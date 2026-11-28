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
    private sealed record Contract(long Id,string Client,string Phone,string Moto,long Remaining,DateOnly? Due,bool Cancelled, ContractKind Kind, int Months, long Price, long InitialAmount, DateOnly? Anchor, DateOnly ContractDate, bool FixedSchedule);
    public IReadOnlyList<ReminderRecord> RefreshAndList(DateOnly today)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="""
SELECT c.id,cl.first_name||' '||cl.last_name,cl.phone1,m.brand||' '||m.model,c.price,
COALESCE((SELECT SUM(p.amount) FROM payments p WHERE p.contract_id=c.id AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)),0),
c.delivery_date,c.months,c.cancelled,c.kind,c.initial_amount,c.first_payment_date,c.contract_date,c.fixed_schedule FROM contracts c JOIN clients cl ON cl.id=c.client_id JOIN motorcycles m ON m.id=c.motorcycle_id
""";
        var contracts=new Dictionary<long,Contract>();using(var r=cmd.ExecuteReader())while(r.Read())
        {
            DateOnly? due=r.IsDBNull(6)?null:ContractRules.DueDate(DateOnly.ParseExact(r.GetString(6),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt32(7));
            contracts.Add(r.GetInt64(0),new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetString(3),checked(r.GetInt64(4)-r.GetInt64(5)),due,r.GetInt64(8)!=0,Enum.Parse<ContractKind>(r.GetString(9)),r.GetInt32(7),r.GetInt64(4),r.GetInt64(10),
                r.IsDBNull(11)?null:DateOnly.ParseExact(r.GetString(11),"yyyy-MM-dd",CultureInfo.InvariantCulture),
                DateOnly.ParseExact(r.GetString(12),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt64(13)!=0));
        }
        var installments = new Dictionary<(long Contract, DateOnly Due), long>();
        void Insert(long contract, string kind, DateOnly date, DateOnly due)
        {
            using var insert=db.CreateCommand();
            insert.Transaction=tx;
            insert.CommandText="INSERT OR IGNORE INTO reminders(contract_id,kind,scheduled_date,due_date) VALUES($contract,$kind,$date,$due)";
            insert.Parameters.AddWithValue("$contract",contract);
            insert.Parameters.AddWithValue("$kind",kind);
            insert.Parameters.AddWithValue("$date",date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            insert.Parameters.AddWithValue("$due",due.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            insert.ExecuteNonQuery();
        }

        foreach (var c in contracts.Values)
        {
            if (c.Kind == ContractKind.Historical)
            {
                if (!c.Cancelled && c.Remaining > 0 && c.Due is { } due)
                    foreach (var occurrence in ReminderSchedule.Through(due,today))
                        Insert(c.Id,occurrence.Kind.ToString(),occurrence.ScheduledDate,due);
                continue;
            }
            if (c.Anchor is not { } anchor) continue;
            using var paymentQuery = db.CreateCommand();
            paymentQuery.Transaction = tx;
            paymentQuery.CommandText = """
SELECT payment_date,amount FROM payments p
WHERE contract_id=$id AND payment_date<=$today
AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)
ORDER BY payment_date,id
""";
            paymentQuery.Parameters.AddWithValue("$id",c.Id);
            paymentQuery.Parameters.AddWithValue("$today",today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            var payments = new List<ScheduledPayment>();
            using (var rows = paymentQuery.ExecuteReader())
                while (rows.Read()) payments.Add(new(DateOnly.ParseExact(rows.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture),rows.GetInt64(1)));

            var schedule = c.FixedSchedule
                ? FixedSchedule.Allocate(c.ContractDate,anchor,c.Months,c.Price,c.InitialAmount,payments)
                    .Where(item=>item.Number>0)
                    .Select(item=>new Installment(item.Due!.Value,item.Amount,item.Unpaid,item.SettledOn))
                : MonthlySchedule.Calculate(anchor,c.Months,c.Price,c.InitialAmount,payments);
            foreach (var item in schedule)
            {
                installments[(c.Id,item.Due)] = item.Unpaid;
                if (c.Cancelled || item.Amount == 0 || (c.FixedSchedule && item.Unpaid == 0)) continue;
                var reminder = item.Due.AddDays(-1);
                var through = item.SettledOn is { } paid ? paid.AddDays(-1) : today;
                if (reminder <= through) Insert(c.Id,"Monthly",reminder,item.Due);
                for (int day = item.Due.DayNumber + 1; day <= through.DayNumber; day += 7)
                    Insert(c.Id,$"MonthlyOverdue{(item.Due.DayNumber-anchor.DayNumber)/30}",DateOnly.FromDayNumber(day),item.Due);
            }
        }
        cmd.Parameters.Clear();cmd.CommandText="SELECT r.id,r.contract_id,r.kind,r.scheduled_date,r.handled_at,a.username,r.due_date FROM reminders r LEFT JOIN accounts a ON a.id=r.handled_by ORDER BY r.scheduled_date,r.id";var result=new List<ReminderRecord>();
        using(var r=cmd.ExecuteReader())while(r.Read())
        {
            if (!contracts.TryGetValue(r.GetInt64(1),out var c)) continue;
            var date=DateOnly.ParseExact(r.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture);
            var kind=r.GetString(2);
            var handled=r.IsDBNull(4)?null:r.GetString(4);
            DateOnly? due = r.IsDBNull(6) ? c.Due : DateOnly.ParseExact(r.GetString(6),"yyyy-MM-dd",CultureInfo.InvariantCulture);
            if (due is null) continue;
            bool monthly = c.Kind != ContractKind.Historical;
            long remaining = monthly ? installments.GetValueOrDefault((c.Id,due.Value)) : c.Remaining;
            bool relevant = !c.Cancelled && remaining > 0 && date <= today && (monthly ||
                (c.Due == due && Enum.TryParse<ReminderKind>(kind,out var parsed) && ReminderSchedule.Matches(due.Value,date,parsed)));
            if (kind.StartsWith("Monthly",StringComparison.Ordinal)) kind = kind == "Monthly" ? "Rappel mensuel" : "Relance hebdomadaire";
            result.Add(new(r.GetInt64(0),c.Id,ContractRules.ShortReference(c.Id),c.Client,c.Phone,c.Moto,remaining,due.Value,kind,date,handled,r.IsDBNull(5)?null:r.GetString(5),relevant));
        }
        tx.Commit();return result;
    }
    public void MarkHandled(long id,long actorId,DateOnly today)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT scheduled_date FROM reminders WHERE id=$id AND handled_at IS NULL";
        cmd.Parameters.AddWithValue("$id",id);
        if (cmd.ExecuteScalar() is not string date ||
            DateOnly.ParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture)>today)
            throw new InvalidOperationException("Rappel non admissible ou déjà traité.");
        cmd.Parameters.Clear();
        cmd.CommandText="UPDATE reminders SET handled_at=$time,handled_by=$actor WHERE id=$id AND handled_at IS NULL";cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Rappel introuvable ou déjà traité.");
        cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'ReminderHandled','Reminder',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new { explicitAction=true }));cmd.ExecuteNonQuery();tx.Commit();
    }
}
