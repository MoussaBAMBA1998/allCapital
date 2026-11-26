using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Domain.Reminders;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Reminders;

public sealed class SqliteReminderRepository(Database database):IReminderRepository
{
    private sealed record Contract(long Id,string Reference,string Client,string Phone,string Moto,long Remaining,DateOnly? Due,bool Cancelled);
    public IReadOnlyList<ReminderRecord> RefreshAndList(DateOnly today)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="""
SELECT c.id,c.reference,cl.first_name||' '||cl.last_name,cl.phone1,m.brand||' '||m.model,c.price,
COALESCE((SELECT SUM(p.amount) FROM payments p WHERE p.contract_id=c.id AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)),0),
c.delivery_date,c.months,c.cancelled FROM contracts c JOIN clients cl ON cl.id=c.client_id JOIN motorcycles m ON m.id=c.motorcycle_id
""";
        var contracts=new Dictionary<long,Contract>();using(var r=cmd.ExecuteReader())while(r.Read())
        {
            DateOnly? due=r.IsDBNull(7)?null:ContractRules.DueDate(DateOnly.ParseExact(r.GetString(7),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt32(8));
            contracts.Add(r.GetInt64(0),new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),checked(r.GetInt64(5)-r.GetInt64(6)),due,r.GetInt64(9)!=0));
        }
        foreach(var c in contracts.Values.Where(c=>!c.Cancelled&&c.Remaining>0&&c.Due is not null))
        foreach(var occurrence in ReminderSchedule.Through(c.Due!.Value,today))
        {
            using var insert=db.CreateCommand();insert.Transaction=tx;insert.CommandText="INSERT OR IGNORE INTO reminders(contract_id,kind,scheduled_date) VALUES($contract,$kind,$date)";
            insert.Parameters.AddWithValue("$contract",c.Id);insert.Parameters.AddWithValue("$kind",occurrence.Kind.ToString());insert.Parameters.AddWithValue("$date",occurrence.ScheduledDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));insert.ExecuteNonQuery();
        }
        cmd.Parameters.Clear();cmd.CommandText="SELECT r.id,r.contract_id,r.kind,r.scheduled_date,r.handled_at,a.username FROM reminders r LEFT JOIN accounts a ON a.id=r.handled_by ORDER BY r.scheduled_date,r.id";var result=new List<ReminderRecord>();
        using(var r=cmd.ExecuteReader())while(r.Read())
        {
            if(!contracts.TryGetValue(r.GetInt64(1),out var c)||c.Due is null)continue;
            var date=DateOnly.ParseExact(r.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture);var kind=r.GetString(2);var handled=r.IsDBNull(4)?null:r.GetString(4);
            bool scheduledForCurrentDue=date<=today&&Enum.TryParse<ReminderKind>(kind,out var parsed)&&ReminderSchedule.Matches(c.Due.Value,date,parsed);
            bool relevant=!c.Cancelled&&c.Remaining>0&&scheduledForCurrentDue;
            if(handled is not null||relevant)result.Add(new(r.GetInt64(0),c.Id,c.Reference,c.Client,c.Phone,c.Moto,c.Remaining,c.Due.Value,kind,date,handled,r.IsDBNull(5)?null:r.GetString(5),relevant));
        }
        tx.Commit();return result;
    }
    public void MarkHandled(long id,long actorId,DateOnly today)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="""
SELECT r.kind,r.scheduled_date,c.delivery_date,c.months,c.cancelled,c.price,
COALESCE((SELECT SUM(p.amount) FROM payments p WHERE p.contract_id=c.id AND NOT EXISTS(SELECT 1 FROM payment_reversals x WHERE x.payment_id=p.id)),0)
FROM reminders r JOIN contracts c ON c.id=r.contract_id WHERE r.id=$id AND r.handled_at IS NULL
""";
        cmd.Parameters.AddWithValue("$id",id);
        using(var row=cmd.ExecuteReader())
        {
            if(!row.Read()||row.IsDBNull(2)||row.GetInt64(4)!=0||row.GetInt64(5)<=row.GetInt64(6))throw new InvalidOperationException("Rappel non admissible ou déjà traité.");
            var due=ContractRules.DueDate(DateOnly.ParseExact(row.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture),row.GetInt32(3));
            var date=DateOnly.ParseExact(row.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture);
            if(date>today||!Enum.TryParse<ReminderKind>(row.GetString(0),out var kind)||!ReminderSchedule.Matches(due,date,kind))throw new InvalidOperationException("Ce rappel ne correspond plus à l'échéance actuelle.");
        }
        cmd.Parameters.Clear();
        cmd.CommandText="UPDATE reminders SET handled_at=$time,handled_by=$actor WHERE id=$id AND handled_at IS NULL";cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Rappel introuvable ou déjà traité.");
        cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'ReminderHandled','Reminder',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new { explicitAction=true }));cmd.ExecuteNonQuery();tx.Commit();
    }
}
