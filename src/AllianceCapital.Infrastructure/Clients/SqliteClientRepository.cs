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
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2,cnib,map_location,witness_cnib,witness_location,home_photo,home_photo_format)
VALUES($ref,$first,$last,$p1,$p2,$address,$wf,$wl,$wp1,$wp2,$cnib,$location,$wcnib,$wlocation,$photo,$format); SELECT last_insert_rowid();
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
        cmd.CommandText = "SELECT first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2,cnib,map_location,witness_cnib,witness_location FROM clients WHERE id=$id AND archived=0";
        cmd.Parameters.AddWithValue("$id", id);
        ClientInput current;
        using (var reader = cmd.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidOperationException("Client introuvable ou archivé.");
            current = Map(reader,0);
        }
        ClientInput input = validateAgainstCurrent(current);
        cmd.Parameters.Clear();
        cmd.CommandText = """
UPDATE clients SET first_name=$first,last_name=$last,phone1=$p1,phone2=$p2,address=$address,
witness_first_name=$wf,witness_last_name=$wl,witness_phone1=$wp1,witness_phone2=$wp2,cnib=$cnib,map_location=$location,witness_cnib=$wcnib,witness_location=$wlocation,
home_photo=COALESCE($photo,home_photo),home_photo_format=COALESCE($format,home_photo_format) WHERE id=$id AND archived=0
""";
        cmd.Parameters.AddWithValue("$id", id); Bind(cmd, input);
        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Client introuvable ou archivé.");
        Audit(db, tx, actorId, "ClientUpdated", id, new { }); tx.Commit();
    }
    public IReadOnlyList<ClientRecord> Search(string search)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
SELECT id,reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2,cnib,map_location,witness_cnib,witness_location
FROM clients WHERE archived=0 AND (instr(lower(reference),lower($s))>0 OR instr(lower(printf('CLI-%04d',id)),lower($s))>0 OR
instr(lower(first_name),lower($s))>0 OR instr(lower(last_name),lower($s))>0 OR
instr(lower(first_name||' '||last_name),lower($s))>0 OR instr(lower(last_name||' '||first_name),lower($s))>0 OR
instr(phone1,$s)>0 OR instr(phone2,$s)>0)
ORDER BY last_name,first_name,id
""";
        cmd.Parameters.AddWithValue("$s", search); using var reader = cmd.ExecuteReader();
        var results = new List<ClientRecord>();
        while (reader.Read()) results.Add(new(reader.GetInt64(0), reader.GetString(1), Map(reader,2)));
        return results;
    }
    public ClientPhoto? ReadPhoto(long id)
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT home_photo_format,home_photo FROM clients WHERE id=$id AND archived=0 AND home_photo IS NOT NULL";
        cmd.Parameters.AddWithValue("$id",id);
        using var row = cmd.ExecuteReader();
        return row.Read() ? new(row.GetString(0),(byte[])row[1]) : null;
    }

    private static ClientInput Map(SqliteDataReader r, int i)
    {
        string? Optional(int offset) => r.IsDBNull(i+offset) ? null : r.GetString(i+offset);
        return new(r.GetString(i),r.GetString(i+1),r.GetString(i+2),r.GetString(i+3),r.GetString(i+4),
            r.GetString(i+5),r.GetString(i+6),r.GetString(i+7),r.GetString(i+8),
            Cnib:Optional(9),Location:Optional(10),WitnessCnib:Optional(11),WitnessLocation:Optional(12));
    }

    private static void Bind(SqliteCommand cmd, ClientInput c)
    {
        cmd.Parameters.AddWithValue("$first", c.FirstName); cmd.Parameters.AddWithValue("$last", c.LastName);
        cmd.Parameters.AddWithValue("$p1", c.Phone1); cmd.Parameters.AddWithValue("$p2", c.Phone2); cmd.Parameters.AddWithValue("$address", c.Address);
        cmd.Parameters.AddWithValue("$wf", c.WitnessFirstName); cmd.Parameters.AddWithValue("$wl", c.WitnessLastName);
        cmd.Parameters.AddWithValue("$wp1", c.WitnessPhone1); cmd.Parameters.AddWithValue("$wp2", c.WitnessPhone2);
        cmd.Parameters.AddWithValue("$cnib",(object?)c.Cnib ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$location",(object?)c.Location ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$wcnib",(object?)c.WitnessCnib ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$wlocation",(object?)c.WitnessLocation ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$photo",(object?)c.Photo?.Content ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$format",(object?)c.Photo?.Format ?? DBNull.Value);
    }
    private static void Audit(SqliteConnection db, SqliteTransaction tx, long actor, string action, long id, object details)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$time,$action,'Client',$id,$details)";
        cmd.Parameters.AddWithValue("$actor", actor); cmd.Parameters.AddWithValue("$time", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$action", action); cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$details", JsonSerializer.Serialize(details)); cmd.ExecuteNonQuery();
    }
}
