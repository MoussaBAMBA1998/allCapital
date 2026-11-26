using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Security;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class LoginThrottleTests
{
    private sealed class Clock:TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>Ticks;
        public override DateTimeOffset GetUtcNow()=>new DateTimeOffset(2027,1,1,0,0,0,TimeSpan.Zero).AddTicks(Ticks);
        public void Advance(TimeSpan value)=>Ticks+=value.Ticks;
    }
    private sealed class Accounts:IAccountService
    {
        public int Attempts;
        public bool IsInitialized()=>true;
        public void Initialize(string administratorPassword,string standardPassword)=>throw new NotSupportedException();
        public AccountIdentity? Authenticate(string username,string password)
        {
            Attempts++;return username.Trim().Equals("admin",StringComparison.OrdinalIgnoreCase) && password=="secret" ? new(1,"admin",Role.Administrator,"revision") :
                username.Trim().Equals("standard",StringComparison.OrdinalIgnoreCase) && password=="secret" ? new(2,"standard",Role.Standard,"revision") : null;
        }
        public bool IsSessionCurrent(AccountIdentity identity)=>true;
        public void ChangeOwnPassword(long accountId,string currentPassword,string newPassword)=>throw new NotSupportedException();
        public void ResetOtherPassword(AccountIdentity administrator,string administratorPassword,string targetUsername,string temporaryPassword)=>throw new NotSupportedException();
    }
    [Fact]public void FiveFailuresCauseTemporaryPauseWithoutAuthenticatingDuringPause()
    {
        var clock=new Clock();var accounts=new Accounts();var sessions=new SessionService(accounts,clock);
        for(int i=0;i<5;i++)Assert.Null(sessions.Login(" ADMIN ","bad"));Assert.Equal(5,accounts.Attempts);
        Assert.Null(sessions.Login("admin","secret"));Assert.Equal(5,accounts.Attempts);
        clock.Advance(TimeSpan.FromSeconds(29));Assert.Null(sessions.Login("admin","secret"));Assert.Equal(5,accounts.Attempts);
        clock.Advance(TimeSpan.FromSeconds(1));var token=sessions.Login("admin","secret");Assert.NotNull(token);Assert.Equal(Role.Administrator,sessions.RequireAdministrator(token).Role);Assert.Equal(6,accounts.Attempts);
    }
    [Fact]public void AccountsAreIndependentAndSuccessfulLoginResetsCount()
    {
        var clock=new Clock();var accounts=new Accounts();var s=new SessionService(accounts,clock);
        for(int i=0;i<4;i++)Assert.Null(s.Login("admin","bad"));Assert.NotNull(s.Login("standard","secret"));Assert.NotNull(s.Login("admin","secret"));
        for(int i=0;i<4;i++)Assert.Null(s.Login("admin","bad"));Assert.NotNull(s.Login("admin","secret"));
    }
    [Fact]public void OldFailuresExpireAndUnknownUsernamesShareBoundedBucket()
    {
        var clock=new Clock();var a=new Accounts();var s=new SessionService(a,clock);
        for(int i=0;i<4;i++)Assert.Null(s.Login("admin","bad"));clock.Advance(TimeSpan.FromMinutes(5));Assert.Null(s.Login("admin","bad"));Assert.NotNull(s.Login("admin","secret"));
        for(int i=0;i<5;i++)Assert.Null(s.Login("different-"+i,"bad"));var count=a.Attempts;Assert.Null(s.Login("another-unknown","bad"));Assert.Equal(count,a.Attempts);Assert.NotNull(s.Login("standard","secret"));
    }
    [Fact]public async Task SimultaneousFailuresCannotBypassPause()
    {
        var clock=new Clock();var a=new Accounts();var s=new SessionService(a,clock);
        await Task.WhenAll(Enumerable.Range(0,20).Select(_=>Task.Run(()=>s.Login("admin","bad"))));Assert.Equal(5,a.Attempts);Assert.Null(s.Login("admin","secret"));
        clock.Advance(TimeSpan.FromSeconds(30));Assert.NotNull(s.Login("admin","secret"));
    }
}
