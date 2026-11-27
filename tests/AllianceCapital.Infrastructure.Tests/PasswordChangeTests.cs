using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class PasswordChangeTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-pass-"+Guid.NewGuid());
    private readonly Database _db;private readonly SessionService _sessions;
    public PasswordChangeTests(){Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db.sqlite"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");_sessions=new SessionService(accounts);}
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    [Theory]
    [InlineData("admin","Administrator-password-1")]
    [InlineData("standard","Secretary-password-2")]
    public void BothRolesCanChangeOwnPasswordAndSessionsAreRevoked(string user,string old)
    {
        var one=_sessions.Login(user,old)!;var two=_sessions.Login(user,old)!;const string fresh="New-password-2027!";
        if (user == "admin")
        {
            Assert.Throws<InvalidOperationException>(()=>_sessions.ChangeOwnPassword(one,old,fresh,fresh));
            _sessions.RenewAdministrator(one,old,fresh,RecoverySetup.Generate("Phrase de test"));
        }
        else _sessions.ChangeOwnPassword(one,old,fresh,fresh);
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.RequireDaily(one));Assert.Throws<UnauthorizedAccessException>(()=>_sessions.RequireDaily(two));Assert.Null(_sessions.Login(user,old));Assert.NotNull(_sessions.Login(user,fresh));
        using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="SELECT action,details FROM audit_events WHERE action IN ('PasswordChanged','AdministratorPasswordChanged')";using var r=c.ExecuteReader();Assert.True(r.Read());Assert.Equal("{}",r.GetString(1));Assert.False(r.Read());
    }
    [Fact]public void PasswordChangeInvalidatesOtherSessionServiceInstances()
    {
        var other=new SessionService(new AccountService(_db));var first=_sessions.Login("standard","Secretary-password-2")!;var stale=other.Login("standard","Secretary-password-2")!;
        _sessions.ChangeOwnPassword(first,"Secretary-password-2","New-password-2027!","New-password-2027!");
        Assert.Throws<UnauthorizedAccessException>(()=>other.RequireDaily(stale));Assert.NotNull(other.Login("standard","New-password-2027!"));
    }
    [Fact]public void WrongCurrentConfirmationAndShortNewPasswordFail()
    {
        var token=_sessions.Login("standard","Secretary-password-2")!;
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ChangeOwnPassword(token,"wrong","New-password-2027!","New-password-2027!"));
        Assert.Throws<ArgumentException>(()=>_sessions.ChangeOwnPassword(token,"Secretary-password-2","New-password-2027!","different"));
        Assert.Throws<ArgumentException>(()=>_sessions.ChangeOwnPassword(token,"Secretary-password-2","short","short"));
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ChangeOwnPassword("bad","Secretary-password-2","New-password-2027!","New-password-2027!"));
        Assert.NotNull(_sessions.Login("standard","Secretary-password-2"));
    }
    [Fact]public void ResetRequiresAdminAndForcesChangeBeforeAnyDailyOperation()
    {
        var admin=_sessions.Login("admin","Administrator-password-1")!;var standard=_sessions.Login("standard","Secretary-password-2")!;
        const string temp="Temporary-password-2027!";
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ResetOtherPassword(standard,"Secretary-password-2","admin",temp,temp));
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ResetOtherPassword(admin,"wrong","standard",temp,temp));
        Assert.Throws<ArgumentException>(()=>_sessions.ResetOtherPassword(admin,"Administrator-password-1","admin",temp,temp));
        Assert.Throws<ArgumentException>(()=>_sessions.ResetOtherPassword(admin,"Administrator-password-1","standard","short","short"));
        Assert.Throws<ArgumentException>(()=>_sessions.ResetOtherPassword(admin,"Administrator-password-1","standard",temp,"different"));
        Assert.NotNull(_sessions.Login("standard","Secretary-password-2"));
        _sessions.ResetOtherPassword(admin,"Administrator-password-1","standard",temp,temp);
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.RequireDaily(standard));Assert.Null(_sessions.Login("standard","Secretary-password-2"));
        var afterRestart=new SessionService(new AccountService(_db));
        var persisted=afterRestart.Login("standard",temp)!;Assert.True(afterRestart.RequiresPasswordChange(persisted));Assert.Throws<UnauthorizedAccessException>(()=>afterRestart.RequireDaily(persisted));
        var restricted=_sessions.Login("standard",temp)!;Assert.True(_sessions.RequiresPasswordChange(restricted));
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.RequireDaily(restricted));Assert.Throws<UnauthorizedAccessException>(()=>_sessions.RequireAdministrator(restricted));
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ChangeOwnPassword(restricted,"wrong","New-password-2027!","New-password-2027!"));
        _sessions.ChangeOwnPassword(restricted,temp,"New-password-2027!","New-password-2027!");Assert.Null(_sessions.Login("standard",temp));var final=_sessions.Login("standard","New-password-2027!")!;Assert.False(_sessions.RequiresPasswordChange(final));Assert.NotNull(_sessions.RequireDaily(final));
        using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="SELECT details FROM audit_events WHERE action='PasswordReset'";Assert.Equal("{}",c.ExecuteScalar());
    }
    [Fact]public void ForcedSessionCannotCallBusinessServicesAndExpiredAdminCannotReset()
    {
        var admin=_sessions.Login("admin","Administrator-password-1")!;
        _sessions.ResetOtherPassword(admin,"Administrator-password-1","standard","Temporary-password-2027!","Temporary-password-2027!");
        var forced=_sessions.Login("standard","Temporary-password-2027!")!;
        var clients=new AllianceCapital.Application.Clients.ClientService(new AllianceCapital.Infrastructure.Clients.SqliteClientRepository(_db),_sessions);
        Assert.Throws<UnauthorizedAccessException>(()=>clients.Search(forced,""));
        Assert.Throws<UnauthorizedAccessException>(()=>clients.Create(forced,new("A","B","70000001","70000002","X","C","D","70000003","70000004")));
        _sessions.Logout(admin);Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ResetOtherPassword(admin,"Administrator-password-1","standard","Other-password-2027!","Other-password-2027!"));
    }
    [Fact]public void HashesUseDistinctFreshSaltsAndAuditContainsNoSecrets()
    {
        (byte[] Salt,byte[] Hash) Read(string username){using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="SELECT salt,password_hash FROM accounts WHERE username=$u";c.Parameters.AddWithValue("$u",username);using var r=c.ExecuteReader();Assert.True(r.Read());return ((byte[])r[0],(byte[])r[1]);}
        var old=Read("standard");var adminSalt=Read("admin");Assert.False(old.Salt.SequenceEqual(adminSalt.Salt));
        var admin=_sessions.Login("admin","Administrator-password-1")!;const string temp="Temporary-password-2027!";
        _sessions.ResetOtherPassword(admin,"Administrator-password-1","standard",temp,temp);var changed=Read("standard");Assert.False(old.Salt.SequenceEqual(changed.Salt));Assert.False(old.Hash.SequenceEqual(changed.Hash));
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT details FROM audit_events WHERE action='PasswordReset'";var details=(string)cmd.ExecuteScalar()!;Assert.Equal("{}",details);Assert.DoesNotContain(temp,details);Assert.DoesNotContain(Convert.ToHexString(changed.Hash),details);
    }
    [Fact]public void StoredPasswordUsesPbkdf2Sha256AndUniqueSalt()
    {
        using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="SELECT salt,password_hash,iterations FROM accounts WHERE username='standard'";using var r=c.ExecuteReader();Assert.True(r.Read());
        var salt=(byte[])r[0];var hash=(byte[])r[1];int iterations=r.GetInt32(2);Assert.Equal(16,salt.Length);Assert.Equal(600000,iterations);Assert.Equal(32,hash.Length);
        var expected=System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("Secretary-password-2",salt,iterations,System.Security.Cryptography.HashAlgorithmName.SHA256,32);
        Assert.True(System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected,hash));
    }
    [Fact]public void RevokedAdministratorAndOversizedPasswordCannotBeUsed()
    {
        var stale=_sessions.Login("admin","Administrator-password-1")!;var fresh=_sessions.Login("admin","Administrator-password-1")!;
        _sessions.RenewAdministrator(fresh,"Administrator-password-1","Changed-admin-password-2027!",RecoverySetup.Generate("Phrase de test"));
        Assert.Throws<UnauthorizedAccessException>(()=>_sessions.ResetOtherPassword(stale,"Administrator-password-1","standard","Temporary-password-2027!","Temporary-password-2027!"));
        Assert.Null(_sessions.Login("admin",new string('x',257)));
        Assert.NotNull(_sessions.Login("standard","Secretary-password-2"));
    }
    [Fact]public void ResetAuditFailureRollsBackCredentialsAndForceFlag()
    {
        var admin=_sessions.Login("admin","Administrator-password-1")!;using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="CREATE TRIGGER reject_reset BEFORE INSERT ON audit_events WHEN NEW.action='PasswordReset' BEGIN SELECT RAISE(ABORT,'test'); END";c.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_sessions.ResetOtherPassword(admin,"Administrator-password-1","standard","Temporary-password-2027!","Temporary-password-2027!"));
        Assert.Null(_sessions.Login("standard","Temporary-password-2027!"));var old=_sessions.Login("standard","Secretary-password-2")!;Assert.False(_sessions.RequiresPasswordChange(old));
    }
    [Fact]public void AuditFailureRollsBackPasswordChange()
    {
        var token=_sessions.Login("standard","Secretary-password-2")!;using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="CREATE TRIGGER reject_password_audit BEFORE INSERT ON audit_events WHEN NEW.action='PasswordChanged' BEGIN SELECT RAISE(ABORT,'test'); END";c.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_sessions.ChangeOwnPassword(token,"Secretary-password-2","New-password-2027!","New-password-2027!"));
        Assert.NotNull(_sessions.Login("standard","Secretary-password-2"));Assert.Null(_sessions.Login("standard","New-password-2027!"));Assert.NotNull(_sessions.RequireDaily(token));
    }
}
