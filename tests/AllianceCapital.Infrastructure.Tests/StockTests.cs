using AllianceCapital.Application.Security;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using AllianceCapital.Infrastructure.Stock;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class StockTests : IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-stock-"+Guid.NewGuid());
    private readonly MotorcycleService _service; private readonly string _admin;
    public StockTests()
    {
        Directory.CreateDirectory(_dir); var db=new Database(Path.Combine(_dir,"db")); db.Initialize();
        var accounts=new AccountService(db); accounts.Initialize("Administrator-password-1","Secretary-password-2");
        var sessions=new SessionService(accounts); _admin=sessions.Login("admin","Administrator-password-1")!;
        _service=new MotorcycleService(new SqliteMotorcycleRepository(db),sessions);
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir,true); }
    [Fact]
    public void AdministratorCreatesAvailableMotorcycleAndDuplicateChassisIsRejected()
    {
        var input=new MotorcycleInput("Honda","CG","abc-123",500000,new DateOnly(2027,1,1),null);
        var bike=_service.Create(_admin,input); Assert.Equal("Available",bike.Status);
        Assert.Single(_service.Search(_admin,"ABC-123"));
        Assert.Throws<SqliteException>(()=>_service.Create(_admin,input with { Chassis="ABC-123" }));
        Assert.Single(_service.Search(_admin,""));
    }
    [Fact]
    public void RejectsInvalidAndUnauthenticatedRequests()
    {
        var input=new MotorcycleInput("A","B","C",0,new DateOnly(2027,1,1),null);
        Assert.Throws<ArgumentException>(()=>_service.Create(_admin,input));
        Assert.Throws<UnauthorizedAccessException>(()=>_service.Create("fake",input with { ReferencePrice=1 }));
    }
}
