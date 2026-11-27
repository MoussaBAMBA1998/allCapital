using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class AdministratorRecoveryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),"ac-account-"+Guid.NewGuid());
    private readonly Database _database;
    private readonly AccountService _accounts;
    private readonly RecoverySetup _first = RecoverySetup.Generate("A");
    private const string Password = "Initial-password-2027!";
    private const string Replacement = "Renewed-password-2027!";

    public AdministratorRecoveryTests()
    {
        _database = new(Path.Combine(_folder,"test.db"));
        _database.Initialize();
        _accounts = new(_database);
        _accounts.Initialize("gestion",Password,"Standard-password-2027!",_first);
    }

    [Theory]
    [InlineData(RecoveryMethod.Phrase)]
    [InlineData(RecoveryMethod.Code)]
    public void BothMethodsRotateCredentialsAndInvalidateExistingSessions(RecoveryMethod method)
    {
        var sessions = new SessionService(_accounts);
        var token = sessions.Login("gestion",Password)!;
        var next = RecoverySetup.Generate("B");
        _accounts.Recover("gestion",method,method==RecoveryMethod.Code?_first.Code:_first.Phrase,Replacement,next);
        Assert.Throws<UnauthorizedAccessException>(()=>sessions.RequireAdministrator(token));
        Assert.Null(_accounts.Authenticate("gestion",Password));
        Assert.NotNull(_accounts.Authenticate("gestion",Replacement));
        Assert.Throws<UnauthorizedAccessException>(()=>_accounts.Recover("gestion",RecoveryMethod.Code,_first.Code,Password,RecoverySetup.Generate("C")));
        Assert.Throws<UnauthorizedAccessException>(()=>_accounts.Recover("gestion",RecoveryMethod.Phrase,_first.Phrase,Password,RecoverySetup.Generate("C")));
        _accounts.Recover("gestion",RecoveryMethod.Code,next.Code,Password,RecoverySetup.Generate("C"));
        Assert.NotNull(_accounts.Authenticate("gestion",Password));
    }

    [Fact]
    public void BothMethodsSharePersistentRateLimit()
    {
        for (var i=0;i<5;i++)
            Assert.Throws<UnauthorizedAccessException>(()=>_accounts.Recover("gestion",RecoveryMethod.Code,"bad",Replacement,RecoverySetup.Generate("B")));
        var reopened = new AccountService(_database);
        Assert.Throws<UnauthorizedAccessException>(()=>reopened.Recover("gestion",RecoveryMethod.Phrase,_first.Phrase,Replacement,RecoverySetup.Generate("B")));
        Assert.NotNull(reopened.Authenticate("gestion",Password));
    }

    [Fact]
    public void AuditFailureRollsBackPasswordAndRecoveryRotation()
    {
        using(var db = _database.Open())
        using(var cmd = db.CreateCommand())
        {
            cmd.CommandText = """
CREATE TRIGGER fail_recovery_audit BEFORE INSERT ON audit_events
WHEN NEW.action='AdministratorPasswordRecovered' BEGIN SELECT RAISE(ABORT,'test'); END;
""";
            cmd.ExecuteNonQuery();
        }
        Assert.Throws<SqliteException>(()=>_accounts.Recover("gestion",RecoveryMethod.Code,_first.Code,Replacement,RecoverySetup.Generate("B")));
        Assert.NotNull(_accounts.Authenticate("gestion",Password));
        using(var db = _database.Open())
        using(var cmd = db.CreateCommand())
        {
            cmd.CommandText = "DROP TRIGGER fail_recovery_audit";
            cmd.ExecuteNonQuery();
        }
        _accounts.Recover("gestion",RecoveryMethod.Code,_first.Code,Replacement,RecoverySetup.Generate("B"));
        Assert.NotNull(_accounts.Authenticate("gestion",Replacement));
    }

    [Fact]
    public async Task ConcurrentRecoveryCannotReuseTheSameCode()
    {
        using var gate = new ManualResetEventSlim(false);
        Task<bool> Recover(string phrase) => Task.Run(() =>
        {
            gate.Wait();
            try
            {
                _accounts.Recover("gestion",RecoveryMethod.Code,_first.Code,Replacement,RecoverySetup.Generate(phrase));
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
        });
        var first = Recover("B");
        var second = Recover("C");
        gate.Set();
        Assert.Single(await Task.WhenAll(first,second),result=>result);
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
SELECT count(*) FROM audit_events WHERE action='AdministratorPasswordRecovered' AND details='{}'
""";
        Assert.Equal(1L,cmd.ExecuteScalar());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder,true);
    }
}
