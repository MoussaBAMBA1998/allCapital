using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using SkiaSharp;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class DocumentTests:IDisposable
{
    private readonly string _dir=Path.Combine(Path.GetTempPath(),"ac-docs-"+Guid.NewGuid());private readonly Database _db;private readonly DocumentService _service;private readonly RegistrationService _registrations;private readonly string _standard;
    public DocumentTests()
    {
        Directory.CreateDirectory(_dir);_db=new Database(Path.Combine(_dir,"db"));_db.Initialize();var accounts=new AccountService(_db);accounts.Initialize("Administrator-password-1","Secretary-password-2");var sessions=new SessionService(accounts);_standard=sessions.Login("standard","Secretary-password-2")!;
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="""
INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('C','A','B','1','2','X','C','D','3','4');
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','CH',100,'2027-01-01','Available');
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('CON',1,1,100,'2024-01-01',1);
""";c.ExecuteNonQuery();}
        _registrations=new RegistrationService(new SqliteRegistrationRepository(_db),sessions);
        _service=new DocumentService(new SqliteDocumentRepository(_db,_dir),new SafeDocumentRenderer(),sessions);
    }
    public void Dispose(){SqliteConnection.ClearAllPools();Directory.Delete(_dir,true);}
    private static byte[] Image(SKEncodedImageFormat format){using var bitmap=new SKBitmap(10,10);bitmap.Erase(SKColors.AliceBlue);using var bytes=bitmap.Encode(format,90);return bytes.ToArray();}
    private static byte[] Pdf(){using var s=new MemoryStream();using(var document=SKDocument.CreatePdf(s)){using var page=document.BeginPage(100,100);page.DrawColor(SKColors.White);document.EndPage();document.Close();}return s.ToArray();}
    private DocumentInput Input(string name,long? client=1,long? motorcycle=null,long? contract=null)=>new("Carte",name,client,motorcycle,contract,true,new DateOnly(2027,1,1),"note");
    [Theory][InlineData("one.pdf")][InlineData("one.jpg")][InlineData("one.jpeg")][InlineData("one.png")]
    public void ImportsAndPreviewsSupportedTypes(string name)
    {
        byte[] bytes=name.EndsWith(".pdf")?Pdf():Image(name.EndsWith(".png")?SKEncodedImageFormat.Png:SKEncodedImageFormat.Jpeg);
        var r=_service.Import(_standard,Input(name),bytes);var preview=_service.Preview(_standard,r.Id);Assert.Equal(1,preview.Pages);Assert.True(preview.Png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}));Assert.True(r.HandedOver);Assert.Equal("note",r.Notes);
    }
    [Fact]
    public void RegistrationWorksWithoutTheDocumentStoreAndChecksAuthorization()
    {
        string path = Path.Combine(_dir,"isolated","db");
        var database = new Database(path);
        database.Initialize();
        var accounts = new AccountService(database);
        accounts.Initialize("Fictitious-Admin-123","Fictitious-Standard-123");
        var session = new SessionService(accounts);
        var token = session.Login("standard","Fictitious-Standard-123")!;
        var registration = new RegistrationService(new SqliteRegistrationRepository(database),session);
        Assert.Empty(registration.Handovers(token,1));
        Assert.Throws<UnauthorizedAccessException>(()=>registration.Handovers("forged",1));
        Assert.Throws<UnauthorizedAccessException>(()=>registration.SaveHandovers("forged",1,new Dictionary<HandoverKind,DateOnly?>()));
        Assert.Throws<InvalidOperationException>(()=>registration.SaveHandovers(token,1,new Dictionary<HandoverKind,DateOnly?>()));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!,"documents")));
    }

    [Fact]
    public void StructuredHandoversAreIndependentAndPreserveImportedFiles()
    {
        var imported = _service.Import(_standard,Input("legacy.png"),Image(SKEncodedImageFormat.Png));
        Assert.Empty(_registrations.Handovers(_standard,1));
        var date = new DateOnly(2024,3,4);
        _registrations.SaveHandovers(_standard,1,new Dictionary<HandoverKind,DateOnly?>
        {
            [HandoverKind.TemporaryPlate] = date,
            [HandoverKind.DepositReceipt] = date.AddDays(1),
            [HandoverKind.FinalPlate] = null
        });
        var status = _registrations.Handovers(_standard,1).ToDictionary(x=>x.Kind,x=>x.Date);
        Assert.Equal(date,status[HandoverKind.TemporaryPlate]);
        Assert.Equal(date.AddDays(1),status[HandoverKind.DepositReceipt]);
        Assert.False(status.ContainsKey(HandoverKind.FinalPlate));
        Assert.Throws<ArgumentException>(()=>_registrations.SaveHandovers(_standard,1,new Dictionary<HandoverKind,DateOnly?>
        {
            [HandoverKind.TemporaryPlate] = date.AddDays(3),
            [HandoverKind.FinalPlate] = new DateOnly(2023,1,1)
        }));
        Assert.Equal(date,_registrations.Handovers(_standard,1).Single(x=>x.Kind==HandoverKind.TemporaryPlate).Date);
        Assert.NotEmpty(_service.Preview(_standard,imported.Id).Png);
    }

    [Fact]public void MultiplePagesCanBePreviewedWithoutOpeningTheOriginal()
    {
        using var stream=new MemoryStream();using(var pdf=SKDocument.CreatePdf(stream)){var p1=pdf.BeginPage(100,150);p1.DrawColor(SKColors.White);pdf.EndPage();var p2=pdf.BeginPage(200,100);p2.DrawColor(SKColors.AliceBlue);pdf.EndPage();pdf.Close();}
        var record=_service.Import(_standard,Input("pages.pdf"),stream.ToArray());var p=_service.Preview(_standard,record.Id,1);Assert.Equal(2,p.Pages);Assert.Equal(1,p.Page);Assert.Throws<ArgumentOutOfRangeException>(()=>_service.Preview(_standard,record.Id,2));
    }
    [Fact]public void UnsupportedInvalidAndSpoofedFilesAreRejected()
    {
        Assert.Throws<ArgumentException>(()=>_service.Import(_standard,Input("x.exe"),Image(SKEncodedImageFormat.Png)));
        Assert.Throws<InvalidDataException>(()=>_service.Import(_standard,Input("x.png"),"corrupt"u8.ToArray()));
        Assert.Throws<InvalidDataException>(()=>_service.Import(_standard,Input("x.jpg"),Image(SKEncodedImageFormat.Png)));
        Assert.Throws<InvalidDataException>(()=>_service.Import(_standard,Input("x.pdf"),"%PDF-broken"u8.ToArray()));
        Assert.Empty(_service.List(_standard,""));
    }
    [Fact]public void CustomerAssociationShowsAndFindsShortAndHistoricalReferences()
    {
        var added=_service.Import(_standard,Input("alias.png"),Image(SKEncodedImageFormat.Png));
        Assert.Contains("A B — CLI-0001",added.Association);
        Assert.Single(_service.List(_standard,"CLI-0001"));Assert.Single(_service.List(_standard,"A B"));Assert.Single(_service.List(_standard,"C"));
    }
    [Fact]public void DuplicateNamesAreDistinctAndAllAssociationsRemainVisibleAfterArchive()
    {
        var bytes=Image(SKEncodedImageFormat.Png);var a=_service.Import(_standard,Input("x.png"),bytes);var b=_service.Import(_standard,Input("x.png",null,1),bytes);var c=_service.Import(_standard,Input("x.png",null,null,1),bytes);
        Assert.Equal(3,new[]{a.Id,b.Id,c.Id}.Distinct().Count());Assert.Equal(3,Directory.GetFiles(Path.Combine(_dir,"documents"),"*.dat").Length);
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="UPDATE clients SET archived=1; UPDATE motorcycles SET archived=1; UPDATE contracts SET cancelled=1";cmd.ExecuteNonQuery();}
        Assert.Equal(3,_service.List(_standard,"x.png").Count);Assert.Single(_service.List(_standard,"CH"));Assert.NotEmpty(_service.Preview(_standard,a.Id).Png);
    }
    [Fact]public void FailureAndAuditFailureLeaveNoRecordsOrFiles()
    {
        var bytes=Image(SKEncodedImageFormat.Png);Assert.Throws<SqliteException>(()=>_service.Import(_standard,Input("x.png",999),bytes));
        using(var db=_db.Open()){using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_document BEFORE INSERT ON audit_events WHEN NEW.action='DocumentImported' BEGIN SELECT RAISE(ABORT,'fail'); END";cmd.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_service.Import(_standard,Input("x.png"),bytes));Assert.Empty(_service.List(_standard,""));Assert.Empty(Directory.GetFiles(Path.Combine(_dir,"documents"),"*.dat"));
    }
    [Fact]public void MissingAndCorruptedFilesAreReported()
    {
        var r=_service.Import(_standard,Input("x.png"),Image(SKEncodedImageFormat.Png));string path=Assert.Single(Directory.GetFiles(Path.Combine(_dir,"documents"),"*.dat"));File.WriteAllBytes(path,[1,2,3]);Assert.Throws<InvalidDataException>(()=>_service.Preview(_standard,r.Id));File.Delete(path);Assert.Throws<FileNotFoundException>(()=>_service.Preview(_standard,r.Id));Assert.Single(_service.List(_standard,""));
    }
    [Fact]public void UnauthorizedAccessAndTraversalAreRejected()
    {
        var bytes=Image(SKEncodedImageFormat.Png);Assert.Throws<UnauthorizedAccessException>(()=>_service.Import("invalid",Input("x.png"),bytes));Assert.Throws<UnauthorizedAccessException>(()=>_service.List("invalid",""));
        var r=_service.Import(_standard,Input("x.png"),bytes);Assert.Throws<UnauthorizedAccessException>(()=>_service.Preview("invalid",r.Id));Assert.Throws<ArgumentException>(()=>_service.Import(_standard,Input("../x.png"),bytes));
    }
    [Fact]public void StatusChangesAreAuditedAndRollbackWhenAuditFails()
    {
        var r=_service.Import(_standard,Input("x.png"),Image(SKEncodedImageFormat.Png));_service.UpdateStatus(_standard,r.Id,false,null,"à recevoir");Assert.False(Assert.Single(_service.List(_standard,"")).HandedOver);
        Assert.Throws<UnauthorizedAccessException>(()=>_service.UpdateStatus("bad",r.Id,true,null,null));
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="SELECT details FROM audit_events WHERE action='DocumentStatusUpdated'";Assert.Contains("previousStatus",(string)c.ExecuteScalar()!);c.CommandText="CREATE TRIGGER fail_status BEFORE INSERT ON audit_events WHEN NEW.action='DocumentStatusUpdated' BEGIN SELECT RAISE(ABORT,'fail'); END";c.ExecuteNonQuery();}
        Assert.Throws<SqliteException>(()=>_service.UpdateStatus(_standard,r.Id,true,new DateOnly(2027,1,2),"test"));Assert.False(Assert.Single(_service.List(_standard,"")).HandedOver);
    }
    [Fact]public void RestartRecoveryRemovesOnlyUnreferencedOwnedNames()
    {
        var r=_service.Import(_standard,Input("x.png"),Image(SKEncodedImageFormat.Png));var d=Path.Combine(_dir,"documents");string orphan=Path.Combine(d,Guid.NewGuid().ToString("N")+".dat"),pending=Path.Combine(d,Guid.NewGuid().ToString("N")+".pending"),unknown=Path.Combine(d,"other.txt");File.WriteAllBytes(orphan,[1]);File.WriteAllBytes(pending,[1]);File.WriteAllBytes(unknown,[1]);
        Assert.Single(_service.List(_standard,""));Assert.False(File.Exists(orphan));Assert.False(File.Exists(pending));Assert.True(File.Exists(unknown));Assert.NotEmpty(_service.Preview(_standard,r.Id).Png);
    }
}
