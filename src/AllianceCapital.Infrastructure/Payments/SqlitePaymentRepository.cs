using AllianceCapital.Domain.Reminders;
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

    public PaymentScheduleData GetSchedule(long contractId)
    {
        using var db = database.Open();
        using var tx = db.BeginTransaction(deferred:true);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$id",contractId);
        cmd.CommandText = "SELECT contract_date,first_payment_date,months,price,initial_amount,fixed_schedule FROM contracts WHERE id=$id";
        var payments = new List<ScheduledPayment>();
        PaymentScheduleData data;
        static DateOnly Date(string value) => DateOnly.ParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidOperationException("Contrat introuvable.");
            data = new(Date(row.GetString(0)),row.IsDBNull(1)?null:Date(row.GetString(1)),
                row.GetInt32(2),row.GetInt64(3),row.GetInt64(4),row.GetInt64(5)!=0,payments);
        }

        cmd.CommandText = """
SELECT p.payment_date,p.amount FROM payments p WHERE p.contract_id=$id
AND NOT EXISTS (SELECT 1 FROM payment_reversals r WHERE r.payment_id=p.id)
ORDER BY p.payment_date,p.id
""";
        using (var rows = cmd.ExecuteReader())
            while (rows.Read()) payments.Add(new(Date(rows.GetString(0)),rows.GetInt64(1)));
        tx.Commit();
        return data;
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
        public PaymentReceipt? FindReplay(PaymentRequest request, long actorId, long remaining)
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
SELECT reference,contract_id,amount,payment_date,method,transaction_reference,notes,created_by
FROM payments WHERE operation_id=$operation
""";
            cmd.Parameters.AddWithValue("$operation", request.OperationId);
            using var row = cmd.ExecuteReader();
            if (!row.Read()) return null;
            var stored = new PaymentRequest(request.OperationId,row.GetInt64(1),row.GetInt64(2),
                DateOnly.ParseExact(row.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture),row.GetString(4),
                row.IsDBNull(5)?null:row.GetString(5),row.IsDBNull(6)?null:row.GetString(6));
            if (stored != request || row.GetInt64(7) != actorId)
                throw new InvalidOperationException("Cet identifiant correspond à une autre opération.");
            return new PaymentReceipt(row.GetString(0),stored.Amount,remaining);
        }

        public void InsertPayment(string reference, PaymentRequest payment, long actorId)
        {
            using var cmd = db.CreateCommand(); cmd.Transaction = transaction;
            cmd.CommandText = """
INSERT INTO payments(reference,operation_id,contract_id,amount,payment_date,method,transaction_reference,notes,created_by,created_at)
VALUES($ref,$op,$contract,$amount,$date,$method,$transaction,$notes,$actor,$created);
UPDATE contracts SET first_payment_date=$date
WHERE id=$contract AND kind<>'Historical' AND first_payment_date IS NULL;
""";
            cmd.Parameters.AddWithValue("$ref", reference); cmd.Parameters.AddWithValue("$op", payment.OperationId);
            cmd.Parameters.AddWithValue("$contract", payment.ContractId); cmd.Parameters.AddWithValue("$amount", payment.Amount);
            cmd.Parameters.AddWithValue("$date", payment.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$method", payment.Method.Trim());
            cmd.Parameters.AddWithValue("$transaction", (object?)payment.TransactionReference ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$notes", (object?)payment.Notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$actor", actorId); cmd.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));
            using var dates = db.CreateCommand();
            dates.Transaction = transaction;
            dates.CommandText = "SELECT contract_date,months,kind FROM contracts WHERE id=$contract";
            dates.Parameters.AddWithValue("$contract",payment.ContractId);
            using (var row = dates.ExecuteReader())
            {
                if (row.Read() && row.GetString(2) != "Historical")
                {
                    if (payment.Date < DateOnly.ParseExact(row.GetString(0),"yyyy-MM-dd",CultureInfo.InvariantCulture))
                        throw new ArgumentException("Le paiement ne peut pas précéder le contrat.");
                    try { _ = payment.Date.AddDays(30 * row.GetInt32(1)); }
                    catch (ArgumentOutOfRangeException) { throw new ArgumentException("La date du paiement dépasse le calendrier pris en charge."); }
                }
            }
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
