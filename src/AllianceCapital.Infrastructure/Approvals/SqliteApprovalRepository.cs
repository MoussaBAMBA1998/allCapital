using AllianceCapital.Application.Contracts;
using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Domain.Payments;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Approvals;

public sealed class SqliteApprovalRepository(Database database):IApprovalRepository
{
    private sealed record PaymentProposal(long ContractId,long OldAmount,string OldDate,string OldMethod,string? OldReference,string? OldNotes,long Amount,string Date,string Method,string? Reference,string? Notes);
    private sealed record ExpenseProposal(ExpenseInput Original,ExpenseInput Proposed);
    private sealed record DeliveryProposal(string OldDate,string? OldNotes,string Date,string? Notes);
    private static string Date(DateOnly d)=>d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static string Now()=>DateTimeOffset.UtcNow.ToString("O");
    public long RequestPayment(PaymentCorrection input,long actorId)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="""
SELECT p.contract_id,p.amount,p.payment_date,p.method,p.transaction_reference,p.notes,c.cancelled,
EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)
FROM payments p JOIN contracts c ON c.id=p.contract_id WHERE p.id=$id
""";cmd.Parameters.AddWithValue("$id",input.PaymentId);
        PaymentProposal proposal;
        using(var r=cmd.ExecuteReader())
        {
            if(!r.Read()||r.GetInt64(6)!=0||r.GetInt64(7)!=0)throw new InvalidOperationException("Paiement introuvable, annulé ou contrat annulé.");
            proposal=new(r.GetInt64(0),r.GetInt64(1),r.GetString(2),r.GetString(3),r.IsDBNull(4)?null:r.GetString(4),r.IsDBNull(5)?null:r.GetString(5),input.Amount,Date(input.Date),input.Method,input.TransactionReference,input.Notes);
        }
        var id=InsertRequest(db,tx,"PaymentCorrection",input.PaymentId,JsonSerializer.Serialize(proposal),input.Reason,actorId);
        Audit(db,tx,actorId,"CorrectionRequested",id,new{kind="PaymentCorrection",input.PaymentId,proposal});tx.Commit();return id;
    }
    public long RequestDelivery(DeliveryCorrection input,long actorId)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT delivery_date,delivery_notes,contract_date,months,cancelled FROM contracts WHERE id=$id";cmd.Parameters.AddWithValue("$id",input.ContractId);
        DeliveryProposal proposal;
        using(var r=cmd.ExecuteReader())
        {
            if(!r.Read()||r.IsDBNull(0)||r.GetInt64(4)!=0)throw new InvalidOperationException("Contrat annulé ou remise non enregistrée.");
            var contractDate=DateOnly.ParseExact(r.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture);
            ContractService.ValidateDeliveryDate(input.Date,contractDate,r.GetInt32(3));
            proposal=new(r.GetString(0),r.IsDBNull(1)?null:r.GetString(1),Date(input.Date),input.Notes);
        }
        var id=InsertRequest(db,tx,"DeliveryCorrection",input.ContractId,JsonSerializer.Serialize(proposal),input.Reason,actorId);
        Audit(db,tx,actorId,"CorrectionRequested",id,new{kind="DeliveryCorrection",input.ContractId,proposal});tx.Commit();return id;
    }
    public long RequestExpense(ExpenseCorrection input,long actorId)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);
        var original=GetCurrentExpense(db,tx,input.ExpenseId);
        var proposal=new ExpenseProposal(original,input.Proposed);
        var id=InsertRequest(db,tx,"ExpenseCorrection",input.ExpenseId,JsonSerializer.Serialize(proposal),input.Reason,actorId);
        Audit(db,tx,actorId,"CorrectionRequested",id,new{kind="ExpenseCorrection",input.ExpenseId,proposal});tx.Commit();return id;
    }
    public IReadOnlyList<ApprovalRecord> List()
    {
        using var db=database.Open();using var cmd=db.CreateCommand();cmd.CommandText="""
SELECT a.id,a.kind,a.target_id,a.proposed_data,a.request_reason,requester.username,a.requested_at,a.status,decider.username,a.decided_at,a.decision_reason,CASE WHEN a.kind='DeliveryCorrection' THEN a.target_id ELSE p.contract_id END
FROM approval_requests a JOIN accounts requester ON requester.id=a.requested_by LEFT JOIN accounts decider ON decider.id=a.decided_by
LEFT JOIN payments p ON a.kind='PaymentCorrection' AND p.id=a.target_id
WHERE a.kind IN ('PaymentCorrection','DeliveryCorrection','ExpenseCorrection') ORDER BY a.id DESC
""";using var r=cmd.ExecuteReader();var result=new List<ApprovalRecord>();
        while(r.Read())result.Add(new(r.GetInt64(0),r.GetString(1),r.GetInt64(2),r.GetString(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.IsDBNull(8)?null:r.GetString(8),r.IsDBNull(9)?null:r.GetString(9),r.IsDBNull(10)?null:r.GetString(10),r.IsDBNull(11)?null:r.GetInt64(11)));return result;
    }
    public void Decide(long requestId,bool approve,string? reason,long actorId)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT kind,target_id,proposed_data,request_reason,status FROM approval_requests WHERE id=$id";cmd.Parameters.AddWithValue("$id",requestId);
        string kind,data,requestReason,status;long target;
        using(var r=cmd.ExecuteReader()) {if(!r.Read())throw new InvalidOperationException("Demande introuvable.");kind=r.GetString(0);target=r.GetInt64(1);data=r.GetString(2);requestReason=r.GetString(3);status=r.GetString(4);}
        if(status!="Pending")throw new InvalidOperationException("La demande a déjà été traitée.");
        if(kind is not ("PaymentCorrection" or "DeliveryCorrection" or "ExpenseCorrection"))throw new InvalidOperationException("Type de demande non pris en charge.");
        if(approve)
        {
            if(kind=="PaymentCorrection")ApplyPayment(db,tx,target,JsonSerializer.Deserialize<PaymentProposal>(data)??throw new InvalidOperationException("Demande invalide."),requestId,requestReason,actorId);
            else if(kind=="DeliveryCorrection")ApplyDelivery(db,tx,target,JsonSerializer.Deserialize<DeliveryProposal>(data)??throw new InvalidOperationException("Demande invalide."),requestId,actorId);
            else ApplyExpense(db,tx,target,JsonSerializer.Deserialize<ExpenseProposal>(data)??throw new InvalidOperationException("Demande invalide."),requestId,actorId);
        }
        cmd.Parameters.Clear();cmd.CommandText="UPDATE approval_requests SET status=$status,decided_by=$actor,decided_at=$time,decision_reason=$reason WHERE id=$id AND status='Pending'";
        cmd.Parameters.AddWithValue("$status",approve?"Approved":"Rejected");cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$time",Now());cmd.Parameters.AddWithValue("$reason",(object?)reason??DBNull.Value);cmd.Parameters.AddWithValue("$id",requestId);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Demande déjà traitée.");
        Audit(db,tx,actorId,approve?"CorrectionApproved":"CorrectionRejected",requestId,new{kind,target,reason});tx.Commit();
    }
    private static void ApplyPayment(SqliteConnection db,SqliteTransaction tx,long paymentId,PaymentProposal p,long requestId,string requestReason,long actor)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="""
SELECT p.contract_id,p.amount,c.price,c.cancelled,EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id),
COALESCE((SELECT SUM(x.amount) FROM payments x WHERE x.contract_id=c.id AND NOT EXISTS(SELECT 1 FROM payment_reversals z WHERE z.payment_id=x.id)),0)
FROM payments p JOIN contracts c ON c.id=p.contract_id WHERE p.id=$id
""";cmd.Parameters.AddWithValue("$id",paymentId);long paid,price,old;
        using(var r=cmd.ExecuteReader())
        {
            if(!r.Read()||r.GetInt64(0)!=p.ContractId||r.GetInt64(1)!=p.OldAmount||r.GetInt64(3)!=0||r.GetInt64(4)!=0)throw new InvalidOperationException("Le paiement n'est plus valide pour correction.");
            old=r.GetInt64(1);price=r.GetInt64(2);paid=r.GetInt64(5);
        }
        PaymentRules.ValidateNewPayment(price,checked(paid-old),p.Amount);
        cmd.Parameters.Clear();
        cmd.CommandText = """
SELECT c.kind,c.initial_amount,c.contract_date,c.delivery_date,
COALESCE((SELECT SUM(other.amount) FROM payments other
 WHERE other.contract_id=c.id AND other.id<>p.id AND other.payment_date<=c.delivery_date
 AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=other.id)),0)
FROM payments p JOIN contracts c ON c.id=p.contract_id WHERE p.id=$id
""";
        cmd.Parameters.AddWithValue("$id",paymentId);
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidOperationException("Paiement introuvable.");
            var kind = Enum.Parse<ContractKind>(row.GetString(0));
            if (kind != ContractKind.Historical && string.CompareOrdinal(p.Date,row.GetString(2)) < 0)
                throw new InvalidOperationException("Le paiement ne peut pas précéder le contrat.");
            if (kind != ContractKind.Historical && !row.IsDBNull(3))
            {
                long atDelivery = checked(row.GetInt64(4) + (string.CompareOrdinal(p.Date,row.GetString(3)) <= 0 ? p.Amount : 0));
                if (atDelivery < ContractRules.RequiredForDelivery(kind,price,row.GetInt64(1)))
                    throw new InvalidOperationException("Cette correction rendrait la remise irrégulière.");
            }
        }
        cmd.Parameters.Clear();cmd.CommandText="INSERT INTO payment_reversals(payment_id,approved_by,reason,created_at) VALUES($id,$actor,$reason,$time)";
        cmd.Parameters.AddWithValue("$id",paymentId);cmd.Parameters.AddWithValue("$actor",actor);cmd.Parameters.AddWithValue("$reason",requestReason);cmd.Parameters.AddWithValue("$time",Now());cmd.ExecuteNonQuery();
        string newReference="PAY-"+Guid.NewGuid().ToString("N").ToUpperInvariant();
        cmd.Parameters.Clear();cmd.CommandText="""
INSERT INTO payments(reference,operation_id,contract_id,amount,payment_date,method,transaction_reference,notes,created_by,created_at)
VALUES($ref,$op,$contract,$amount,$date,$method,$transaction,$notes,$actor,$time); SELECT last_insert_rowid();
""";cmd.Parameters.AddWithValue("$ref",newReference);cmd.Parameters.AddWithValue("$op","correction-"+requestId);cmd.Parameters.AddWithValue("$contract",p.ContractId);cmd.Parameters.AddWithValue("$amount",p.Amount);cmd.Parameters.AddWithValue("$date",p.Date);cmd.Parameters.AddWithValue("$method",p.Method);cmd.Parameters.AddWithValue("$transaction",(object?)p.Reference??DBNull.Value);cmd.Parameters.AddWithValue("$notes",(object?)p.Notes??DBNull.Value);cmd.Parameters.AddWithValue("$actor",actor);cmd.Parameters.AddWithValue("$time",Now());long replacement=(long)cmd.ExecuteScalar()!;
        Audit(db,tx,actor,"PaymentCorrected",paymentId,new{requestId,replacement,newReference,oldAmount=old,newAmount=p.Amount,contractId=p.ContractId});
    }
    private static void ApplyDelivery(SqliteConnection db,SqliteTransaction tx,long id,DeliveryProposal p,long requestId,long actor)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="""
SELECT delivery_date,delivery_notes,contract_date,months,cancelled,kind,price,initial_amount,
COALESCE((SELECT SUM(p.amount) FROM payments p
 WHERE p.contract_id=contracts.id AND p.payment_date<=$date
 AND NOT EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)),0)
FROM contracts WHERE id=$id
""";cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$date",p.Date);
        using(var r=cmd.ExecuteReader())
        {
            if(!r.Read()||r.IsDBNull(0)||r.GetInt64(4)!=0||r.GetString(0)!=p.OldDate||(r.IsDBNull(1)?null:r.GetString(1))!=p.OldNotes)throw new InvalidOperationException("La remise a changé depuis la demande.");
            var date=DateOnly.ParseExact(p.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture);if(date<DateOnly.ParseExact(r.GetString(2),"yyyy-MM-dd",CultureInfo.InvariantCulture))throw new InvalidOperationException("La remise ne peut pas précéder le contrat.");_=ContractRules.DueDate(date,r.GetInt32(3));
            var kind = Enum.Parse<ContractKind>(r.GetString(5));
            if (r.GetInt64(8) < ContractRules.RequiredForDelivery(kind,r.GetInt64(6),r.GetInt64(7)))
                throw new InvalidOperationException("La condition de paiement n’était pas remplie à cette date.");
        }
        cmd.Parameters.Clear();cmd.CommandText="UPDATE contracts SET delivery_date=$date,delivery_notes=$notes WHERE id=$id AND cancelled=0";cmd.Parameters.AddWithValue("$date",p.Date);cmd.Parameters.AddWithValue("$notes",(object?)p.Notes??DBNull.Value);cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Correction de remise impossible.");
        Audit(db,tx,actor,"DeliveryCorrected",id,new{requestId,originalDate=p.OldDate,originalNotes=p.OldNotes,newDate=p.Date,newNotes=p.Notes});
    }
    private static ExpenseInput GetCurrentExpense(SqliteConnection db,SqliteTransaction tx,long id)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT expense_date,category,amount,description,motorcycle_id,contract_id FROM expenses e WHERE e.id=$id AND NOT EXISTS(SELECT 1 FROM expense_corrections x WHERE x.original_id=e.id)";
        cmd.Parameters.AddWithValue("$id",id);using var r=cmd.ExecuteReader();
        if(!r.Read())throw new InvalidOperationException("Dépense introuvable ou déjà corrigée.");
        return new(DateOnly.ParseExact(r.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.GetString(1),r.GetInt64(2),r.GetString(3),r.IsDBNull(4)?null:r.GetInt64(4),r.IsDBNull(5)?null:r.GetInt64(5));
    }
    private static void ApplyExpense(SqliteConnection db,SqliteTransaction tx,long id,ExpenseProposal p,long requestId,long actor)
    {
        if(GetCurrentExpense(db,tx,id)!=p.Original)throw new InvalidOperationException("La dépense a changé depuis la demande.");
        var value=ExpenseService.Validate(p.Proposed);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO expenses(expense_date,category,amount,description,motorcycle_id,contract_id) VALUES($date,$category,$amount,$description,$moto,$contract); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$date",Date(value.Date));cmd.Parameters.AddWithValue("$category",value.Category);cmd.Parameters.AddWithValue("$amount",value.Amount);cmd.Parameters.AddWithValue("$description",value.Description);cmd.Parameters.AddWithValue("$moto",(object?)value.MotorcycleId??DBNull.Value);cmd.Parameters.AddWithValue("$contract",(object?)value.ContractId??DBNull.Value);
        var replacement=(long)cmd.ExecuteScalar()!;cmd.Parameters.Clear();cmd.CommandText="INSERT INTO expense_corrections(original_id,replacement_id,request_id) VALUES($id,$replacement,$request)";
        cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$replacement",replacement);cmd.Parameters.AddWithValue("$request",requestId);cmd.ExecuteNonQuery();
        Audit(db,tx,actor,"ExpenseCorrected",requestId,new{originalId=id,replacementId=replacement,p.Original,p.Proposed});
    }
    private static long InsertRequest(SqliteConnection db,SqliteTransaction tx,string kind,long target,string data,string reason,long actor)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO approval_requests(kind,target_id,proposed_data,request_reason,requested_by,requested_at,status) VALUES($kind,$target,$data,$reason,$actor,$time,'Pending'); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$kind",kind);cmd.Parameters.AddWithValue("$target",target);cmd.Parameters.AddWithValue("$data",data);cmd.Parameters.AddWithValue("$reason",reason);cmd.Parameters.AddWithValue("$actor",actor);cmd.Parameters.AddWithValue("$time",Now());return (long)cmd.ExecuteScalar()!;
    }
    private static void Audit(SqliteConnection db,SqliteTransaction tx,long actor,string action,long id,object details)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,$action,'Approval',$id,$details)";
        cmd.Parameters.AddWithValue("$actor",actor);cmd.Parameters.AddWithValue("$time",Now());cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(details));cmd.ExecuteNonQuery();
    }
}
