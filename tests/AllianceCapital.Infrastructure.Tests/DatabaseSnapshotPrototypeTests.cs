using System.Security.Cryptography;
using AllianceCapital.Infrastructure.Backup;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class DatabaseSnapshotPrototypeTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-snapshot-"+Guid.NewGuid());
    private readonly Database _db;
    private const string Passphrase="phrase de test longue";
    public DatabaseSnapshotPrototypeTests(){Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"live.db"));_db.Initialize();LegacySchema.ReturnToV4(_db);using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="ALTER TABLE accounts DROP COLUMN must_change_password; PRAGMA user_version=3";c.ExecuteNonQuery();}
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    [Fact]public void ConsistentDatabaseSnapshotIsEncryptedAndVerifiable()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('CLI-TEST','ALICE','FAKE','1','2','X','B','C','3','4')";c.ExecuteNonQuery();}
        var backup=DatabaseSnapshotPrototype.Create(_db,Passphrase);
        Assert.DoesNotContain(Convert.ToHexString("ALICE"u8),Convert.ToHexString(backup));
        var summary=DatabaseSnapshotPrototype.Verify(backup,Passphrase);Assert.Equal(3,summary.SchemaVersion);Assert.Equal(1,summary.ClientCount);Assert.Equal(0,summary.ContractCount);
        Assert.True(_db.VerifyIntegrity());
    }
    [Fact]public void IncorrectPassphraseAndCorruptionAreRejectedWithoutChangingLiveData()
    {
        var backup=DatabaseSnapshotPrototype.Create(_db,Passphrase);
        Assert.Throws<CryptographicException>(()=>DatabaseSnapshotPrototype.Verify(backup,"wrong-passphrase-123"));
        backup[^1]^=0x80;Assert.Throws<CryptographicException>(()=>DatabaseSnapshotPrototype.Verify(backup,Passphrase));Assert.True(_db.VerifyIntegrity());
    }
    [Fact]public void AuthenticatedNonDatabaseIsRejected()
    {
        var backup=EncryptedBackupEnvelope.Encrypt("not a sqlite database"u8,Passphrase);
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Verify(backup,Passphrase));
    }
    [Fact]public void AuthenticatedDamagedDatabaseIsRejectedWithoutChangingLiveData()
    {
        var good=DatabaseSnapshotPrototype.Create(_db,Passphrase);
        var bytes=EncryptedBackupEnvelope.Decrypt(good,Passphrase);bytes[0]^=0xff;
        var damaged=EncryptedBackupEnvelope.Encrypt(bytes,Passphrase);CryptographicOperations.ZeroMemory(bytes);
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Verify(damaged,Passphrase));Assert.True(_db.VerifyIntegrity());
    }
    [Fact]public void UnsupportedSchemaIsRejected()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="PRAGMA user_version=4";cmd.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Create(_db,Passphrase));
    }
    [Fact]public void CurrentSchemaIsRejectedWithoutChangingData()
    {
        _db.Initialize();
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Create(_db,Passphrase));
        Assert.True(_db.VerifyIntegrity());using var db=_db.Open();using var c=db.CreateCommand();c.CommandText="PRAGMA user_version";Assert.Equal  (7L,c.ExecuteScalar());
    }
    [Fact]public void SnapshotIncludesCommittedWalChanges()
    {
        using var db=_db.Open();using(var cmd=db.CreateCommand()){cmd.CommandText="PRAGMA journal_mode=WAL";Assert.Equal("wal",((string)cmd.ExecuteScalar()!).ToLowerInvariant());
            cmd.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('WAL','A','B','1','2','X','C','D','3','4')";cmd.ExecuteNonQuery();}
        var backup=DatabaseSnapshotPrototype.Create(_db,Passphrase);Assert.Equal(1,DatabaseSnapshotPrototype.Verify(backup,Passphrase).ClientCount);
    }
    [Fact]public void BrokenForeignKeysCauseCreationToFailClosed()
    {
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="PRAGMA foreign_keys=OFF; INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('BROKEN',999,999,10,'2027-01-01',1)";cmd.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Create(_db,Passphrase));
    }
    [Fact]public void DocumentRecordsCauseCreationToFailClosed()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('CLI','A','B','1','2','X','C','D','3','4'); INSERT INTO document_types(name) VALUES('type'); INSERT INTO documents(document_type_id,client_id) VALUES(1,1);";c.ExecuteNonQuery();}
        Assert.Throws<InvalidDataException>(()=>DatabaseSnapshotPrototype.Create(_db,Passphrase));Assert.True(_db.VerifyIntegrity());
    }
}
