using AllianceCapital.Infrastructure.Persistence;

namespace AllianceCapital.Infrastructure.Tests;

/// <summary>Builds legacy fixtures from the empty schema before inserting sample data.</summary>
internal static class LegacySchema
{
    internal static void ReturnToV4(Database database)
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
DROP TABLE account_recovery;
DROP TABLE document_handovers;
ALTER TABLE reminders DROP COLUMN due_date;
ALTER TABLE clients DROP COLUMN home_photo_format;
ALTER TABLE clients DROP COLUMN home_photo;
ALTER TABLE clients DROP COLUMN witness_location;
ALTER TABLE clients DROP COLUMN witness_cnib;
ALTER TABLE clients DROP COLUMN map_location;
ALTER TABLE clients DROP COLUMN cnib;
ALTER TABLE contracts DROP COLUMN fixed_schedule;
ALTER TABLE contracts DROP COLUMN first_payment_date;
ALTER TABLE contracts DROP COLUMN initial_amount;
ALTER TABLE contracts DROP COLUMN kind;
PRAGMA user_version=4;
""";
        cmd.ExecuteNonQuery();
    }
}
