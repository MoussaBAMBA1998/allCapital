using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Security;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Approvals;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using AllianceCapital.Infrastructure.Stock;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class ApprovalTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-approval-"+Guid.NewGuid());
    private readonly Database _db;private readonly ApprovalService _approvals;private readonly PaymentService _payments;private readonly ContractService _contracts;
    private readonly string _admin,_standard;private readonly long _contract,_payment;
    public ApprovalTests()
    {
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");
        var sessions=new SessionService(accounts);_admin=sessions.Login("admin","Administrator-password-1")!;_standard=sessions.Login("standard","Secretary-password-2")!;
        var clients=new ClientService(new SqliteClientRepository(_db),sessions,new SafeDocumentRenderer());var bikes=new MotorcycleService(new SqliteMotorcycleRepository(_db),sessions);
        _contracts=new ContractService(new SqliteContractRepository(_db),sessions);_payments=new PaymentService(new SqlitePaymentRepository(_db),sessions);_approvals=new ApprovalService(new SqliteApprovalRepository(_db),sessions);
        var client=clients.Create(_standard,new("A","B","70000001","70000002","Ouaga","C","D","70000003","70000004",Cnib:"TEST-CNIB",Location:"12.36,-1.53",Photo:ClientFixture.Photo));var bike=bikes.Create(_standard,new("A","B","TEST",1000,new DateOnly(2027,1,1),null));
        _contract=_contracts.Create(_standard,new(client.Id,bike.Id,1000,new DateOnly(2027,1,1),1,null)).Id;_contracts.Deliver(_standard,_contract,new DateOnly(2027,1,31),"initial");
        _payments.Record(_standard,new("original",_contract,200,new DateOnly(2027,2,1),"Espèces",null,"original"));_payment=Assert.Single(_payments.History(_standard,_contract)).Id;
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    private long Request(long amount=300)=>_approvals.RequestPayment(_standard,new(_payment,amount,new DateOnly(2027,2,2),"Espèces",null,"corrigé","erreur de saisie"));
    [Fact]
    public void PaymentAndDeliveryRequestsExposeTheLinkedContract()
    {
        long payment = Request();
        long delivery = _approvals.RequestDelivery(_standard,new(_contract,new DateOnly(2027,2,1),"corrigé","date erronée"));
        var records = _approvals.List(_standard);
        Assert.Equal(_contract,Assert.Single(records,r=>r.Id==payment).ContractId);
        Assert.Equal(_contract,Assert.Single(records,r=>r.Id==delivery).ContractId);
    }

    [Fact] public void ApprovedCorrectionRetainsOriginalAndRecalculatesBalance()
    {
        long id=Request();Assert.Throws<UnauthorizedAccessException>(()=>_approvals.Decide(_standard,id,true,"ok"));
        _approvals.Decide(_admin,id,true,"vérifié");var rows=_payments.History(_admin,_contract);Assert.Equal(2,rows.Count);Assert.True(rows.Single(x=>x.Id==_payment).Reversed);Assert.Equal(300,rows.Single(x=>!x.Reversed).Amount);
        Assert.Equal(700,Assert.Single(_contracts.Search(_admin,"")).Remaining);var request=Assert.Single(_approvals.List(_standard));Assert.Equal("Approved",request.Status);Assert.Equal("standard",request.RequestedBy);Assert.Equal("admin",request.DecidedBy);Assert.Equal("vérifié",request.DecisionReason);
        Assert.Throws<InvalidOperationException>(()=>_approvals.Decide(_admin,id,true,"again"));
    }
    [Fact] public void OverpaymentAfterAnotherPaymentIsRejectedAndLeavesRequestPending()
    {
        var id=Request(400);_payments.Record(_admin,new("later",_contract,700,new DateOnly(2027,2,3),"Espèces",null,null));
        Assert.Throws<ArgumentOutOfRangeException>(()=>_approvals.Decide(_admin,id,true,"ok"));Assert.All(_payments.History(_admin,_contract),p=>Assert.False(p.Reversed));
        Assert.Equal(100,Assert.Single(_contracts.Search(_admin,"")).Remaining);Assert.Equal("Pending",Assert.Single(_approvals.List(_admin)).Status);
    }
    [Fact] public void RejectionRequiresReasonAndDoesNotAlterPayment()
    {
        long id=Request();Assert.Throws<ArgumentException>(()=>_approvals.Decide(_admin,id,false," "));
        _approvals.Decide(_admin,id,false,"Justificatif insuffisant");Assert.Equal("Rejected",Assert.Single(_approvals.List(_admin)).Status);Assert.False(Assert.Single(_payments.History(_admin,_contract)).Reversed);
    }
    [Fact] public void DeliveryCorrectionPreservesHistoryAndRecalculatesDueDate()
    {
        long id=_approvals.RequestDelivery(_standard,new(_contract,new DateOnly(2027,2,1),"corrigé","date erronée"));
        _approvals.Decide(_admin,id,true,"vérifié");Assert.Equal(new DateOnly(2027,3,1),Assert.Single(_contracts.Search(_admin,"")).DueDate);
        var history=Assert.Single(_approvals.List(_admin));Assert.Contains("2027-01-31",history.ProposedData);Assert.Contains("2027-02-01",history.ProposedData);
    }
    [Fact] public void FailureOfAuditRollsBackFinancialCorrection()
    {
        var id=Request();using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_approval BEFORE INSERT ON audit_events WHEN NEW.action='CorrectionApproved' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_approvals.Decide(_admin,id,true,"ok"));Assert.False(Assert.Single(_payments.History(_admin,_contract)).Reversed);Assert.Equal("Pending",Assert.Single(_approvals.List(_admin)).Status);
    }
    [Fact] public void AdministratorCanRequestAndApproveExactRemainingCorrection()
    {
        _payments.Record(_admin,new("later-exact",_contract,700,new DateOnly(2027,2,3),"Espèces",null,null));
        var id=_approvals.RequestPayment(_admin,new(_payment,300,new DateOnly(2027,2,2),"Espèces",null,"corrigé","motif"));
        _approvals.Decide(_admin,id,true,"vérifié");Assert.Equal(0,Assert.Single(_contracts.Search(_admin,"")).Remaining);
    }
    [Fact] public async Task ConcurrentDecisionsApplyOnlyOnce()
    {
        var id=Request();using var gate=new ManualResetEventSlim(false);
        async Task<bool> Decide()=>await Task.Run(()=>{gate.Wait();try{_approvals.Decide(_admin,id,true,"vérifié");return true;}catch(InvalidOperationException){return false;}});
        var a=Decide();var b=Decide();gate.Set();var results=await Task.WhenAll(a,b);
        Assert.Equal(1,results.Count(x=>x));Assert.Equal(2,_payments.History(_admin,_contract).Count);Assert.Equal(700,Assert.Single(_contracts.Search(_admin,"")).Remaining);
    }
    [Fact] public void RequestAuditFailureLeavesNoRequest()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_request BEFORE INSERT ON audit_events WHEN NEW.action='CorrectionRequested' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>Request());Assert.Empty(_approvals.List(_admin));
    }
    [Fact] public void InvalidSessionsCannotReadOrSubmitRequests()
    {
        Assert.Throws<UnauthorizedAccessException>(()=>_approvals.List("forged"));
        Assert.Throws<UnauthorizedAccessException>(()=>_approvals.RequestDelivery("forged",new(_contract,new DateOnly(2027,2,1),null,"motif")));
    }
    [Fact] public void PendingRequestIsUniqueAndDeliveryChangesAreDetected()
    {
        var id=_approvals.RequestDelivery(_standard,new(_contract,new DateOnly(2027,2,1),"new","motif"));
        Assert.Throws<SqliteException>(()=>_approvals.RequestDelivery(_standard,new(_contract,new DateOnly(2027,2,2),"new","motif")));
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="UPDATE contracts SET delivery_date='2027-02-03' WHERE id=1";cmd.ExecuteNonQuery();}
        Assert.Throws<InvalidOperationException>(()=>_approvals.Decide(_admin,id,true,"ok"));Assert.Equal("Pending",Assert.Single(_approvals.List(_admin)).Status);
    }
}
