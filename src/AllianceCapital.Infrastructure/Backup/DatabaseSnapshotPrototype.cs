using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AllianceCapital.Infrastructure.Backup;

/// <summary>
/// Experimental building block, NOT a backup/restore service. It has no authorization,
/// audit, document support, UI or file publication and must not be exposed to application users.
/// Only a schema-v3 database without document records is accepted. Both snapshot and validation
/// are performed in memory. No plaintext temporary files are created by this class.
/// </summary>
public static class DatabaseSnapshotPrototype
{
    public sealed record Summary(int SchemaVersion,long ClientCount,long ContractCount);

    public static byte[] Create(Database database,string passphrase)
    {
        ArgumentNullException.ThrowIfNull(database);
        using var source=database.Open();using var copy=OpenMemory();
        // SQLite online backup creates a transactionally consistent snapshot even with WAL.
        source.BackupDatabase(copy);
        _=Validate(copy);
        using var sizeQuery=copy.CreateCommand();
        sizeQuery.CommandText="SELECT (SELECT page_count FROM pragma_page_count) * (SELECT page_size FROM pragma_page_size)";
        long size=Convert.ToInt64(sizeQuery.ExecuteScalar());
        if(size<=0 || size>EncryptedBackupEnvelope.MaximumPayloadBytes)throw new InvalidOperationException("Instantané trop volumineux.");
        IntPtr serialized=raw.sqlite3_serialize(copy.Handle!,"main",out long length,0);
        if(serialized==IntPtr.Zero)throw new InvalidOperationException("Impossible de créer l'instantané SQLite.");
        byte[]? bytes=null;
        try
        {
            if(length<=0 || length>EncryptedBackupEnvelope.MaximumPayloadBytes)throw new InvalidOperationException("Instantané trop volumineux.");
            bytes=new byte[checked((int)length)];Marshal.Copy(serialized,bytes,0,bytes.Length);
            if(bytes.Length<100 || !bytes.AsSpan(0,16).SequenceEqual("SQLite format 3\0"u8))throw new InvalidDataException("Instantané SQLite invalide.");
            // SQLite documents this conversion before deserializing an online-backup image
            // whose source used WAL; the backup API has already included committed WAL pages.
            if(bytes[18]==2 && bytes[19]==2){bytes[18]=1;bytes[19]=1;}
            var encrypted=EncryptedBackupEnvelope.Encrypt(bytes,passphrase);
            _=Verify(encrypted,passphrase); // fail closed if the serialized image cannot be reopened
            return encrypted;
        }
        finally{if(bytes is not null)CryptographicOperations.ZeroMemory(bytes);raw.sqlite3_free(serialized);}
    }

    public static Summary Verify(ReadOnlySpan<byte> envelope,string passphrase)
    {
        byte[] bytes=EncryptedBackupEnvelope.Decrypt(envelope,passphrase);
        try
        {
            using var db=OpenMemory();
            IntPtr data=raw.sqlite3_malloc64(bytes.Length);
            if(data==IntPtr.Zero)throw new OutOfMemoryException();
            bool transferred=false;
            try
            {
                Marshal.Copy(bytes,0,data,bytes.Length);
                // FREEONCLOSE | READONLY. SQLite consumes the allocation even on an error.
                transferred=true;
                int rc=raw.sqlite3_deserialize(db.Handle!,"main",data,bytes.Length,bytes.Length,1|4);
                if(rc!=raw.SQLITE_OK)throw new InvalidDataException("Base SQLite invalide.");
                return Validate(db);
            }
            finally{if(!transferred)raw.sqlite3_free(data);}
        }
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    private static SqliteConnection OpenMemory()
    {
        var db=new SqliteConnection("Data Source=:memory:;Pooling=False;Foreign Keys=True");db.Open();using var cmd=db.CreateCommand();cmd.CommandText="PRAGMA temp_store=MEMORY";cmd.ExecuteNonQuery();return db;
    }
    private static Summary Validate(SqliteConnection db)
    {
        try
        {
            using var cmd=db.CreateCommand();cmd.CommandText="PRAGMA integrity_check";
            using(var r=cmd.ExecuteReader())if(!r.Read() || r.GetString(0)!="ok" || r.Read())throw new InvalidDataException("Intégrité SQLite invalide.");
            cmd.CommandText="PRAGMA foreign_key_check";using(var r=cmd.ExecuteReader())if(r.Read())throw new InvalidDataException("Références SQLite invalides.");
            cmd.CommandText="PRAGMA user_version";int version=Convert.ToInt32(cmd.ExecuteScalar());
            if(version!=3)throw new InvalidDataException("Version de base incompatible.");
            // Fail closed until document payloads and their lifecycle are implemented.
            cmd.CommandText="SELECT count(*) FROM documents";
            if(Convert.ToInt64(cmd.ExecuteScalar())!=0)throw new InvalidDataException("Documents non pris en charge par cet instantané expérimental.");
            cmd.CommandText="SELECT count(*) FROM clients";long clients=Convert.ToInt64(cmd.ExecuteScalar());
            cmd.CommandText="SELECT count(*) FROM contracts";long contracts=Convert.ToInt64(cmd.ExecuteScalar());
            return new(version,clients,contracts);
        }
        catch(SqliteException e){throw new InvalidDataException("Base SQLite invalide ou incompatible.",e);}
    }
}
