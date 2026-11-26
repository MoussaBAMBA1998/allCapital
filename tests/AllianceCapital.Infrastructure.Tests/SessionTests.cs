using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ac-sessions-" + Guid.NewGuid());
    private readonly SessionService _sessions;
    public SessionTests()
    {
        Directory.CreateDirectory(_dir);
        var db = new Database(Path.Combine(_dir, "db.sqlite")); db.Initialize();
        var accounts = new AccountService(db); accounts.Initialize("Administrator-password-1", "Secretary-password-2");
        _sessions = new SessionService(accounts);
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }
    [Fact]
    public void StandardCannotAdministerAndAdministratorCanDoDailyWork()
    {
        var standard = _sessions.Login("standard", "Secretary-password-2")!;
        var admin = _sessions.Login("admin", "Administrator-password-1")!;
        Assert.NotNull(_sessions.RequireDaily(standard));
        Assert.NotNull(_sessions.RequireDaily(admin));
        Assert.NotNull(_sessions.RequireAdministrator(admin));
        Assert.Throws<UnauthorizedAccessException>(() => _sessions.RequireAdministrator(standard));
    }
    [Fact]
    public void ExpiredSessionIsRejected()
    {
        var clock = new AdjustableClock();
        var db = new Database(Path.Combine(_dir, "expiry.sqlite")); db.Initialize();
        var accounts = new AccountService(db); accounts.Initialize("Administrator-password-1", "Secretary-password-2");
        var sessions = new SessionService(accounts, clock);
        var token = sessions.Login("admin", "Administrator-password-1")!;
        clock.Now = clock.Now.AddHours(8);
        Assert.Throws<UnauthorizedAccessException>(() => sessions.RequireDaily(token));
    }
    private sealed class AdjustableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }

    [Fact]
    public void RealAccountsThrottleWrongPasswordsTemporarilyWithoutPermanentLockout()
    {
        var clock=new AdjustableClock();var db=new Database(Path.Combine(_dir,"throttle.sqlite"));db.Initialize();
        var accounts=new AccountService(db);accounts.Initialize("Administrator-password-1","Secretary-password-2");var sessions=new SessionService(accounts,clock);
        for(int i=0;i<5;i++)Assert.Null(sessions.Login("admin","wrong"));
        Assert.Null(sessions.Login("admin","Administrator-password-1"));Assert.NotNull(sessions.Login("standard","Secretary-password-2"));
        clock.Now=clock.Now.AddSeconds(30);Assert.NotNull(sessions.Login("admin","Administrator-password-1"));
    }

    [Fact]
    public void InvalidAndRevokedTokensAreRejected()
    {
        Assert.Null(_sessions.Login("admin", "bad"));
        Assert.Throws<UnauthorizedAccessException>(() => _sessions.RequireDaily("forged"));
        var token = _sessions.Login("admin", "Administrator-password-1")!;
        _sessions.Logout(token);
        Assert.Throws<UnauthorizedAccessException>(() => _sessions.RequireDaily(token));
    }
}
