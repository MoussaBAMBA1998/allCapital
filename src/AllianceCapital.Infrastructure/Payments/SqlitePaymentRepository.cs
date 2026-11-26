using System.Globalization;
using System.Text.Json;
using AllianceCapital.Application.Payments;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Payments;

public sealed class SqlitePaymentRepository(Database database) : IPaymentRepository
{
    public T InTransaction<T>(Func<IPaymentTransaction, T> work)
    {
        using var db = database.Open();
        using var transaction = db.BeginTransaction(deferred: false);
        var result = work(new Transaction(db, transaction));
        transaction.Commit();
        return result;
    }

    public IReadOnlyList<PaymentHistoryItem> GetHistory(long contractId)
    {
        using var db=database.Open(); using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT p.id,p.reference,p.amount,p.payment_date,p.method,p.transaction_reference,p.notes,EXISTS(SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id) FROM payments p WHERE p.contract_id=$id ORDER BY p.payment_date,p.id";
        cmd.Parameters.AddWithValue("$id",contractId); using var reader=cmd.ExecuteReader(); var result=new List<PaymentHistoryItem>();
        while(reader.Read())result.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetInt64(2),DateOnly.ParseExact(reader.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture),reader.GetString(4),reader.IsDBNull(5)?null:reader.GetString(5),reader.IsDBNull(6)?null:reader.GetString(6),reader.GetInt64(7)!=0));
        return result;
    }

    private sealed class Transaction(SqliteConnection db, SqliteTransaction transaction) : IPaymentTransaction
    {
        public ContractPaymentState? GetContract(long id)
        {
            using var cmd = db.CreateCommand(); cmd.Transaction = transaction;
            cmd.CommandText = """
SELECT c.price,c.cancelled,COALESCE((SELECT SUM(p.amount) FROM payments p
 WHERE p.contract_id=c.id AND NOT EXISTS (SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)),0)
FROM contracts c WHERE c.id=$id
""";
            cmd.Parameters.AddWithValue("$id", id);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? new ContractPaymentState(reader.GetInt64(0), reader.GetInt64(2), reader.GetInt64(1) != 0) : null;
        }
        public void InsertPayment(string reference, PaymentRequest payment, long actorId)
        {
            using var cmd = db.CreateCommand(); cmd.Transaction = transaction;
            cmd.CommandText = """
INSERT INTO payments(reference,operation_id,contract_id,amount,payment_date,method,transaction_reference,notes,created_by,created_at)
VALUES($ref,$op,$contract,$amount,$date,$method,$transaction,$notes,$actor,$created)
""";
            cmd.Parameters.AddWithValue("$ref", reference); cmd.Parameters.AddWithValue("$op", payment.OperationId);
            cmd.Parameters.AddWithValue("$contract", payment.ContractId); cmd.Parameters.AddWithValue("$amount", payment.Amount);
            cmd.Parameters.AddWithValue("$date", payment.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$method", payment.Method.Trim());
            cmd.Parameters.AddWithValue("$transaction", (object?)payment.TransactionReference ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$notes", (object?)payment.Notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$actor", actorId); cmd.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
        public void RecordAudit(long actorId, string reference, long contractId, long amount)
        {
            using var cmd = db.CreateCommand(); cmd.Transaction = transaction;
            cmd.CommandText = "INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,'PaymentRecorded','Contract',$id,$details)";
            cmd.Parameters.AddWithValue("$actor", actorId); cmd.Parameters.AddWithValue("$time", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id", contractId); cmd.Parameters.AddWithValue("$details", JsonSerializer.Serialize(new { reference, amount }));
            cmd.ExecuteNonQuery();
        }
    }
}
