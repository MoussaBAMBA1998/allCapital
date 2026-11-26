using System.Security.Cryptography;
using AllianceCapital.Application.Backups;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Backup;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class EncryptedRecoveryJournalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(),"ac-journal-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly Guid _profile = Guid.NewGuid();
    private string PathName => Path.Combine(_dir,"journal.db");
    public EncryptedRecoveryJournalTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); CryptographicOperations.ZeroMemory(_key); Directory.Delete(_dir,true); }
    private static RecoveryJournalEvent Entry() => new(Guid.NewGuid(), Guid.NewGuid(), RecoveryEventKind.RestoreStarted,
        DateTimeOffset.UtcNow, Guid.NewGuid(), Guid.NewGuid(), 1, "admin", new string('A',64), null);
    private void Alter(string sql)
    {
        using var db = new SqliteConnection("Data Source="+PathName+";Pooling=False");db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText=sql;cmd.ExecuteNonQuery();
    }
    [Fact] public void RoundTripAndIdenticalRetryIsIdempotent()
    {
        var first=Entry();using(var j=EncryptedRecoveryJournal.Create(PathName,_profile,_key)){j.Append(first);j.Append(first);Assert.Single(j.ReadVerified());Assert.Throws<InvalidDataException>(()=>j.Append(first with {Kind=RecoveryEventKind.RestoreFailed}));}
        using var reopened=EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key);Assert.Equal(first,Assert.Single(reopened.ReadVerified()));
        Assert.Throws<IOException>(()=>EncryptedRecoveryJournal.Create(PathName,_profile,_key));
    }
    [Fact] public void CiphertextHidesContentsAndWrongKeyOrProfileFails()
    {
        using(var j=EncryptedRecoveryJournal.Create(PathName,_profile,_key)){j.Append(Entry() with {AdministratorName="VisibleOnlyAfterDecryption"});}
        foreach(string f in Directory.GetFiles(_dir))Assert.DoesNotContain("VisibleOnlyAfterDecryption",System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)));
        Assert.Throws<InvalidDataException>(()=>EncryptedRecoveryJournal.OpenExisting(PathName,_profile,RandomNumberGenerator.GetBytes(32)));
        Assert.Throws<InvalidDataException>(()=>EncryptedRecoveryJournal.OpenExisting(PathName,Guid.NewGuid(),_key));
    }
    [Theory]
    [InlineData("UPDATE journal_entry SET ciphertext=zeroblob(length(ciphertext)) WHERE seq=1")]
    [InlineData("UPDATE journal_entry SET tag=zeroblob(16) WHERE seq=1")]
    [InlineData("DELETE FROM journal_entry WHERE seq=1")]
    [InlineData("UPDATE journal_meta SET head=0 WHERE id=1")]
    [InlineData("CREATE VIEW attacker AS SELECT * FROM journal_entry")]
    public void ModificationsOrTruncationAreRejected(string sql)
    {
        using(var j=EncryptedRecoveryJournal.Create(PathName,_profile,_key)){j.Append(Entry());j.Append(Entry());}
        Alter(sql);Assert.Throws<InvalidDataException>(()=>EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key));
    }
    [Fact] public void ExistingFileIsNotCreatedImplicitly()
    {
        Assert.Throws<SqliteException>(()=>EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key));Assert.False(File.Exists(PathName));
    }
    [Fact] public async Task MultipleInstancesSerializeAppends()
    {
        using var first=EncryptedRecoveryJournal.Create(PathName,_profile,_key);using var second=EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key);
        var a=Entry();var b=Entry();await Task.WhenAll(Task.Run(()=>first.Append(a)),Task.Run(()=>second.Append(b)));
        var all=first.ReadVerified();Assert.Equal(2,all.Count);Assert.Contains(a,all);Assert.Contains(b,all);
    }
    [Fact] public void OptionalCheckpointDetectsWholeJournalRollback()
    {
        byte[] checkpoint;
        using(var j=EncryptedRecoveryJournal.Create(PathName,_profile,_key)){j.Append(Entry());}
        string old=Path.Combine(_dir,"old.db");File.Copy(PathName,old);
        using(var j=EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key)){j.Append(Entry());checkpoint=j.CreateCheckpoint();j.VerifyCheckpoint(checkpoint);j.Append(Entry());j.VerifyCheckpoint(checkpoint);}
        File.Copy(old,PathName,true);
        using var rolledBack=EncryptedRecoveryJournal.OpenExisting(PathName,_profile,_key); // valid older chain alone cannot prove rollback
        Assert.Single(rolledBack.ReadVerified());Assert.Throws<InvalidDataException>(()=>rolledBack.VerifyCheckpoint(checkpoint));
    }
    [Fact] public void CheckpointTamperingIsRejected()
    {
        using var journal=EncryptedRecoveryJournal.Create(PathName,_profile,_key);journal.Append(Entry());var witness=journal.CreateCheckpoint();witness[20]^=1;
        Assert.Throws<InvalidDataException>(()=>journal.VerifyCheckpoint(witness));
    }
    [Fact] public void AdministratorOnlyMayReadViaService()
    {
        var database=new Database(Path.Combine(_dir,"accounts.db"));database.Initialize();var accounts=new AccountService(database);accounts.Initialize("Administrator-password-1","Secretary-password-2");
        var sessions=new SessionService(accounts);var admin=sessions.Login("admin","Administrator-password-1");var standard=sessions.Login("standard","Secretary-password-2");
        using var journal=EncryptedRecoveryJournal.Create(PathName,_profile,_key);journal.Append(Entry());var service=new RecoveryJournalService(journal,sessions);
        Assert.Single(service.Read(admin));Assert.Throws<UnauthorizedAccessException>(()=>service.Read(standard));Assert.Throws<UnauthorizedAccessException>(()=>service.Read(null));
    }
}
