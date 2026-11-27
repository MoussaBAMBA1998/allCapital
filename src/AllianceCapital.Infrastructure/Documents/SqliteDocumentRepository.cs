using System.Globalization;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Documents;

/// <summary>Private directory and metadata are coordinated under a process-wide file lock.</summary>
public sealed class SqliteDocumentRepository:IDocumentRepository
{
    private readonly Database _database;private readonly string _directory;
    public SqliteDocumentRepository(Database database,string privateDataDirectory)
    {
        _database=database;_directory=Path.Combine(Path.GetFullPath(privateDataDirectory),"documents");
        Directory.CreateDirectory(_directory);
        if((File.GetAttributes(_directory)&FileAttributes.ReparsePoint)!=0)throw new IOException("Répertoire documentaire invalide.");
        if(OperatingSystem.IsWindows())ProtectWindows(_directory);
        else if(OperatingSystem.IsLinux()||OperatingSystem.IsMacOS())File.SetUnixFileMode(_directory,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else throw new PlatformNotSupportedException();
    }
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ProtectWindows(string path)
    {
        var user=WindowsIdentity.GetCurrent().User??throw new UnauthorizedAccessException("Compte Windows introuvable.");
        var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
        var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
        var inherit=InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,inherit,PropagationFlags.None,AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(system,FileSystemRights.FullControl,inherit,PropagationFlags.None,AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(acl);
    }
    private FileStream Lock()=>new(Path.Combine(_directory,".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    private static bool IsOwnedName(string name,string suffix)=>name.Length==32+suffix.Length && name.EndsWith(suffix,StringComparison.Ordinal) && name.AsSpan(0,32).ToString().All(c=>char.IsAsciiHexDigit(c));
    private string FilePath(string storage){if(!IsOwnedName(storage,".dat"))throw new InvalidDataException("Nom de stockage invalide.");return Path.Combine(_directory,storage);}
    public IReadOnlyList<DocumentHandover> Handovers(long contractId)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT kind,handed_over_date FROM document_handovers WHERE contract_id=$id";
        cmd.Parameters.AddWithValue("$id",contractId);
        using var rows = cmd.ExecuteReader();
        var result = new List<DocumentHandover>();
        while (rows.Read())
            result.Add(new(contractId,Enum.Parse<HandoverKind>(rows.GetString(0)),
                DateOnly.ParseExact(rows.GetString(1),"yyyy-MM-dd",CultureInfo.InvariantCulture)));
        return result;
    }

    public void SaveHandovers(long contractId,IReadOnlyDictionary<HandoverKind,DateOnly?> dates,long actorId)
    {
        using var db = _database.Open();
        using var tx = db.BeginTransaction(deferred:false);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT contract_date FROM contracts WHERE id=$contract";
        cmd.Parameters.AddWithValue("$contract",contractId);
        if (cmd.ExecuteScalar() is not string start)
            throw new InvalidOperationException("Contrat introuvable.");
        var contractDate = DateOnly.ParseExact(start,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        foreach (var (kind,date) in dates)
        {
            if (date < contractDate) throw new ArgumentException("La remise ne peut pas précéder le contrat.");
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$contract",contractId);
            cmd.Parameters.AddWithValue("$kind",kind.ToString());
            if (date is { } handedOver)
            {
                cmd.CommandText = """
INSERT INTO document_handovers(contract_id,kind,handed_over_date) VALUES($contract,$kind,$date)
ON CONFLICT(contract_id,kind) DO UPDATE SET handed_over_date=excluded.handed_over_date
WHERE handed_over_date<>excluded.handed_over_date
""";
                cmd.Parameters.AddWithValue("$date",handedOver.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            }
            else cmd.CommandText = "DELETE FROM document_handovers WHERE contract_id=$contract AND kind=$kind";
            if (cmd.ExecuteNonQuery() == 0) continue;
            cmd.Parameters.Clear();
            cmd.CommandText = """
INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details)
VALUES($actor,$time,'DocumentHandoverUpdated','Contract',$id,$details)
""";
            cmd.Parameters.AddWithValue("$actor",actorId);
            cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id",contractId);
            cmd.Parameters.AddWithValue("$details",System.Text.Json.JsonSerializer.Serialize(new { kind=kind.ToString(),date }));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public DocumentRecord Import(DocumentInput input,byte[] content,long actorId)
    {
        using var gate=Lock();RecoverLocked();string stem=Guid.NewGuid().ToString("N");string final=stem+".dat";string pending=Path.Combine(_directory,stem+".pending");string path=FilePath(final);bool committed=false;
        try
        {
            using(var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){file.Write(content);file.Flush(true);}
            File.Move(pending,path,false);
            using var db=_database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
            cmd.CommandText="INSERT INTO document_types(name) VALUES($name) ON CONFLICT(name) DO NOTHING; SELECT id FROM document_types WHERE name=$name";cmd.Parameters.AddWithValue("$name",input.Name);long type=Convert.ToInt64(cmd.ExecuteScalar());
            cmd.Parameters.Clear();cmd.CommandText="""
INSERT INTO documents(document_type_id,client_id,motorcycle_id,contract_id,handed_over,handed_over_date,notes,file_name,storage_name,content_hash,size_bytes)
VALUES($type,$client,$moto,$contract,$status,$date,$notes,$name,$storage,$hash,$size); SELECT last_insert_rowid();
""";
            cmd.Parameters.AddWithValue("$type",type);cmd.Parameters.AddWithValue("$client",(object?)input.ClientId??DBNull.Value);cmd.Parameters.AddWithValue("$moto",(object?)input.MotorcycleId??DBNull.Value);cmd.Parameters.AddWithValue("$contract",(object?)input.ContractId??DBNull.Value);
            cmd.Parameters.AddWithValue("$status",input.HandedOver?1:0);cmd.Parameters.AddWithValue("$date",input.HandedOverDate is null?DBNull.Value:input.HandedOverDate.Value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));cmd.Parameters.AddWithValue("$notes",(object?)input.Notes??DBNull.Value);
            cmd.Parameters.AddWithValue("$name",input.FileName);cmd.Parameters.AddWithValue("$storage",final);cmd.Parameters.AddWithValue("$hash",Convert.ToHexString(SHA256.HashData(content)));cmd.Parameters.AddWithValue("$size",content.Length);long id=(long)cmd.ExecuteScalar()!;
            cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($a,$at,'DocumentImported','Document',$id,$details)";
            cmd.Parameters.AddWithValue("$a",actorId);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new{input.Name,input.ClientId,input.MotorcycleId,input.ContractId,Size=content.Length}));cmd.ExecuteNonQuery();
            cmd.Parameters.Clear();cmd.CommandText="""
SELECT CASE WHEN d.client_id IS NOT NULL THEN 'Client : '||cl.first_name||' '||cl.last_name||' — '||printf('CLI-%04d',cl.id) WHEN d.motorcycle_id IS NOT NULL THEN 'Moto : '||m.brand||' '||m.model||' — '||m.chassis ELSE 'Contrat : '||c.reference END
FROM documents d LEFT JOIN clients cl ON cl.id=d.client_id LEFT JOIN motorcycles m ON m.id=d.motorcycle_id LEFT JOIN contracts c ON c.id=d.contract_id WHERE d.id=$id
""";cmd.Parameters.AddWithValue("$id",id);var association=(string)cmd.ExecuteScalar()!;
            var record=new DocumentRecord(id,input.Name,input.FileName,input.ClientId,input.MotorcycleId,input.ContractId,association,input.HandedOver,input.HandedOverDate,input.Notes,content.Length);
            tx.Commit();committed=true;return record;
        }
        finally
        {
            if(File.Exists(pending))File.Delete(pending);
            if(!committed && File.Exists(path))
            {
                // If commit outcome is uncertain, preserve the file unless a reliable read proves it unreferenced.
                try{using var db=_database.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM documents WHERE storage_name=$name";cmd.Parameters.AddWithValue("$name",final);if(Convert.ToInt64(cmd.ExecuteScalar())==0)File.Delete(path);}catch(Exception){/* recovery later; never delete on uncertain outcome */}
            }
        }
    }
    public IReadOnlyList<DocumentRecord> List(string search){using var gate=Lock();RecoverLocked();return Query(search,null);}
    private IReadOnlyList<DocumentRecord> Query(string search,long? id)
    {
        using var db=_database.Open();using var cmd=db.CreateCommand();cmd.CommandText="""
SELECT d.id,t.name,d.file_name,d.client_id,d.motorcycle_id,d.contract_id,
CASE WHEN d.client_id IS NOT NULL THEN 'Client : '||cl.first_name||' '||cl.last_name||' — '||printf('CLI-%04d',cl.id) WHEN d.motorcycle_id IS NOT NULL THEN 'Moto : '||m.brand||' '||m.model||' — '||m.chassis ELSE 'Contrat : '||c.reference END,
d.handed_over,d.handed_over_date,d.notes,d.size_bytes
FROM documents d JOIN document_types t ON t.id=d.document_type_id LEFT JOIN clients cl ON cl.id=d.client_id LEFT JOIN motorcycles m ON m.id=d.motorcycle_id LEFT JOIN contracts c ON c.id=d.contract_id
WHERE ($id IS NULL OR d.id=$id) AND (instr(lower(t.name),lower($q))>0 OR instr(lower(coalesce(d.file_name,'')),lower($q))>0 OR instr(lower(coalesce(cl.reference,'')),lower($q))>0 OR instr(lower(CASE WHEN cl.id IS NULL THEN '' ELSE printf('CLI-%04d',cl.id) END),lower($q))>0 OR instr(lower(coalesce(cl.first_name||' '||cl.last_name,'')),lower($q))>0 OR instr(lower(coalesce(cl.last_name,'')),lower($q))>0 OR instr(lower(coalesce(m.chassis,'')),lower($q))>0 OR instr(lower(coalesce(c.reference,'')),lower($q))>0) ORDER BY d.id DESC
""";
        cmd.Parameters.AddWithValue("$id",(object?)id??DBNull.Value);cmd.Parameters.AddWithValue("$q",search);using var r=cmd.ExecuteReader();var list=new List<DocumentRecord>();while(r.Read())list.Add(new(r.GetInt64(0),r.GetString(1),r.IsDBNull(2)?"":r.GetString(2),r.IsDBNull(3)?null:r.GetInt64(3),r.IsDBNull(4)?null:r.GetInt64(4),r.IsDBNull(5)?null:r.GetInt64(5),r.GetString(6),r.GetInt64(7)!=0,r.IsDBNull(8)?null:DateOnly.ParseExact(r.GetString(8),"yyyy-MM-dd",CultureInfo.InvariantCulture),r.IsDBNull(9)?null:r.GetString(9),r.IsDBNull(10)?0:r.GetInt64(10)));return list;
    }
    public void UpdateStatus(long id,bool handedOver,DateOnly? date,string? notes,long actorId)
    {
        using var db=_database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT handed_over,handed_over_date,notes FROM documents WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);
        bool previousStatus;string? previousDate,previousNotes;using(var r=cmd.ExecuteReader()){if(!r.Read())throw new InvalidOperationException("Document introuvable.");previousStatus=r.GetInt64(0)!=0;previousDate=r.IsDBNull(1)?null:r.GetString(1);previousNotes=r.IsDBNull(2)?null:r.GetString(2);}
        cmd.Parameters.Clear();cmd.CommandText="UPDATE documents SET handed_over=$status,handed_over_date=$date,notes=$notes WHERE id=$id";cmd.Parameters.AddWithValue("$status",handedOver?1:0);cmd.Parameters.AddWithValue("$date",date is null?DBNull.Value:date.Value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));cmd.Parameters.AddWithValue("$notes",(object?)notes??DBNull.Value);cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Document introuvable.");
        cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($a,$at,'DocumentStatusUpdated','Document',$id,$details)";cmd.Parameters.AddWithValue("$a",actorId);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new{previousStatus,previousDate,previousNotes,handedOver,date,notes}));cmd.ExecuteNonQuery();tx.Commit();
    }
    public (string FileName,byte[] Content) Read(long id)
    {
        using var gate=Lock();using var db=_database.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT file_name,storage_name,content_hash,size_bytes FROM documents WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);
        using var r=cmd.ExecuteReader();if(!r.Read()||r.IsDBNull(0)||r.IsDBNull(1)||r.IsDBNull(2)||r.IsDBNull(3))throw new FileNotFoundException("Fichier associé introuvable.");
        string fileName=r.GetString(0),path=FilePath(r.GetString(1)),hash=r.GetString(2);long size=r.GetInt64(3);
        if(size<=0||size>DocumentService.MaximumBytes)throw new InvalidDataException("Taille du fichier invalide.");
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Fichier documentaire invalide.");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(file.Length!=size)throw new InvalidDataException("Fichier modifié ou corrompu.");
        var bytes=new byte[(int)size];file.ReadExactly(bytes);if(!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Fichier modifié ou corrompu.");return(fileName,bytes);
    }
    private void RecoverLocked()
    {
        using var db=_database.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT storage_name FROM documents WHERE storage_name IS NOT NULL";using var r=cmd.ExecuteReader();var referenced=new HashSet<string>(StringComparer.Ordinal);while(r.Read())referenced.Add(r.GetString(0));
        foreach(string path in Directory.EnumerateFiles(_directory)){string name=Path.GetFileName(path);if((IsOwnedName(name,".pending") || (IsOwnedName(name,".dat")&&!referenced.Contains(name))) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)File.Delete(path);}
    }
}
