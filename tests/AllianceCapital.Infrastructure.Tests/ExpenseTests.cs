using AllianceCapital.Application.Expenses;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Expenses;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class ExpenseTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-expense-"+Guid.NewGuid());private readonly Database _db;
    private readonly ExpenseService _expenses;private readonly string _admin,_standard;
    public ExpenseTests()
    {
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");
        var sessions=new SessionService(accounts);_admin=sessions.Login("admin","Administrator-password-1")!;_standard=sessions.Login("standard","Secretary-password-2")!;
        _expenses=new ExpenseService(new SqliteExpenseRepository(_db),sessions);
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    [Fact] public void BothRolesCanRecordAndViewExpenses()
    {
        var x=new ExpenseInput(new DateOnly(2027,1,2),"Transport",1000,"Carburant",null,null);
        _expenses.Create(_admin,x);_expenses.Create(_standard,x);Assert.Equal(2,_expenses.List(_standard).Count);
    }
    [Fact] public void InvalidExpenseAndUnauthorizedSessionAreRejected()
    {
        var x=new ExpenseInput(new DateOnly(2027,1,2),"Transport",1000,"Carburant",null,null);
        Assert.Throws<ArgumentException>(()=>_expenses.Create(_admin,x with{Amount=0}));
        Assert.Throws<ArgumentException>(()=>_expenses.Create(_admin,x with{Category="Nouvelle catégorie"}));
        Assert.Throws<ArgumentException>(()=>_expenses.Create(_admin,x with{MotorcycleId=1,ContractId=1}));
        Assert.Throws<UnauthorizedAccessException>(()=>_expenses.Create("fake",x));Assert.Empty(_expenses.List(_admin));
    }
    [Fact] public void AuditFailureRollsBackExpense()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_expense_audit BEFORE INSERT ON audit_events WHEN NEW.action='ExpenseRecorded' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_expenses.Create(_admin,new(new DateOnly(2027,1,2),"Transport",1000,"Carburant",null,null)));
        Assert.Empty(_expenses.List(_admin));
    }
}
