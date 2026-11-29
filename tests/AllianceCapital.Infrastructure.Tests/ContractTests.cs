using AllianceCapital.Application.Approvals;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Infrastructure.Approvals;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Security;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using AllianceCapital.Infrastructure.Stock;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed partial class ContractTests : IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-contract-"+Guid.NewGuid());
    private readonly Database _db; private readonly ClientService _clients; private readonly ContractService _contracts; private readonly MotorcycleService _motorcycles; private readonly PaymentService _payments;
    private readonly SessionService _sessions;
    private readonly string _admin,_standard; private readonly long _client,_bike;
    public ContractTests()
    {
        Directory.CreateDirectory(_dir); _db=new Database(Path.Combine(_dir,"db"));_db.Initialize(); var accounts=new AccountService(_db);
        accounts.Initialize("Administrator-password-1","Secretary-password-2");var sessions=new SessionService(accounts);_sessions=sessions;
        _admin=sessions.Login("admin","Administrator-password-1")!;_standard=sessions.Login("standard","Secretary-password-2")!;
        _clients=new ClientService(new SqliteClientRepository(_db),sessions,new SafeDocumentRenderer());_motorcycles=new MotorcycleService(new SqliteMotorcycleRepository(_db),sessions);
        _contracts=new ContractService(new SqliteContractRepository(_db),sessions);_payments=new PaymentService(new SqlitePaymentRepository(_db),sessions);
        _client=_clients.Create(_standard,new("A","B","70000001","70000002","Ouaga","C","D","70000003","70000004",Cnib:"TEST-CNIB",Location:"12.36,-1.53",Photo:ClientFixture.Photo)).Id;
        _bike=_motorcycles.Create(_admin,new("Honda","CG","ABC",2000,new DateOnly(2027,1,1),null)).Id;
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    private ContractRecord Create()=>_contracts.Create(_standard,new(_client,_bike,1000,new DateOnly(2027,1,1),1,"conditions"));
    private string Status()=>Assert.Single(_motorcycles.Search(_admin,"")).Status;
    [Fact]
    public void FixedScheduleRefreshesAfterCorrectionAndSettlesBeforeExplicitDelivery()
    {
        var date = new DateOnly(2027,1,1);
        var contract = _contracts.Create(_standard,new(_client,_bike,300_000,date,6,null,ContractKind.Installment));
        Assert.True(contract.FixedSchedule);
        Assert.Equal(2000,Assert.Single(_motorcycles.Search(_standard,"")).Details.ReferencePrice);
        var preview = _payments.Schedule(_standard,contract.Id,date);
        Assert.Null(preview.Rows[0].Due);
        Assert.Equal(300_000,preview.Rows.Sum(row=>row.Amount));
        _payments.Record(_standard,new("first",contract.Id,20_000,date,"Espèces",null,null));
        var before = _payments.Schedule(_standard,contract.Id,date).Rows;
        Assert.Equal(date.AddDays(30),before[0].Due);
        Assert.Equal(30_000,before[0].Unpaid);

        var payment = Assert.Single(_payments.History(_standard,contract.Id));
        var approvals = new ApprovalService(new SqliteApprovalRepository(_db),_sessions);
        var request = approvals.RequestPayment(_standard,new(payment.Id,100_000,date.AddDays(1),"Espèces",null,null,"Montant de test"));
        approvals.Decide(_admin,request,true,"Validation");
        var after = _payments.Schedule(_standard,contract.Id,date.AddDays(1)).Rows;
        Assert.Equal(before.Select(row=>(row.Due,row.Amount)),after.Select(row=>(row.Due,row.Amount)));
        Assert.Equal(0,after[1].Unpaid);
        Assert.Equal(200_000,after.Sum(row=>row.Unpaid));

        Assert.Throws<ArgumentOutOfRangeException>(()=>_payments.Record(_standard,new("excess",contract.Id,200_001,date.AddDays(2),"Espèces",null,null)));
        Assert.Equal(0,_payments.Record(_standard,new("last",contract.Id,200_000,date.AddDays(2),"Espèces",null,null)).NewBalance);
        var settled = Assert.Single(_contracts.Search(_standard,contract.ShortReference));
        Assert.Equal("Soldé",settled.Status);
        Assert.Null(settled.DeliveryDate);
        _contracts.Deliver(_standard,contract.Id,date.AddDays(2),null);
        Assert.Equal("Delivered",Status());
    }

    [Fact]
    public void DashboardSnapshotReflectsApprovedCorrectionAndExistingApprovalPermissions()
    {
        var date=new DateOnly(2027,1,1);
        var c=_contracts.Create(_standard,new(_client,_bike,300_000,date,6,null,ContractKind.Installment));
        _payments.Record(_standard,new("dashboard",c.Id,20_000,date,"Espèces",null,null));
        var service=new DashboardAnalytics(new AllianceCapital.Infrastructure.Dashboard.SqliteDashboardRepository(_db),_sessions);
        var approvals=new ApprovalService(new SqliteApprovalRepository(_db),_sessions);
        var id=approvals.RequestPayment(_standard,new(Assert.Single(_payments.History(_standard,c.Id)).Id,
            100_000,date.AddMonths(1),"Espèces",null,null,"Correction fictive"));
        var period=new ReportingPeriod(2027,1);
        Assert.Throws<UnauthorizedAccessException>(()=>service.Load("invalide",period,date));
        Assert.Equal(1,service.Load(_standard,period,date).Data.PendingCorrections);
        Assert.Throws<UnauthorizedAccessException>(()=>approvals.Decide(_standard,id,true,"Validation"));
        Assert.Equal(1,service.Load(_admin,period,date).Data.PendingCorrections);
        approvals.Decide(_admin,id,true,"Validation");
        var jan=service.Load(_admin,period,date.AddMonths(2));
        Assert.Equal(0,jan.Data.PendingCorrections);
        Assert.Empty(jan.PeriodPayments);
        Assert.Equal(0,jan.Rate);
        var feb=service.Load(_standard,new(2027,2),date.AddMonths(2));
        Assert.Equal(100_000,feb.Cash);
        Assert.Equal(200_000,feb.Remaining);
        Assert.Single(feb.PeriodPayments);
    }

    [Fact]
    public void LegacyAndNewReferencesAreSearchableStableAndUntruncated()
    {
        using (var db = _db.Open())
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
INSERT INTO contracts(id,reference,client_id,motorcycle_id,price,contract_date,months)
VALUES(9999,'ANCIEN-123',1,1,1000,'2027-01-01',1);
INSERT INTO audit_events(action,occurred_at,entity_type,entity_id,details)
VALUES('Legacy','2027-01-01','Contract',9999,'ANCIEN-123');
UPDATE motorcycles SET status='SoldAwaitingDelivery' WHERE id=1;
""";
            cmd.ExecuteNonQuery();
        }
        var original = Assert.Single(_contracts.Search(_standard,"ctr-9999"));
        Assert.Equal("CTR-9999",original.ShortReference);
        Assert.Equal(original,Assert.Single(_contracts.Search(_standard,"ancien-123")));

        _contracts.Cancel(_admin,original.Id,false,"Contrat de test");
        var next = Create();
        Assert.Equal("CTR-10000",next.ShortReference);
        Assert.Equal(next,Assert.Single(_contracts.Search(_standard,"ctr-10000")));
        Assert.Equal(next,Assert.Single(_contracts.Search(_standard,next.Reference)));
        var cancelled = Assert.Single(_contracts.Search(_standard,original.ShortReference));
        Assert.True(cancelled.Cancelled);
        Assert.Equal(original.Reference,cancelled.Reference);
        Assert.Equal(original.ClientId,cancelled.ClientId);
        Assert.Equal(original.MotorcycleId,cancelled.MotorcycleId);

        using var check = _db.Open();
        using var audit = check.CreateCommand();
        audit.CommandText = "SELECT details FROM audit_events WHERE action='Legacy' AND entity_id=9999";
        Assert.Equal("ANCIEN-123",audit.ExecuteScalar());
    }

    [Theory]
    [InlineData(ContractKind.Credit,3,300,300)]
    [InlineData(ContractKind.Installment,6,0,1000)]
    public void DeliveryRequiresValidPaymentsAlreadyCollected(ContractKind kind,int months,long initial,long threshold)
    {
        var date = new DateOnly(2027,1,1);
        var c = _contracts.Create(_standard,new(_client,_bike,1000,date,months,null,kind,initial));
        _payments.Record(_standard,new("first",c.Id,threshold-1,date,"Espèces",null,null));
        Assert.Throws<InvalidOperationException>(()=>_contracts.Deliver(_standard,c.Id,date,null));
        _payments.Record(_standard,new("last",c.Id,1,date.AddDays(1),"Espèces",null,null));
        Assert.Throws<InvalidOperationException>(()=>_contracts.Deliver(_standard,c.Id,date,null));
        _contracts.Deliver(_standard,c.Id,date.AddDays(1),null);
        var actual = Assert.Single(_contracts.Search(_admin,c.Reference));
        Assert.Equal(date,actual.FirstPaymentDate);
        Assert.Equal(date.AddDays(30*months),actual.DueDate);
        Assert.Equal("Delivered",Status());
    }

    [Fact]
    public void CorrectionCannotReopenDeliveredInstallment()
    {
        var date = new DateOnly(2027,1,1);
        var c = _contracts.Create(_standard,new(_client,_bike,1000,date,12,null,ContractKind.Installment));
        _payments.Record(_standard,new("settlement",c.Id,1000,date,"Espèces",null,null));
        _contracts.Deliver(_standard,c.Id,date,null);
        var item = Assert.Single(_payments.History(_standard,c.Id));
        var approvals = new ApprovalService(new SqliteApprovalRepository(_db),_sessions);
        var id = approvals.RequestPayment(_standard,new(item.Id,999,date,"Espèces",null,null,"Correction fictive"));
        Assert.Throws<InvalidOperationException>(()=>approvals.Decide(_admin,id,true,"Contrôle"));
        Assert.Equal(0,Assert.Single(_contracts.Search(_standard,c.Reference)).Remaining);
        Assert.False(Assert.Single(_payments.History(_standard,c.Id)).Reversed);
    }

    [Fact]
    public void DashboardUsesPersistedDataAndExcludesCancelledContracts()
    {
        var dashboard=new DashboardService(_clients,_motorcycles,_contracts);
        var initial=dashboard.GetSummary(_standard);Assert.Equal(1,initial.Clients);Assert.Equal(1,initial.AvailableMotorcycles);Assert.Equal(0,initial.RemainingAmount);
        var c=Create();var active=dashboard.GetSummary(_admin);Assert.Equal(1,active.ActiveContracts);Assert.Equal(1000,active.RemainingAmount);
        _contracts.Cancel(_admin,c.Id,false,"motif");var cancelled=dashboard.GetSummary(_admin);Assert.Equal(0,cancelled.ActiveContracts);Assert.Equal(0,cancelled.RemainingAmount);
        Assert.Throws<UnauthorizedAccessException>(()=>dashboard.GetSummary("fake"));
    }
    [Fact]
    public void CreationRequiresValidClientAndAvailableMotorcycleAndPreservesAgreedPrice()
    {
        Assert.Throws<InvalidOperationException>(()=>_contracts.Create(_standard,new(999,_bike,1000,new DateOnly(2027,1,1),1,null)));
        Assert.Equal("Available",Status());
        Assert.Throws<ArgumentException>(()=>_contracts.Create(_standard,new(_client,_bike,1000,new DateOnly(2027,1,1),0,null)));
        var c=Create(); Assert.Equal("SoldAwaitingDelivery",Status());
        Assert.Throws<InvalidOperationException>(()=>Create());
        _motorcycles.Update(_admin,_bike,new("Honda","CG","ABC",3000,new DateOnly(2027,1,1),null));
        Assert.Equal(1000,Assert.Single(_contracts.Search(_admin,c.Reference)).Price);
    }
    [Fact]
    public void InvalidDateAndDurationCannotChangeStockOrCreateContract()
    {
        Assert.Throws<ArgumentException>(()=>_contracts.Create(_standard,new(_client,_bike,1000,DateOnly.MaxValue,1,null)));
        Assert.Throws<ArgumentException>(()=>_contracts.Create(_standard,new(_client,_bike,1000,new DateOnly(2027,1,1),1201,null)));
        Assert.Equal("Available",Status());Assert.Empty(_contracts.Search(_admin,""));
        var c=Create();Assert.Throws<ArgumentException>(()=>_contracts.Deliver(_standard,c.Id,new DateOnly(2026,12,31),null));
        Assert.Null(Assert.Single(_contracts.Search(_standard,"")).DeliveryDate);Assert.Equal("SoldAwaitingDelivery",Status());
    }
    [Fact]
    public void DeliveryStartsDueDateAndPaidStatusIsDerived()
    {
        var c=Create(); Assert.Null(c.DueDate);
        _contracts.Deliver(_admin,c.Id,new DateOnly(2027,1,31),null);
        Assert.Equal("Delivered",Status());
        Assert.Throws<InvalidOperationException>(()=>_contracts.Deliver(_standard,c.Id,new DateOnly(2027,2,1),null));
        var delivered=Assert.Single(_contracts.Search(_standard,""));Assert.Equal(new DateOnly(2027,2,28),delivered.DueDate);
        _payments.Record(_admin,new("op1",c.Id,1000,new DateOnly(2027,2,1),"Espèces",null,null));
        Assert.Equal("Soldé",Assert.Single(_contracts.Search(_admin,"")).Status);
    }
    [Fact]
    public void CancellationRequiresAdminVerifiedReturnAndCannotRepeat()
    {
        var c=Create();_contracts.Deliver(_standard,c.Id,new DateOnly(2027,1,2),null);
        Assert.Throws<UnauthorizedAccessException>(()=>_contracts.Cancel(_standard,c.Id,true,"motif"));
        Assert.Throws<InvalidOperationException>(()=>_contracts.Cancel(_admin,c.Id,false,"motif"));
        Assert.Equal("Delivered",Status());
        _contracts.Cancel(_admin,c.Id,true,"retour vérifié");Assert.Equal("Available",Status());
        Assert.Equal("Annulé",Assert.Single(_contracts.Search(_admin,"")).Status);
        Assert.Throws<InvalidOperationException>(()=>_contracts.Cancel(_admin,c.Id,true,"répétition"));
        Assert.Equal("Available",Status());
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM audit_events WHERE action='ContractCancelled'";Assert.Equal(1L,(long)cmd.ExecuteScalar()!);
        var next=Create();Assert.NotEqual(c.Id,next.Id);
    }
    [Fact]
    public void RecordedPaymentBlocksCancellationAndPreservesStock()
    {
        var c=Create();_payments.Record(_standard,new("op",c.Id,1,new DateOnly(2027,1,1),"Espèces",null,null));
        Assert.Throws<InvalidOperationException>(()=>_contracts.Cancel(_admin,c.Id,false,"motif"));
        Assert.Equal("SoldAwaitingDelivery",Status());Assert.Equal("Actif",Assert.Single(_contracts.Search(_admin,"")).Status);
    }
    [Fact]
    public void FailedCreationRollsBackStockAssignment()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_create BEFORE INSERT ON audit_events WHEN NEW.action='ContractCreated' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>Create());
        Assert.Equal("Available",Status()); Assert.Empty(_contracts.Search(_admin,""));
    }
    [Fact]
    public async Task ConcurrentAssignmentsCannotSellSameMotorcycleTwice()
    {
        using var gate=new ManualResetEventSlim(false);
        async Task<bool> Run()=>await Task.Run(()=>{gate.Wait();try{Create();return true;}catch(InvalidOperationException){return false;}});
        var first=Run();var second=Run();gate.Set();var results=await Task.WhenAll(first,second);
        Assert.Equal(1,results.Count(x=>x));Assert.Single(_contracts.Search(_admin,""));Assert.Equal("SoldAwaitingDelivery",Status());
    }
    [Fact]
    public void ReversedPaymentStillBlocksCancellation()
    {
        var c=Create();_payments.Record(_standard,new("rev-op",c.Id,1,new DateOnly(2027,1,1),"Espèces",null,null));
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO payment_reversals(payment_id,approved_by,reason,created_at) SELECT id,created_by,'test','2027-01-01' FROM payments";cmd.ExecuteNonQuery();}
        Assert.Throws<InvalidOperationException>(()=>_contracts.Cancel(_admin,c.Id,false,"motif"));
        Assert.Equal("SoldAwaitingDelivery",Status());
    }
    [Fact]
    public void AuditFailureRollsBackCancellationAndStock()
    {
        var c=Create();using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_cancel BEFORE INSERT ON audit_events WHEN NEW.action='ContractCancelled' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_contracts.Cancel(_admin,c.Id,false,"motif"));
        Assert.Equal("SoldAwaitingDelivery",Status());Assert.Equal("Actif",Assert.Single(_contracts.Search(_admin,"")).Status);
    }
}
