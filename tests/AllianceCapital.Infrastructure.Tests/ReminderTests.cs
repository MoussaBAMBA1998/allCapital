using AllianceCapital.Domain.Contracts;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Application.Security;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Reminders;
using AllianceCapital.Infrastructure.Security;
using AllianceCapital.Infrastructure.Stock;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class ReminderTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-reminder-"+Guid.NewGuid());private readonly Database _db;private readonly SessionService _sessions;
    private readonly ReminderService _reminders;private readonly ContractService _contracts;private readonly PaymentService _payments;private readonly TestClock _clock=new();
    private readonly string _admin,_standard;private readonly long _contract;private readonly DateOnly _due=new(2027,2,28);
    public ReminderTests()
    {
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");
        _sessions=new SessionService(accounts);_admin=_sessions.Login("admin","Administrator-password-1")!;_standard=_sessions.Login("standard","Secretary-password-2")!;
        var clients=new ClientService(new SqliteClientRepository(_db),_sessions,new SafeDocumentRenderer());var bikes=new MotorcycleService(new SqliteMotorcycleRepository(_db),_sessions);
        _contracts=new ContractService(new SqliteContractRepository(_db),_sessions);_payments=new PaymentService(new SqlitePaymentRepository(_db),_sessions);_reminders=new ReminderService(new SqliteReminderRepository(_db),_sessions,_clock);
        var c=clients.Create(_standard,new("A","B","70000001","70000002","Ouaga","C","D","70000003","70000004",Cnib:"TEST-CNIB",Location:"12.36,-1.53",Photo:ClientFixture.Photo));var b=bikes.Create(_standard,new("A","B","ABC",1000,new DateOnly(2027,1,1),null));
        _contract=_contracts.Create(_standard,new(c.Id,b.Id,1000,new DateOnly(2027,1,1),1,null)).Id;_contracts.Deliver(_admin,_contract,new DateOnly(2027,1,31),null);
    }
    private sealed class TestClock:TimeProvider { public DateTimeOffset Now=new(2027,1,1,0,0,0,TimeSpan.Zero);public override DateTimeOffset GetUtcNow()=>Now;public override TimeZoneInfo LocalTimeZone=>TimeZoneInfo.Utc; }
    private void On(DateOnly date)=>_clock.Now=new DateTimeOffset(date.ToDateTime(new TimeOnly(12,0)),TimeSpan.Zero);
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    [Fact]
    public void MonthlyRemindersStayVisibleAndKeepTheirDueDateAfterSettlement()
    {
        using(var db = _db.Open())
        using(var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','XYZ',1000,'2027-01-01','Available');
""";
            cmd.ExecuteNonQuery();
        }
        var anchor = new DateOnly(2027,11,11);
        var contract = _contracts.Create(_standard,new(1,2,700,anchor,6,null,ContractKind.Installment));
        _payments.Record(_standard,new("first-month",contract.Id,100,anchor,"Espèces",null,null));
        On(anchor.AddDays(29));
        var reminder = Assert.Single(_reminders.List(_standard),r=>r.ContractId==contract.Id);
        Assert.Equal(contract.ShortReference,reminder.ContractReference);
        Assert.Equal(17,reminder.Remaining);
        Assert.Equal(new DateOnly(2027,12,10),reminder.ScheduledDate);
        Assert.Equal(new DateOnly(2027,12,11),reminder.DueDate);
        On(anchor.AddDays(38));
        Assert.Equal(3,_reminders.List(_standard).Count(r=>r.ContractId==contract.Id));
        _payments.Record(_admin,new("last-month",contract.Id,600,anchor.AddDays(38),"Espèces",null,null));
        On(anchor.AddDays(75));
        var retained = _reminders.List(_admin).Where(r=>r.ContractId==contract.Id).ToArray();
        Assert.Equal(3,retained.Length);
        Assert.All(retained,row=>{ Assert.Equal(reminder.DueDate,row.DueDate); Assert.False(row.IsRelevant); Assert.Null(row.HandledAt); });
        _reminders.MarkHandled(_admin,reminder.Id);
        Assert.NotNull(_reminders.List(_admin).Single(r=>r.Id==reminder.Id).HandledAt);
    }

    [Fact]public void AllOccurrencesAreIndividualAndSurviveRestartWithoutDuplicates()
    {
        On(_due.AddDays(15));var rows=_reminders.List(_standard);Assert.Equal(new[]{-15,-7,-2,0,1,8,15},rows.Select(r=>r.ScheduledDate.DayNumber-_due.DayNumber));
        Assert.Equal(7,rows.Select(r=>r.Id).Distinct().Count());var reopened=new ReminderService(new SqliteReminderRepository(_db),_sessions,_clock);
        Assert.Equal(rows.Select(x=>x.Id),reopened.List(_admin).Select(x=>x.Id));
    }
    [Fact]
    public void DashboardKeepsCurrentPendingRemindersWhenBrowsingHistory()
    {
        var today=_due.AddDays(15);
        On(today);
        var rows=_reminders.List(_standard);
        var dashboard=new AllianceCapital.Application.Dashboard.DashboardAnalytics(
            new AllianceCapital.Infrastructure.Dashboard.SqliteDashboardRepository(_db),_sessions);
        var history=dashboard.Load(_standard,new(2025,1),today);
        Assert.Equal(7,history.Data.PendingReminders);
        Assert.Single(history.Priority);
        Assert.Empty(history.PeriodPayments);
        Assert.All(_reminders.List(_standard),r=>Assert.Null(r.HandledAt));
        _reminders.MarkHandled(_standard,rows[0].Id);
        Assert.Equal(6,dashboard.Load(_standard,new(2027,null),today).Data.PendingReminders);
    }

    [Fact]public void ExplicitHandlingPreservesHistoryAndPaymentDoesNotMarkOthersHandled()
    {
        On(_due);var rows=_reminders.List(_standard);_reminders.MarkHandled(_standard,rows[0].Id);Assert.Throws<InvalidOperationException>(()=>_reminders.MarkHandled(_admin,rows[0].Id));
        _payments.Record(_admin,new("full",_contract,1000,_due,"Espèces",null,null));_reminders.MarkHandled(_admin,rows[1].Id);On(_due.AddDays(20));
        var history=_reminders.List(_admin);Assert.Equal(4,history.Count);Assert.NotNull(history[0].HandledAt);Assert.Equal("standard",history[0].HandledBy);Assert.False(history[0].IsRelevant);
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM reminders WHERE handled_at IS NULL";Assert.Equal(2L,(long)cmd.ExecuteScalar()!);
    }
    [Fact]public void CancellationStopsGenerationWithoutMarkingPastOccurrencesHandled()
    {
        On(_due.AddDays(-2));var count=_reminders.List(_admin).Count;_contracts.Cancel(_admin,_contract,true,"retour vérifié");On(_due.AddDays(30));Assert.All(_reminders.List(_standard),row=>{ Assert.Null(row.HandledAt); Assert.False(row.IsRelevant); });
        Assert.Equal(count,_reminders.List(_standard).Count);
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM reminders WHERE handled_at IS NULL";Assert.Equal((long)count,(long)cmd.ExecuteScalar()!);
    }
    [Fact]public void HandlingAuditFailureRollsBackAndAuthorizationIsEnforced()
    {
        On(_due.AddDays(-15));var row=Assert.Single(_reminders.List(_admin));Assert.Throws<UnauthorizedAccessException>(()=>_reminders.MarkHandled("invalid",row.Id));
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_reminder BEFORE INSERT ON audit_events WHEN NEW.action='ReminderHandled' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_reminders.MarkHandled(_admin,row.Id));Assert.Null(Assert.Single(_reminders.List(_admin)).HandledAt);
    }
}
