using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Approvals;
using AllianceCapital.Infrastructure.Expenses;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class ExpenseApprovalTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-expapprove-"+Guid.NewGuid());private readonly Database _db;private readonly ExpenseService _expenses;private readonly ApprovalService _approvals;
    private readonly string _admin,_standard;private readonly ExpenseRecord _expense;
    public ExpenseApprovalTests()
    {
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");var sessions=new SessionService(accounts);
        _admin=sessions.Login("admin","Administrator-password-1")!;_standard=sessions.Login("standard","Secretary-password-2")!;_expenses=new ExpenseService(new SqliteExpenseRepository(_db),sessions);_approvals=new ApprovalService(new SqliteApprovalRepository(_db),sessions);
        _expense=_expenses.Create(_standard,new(new DateOnly(2027,1,1),"Transport",500,"Essence",null,null));
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    private long Request()=>_approvals.RequestExpense(_standard,new(_expense.Id,_expense.Details with{Amount=600,Description="Correction"},"erreur"));
    [Fact]public void ApprovalPreservesOriginalAndHistoryAndPreventsDoubleProcessing()
    {
        var id=Request();Assert.Throws<UnauthorizedAccessException>(()=>_approvals.Decide(_standard,id,true,""));_approvals.Decide(_admin,id,true,"vérifié");
        var current=Assert.Single(_expenses.List(_admin));Assert.Equal(600,current.Details.Amount);Assert.NotEqual(_expense.Id,current.Id);
        var record=Assert.Single(_approvals.List(_admin));Assert.Equal("Approved",record.Status);Assert.Contains("Original",record.ProposedData);Assert.Contains("Proposed",record.ProposedData);
        Assert.Throws<InvalidOperationException>(()=>_approvals.Decide(_admin,id,true,""));
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT amount FROM expenses WHERE id=$id";cmd.Parameters.AddWithValue("$id",_expense.Id);Assert.Equal(500L,(long)cmd.ExecuteScalar()!);
        cmd.CommandText="UPDATE expenses SET amount=1 WHERE id=$id";Assert.Throws<SqliteException>(()=>cmd.ExecuteNonQuery());
    }
    [Fact]public void RejectionRequiresReasonAndChangesNothing()
    {
        var id=Request();Assert.Throws<ArgumentException>(()=>_approvals.Decide(_admin,id,false," "));_approvals.Decide(_admin,id,false,"refusé");Assert.Equal(500,Assert.Single(_expenses.List(_standard)).Details.Amount);Assert.Equal("refusé",Assert.Single(_approvals.List(_admin)).DecisionReason);
    }
    [Fact]public void DuplicatePendingRequestsArePrevented()
    {
        Request();Assert.Throws<SqliteException>(()=>Request());Assert.Single(_approvals.List(_admin));
    }
    [Fact]public void FailedAuditRollsBackExpenseCorrection()
    {
        var id=Request();using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_expense_correction BEFORE INSERT ON audit_events WHEN NEW.action='CorrectionApproved' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_approvals.Decide(_admin,id,true,"ok"));Assert.Equal(500,Assert.Single(_expenses.List(_admin)).Details.Amount);Assert.Equal("Pending",Assert.Single(_approvals.List(_admin)).Status);
    }
}
