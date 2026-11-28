using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Persistence;

/// <summary>Versioned initialization for a new local database. No application data is erased.</summary>
public sealed class Database
{
    private readonly string _connectionString;
    public Database(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Database path is required.", nameof(path));
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath, Mode = SqliteOpenMode.ReadWriteCreate, ForeignKeys = true }.ToString();
    }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    public void Initialize()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(check.ExecuteScalar());
        if (version > 8) throw new InvalidOperationException("La base de données provient d'une version plus récente.");
        if (version == 0)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = SchemaV1;
            command.ExecuteNonQuery();
            version = 1;
        }
        if (version == 1)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = SchemaV2;
            command.ExecuteNonQuery();
            version = 2;
        }
        if (version == 2)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = SchemaV3;
            command.ExecuteNonQuery();
            version = 3;
        }
        if (version == 3)
        {
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "ALTER TABLE accounts ADD COLUMN must_change_password INTEGER NOT NULL DEFAULT 0 CHECK(must_change_password IN (0,1)); PRAGMA user_version=4;";
            command.ExecuteNonQuery();
        }
        if (version <= 4)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
ALTER TABLE contracts ADD COLUMN kind TEXT NOT NULL DEFAULT 'Historical' CHECK(kind IN ('Historical','Credit','Installment'));
ALTER TABLE contracts ADD COLUMN initial_amount INTEGER NOT NULL DEFAULT 0 CHECK(
    (kind='Historical' AND initial_amount=0) OR
    (kind='Credit' AND typeof(initial_amount)='integer' AND initial_amount BETWEEN 1 AND price AND months BETWEEN 1 AND 12) OR
    (kind='Installment' AND initial_amount=0 AND months IN (6,12)));
ALTER TABLE contracts ADD COLUMN first_payment_date TEXT;
PRAGMA user_version=5;
""";
            command.ExecuteNonQuery();
        }
        if (version <= 5)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
ALTER TABLE reminders ADD COLUMN due_date TEXT;
UPDATE reminders SET due_date=CASE kind
    WHEN 'FifteenDaysBefore' THEN date(scheduled_date,'+15 days')
    WHEN 'SevenDaysBefore' THEN date(scheduled_date,'+7 days')
    WHEN 'TwoDaysBefore' THEN date(scheduled_date,'+2 days')
    WHEN 'DueDate' THEN scheduled_date
END WHERE kind IN ('FifteenDaysBefore','SevenDaysBefore','TwoDaysBefore','DueDate');
CREATE TABLE document_handovers (
 contract_id INTEGER NOT NULL REFERENCES contracts(id),
 kind TEXT NOT NULL CHECK(kind IN ('TemporaryPlate','DepositReceipt','FinalPlate')),
 handed_over_date TEXT NOT NULL,
 PRIMARY KEY(contract_id,kind)
);
ALTER TABLE clients ADD COLUMN cnib TEXT;
ALTER TABLE clients ADD COLUMN map_location TEXT;
ALTER TABLE clients ADD COLUMN witness_cnib TEXT;
ALTER TABLE clients ADD COLUMN witness_location TEXT;
ALTER TABLE clients ADD COLUMN home_photo BLOB;
ALTER TABLE clients ADD COLUMN home_photo_format TEXT;
PRAGMA user_version=6;
""";
            command.ExecuteNonQuery();
        }
        if (version <= 6)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
CREATE TABLE account_recovery (
 account_id INTEGER PRIMARY KEY REFERENCES accounts(id),
 phrase_salt BLOB NOT NULL CHECK(length(phrase_salt)=16),
 phrase_hash BLOB NOT NULL CHECK(length(phrase_hash)=32),
 phrase_iterations INTEGER NOT NULL CHECK(phrase_iterations>=100000),
 code_hash BLOB NOT NULL CHECK(length(code_hash)=32),
 failed_attempts INTEGER NOT NULL DEFAULT 0 CHECK(failed_attempts>=0),
 retry_after INTEGER NOT NULL DEFAULT 0
);
PRAGMA user_version=7;
""";
            command.ExecuteNonQuery();
        }
        if (version <= 7)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
ALTER TABLE contracts ADD COLUMN fixed_schedule INTEGER NOT NULL DEFAULT 0 CHECK(fixed_schedule IN (0,1));
PRAGMA user_version=8;
""";
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public bool VerifyIntegrity()
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        using var reader = cmd.ExecuteReader();
        if (!reader.Read() || reader.GetString(0) != "ok" || reader.Read()) return false;
        reader.Close();
        cmd.CommandText = "PRAGMA foreign_key_check;";
        using var foreignKeys = cmd.ExecuteReader();
        return !foreignKeys.Read();
    }

    /// <summary>Reject changed, missing or extra schema objects before trusting an archive.
    /// The expected schema is constructed only from the application's own migration SQL.</summary>
    public static void VerifyExactV3Schema(SqliteConnection candidate)
    {
        using var reference = new SqliteConnection("Data Source=:memory:;Pooling=False");
        reference.Open();
        using (var create = reference.CreateCommand())
        {
            create.CommandText = SchemaV1 + "\n" + SchemaV2 + "\n" + SchemaV3;
            create.ExecuteNonQuery();
        }
        static List<(string Type, string Name, string Table, string? Sql)> Objects(SqliteConnection db)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT type,name,tbl_name,sql FROM sqlite_schema WHERE substr(name,1,7) <> 'sqlite_' ORDER BY type,name COLLATE BINARY";
            using var r = cmd.ExecuteReader();
            var result = new List<(string, string, string, string?)>();
            while (r.Read())
            {
                if (result.Count >= 1000) throw new InvalidDataException("Schéma excessif.");
                result.Add((r.GetString(0),r.GetString(1),r.GetString(2),r.IsDBNull(3) ? null : r.GetString(3)));
            }
            return result;
        }
        if (!Objects(reference).SequenceEqual(Objects(candidate)))
            throw new InvalidDataException("Schéma de sauvegarde incompatible ou modifié.");
    }

    private const string SchemaV3 = """
CREATE TABLE expense_corrections (
 id INTEGER PRIMARY KEY, original_id INTEGER NOT NULL UNIQUE REFERENCES expenses(id),
 replacement_id INTEGER NOT NULL UNIQUE REFERENCES expenses(id),
 request_id INTEGER NOT NULL UNIQUE REFERENCES approval_requests(id),
 CHECK(original_id <> replacement_id)
);
CREATE TRIGGER expense_no_update BEFORE UPDATE ON expenses BEGIN SELECT RAISE(ABORT,'Expenses are immutable'); END;
CREATE TRIGGER expense_no_delete BEFORE DELETE ON expenses BEGIN SELECT RAISE(ABORT,'Expenses are immutable'); END;
CREATE TRIGGER expense_correction_no_update BEFORE UPDATE ON expense_corrections BEGIN SELECT RAISE(ABORT,'Expense corrections are immutable'); END;
CREATE TRIGGER expense_correction_no_delete BEFORE DELETE ON expense_corrections BEGIN SELECT RAISE(ABORT,'Expense corrections are immutable'); END;
PRAGMA user_version=3;
""";

    private const string SchemaV2 = """
CREATE UNIQUE INDEX ux_pending_correction ON approval_requests(kind,target_id) WHERE status='Pending';
CREATE TRIGGER reversal_no_update BEFORE UPDATE ON payment_reversals BEGIN SELECT RAISE(ABORT,'Payment reversals are immutable'); END;
CREATE TRIGGER reversal_no_delete BEFORE DELETE ON payment_reversals BEGIN SELECT RAISE(ABORT,'Payment reversals are immutable'); END;
PRAGMA user_version=2;
""";

    private const string SchemaV1 = """
CREATE TABLE accounts (
 id INTEGER PRIMARY KEY, username TEXT NOT NULL UNIQUE COLLATE NOCASE,
 role TEXT NOT NULL UNIQUE CHECK(role IN ('Standard','Administrator')),
 salt BLOB NOT NULL, password_hash BLOB NOT NULL, iterations INTEGER NOT NULL CHECK(iterations >= 100000)
);
CREATE TABLE clients (
 id INTEGER PRIMARY KEY, reference TEXT NOT NULL UNIQUE, first_name TEXT NOT NULL, last_name TEXT NOT NULL,
 phone1 TEXT NOT NULL, phone2 TEXT NOT NULL, address TEXT NOT NULL,
 witness_first_name TEXT NOT NULL, witness_last_name TEXT NOT NULL, witness_phone1 TEXT NOT NULL, witness_phone2 TEXT NOT NULL,
 archived INTEGER NOT NULL DEFAULT 0 CHECK(archived IN (0,1))
);
CREATE TABLE motorcycles (
 id INTEGER PRIMARY KEY, brand TEXT NOT NULL, model TEXT NOT NULL, chassis TEXT NOT NULL UNIQUE COLLATE NOCASE,
 reference_price INTEGER NOT NULL CHECK(reference_price > 0), stock_date TEXT NOT NULL,
 status TEXT NOT NULL CHECK(status IN ('Available','Reserved','SoldAwaitingDelivery','Delivered')),
 notes TEXT, archived INTEGER NOT NULL DEFAULT 0 CHECK(archived IN (0,1))
);
CREATE TABLE contracts (
 id INTEGER PRIMARY KEY, reference TEXT NOT NULL UNIQUE, client_id INTEGER NOT NULL REFERENCES clients(id),
 motorcycle_id INTEGER NOT NULL REFERENCES motorcycles(id), price INTEGER NOT NULL CHECK(price > 0),
 contract_date TEXT NOT NULL, months INTEGER NOT NULL CHECK(months > 0), terms TEXT,
 delivery_date TEXT, delivery_notes TEXT, cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1))
);
CREATE UNIQUE INDEX ux_active_motorcycle ON contracts(motorcycle_id) WHERE cancelled = 0;
CREATE TABLE payments (
 id INTEGER PRIMARY KEY, reference TEXT NOT NULL UNIQUE, operation_id TEXT NOT NULL UNIQUE,
 contract_id INTEGER NOT NULL REFERENCES contracts(id), amount INTEGER NOT NULL CHECK(amount > 0),
 payment_date TEXT NOT NULL, method TEXT NOT NULL, transaction_reference TEXT, notes TEXT,
 created_by INTEGER NOT NULL REFERENCES accounts(id), created_at TEXT NOT NULL
);
CREATE TABLE payment_reversals (
 id INTEGER PRIMARY KEY, payment_id INTEGER NOT NULL UNIQUE REFERENCES payments(id),
 approved_by INTEGER NOT NULL REFERENCES accounts(id), reason TEXT NOT NULL, created_at TEXT NOT NULL
);
CREATE TABLE reminders (
 id INTEGER PRIMARY KEY, contract_id INTEGER NOT NULL REFERENCES contracts(id), kind TEXT NOT NULL,
 scheduled_date TEXT NOT NULL, handled_at TEXT, handled_by INTEGER REFERENCES accounts(id),
 UNIQUE(contract_id,kind,scheduled_date), CHECK((handled_at IS NULL) = (handled_by IS NULL))
);
CREATE TABLE follow_ups (
 id INTEGER PRIMARY KEY, contract_id INTEGER NOT NULL REFERENCES contracts(id), contact_date TEXT NOT NULL,
 method TEXT NOT NULL, result TEXT NOT NULL, promised_date TEXT, notes TEXT
);
CREATE TABLE expenses (
 id INTEGER PRIMARY KEY, expense_date TEXT NOT NULL, category TEXT NOT NULL, amount INTEGER NOT NULL CHECK(amount > 0),
 description TEXT NOT NULL, motorcycle_id INTEGER REFERENCES motorcycles(id), contract_id INTEGER REFERENCES contracts(id),
 CHECK(motorcycle_id IS NULL OR contract_id IS NULL)
);
CREATE TABLE document_types (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, active INTEGER NOT NULL DEFAULT 1 CHECK(active IN (0,1)));
CREATE TABLE documents (
 id INTEGER PRIMARY KEY, document_type_id INTEGER NOT NULL REFERENCES document_types(id),
 client_id INTEGER REFERENCES clients(id), motorcycle_id INTEGER REFERENCES motorcycles(id), contract_id INTEGER REFERENCES contracts(id),
 handed_over INTEGER NOT NULL DEFAULT 0 CHECK(handed_over IN (0,1)), handed_over_date TEXT, notes TEXT,
 file_name TEXT, storage_name TEXT UNIQUE, content_hash TEXT, size_bytes INTEGER,
 CHECK((client_id IS NOT NULL)+(motorcycle_id IS NOT NULL)+(contract_id IS NOT NULL)=1)
);
CREATE TABLE approval_requests (
 id INTEGER PRIMARY KEY, kind TEXT NOT NULL CHECK(kind IN ('PaymentCorrection','DeliveryCorrection','ExpenseCorrection','ContractCancellation')),
 target_id INTEGER NOT NULL, proposed_data TEXT NOT NULL, request_reason TEXT NOT NULL,
 requested_by INTEGER NOT NULL REFERENCES accounts(id), requested_at TEXT NOT NULL,
 status TEXT NOT NULL CHECK(status IN ('Pending','Approved','Rejected')),
 decided_by INTEGER REFERENCES accounts(id), decided_at TEXT, decision_reason TEXT
);
CREATE TABLE audit_events (
 id INTEGER PRIMARY KEY, actor_id INTEGER REFERENCES accounts(id), occurred_at TEXT NOT NULL,
 action TEXT NOT NULL, entity_type TEXT NOT NULL, entity_id INTEGER, details TEXT NOT NULL
);
CREATE TRIGGER audit_no_update BEFORE UPDATE ON audit_events BEGIN SELECT RAISE(ABORT,'Audit events are immutable'); END;
CREATE TRIGGER audit_no_delete BEFORE DELETE ON audit_events BEGIN SELECT RAISE(ABORT,'Audit events are immutable'); END;
CREATE TRIGGER payment_no_update BEFORE UPDATE ON payments BEGIN SELECT RAISE(ABORT,'Payments are immutable'); END;
CREATE TRIGGER payment_no_delete BEFORE DELETE ON payments BEGIN SELECT RAISE(ABORT,'Payments are immutable'); END;
CREATE INDEX ix_clients_name ON clients(last_name,first_name);
CREATE INDEX ix_clients_phone1 ON clients(phone1);
CREATE INDEX ix_clients_phone2 ON clients(phone2);
CREATE INDEX ix_contracts_client ON contracts(client_id);
CREATE INDEX ix_payments_contract ON payments(contract_id);
CREATE INDEX ix_reminders_date ON reminders(scheduled_date,handled_at);
CREATE INDEX ix_followups_contract ON follow_ups(contract_id,contact_date);
CREATE INDEX ix_expenses_date ON expenses(expense_date,category);
PRAGMA user_version=1;
""";
}
