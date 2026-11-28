using AllianceCapital.Domain.Security;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class DatabaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "alliance-tests-" + Guid.NewGuid());
    private readonly Database _db;
    public DatabaseTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new Database(Path.Combine(_dir, "test.db"));
        _db.Initialize();
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }

    [Fact]
    public void VersionSevenKeepsExistingContractOnItsOriginalScheduleRule()
    {
        using (var db = _db.Open())
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
ALTER TABLE contracts DROP COLUMN fixed_schedule;
PRAGMA user_version=7;
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2)
 VALUES('C','A','B','1','2','X','C','D','3','4');
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','C',1200,'2024-01-01','SoldAwaitingDelivery');
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months,kind,first_payment_date)
 VALUES('CT',1,1,1200,'2024-01-01',6,'Installment','2024-01-02');
""";
            cmd.ExecuteNonQuery();
        }
        _db.Initialize();
        var contract = Assert.Single(new AllianceCapital.Infrastructure.Contracts.SqliteContractRepository(_db).Search("CT"));
        Assert.False(contract.FixedSchedule);
        Assert.Equal(new DateOnly(2024,1,2),contract.FirstPaymentDate);
        Assert.Equal(1200,contract.Price);
        Assert.True(_db.VerifyIntegrity());
    }

    [Fact]
    public void InitializeIsIdempotentAndDatabaseIsValid()
    {
        _db.Initialize();
        Assert.True(_db.VerifyIntegrity());
        using var db = _db.Open();
        using var cmd = db.CreateCommand(); cmd.CommandText = "PRAGMA user_version";
        Assert.Equal(8L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void VersionOneMigratesWithoutDeletingExistingRecords()
    {
        LegacySchema.ReturnToV4(_db);
        using(var db=_db.Open()) { using var cmd=db.CreateCommand();
            cmd.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('OLD','A','B','1','2','X','C','D','3','4'); ALTER TABLE accounts DROP COLUMN must_change_password; DROP TRIGGER expense_no_update; DROP TRIGGER expense_no_delete; DROP TABLE expense_corrections; DROP INDEX ux_pending_correction; DROP TRIGGER reversal_no_update; DROP TRIGGER reversal_no_delete; PRAGMA user_version=1;";
            cmd.ExecuteNonQuery(); }
        _db.Initialize();using var check=_db.Open();using var query=check.CreateCommand();query.CommandText="SELECT COUNT(*) FROM clients WHERE reference='OLD'";Assert.Equal(1L,(long)query.ExecuteScalar()!);Assert.True(_db.VerifyIntegrity());
    }

    [Fact]
    public void VersionThreeMigrationPreservesAccountCredentialsAndCustomerData()
    {
        var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");
        LegacySchema.ReturnToV4(_db);
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('ORIGINAL','A','B','1','2','X','C','D','3','4'); ALTER TABLE accounts DROP COLUMN must_change_password; PRAGMA user_version=3";cmd.ExecuteNonQuery();}
        _db.Initialize();Assert.NotNull(accounts.Authenticate("standard","Secretary-password-2"));Assert.False(accounts.Authenticate("standard","Secretary-password-2")!.MustChangePassword);
        using var check=_db.Open();using var query=check.CreateCommand();query.CommandText="SELECT COUNT(*) FROM clients WHERE reference='ORIGINAL' AND phone1='1'";Assert.Equal(1L,(long)query.ExecuteScalar()!);Assert.True(_db.VerifyIntegrity());
    }

    [Fact]
    public void VersionFourMigrationPreservesLegacyContractPaymentExpenseAndReminder()
    {
        LegacySchema.ReturnToV4(_db);
        using(var db = _db.Open())
        using(var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
INSERT INTO accounts(username,role,salt,password_hash,iterations) VALUES('standard','Standard',zeroblob(16),zeroblob(32),600000);
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2)
VALUES('LEGACY','A','B','1','2','X','C','D','3','4');
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','C',100,'2024-01-01','Delivered');
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months,delivery_date)
VALUES('LEGACY-CON',1,1,100,'2024-01-01',24,'2024-01-02');
INSERT INTO payments(reference,operation_id,contract_id,amount,payment_date,method,created_by,created_at)
VALUES('PAY','OP',1,25,'2024-01-02','Espèces',1,'2024-01-02');
INSERT INTO expenses(expense_date,category,amount,description,contract_id) VALUES('2024-01-03','X',10,'legacy',1);
INSERT INTO reminders(contract_id,kind,scheduled_date,handled_at,handled_by)
VALUES(1,'TwoDaysBefore','2025-12-31','2026-01-01',1);
""";
            cmd.ExecuteNonQuery();
        }
        _db.Initialize();
        Assert.True(_db.VerifyIntegrity());
        var data=new AllianceCapital.Infrastructure.Dashboard.SqliteDashboardRepository(_db).Read();
        var report=new AllianceCapital.Application.Dashboard.DashboardReport(data,new(2024,1),new(2026,1,3));
        Assert.Equal(25,report.Cash);
        Assert.Equal(75,report.Overdue);
        Assert.Null(Assert.Single(data.Clients).Created);
        using var check = _db.Open();
        using var query = check.CreateCommand();
        query.CommandText = """
SELECT c.kind,c.months,p.amount,e.amount,r.due_date,r.handled_by,cl.cnib
FROM contracts c JOIN payments p ON p.contract_id=c.id JOIN expenses e ON e.contract_id=c.id
JOIN reminders r ON r.contract_id=c.id JOIN clients cl ON cl.id=c.client_id
""";
        using var row = query.ExecuteReader();
        Assert.True(row.Read());
        Assert.Equal("Historical",row.GetString(0));
        Assert.Equal(24,row.GetInt64(1));
        Assert.Equal(25,row.GetInt64(2));
        Assert.Equal(10,row.GetInt64(3));
        Assert.Equal("2026-01-02",row.GetString(4));
        Assert.Equal(1,row.GetInt64(5));
        Assert.True(row.IsDBNull(6));
    }

    [Fact]
    public void BootstrapCreatesExactlyTwoAccountsAndDoesNotOverwriteThem()
    {
        var accounts = new AccountService(_db);
        Assert.False(accounts.IsInitialized());
        accounts.Initialize("Administrator-password-1", "Secretary-password-2");
        Assert.True(accounts.IsInitialized());
        Assert.Equal(Role.Administrator, accounts.Authenticate("ADMIN", "Administrator-password-1")!.Role);
        Assert.Equal(Role.Standard, accounts.Authenticate("standard", "Secretary-password-2")!.Role);
        Assert.Null(accounts.Authenticate("admin", "wrong-password"));
        Assert.Null(accounts.Authenticate("unknown", "Administrator-password-1"));
        Assert.Throws<InvalidOperationException>(() => accounts.Initialize("Another-long-password", "Different-long-password"));
    }

    [Fact]
    public void ForeignKeysAndUniqueChassisAreEnforced()
    {
        using var db = _db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','CH1',100,'2027-01-01','Available')";
        cmd.ExecuteNonQuery();
        Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
        cmd.CommandText = "INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('C1',999,1,100,'2027-01-01',1)";
        Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
    }

    [Fact]
    public void AuditHistoryCannotBeSilentlyChanged()
    {
        using var db = _db.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO audit_events(occurred_at,action,entity_type,details) VALUES('2027-01-01T00:00:00Z','test','test','{}')";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "DELETE FROM audit_events";
        Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
        cmd.CommandText = "UPDATE audit_events SET details='changed'";
        Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
    }
}
