using System.Globalization;
using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Persistence;

namespace AllianceCapital.Infrastructure.Documents;

public sealed class SqliteRegistrationRepository(Database database) : IRegistrationRepository
{
    public IReadOnlyList<DocumentHandover> Handovers(long contractId)
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT kind,handed_over_date FROM document_handovers WHERE contract_id=$id";
        cmd.Parameters.AddWithValue("$id",contractId);
        using var rows = cmd.ExecuteReader();
        var result = new List<DocumentHandover>();
        while (rows.Read())
            result.Add(new(contractId,Enum.Parse<HandoverKind>(rows.GetString(0)),
                DateOnly.ParseExact(rows.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture)));
        return result;
    }

    public void SaveHandovers(long contractId,IReadOnlyDictionary<HandoverKind,DateOnly?> dates,long actorId)
    {
        using var db = database.Open();
        using var tx = db.BeginTransaction(deferred:false);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT contract_date FROM contracts WHERE id=$contract";
        cmd.Parameters.AddWithValue("$contract",contractId);
        if (cmd.ExecuteScalar() is not string start)
            throw new InvalidOperationException("Contrat introuvable.");
        var contractDate = DateOnly.ParseExact(start,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        foreach (var (kind,date) in dates)
        {
            if (date < contractDate) throw new ArgumentException("La remise ne peut pas précéder le contrat.");
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$contract",contractId);
            cmd.Parameters.AddWithValue("$kind",kind.ToString());
            if (date is { } handedOver)
            {
                cmd.CommandText = """
INSERT INTO document_handovers(contract_id,kind,handed_over_date) VALUES($contract,$kind,$date)
ON CONFLICT(contract_id,kind) DO UPDATE SET handed_over_date=excluded.handed_over_date
WHERE handed_over_date<>excluded.handed_over_date
""";
                cmd.Parameters.AddWithValue("$date",handedOver.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            }
            else cmd.CommandText = "DELETE FROM document_handovers WHERE contract_id=$contract AND kind=$kind";
            if (cmd.ExecuteNonQuery() == 0) continue;
            cmd.Parameters.Clear();
            cmd.CommandText = """
INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details)
VALUES($actor,$time,'DocumentHandoverUpdated','Contract',$id,$details)
""";
            cmd.Parameters.AddWithValue("$actor",actorId);
            cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id",contractId);
            cmd.Parameters.AddWithValue("$details",System.Text.Json.JsonSerializer.Serialize(new { kind=kind.ToString(),date }));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
