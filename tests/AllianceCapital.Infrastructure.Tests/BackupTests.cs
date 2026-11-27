using System.IO.Compression;
using System.Security.Cryptography;
using AllianceCapital.Application.Backups;
using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Backup;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using SkiaSharp;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class BackupTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-backup-"+Guid.NewGuid());private readonly Database _db;private readonly BackupService _backups;private readonly DocumentService _documents;private readonly string _admin,_standard;
    private const string Phrase="une phrase de test assez longue";
    public BackupTests()
    {
        // These are historical v3 prototype tests, not an enabled application feature.
        // The live v4 authentication database is separate; both test-only databases create
        // accounts in the same order so actor foreign keys match the v3 fixture.
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"legacy-v3.db"));_db.Initialize();
        new AccountService(_db).Initialize("Administrator-password-1","Secretary-password-2");
        LegacySchema.ReturnToV4(_db);
        using(var legacy=_db.Open()){using var c=legacy.CreateCommand();c.CommandText="ALTER TABLE accounts DROP COLUMN must_change_password; PRAGMA user_version=3";c.ExecuteNonQuery();}
        var authDb=new Database(Path.Combine(_dir,"authentication-v4.db"));authDb.Initialize();var accounts=new AccountService(authDb);accounts.Initialize("Administrator-password-1","Secretary-password-2");var sessions=new SessionService(accounts);_admin=sessions.Login("admin","Administrator-password-1")!;_standard=sessions.Login("standard","Secretary-password-2")!;
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('C1','Client','Fictif','1','2','X','C','D','3','4')";cmd.ExecuteNonQuery();}
        _documents=new DocumentService(new SqliteDocumentRepository(_db,_dir),new SafeDocumentRenderer(),sessions);_backups=new BackupService(new SqliteBackupRepository(_db,_dir),sessions);
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    private DocumentRecord AddDocument()
    {
        using var bmp=new SKBitmap(10,10);bmp.Erase(SKColors.Blue);using var encoded=bmp.Encode(SKEncodedImageFormat.Png,100);
        return _documents.Import(_standard,new("Carte","carte.png",1,null,null,false,null,null),encoded.ToArray());
    }
    private string Output(string name="test.acbackup")=>Path.Combine(_dir,name);
    [Fact]public void BackupIncludesDatabaseAndDocumentsAndAudits()
    {
        AddDocument();var result=_backups.Create(_admin,Output(),Phrase);Assert.Equal(1,result.Customers);Assert.Equal(1,result.Documents);Assert.True(result.DocumentBytes>0);
        Assert.Equal(result,_backups.Verify(_admin,Output(),Phrase));var encrypted=File.ReadAllBytes(Output());Assert.DoesNotContain(Convert.ToHexString("Client"u8),Convert.ToHexString(encrypted));
        using var db=_db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT COUNT(*) FROM audit_events WHERE action='BackupCreated'";Assert.Equal(1L,(long)cmd.ExecuteScalar()!);
        var plaintext=EncryptedBackupEnvelope.Decrypt(encrypted,Phrase);try{using var zip=new ZipArchive(new MemoryStream(plaintext),ZipArchiveMode.Read);Assert.NotNull(zip.GetEntry("database.sqlite"));Assert.Single(zip.Entries,e=>e.FullName.StartsWith("documents/"));}finally{CryptographicOperations.ZeroMemory(plaintext);}
    }
    [Fact]public void WrongPassphraseAndTamperingFailWithoutChangingLiveData()
    {
        AddDocument();_backups.Create(_admin,Output(),Phrase);Assert.Throws<CryptographicException>(()=>_backups.Verify(_admin,Output(),"mauvaise phrase secrète"));
        var bytes=File.ReadAllBytes(Output());bytes[^1]^=1;File.WriteAllBytes(Output(),bytes);Assert.Throws<CryptographicException>(()=>_backups.Verify(_admin,Output(),Phrase));Assert.True(_db.VerifyIntegrity());Assert.Single(_documents.List(_standard,""));
    }
    [Fact]public void OnlyAdminCanCreateOrVerify()
    {
        Assert.False(_backups.CanManage(_standard));Assert.True(_backups.CanManage(_admin));Assert.Throws<UnauthorizedAccessException>(()=>_backups.Create(_standard,Output(),Phrase));Assert.False(File.Exists(Output()));
        _backups.Create(_admin,Output(),Phrase);Assert.Throws<UnauthorizedAccessException>(()=>_backups.Verify(_standard,Output(),Phrase));Assert.Throws<UnauthorizedAccessException>(()=>_backups.Verify("bad",Output(),Phrase));
    }
    [Fact]public void MissingOrCorruptedDocumentFailsWithoutPublishing()
    {
        AddDocument();var p=Assert.Single(Directory.GetFiles(Path.Combine(_dir,"documents"),"*.dat"));File.WriteAllBytes(p,[1,2,3]);Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));File.Delete(p);Assert.Throws<FileNotFoundException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));
    }
    [Fact]public void ExistingTargetNeverOverwrittenAndUnexpectedTriggerIsRejected()
    {
        File.WriteAllText(Output(),"keep");Assert.Throws<IOException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.Equal("keep",File.ReadAllText(Output()));
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="CREATE TRIGGER fail_backup BEFORE INSERT ON audit_events WHEN NEW.action='BackupCreated' BEGIN SELECT RAISE(ABORT,'fail'); END";c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output("error.acbackup"),Phrase));Assert.False(File.Exists(Output("error.acbackup")));Assert.Empty(Directory.GetFiles(_dir,"*.partial"));
    }
    [Theory]
    [InlineData("DROP TRIGGER audit_no_delete")]
    [InlineData("DROP TRIGGER payment_no_update")]
    [InlineData("DROP INDEX ux_active_motorcycle")]
    [InlineData("CREATE VIEW injected_view AS SELECT * FROM clients")]
    [InlineData("CREATE VIEW sqliteXhidden AS SELECT * FROM clients")]
    public void ModifiedSchemaIsRejectedBeforePublication(string sql)
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText=sql;c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));
    }
    [Fact]public void CaseVariantDocumentNamesAreRejected()
    {
        AddDocument();using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="UPDATE documents SET storage_name=upper(substr(storage_name,1,32)) || '.dat'";c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));
    }
    [Fact]public void WalSnapshotCapturesCommittedRows()
    {
        using var db=_db.Open();using(var c=db.CreateCommand()){c.CommandText="PRAGMA journal_mode=WAL";Assert.Equal("wal",((string)c.ExecuteScalar()!).ToLowerInvariant());c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('C2','A','B','1','2','X','C','D','3','4')";c.ExecuteNonQuery();}
        var result=_backups.Create(_admin,Output(),Phrase);Assert.Equal(2,result.Customers);Assert.Equal(result,_backups.Verify(_admin,Output(),Phrase));
    }
    [Fact]public void BrokenForeignKeysAreNotPackaged()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="PRAGMA foreign_keys=OFF; INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('BROKEN',999,999,10,'2027-01-01',1)";c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));
    }
    [Fact]public void IncompatibleVersionIsRejected()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="PRAGMA user_version=4";c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));Assert.False(File.Exists(Output()));
    }
    [Fact]public void RealVersionFourIsRejectedWithoutPublishingOrChangingData()
    {
        _db.Initialize(); // Genuine migration, rather than only changing PRAGMA user_version.
        Assert.Throws<InvalidDataException>(()=>_backups.Create(_admin,Output(),Phrase));
        Assert.False(File.Exists(Output()));Assert.Empty(Directory.GetFiles(_dir,"*.partial"));
        using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="SELECT COUNT(*) FROM clients WHERE reference='C1'";Assert.Equal(1L,c.ExecuteScalar());Assert.True(_db.VerifyIntegrity());
    }
    [Fact]public void RestorePreflightValidatesThenCreatesVerifiedSafetyCopyWithoutRestoring()
    {
        AddDocument();_backups.Create(_admin,Output(),Phrase);
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('C2','A','B','1','2','X','C','D','3','4')";c.ExecuteNonQuery();}
        var preflight=new RestorePreflightService(_backups);var result=preflight.Prepare(_admin,Output(),Phrase,Output("safety.acbackup"),Phrase);
        Assert.Equal(1,result.Candidate.Customers);Assert.Equal(2,result.Safety.Customers);Assert.Equal(1,result.Safety.Documents);Assert.Equal(result.Safety,_backups.Verify(_admin,Output("safety.acbackup"),Phrase));
        Assert.Throws<IOException>(()=>preflight.Prepare(_admin,Output(),Phrase,Output("safety.acbackup"),Phrase));
        using var live=_db.Open();using var cmd=live.CreateCommand();cmd.CommandText="SELECT COUNT(*) FROM clients";Assert.Equal(2L,cmd.ExecuteScalar());Assert.Single(_documents.List(_standard,""));
    }
    [Fact]public void RestorePreflightRejectsUnauthorizedInvalidSourceAndFailedSafety()
    {
        AddDocument();_backups.Create(_admin,Output(),Phrase);var preflight=new RestorePreflightService(_backups);string safety=Output("safety.acbackup");
        Assert.Throws<UnauthorizedAccessException>(()=>preflight.Prepare(_standard,Output(),Phrase,safety,Phrase));Assert.False(File.Exists(safety));
        Assert.Throws<CryptographicException>(()=>preflight.Prepare(_admin,Output(),"mauvaise phrase secrète",safety,Phrase));Assert.False(File.Exists(safety));
        Assert.Throws<ArgumentException>(()=>preflight.Prepare(_admin,Output(),Phrase,Output(),Phrase));
        File.Delete(Assert.Single(Directory.GetFiles(Path.Combine(_dir,"documents"),"*.dat")));
        Assert.Throws<FileNotFoundException>(()=>preflight.Prepare(_admin,Output(),Phrase,safety,Phrase));Assert.False(File.Exists(safety));Assert.True(_db.VerifyIntegrity());
    }
    [Fact]public void AuthenticatedArchiveWithDuplicateDatabaseEntryIsRejected()
    {
        _backups.Create(_admin,Output(),Phrase);byte[] plain=EncryptedBackupEnvelope.Decrypt(File.ReadAllBytes(Output()),Phrase);
        try{using var src=new ZipArchive(new MemoryStream(plain),ZipArchiveMode.Read);using var output=new MemoryStream();using(var z=new ZipArchive(output,ZipArchiveMode.Create,true)){for(int i=0;i<2;i++){using var dest=z.CreateEntry("database.sqlite").Open();using var input=src.GetEntry("database.sqlite")!.Open();input.CopyTo(dest);}}File.WriteAllBytes(Output("duplicate.acbackup"),EncryptedBackupEnvelope.Encrypt(output.ToArray(),Phrase));}
        finally{CryptographicOperations.ZeroMemory(plain);}
        Assert.Throws<InvalidDataException>(()=>_backups.Verify(_admin,Output("duplicate.acbackup"),Phrase));
    }
    [Fact]public void AuthenticatedArchiveWithAlteredSchemaIsRejected()
    {
        _backups.Create(_admin,Output(),Phrase);byte[] plain=EncryptedBackupEnvelope.Decrypt(File.ReadAllBytes(Output()),Phrase);string dbFile=Output("candidate.db");
        try
        {
            using(var z=new ZipArchive(new MemoryStream(plain),ZipArchiveMode.Read)){using var input=z.GetEntry("database.sqlite")!.Open();using var output=File.Create(dbFile);input.CopyTo(output);}
            using(var db=new SqliteConnection("Data Source="+dbFile+";Pooling=False")){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER audit_no_delete";cmd.ExecuteNonQuery();}
            using var bytes=new MemoryStream();using(var z=new ZipArchive(bytes,ZipArchiveMode.Create,true)){using var dest=z.CreateEntry("database.sqlite").Open();using var input=File.OpenRead(dbFile);input.CopyTo(dest);}File.WriteAllBytes(Output("schema.acbackup"),EncryptedBackupEnvelope.Encrypt(bytes.ToArray(),Phrase));
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
        Assert.Throws<InvalidDataException>(()=>_backups.Verify(_admin,Output("schema.acbackup"),Phrase));
    }
    [Fact]public void AuthenticatedArchiveMissingDocumentIsRejected()
    {
        AddDocument();_backups.Create(_admin,Output(),Phrase);byte[] plain=EncryptedBackupEnvelope.Decrypt(File.ReadAllBytes(Output()),Phrase);
        try
        {
            using var oldZip=new ZipArchive(new MemoryStream(plain),ZipArchiveMode.Read);using var memory=new MemoryStream();using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true)){var e=zip.CreateEntry("database.sqlite");using var dst=e.Open();using var src=oldZip.GetEntry("database.sqlite")!.Open();src.CopyTo(dst);}File.WriteAllBytes(Output("missing.acbackup"),EncryptedBackupEnvelope.Encrypt(memory.ToArray(),Phrase));
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
        Assert.Throws<InvalidDataException>(()=>_backups.Verify(_admin,Output("missing.acbackup"),Phrase));Assert.Single(_documents.List(_standard,""));
    }
}
