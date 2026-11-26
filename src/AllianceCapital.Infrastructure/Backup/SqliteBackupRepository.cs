using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using AllianceCapital.Application.Backups;
using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AllianceCapital.Infrastructure.Backup;

/// <summary>Creates and verifies encrypted database-and-document snapshots. Does not restore.</summary>
public sealed class SqliteBackupRepository(Database database,string privateDataDirectory):IBackupRepository
{
    private readonly string _documents=Path.Combine(Path.GetFullPath(privateDataDirectory),"documents");
    private const int MaxBytes=EncryptedBackupEnvelope.MaximumPayloadBytes;
    private sealed record Doc(string Name,string Hash,int Size);
    private sealed record Catalog(long Customers,long Contracts,List<Doc> Documents);

    public BackupSummary Create(string destination,string passphrase,long actorId)
    {
        string target=Path.GetFullPath(destination);if(File.Exists(target))throw new IOException("Ce fichier existe déjà ; choisissez un autre nom.");
        if(!Directory.Exists(_documents))throw new DirectoryNotFoundException("Répertoire documentaire introuvable.");
        if((File.GetAttributes(_documents)&FileAttributes.ReparsePoint)!=0)throw new IOException("Répertoire documentaire invalide.");
        byte[]? plain=null;byte[]? cipher=null;
        try
        {
            // Same gate as document import/cleanup: prevents a DB snapshot/file race.
            using(var gate=new FileStream(Path.Combine(_documents,".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            using(var source=database.Open())using(var snapshot=MemoryDb())
            {
                source.BackupDatabase(snapshot);var catalog=CheckDatabase(snapshot);byte[] db=Serialize(snapshot);
                try
                {
                    long total=db.Length;foreach(var d in catalog.Documents)total=checked(total+d.Size);
                    if(total>MaxBytes-2_000_000)throw new InvalidDataException("Sauvegarde trop volumineuse pour cette version.");
                    using var stream=new MemoryStream();
                    using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
                    {
                        WriteEntry(zip,"database.sqlite",db);
                        foreach(var d in catalog.Documents)
                        {
                            string path=Path.Combine(_documents,d.Name);
                            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Document inaccessible ou non sûr.");
                            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                            if(file.Length!=d.Size)throw new InvalidDataException("Document manquant ou modifié.");
                            byte[] content=new byte[d.Size];try{file.ReadExactly(content);CheckHash(content,d.Hash);WriteEntry(zip,"documents/"+d.Name,content);}finally{CryptographicOperations.ZeroMemory(content);}
                        }
                    }
                    if(stream.Length>MaxBytes)throw new InvalidDataException("Sauvegarde trop volumineuse.");plain=stream.ToArray();
                }
                finally{CryptographicOperations.ZeroMemory(db);}
            }
            cipher=EncryptedBackupEnvelope.Encrypt(plain,passphrase);
            var summary=VerifyBytes(cipher,passphrase);
            string parent=Path.GetDirectoryName(target)??throw new ArgumentException("Destination invalide.");
            string stage=Path.Combine(parent,"."+Path.GetFileName(target)+"."+Guid.NewGuid().ToString("N")+".partial");bool published=false;
            try
            {
                using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){output.Write(cipher);output.Flush(true);}
                _=Verify(stage,passphrase); // validate bytes actually written, before publishing
                File.Move(stage,target,false);published=true;
                try{Audit(actorId,cipher.Length,Convert.ToHexString(SHA256.HashData(cipher)));}
                catch{try{File.Delete(target);}catch(IOException){}throw;}
            }
            finally{if(!published && File.Exists(stage))File.Delete(stage);}
            return summary;
        }
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);if(cipher is not null)CryptographicOperations.ZeroMemory(cipher);}
    }
    public BackupSummary Verify(string source,string passphrase)
    {
        using var file=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read);if(file.Length<=0||file.Length>MaxBytes+1024)throw new InvalidDataException("Sauvegarde invalide ou trop volumineuse.");
        byte[] encrypted=new byte[checked((int)file.Length)];try{file.ReadExactly(encrypted);return VerifyBytes(encrypted,passphrase);}finally{CryptographicOperations.ZeroMemory(encrypted);}
    }
    private static BackupSummary VerifyBytes(byte[] encrypted,string passphrase)
    {
        byte[] plain=EncryptedBackupEnvelope.Decrypt(encrypted,passphrase);
        try
        {
            using var stream=new MemoryStream(plain,false);using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
            if(zip.Entries.Count is <1 or >10001)throw new InvalidDataException("Archive invalide.");
            var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
            long sum=0;foreach(var e in zip.Entries){if(!entries.TryAdd(e.FullName,e)||e.Length<0||e.Length>MaxBytes)throw new InvalidDataException("Archive invalide.");sum=checked(sum+e.Length);if(sum>MaxBytes)throw new InvalidDataException("Archive trop volumineuse.");}
            if(!entries.Remove("database.sqlite",out var dbEntry))throw new InvalidDataException("Base absente.");
            byte[] dbBytes=ReadEntry(dbEntry,MaxBytes);
            try
            {
                using var db=Deserialize(dbBytes);var catalog=CheckDatabase(db);
                if(entries.Count!=catalog.Documents.Count)throw new InvalidDataException("Pièces manquantes ou supplémentaires.");
                long bytes=0;foreach(var doc in catalog.Documents)
                {
                    if(!entries.Remove("documents/"+doc.Name,out var entry)||entry.Length!=doc.Size)throw new InvalidDataException("Document manquant ou taille invalide.");
                    byte[] content=ReadEntry(entry,DocumentService.MaximumBytes);try{CheckHash(content,doc.Hash);}finally{CryptographicOperations.ZeroMemory(content);}bytes=checked(bytes+doc.Size);
                }
                if(entries.Count!=0)throw new InvalidDataException("Archive invalide.");
                return new(3,catalog.Customers,catalog.Contracts,catalog.Documents.Count,bytes);
            }
            finally{CryptographicOperations.ZeroMemory(dbBytes);}
        }
        catch(OverflowException e){throw new InvalidDataException("Archive trop volumineuse.",e);}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    private static void WriteEntry(ZipArchive zip,string name,byte[] bytes){var e=zip.CreateEntry(name,CompressionLevel.Optimal);using var s=e.Open();s.Write(bytes);}
    private static byte[] ReadEntry(ZipArchiveEntry entry,int max)
    {
        if(entry.Length<0||entry.Length>max)throw new InvalidDataException("Élément trop volumineux.");var bytes=new byte[(int)entry.Length];using var s=entry.Open();s.ReadExactly(bytes);if(s.ReadByte()!=-1)throw new InvalidDataException("Longueur incorrecte.");return bytes;
    }
    private static void CheckHash(byte[] content,string expected)
    {
        byte[] hash;try{hash=Convert.FromHexString(expected);}catch(FormatException e){throw new InvalidDataException("Empreinte invalide.",e);}
        if(hash.Length!=32||!CryptographicOperations.FixedTimeEquals(hash,SHA256.HashData(content)))throw new InvalidDataException("Document modifié ou corrompu.");
    }
    private static SqliteConnection MemoryDb(){var db=new SqliteConnection("Data Source=:memory:;Pooling=False;Foreign Keys=True");db.Open();using var c=db.CreateCommand();c.CommandText="PRAGMA temp_store=MEMORY";c.ExecuteNonQuery();return db;}
    private static byte[] Serialize(SqliteConnection db)
    {
        using var size=db.CreateCommand();size.CommandText="SELECT (SELECT page_count FROM pragma_page_count) * (SELECT page_size FROM pragma_page_size)";long length=Convert.ToInt64(size.ExecuteScalar());if(length<=0||length>MaxBytes)throw new InvalidDataException("Base trop volumineuse.");
        IntPtr ptr=raw.sqlite3_serialize(db.Handle!,"main",out long n,0);if(ptr==IntPtr.Zero)throw new InvalidDataException("Instantané SQLite impossible.");
        try{if(n<=0||n>MaxBytes)throw new InvalidDataException("Base trop volumineuse.");var b=new byte[(int)n];Marshal.Copy(ptr,b,0,b.Length);if(b.Length<100||!b.AsSpan(0,16).SequenceEqual("SQLite format 3\0"u8))throw new InvalidDataException("Base invalide.");if(b[18]==2&&b[19]==2){b[18]=1;b[19]=1;}return b;}finally{raw.sqlite3_free(ptr);}
    }
    private static SqliteConnection Deserialize(byte[] bytes)
    {
        var db=MemoryDb();IntPtr data=raw.sqlite3_malloc64(bytes.Length);if(data==IntPtr.Zero){db.Dispose();throw new OutOfMemoryException();}bool transferred=false;
        try{Marshal.Copy(bytes,0,data,bytes.Length);transferred=true;int rc=raw.sqlite3_deserialize(db.Handle!,"main",data,bytes.Length,bytes.Length,1|4);if(rc!=raw.SQLITE_OK)throw new InvalidDataException("Base invalide.");return db;}
        catch{db.Dispose();throw;}finally{if(!transferred)raw.sqlite3_free(data);}
    }
    private static Catalog CheckDatabase(SqliteConnection db)
    {
        try
        {
            using var c=db.CreateCommand();c.CommandText="PRAGMA trusted_schema=OFF";c.ExecuteNonQuery();
            Database.VerifyExactV3Schema(db);
            c.CommandText="PRAGMA integrity_check";using(var r=c.ExecuteReader())if(!r.Read()||r.GetString(0)!="ok"||r.Read())throw new InvalidDataException("Base corrompue.");
            c.CommandText="PRAGMA foreign_key_check";using(var r=c.ExecuteReader())if(r.Read())throw new InvalidDataException("Références invalides.");
            c.CommandText="PRAGMA user_version";if(Convert.ToInt32(c.ExecuteScalar())!=3)throw new InvalidDataException("Version de base incompatible.");
            foreach(string table in new[]{"accounts","clients","motorcycles","contracts","payments","payment_reversals","reminders","follow_ups","expenses","expense_corrections","document_types","documents","approval_requests","audit_events"})
            {c.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$n";c.Parameters.Clear();c.Parameters.AddWithValue("$n",table);if(Convert.ToInt64(c.ExecuteScalar())!=1)throw new InvalidDataException("Schéma incomplet.");}
            c.Parameters.Clear();c.CommandText="SELECT count(*) FROM clients";long customers=Convert.ToInt64(c.ExecuteScalar());c.CommandText="SELECT count(*) FROM contracts";long contracts=Convert.ToInt64(c.ExecuteScalar());
            c.CommandText="SELECT storage_name,content_hash,size_bytes FROM documents";var docs=new List<Doc>();using var reader=c.ExecuteReader();
            while(reader.Read())
            {
                if(reader.IsDBNull(0)||reader.IsDBNull(1)||reader.IsDBNull(2))throw new InvalidDataException("Document incomplet.");string name=reader.GetString(0),hash=reader.GetString(1);long size=reader.GetInt64(2);
                if(name.Length!=36||!name.EndsWith(".dat",StringComparison.Ordinal)||!name.AsSpan(0,32).ToString().All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f')||size<=0||size>DocumentService.MaximumBytes||hash.Length!=64||!hash.All(char.IsAsciiHexDigit))throw new InvalidDataException("Métadonnées documentaires invalides.");
                docs.Add(new(name,hash,(int)size));if(docs.Count>10000)throw new InvalidDataException("Trop de documents.");
            }
            return new(customers,contracts,docs);
        }
        catch(SqliteException e){throw new InvalidDataException("Base invalide ou incompatible.",e);}
    }
    private void Audit(long actorId,int bytes,string hash)
    {
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$at,'BackupCreated','Backup',NULL,$details)";
        cmd.Parameters.AddWithValue("$actor",actorId);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new{bytes,sha256=hash}));cmd.ExecuteNonQuery();tx.Commit();
    }
}
