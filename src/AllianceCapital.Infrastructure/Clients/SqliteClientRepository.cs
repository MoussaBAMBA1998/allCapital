using System.Text.Json;
using AllianceCapital.Application.Clients;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Clients;

public sealed class SqliteClientRepository(Database database) : IClientRepository
{
    public ClientRecord Create(ClientInput input, long actorId)
    {
        using var db = database.Open(); using var tx = db.BeginTransaction(deferred: false); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        string reference = "CLI-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        cmd.CommandText = """
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2)
VALUES($ref,$first,$last,$p1,$p2,$address,$wf,$wl,$wp1,$wp2); SELECT last_insert_rowid();
""";
        cmd.Parameters.AddWithValue("$ref", reference); Bind(cmd, input);
        long id = (long)cmd.ExecuteScalar()!;
        Audit(db, tx, actorId, "ClientCreated", id, new { reference });
        tx.Commit(); return new(id, reference, input);
    }
    public void Update(long id, Func<ClientInput, ClientInput> validateAgainstCurrent, long actorId)
    {
        ArgumentNullException.ThrowIfNull(validateAgainstCurrent);
        using var db = database.Open(); using var tx = db.BeginTransaction(deferred: false); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2 FROM clients WHERE id=$id AND archived=0";
        cmd.Parameters.AddWithValue("$id", id);
        ClientInput current;
        using (var reader = cmd.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidOperationException("Client introuvable ou archivé.");
            current = new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8));
        }
        ClientInput input = validateAgainstCurrent(current);
        cmd.Parameters.Clear();
        cmd.CommandText = """
UPDATE clients SET first_name=$first,last_name=$last,phone1=$p1,phone2=$p2,address=$address,
witness_first_name=$wf,witness_last_name=$wl,witness_phone1=$wp1,witness_phone2=$wp2 WHERE id=$id AND archived=0
""";
        cmd.Parameters.AddWithValue("$id", id); Bind(cmd, input);
        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Client introuvable ou archivé.");
        Audit(db, tx, actorId, "ClientUpdated", id, new { }); tx.Commit();
    }
    public IReadOnlyList<ClientRecord> Search(string search)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
SELECT id,reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2
FROM clients WHERE archived=0 AND (instr(lower(reference),lower($s))>0 OR instr(lower(printf('CLI-%04d',id)),lower($s))>0 OR
instr(lower(first_name),lower($s))>0 OR instr(lower(last_name),lower($s))>0 OR
instr(lower(first_name||' '||last_name),lower($s))>0 OR instr(lower(last_name||' '||first_name),lower($s))>0 OR
instr(phone1,$s)>0 OR instr(phone2,$s)>0)
ORDER BY last_name,first_name,id
""";
        cmd.Parameters.AddWithValue("$s", search); using var reader = cmd.ExecuteReader();
        var results = new List<ClientRecord>();
        while (reader.Read()) results.Add(new(reader.GetInt64(0), reader.GetString(1), new(reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetString(10))));
        return results;
    }
    private static void Bind(SqliteCommand cmd, ClientInput c)
    {
        cmd.Parameters.AddWithValue("$first", c.FirstName); cmd.Parameters.AddWithValue("$last", c.LastName);
        cmd.Parameters.AddWithValue("$p1", c.Phone1); cmd.Parameters.AddWithValue("$p2", c.Phone2); cmd.Parameters.AddWithValue("$address", c.Address);
        cmd.Parameters.AddWithValue("$wf", c.WitnessFirstName); cmd.Parameters.AddWithValue("$wl", c.WitnessLastName);
        cmd.Parameters.AddWithValue("$wp1", c.WitnessPhone1); cmd.Parameters.AddWithValue("$wp2", c.WitnessPhone2);
    }
    private static void Audit(SqliteConnection db, SqliteTransaction tx, long actor, string action, long id, object details)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,$action,'Client',$id,$details)";
        cmd.Parameters.AddWithValue("$actor", actor); cmd.Parameters.AddWithValue("$time", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$action", action); cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$details", JsonSerializer.Serialize(details)); cmd.ExecuteNonQuery();
    }
}
