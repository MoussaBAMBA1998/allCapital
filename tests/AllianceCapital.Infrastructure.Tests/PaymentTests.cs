using AllianceCapital.Application.Payments;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class PaymentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "alliance-payment-" + Guid.NewGuid());
    private readonly Database _db;
    private readonly PaymentService _service;
    private readonly string _actor;
    private readonly AllianceCapital.Application.Security.SessionService _sessions;
    public PaymentTests()
    {
        Directory.CreateDirectory(_dir); _db = new Database(Path.Combine(_dir, "app.db")); _db.Initialize();
        var accounts = new AccountService(_db); accounts.Initialize("Administrator-password-1", "Secretary-password-2");
        _sessions = new AllianceCapital.Application.Security.SessionService(accounts);
        _actor = _sessions.Login("standard", "Secretary-password-2")!;
        using var db = _db.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2)
VALUES('CLI-1','A','B','1','2','Address','C','D','3','4');
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','CH1',1000,'2027-01-01','SoldAwaitingDelivery');
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('CON-1',1,1,1000,'2027-01-01',3);
""";
        cmd.ExecuteNonQuery(); _service = new PaymentService(new SqlitePaymentRepository(_db), _sessions);
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }
    private PaymentRequest Request(string operation, long amount) => new(operation, 1, amount, new DateOnly(2027,1,1), "Espèces", null, null);
    private long Count(string table) { using var db = _db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = $"SELECT COUNT(*) FROM {table}"; return (long)cmd.ExecuteScalar()!; }

    [Fact]
    public void PaymentAndAuditCommitAndExcessRollsBack()
    {
        var result = _service.Record(_actor, Request("op1", 600));
        Assert.Equal(400, result.NewBalance);
        Assert.Throws<ArgumentOutOfRangeException>(() => _service.Record(_actor, Request("op2", 401)));
        Assert.Equal(1, Count("payments")); Assert.Equal(1, Count("audit_events"));
        Assert.Equal(0, _service.Record(_actor, Request("op3", 400)).NewBalance);
    }
    [Fact]
    public void PaymentNeverCreatesCreditOrMovesToAnotherContract()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','CH2',1000,'2027-01-01','SoldAwaitingDelivery'); INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('CON-2',1,2,1000,'2027-01-01',3)";cmd.ExecuteNonQuery();}
        Assert.Equal(0,_service.Record(_actor,Request("full",1000)).NewBalance);
        Assert.Throws<ArgumentOutOfRangeException>(()=>_service.Record(_actor,Request("extra",1)));
        Assert.Throws<ArgumentException>(()=>_service.Record(_actor,Request("refund",-1)));
        Assert.Empty(_service.History(_actor,2));Assert.Single(_service.History(_actor,1));
        using var db2=_db.Open();using var c=db2.CreateCommand();c.CommandText="UPDATE payments SET contract_id=2 WHERE contract_id=1";Assert.Throws<SqliteException>(()=>c.ExecuteNonQuery());
        c.CommandText="SELECT COALESCE(SUM(amount),0) FROM payments WHERE contract_id=2";Assert.Equal(0L,c.ExecuteScalar());Assert.Equal(1,Count("audit_events"));
    }
    [Fact]
    public void PaymentTextLimitsAreEnforcedWithoutUiAndNoPartialWrites()
    {
        Assert.Throws<ArgumentException>(()=>_service.Record(_actor,Request("op",1) with { Method=new string('X',201) }));
        Assert.Throws<ArgumentException>(()=>_service.Record(_actor,Request("op",1) with { Notes=new string('X',2001) }));
        Assert.Throws<ArgumentException>(()=>_service.Record(_actor,Request("op",1) with { TransactionReference=new string('X',201) }));
        Assert.Throws<ArgumentException>(()=>_service.Record(_actor,Request(new string('X',201),1)));
        Assert.Equal(0,Count("payments"));Assert.Equal(0,Count("audit_events"));
    }
    [Fact]
    public void HistoryIsSessionProtectedAndRetainsReversedEntries()
    {
        _service.Record(_actor, Request("history-op", 100));
        Assert.False(Assert.Single(_service.History(_actor, 1)).Reversed);
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO payment_reversals(payment_id,approved_by,reason,created_at) SELECT id,created_by,'test','2027-01-01' FROM payments";cmd.ExecuteNonQuery();}
        Assert.True(Assert.Single(_service.History(_actor, 1)).Reversed);
        Assert.Throws<UnauthorizedAccessException>(()=>_service.History("forged",1));
    }

    [Fact]
    public void DuplicateOperationReplaysWithoutAdditionalAudit()
    {
        var receipt = _service.Record(_actor, Request("op1",100));
        Assert.Equal(receipt,_service.Record(_actor,Request("op1",100)));
        Assert.Throws<InvalidOperationException>(()=>_service.Record(_actor,Request("op1",101)));
        Assert.Equal(1, Count("payments")); Assert.Equal(1, Count("audit_events"));
    }
    [Fact]
    public void AuditFailureRollsBackPayment()
    {
        using (var db = _db.Open()) { using var cmd = db.CreateCommand();
            cmd.CommandText = "CREATE TRIGGER fail_audit BEFORE INSERT ON audit_events BEGIN SELECT RAISE(ABORT,'audit failure'); END";
            cmd.ExecuteNonQuery(); }
        Assert.Throws<SqliteException>(() => _service.Record(_actor, Request("op-audit", 100)));
        Assert.Equal(0, Count("payments")); Assert.Equal(0, Count("audit_events"));
    }

    [Fact]
    public async Task ConcurrentPaymentsCannotOverpay()
    {
        using var gate = new ManualResetEventSlim(false);
        async Task<bool> TryPay(string op) => await Task.Run(() =>
        {
            gate.Wait();
            try { _service.Record(_actor, Request(op, 600)); return true; }
            catch (ArgumentOutOfRangeException) { return false; }
        });
        var first = TryPay("concurrent-1"); var second = TryPay("concurrent-2");
        gate.Set(); var results = await Task.WhenAll(first, second);
        Assert.Equal(1, results.Count(x => x));
        Assert.Equal(1, Count("payments")); Assert.Equal(1, Count("audit_events"));
    }

    [Fact]
    public void ForgedSessionCannotRecordPayment()
    {
        Assert.Throws<UnauthorizedAccessException>(() => _service.Record("fake-admin", Request("forged", 1)));
        Assert.Equal(0, Count("payments"));
    }

    [Fact]
    public void CancelledContractRejectsPayment()
    {
        using var db = _db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "UPDATE contracts SET cancelled=1 WHERE id=1"; cmd.ExecuteNonQuery();
        Assert.Throws<InvalidOperationException>(() => _service.Record(_actor, Request("op1", 100)));
        Assert.Equal(0, Count("payments"));
    }
}
