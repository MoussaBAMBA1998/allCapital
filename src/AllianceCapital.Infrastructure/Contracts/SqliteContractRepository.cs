using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Contracts;

public sealed class SqliteContractRepository(Database database) : IContractRepository
{
    private static string Date(DateOnly date)=>date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    public ContractRecord Create(ContractInput input,long actorId)
    {
        using var db=database.Open(); using var tx=db.BeginTransaction(deferred:false); using var cmd=db.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="SELECT COUNT(*) FROM clients WHERE id=$id AND archived=0"; cmd.Parameters.AddWithValue("$id",input.ClientId);
        if((long)cmd.ExecuteScalar()! != 1) throw new InvalidOperationException("Client introuvable ou archivé.");
        cmd.Parameters.Clear(); cmd.CommandText="UPDATE motorcycles SET status='SoldAwaitingDelivery' WHERE id=$id AND archived=0 AND status='Available'";
        cmd.Parameters.AddWithValue("$id",input.MotorcycleId);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Moto indisponible.");
        cmd.Parameters.Clear(); cmd.CommandText="""
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months,terms,kind,initial_amount,fixed_schedule)
VALUES($ref,$client,$moto,$price,$date,$months,$terms,$kind,$initial,$fixed); SELECT last_insert_rowid();
""";
        var reference="CON-"+Guid.NewGuid().ToString("N").ToUpperInvariant();
        cmd.Parameters.AddWithValue("$ref",reference); cmd.Parameters.AddWithValue("$client",input.ClientId); cmd.Parameters.AddWithValue("$moto",input.MotorcycleId);
        cmd.Parameters.AddWithValue("$price",input.Price); cmd.Parameters.AddWithValue("$date",Date(input.ContractDate)); cmd.Parameters.AddWithValue("$months",input.Months); cmd.Parameters.AddWithValue("$terms",(object?)input.Terms??DBNull.Value);
        cmd.Parameters.AddWithValue("$kind",input.Kind.ToString());
        cmd.Parameters.AddWithValue("$initial",input.InitialAmount);
        cmd.Parameters.AddWithValue("$fixed",input.Kind != ContractKind.Historical ? 1 : 0);
        var id=(long)cmd.ExecuteScalar()!; Audit(db,tx,actorId,"ContractCreated",id,new { reference,input.ClientId,input.MotorcycleId,input.Price,input.Months });
        var contract=Get(db,tx,id); tx.Commit(); return contract;
    }
    public void Deliver(long id,DateOnly date,string? notes,long actorId)
    {
        using var db=database.Open(); using var tx=db.BeginTransaction(deferred:false); var contract=Get(db,tx,id);
        if(contract.Cancelled || contract.DeliveryDate is not null) throw new InvalidOperationException("La remise ne peut pas être enregistrée pour ce contrat.");
        ContractService.ValidateDeliveryDate(date,contract.ContractDate,contract.Months);
        if (contract.Kind != ContractKind.Historical)
        {
            using var paid = db.CreateCommand();
            paid.Transaction = tx;
            paid.CommandText = """
SELECT COALESCE(SUM(p.amount),0) FROM payments p
WHERE p.contract_id=$contract AND p.payment_date <= $date
AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)
""";
            paid.Parameters.AddWithValue("$contract",id);
            paid.Parameters.AddWithValue("$date",Date(date));
            if ((long)paid.ExecuteScalar()! < ContractRules.RequiredForDelivery(contract.Kind,contract.Price,contract.InitialAmount))
                throw new InvalidOperationException(contract.Kind == ContractKind.Credit
                    ? "La somme initiale doit être intégralement encaissée avant la remise."
                    : "Le contrat doit être entièrement payé avant la remise.");
        }
        using var cmd=db.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="UPDATE contracts SET delivery_date=$date,delivery_notes=$notes WHERE id=$id AND cancelled=0 AND delivery_date IS NULL";
        cmd.Parameters.AddWithValue("$date",Date(date)); cmd.Parameters.AddWithValue("$notes",(object?)notes??DBNull.Value); cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Remise non enregistrée.");
        cmd.Parameters.Clear(); cmd.CommandText="UPDATE motorcycles SET status='Delivered' WHERE id=$id AND status='SoldAwaitingDelivery'"; cmd.Parameters.AddWithValue("$id",contract.MotorcycleId);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Statut de stock incohérent.");
        Audit(db,tx,actorId,"MotorcycleDelivered",id,new { date=Date(date),notes }); tx.Commit();
    }
    public void Cancel(long id,bool returnVerified,string reason,long actorId)
    {
        using var db=database.Open(); using var tx=db.BeginTransaction(deferred:false); var contract=Get(db,tx,id);
        if(contract.Cancelled) throw new InvalidOperationException("Le contrat est déjà annulé.");
        using var cmd=db.CreateCommand(); cmd.Transaction=tx; cmd.CommandText="SELECT COUNT(*) FROM payments WHERE contract_id=$id"; cmd.Parameters.AddWithValue("$id",id);
        if((long)cmd.ExecuteScalar()!>0) throw new InvalidOperationException("Ce contrat comporte des paiements enregistrés. Un traitement administratif hors application est nécessaire.");
        if(contract.DeliveryDate is not null && !returnVerified) throw new InvalidOperationException("Le retour physique de la moto doit être vérifié avant l'annulation.");
        cmd.Parameters.Clear(); cmd.CommandText="UPDATE contracts SET cancelled=1 WHERE id=$id AND cancelled=0"; cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Annulation déjà effectuée.");
        cmd.Parameters.Clear(); cmd.CommandText="UPDATE motorcycles SET status='Available' WHERE id=$id AND status=$expected"; cmd.Parameters.AddWithValue("$id",contract.MotorcycleId);
        cmd.Parameters.AddWithValue("$expected",contract.DeliveryDate is null?"SoldAwaitingDelivery":"Delivered");
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Statut de stock incohérent. Annulation non effectuée.");
        Audit(db,tx,actorId,"ContractCancelled",id,new { reason,returnVerified,motorcycleId=contract.MotorcycleId }); tx.Commit();
    }
    public IReadOnlyList<ContractRecord> Search(string query)
    {
        using var db=database.Open(); using var cmd=db.CreateCommand();
        cmd.CommandText=Select+" WHERE instr(lower(c.reference),lower($q))>0 OR instr(lower(printf('CTR-%04d',c.id)),lower($q))>0 OR instr(lower(cl.last_name),lower($q))>0 OR instr(lower(cl.first_name||' '||cl.last_name),lower($q))>0 OR instr(lower(m.chassis),lower($q))>0 ORDER BY c.id DESC";
        cmd.Parameters.AddWithValue("$q",query); using var r=cmd.ExecuteReader(); var result=new List<ContractRecord>(); while(r.Read()) result.Add(Map(r)); return result;
    }
    private static ContractRecord Get(SqliteConnection db,SqliteTransaction tx,long id)
    {
        using var cmd=db.CreateCommand(); cmd.Transaction=tx; cmd.CommandText=Select+" WHERE c.id=$id"; cmd.Parameters.AddWithValue("$id",id);
        using var r=cmd.ExecuteReader(); return r.Read()?Map(r):throw new InvalidOperationException("Contrat introuvable.");
    }
    internal const string Select="""
SELECT c.id,c.reference,c.client_id,cl.first_name||' '||cl.last_name,c.motorcycle_id,m.brand||' '||m.model||' ('||m.chassis||')',
c.price,COALESCE((SELECT SUM(p.amount) FROM payments p WHERE p.contract_id=c.id AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)),0),
c.contract_date,c.months,c.terms,c.delivery_date,c.cancelled,c.delivery_notes,c.kind,c.initial_amount,c.first_payment_date,c.fixed_schedule FROM contracts c JOIN clients cl ON cl.id=c.client_id JOIN motorcycles m ON m.id=c.motorcycle_id
""";
    internal static ContractRecord Map(SqliteDataReader r)=>new(r.GetInt64(0),r.GetString(1),r.GetInt64(2),r.GetString(3),r.GetInt64(4),r.GetString(5),r.GetInt64(6),r.GetInt64(7),DateOnly.ParseExact(r.GetString(8),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt32(9),r.IsDBNull(10)?null:r.GetString(10),r.IsDBNull(11)?null:DateOnly.ParseExact(r.GetString(11),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt64(12)!=0,r.IsDBNull(13)?null:r.GetString(13),Enum.Parse<ContractKind>(r.GetString(14)),r.GetInt64(15),
        r.IsDBNull(16)?null:DateOnly.ParseExact(r.GetString(16),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetInt64(17)!=0);
    private static void Audit(SqliteConnection db,SqliteTransaction tx,long actor,string action,long id,object details)
    {
        using var cmd=db.CreateCommand(); cmd.Transaction=tx; cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($a,$t,$action,'Contract',$id,$d)";
        cmd.Parameters.AddWithValue("$a",actor);cmd.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$d",JsonSerializer.Serialize(details));cmd.ExecuteNonQuery();
    }
}
