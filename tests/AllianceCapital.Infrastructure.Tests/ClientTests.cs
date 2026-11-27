using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class ClientTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ac-client-" + Guid.NewGuid());
    private readonly ClientService _clients;
    private readonly Database _db;
    private readonly string _standard, _admin;
    public ClientTests()
    {
        Directory.CreateDirectory(_dir); var db = new Database(Path.Combine(_dir, "db.sqlite")); _db = db; db.Initialize();
        var accounts = new AccountService(db); accounts.Initialize("Administrator-password-1", "Secretary-password-2");
        var sessions = new SessionService(accounts);
        _standard = sessions.Login("standard", "Secretary-password-2")!; _admin = sessions.Login("admin", "Administrator-password-1")!;
        _clients = new ClientService(new SqliteClientRepository(db), sessions,new SafeDocumentRenderer());
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }
    private static ClientInput Input => new("Awa", "Traore", "70000001", "70000002", "Ouaga", "Moussa", "T", "70000003", "70000004",Cnib:"TEST-CNIB",Location:"12.36,-1.53",Photo:ClientFixture.Photo);
    [Fact]
    public void NewClientRequiresCnibLocationAndValidatedPhoto()
    {
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with { Cnib=null }));
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with { Location=null }));
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with { Photo=null }));
        Assert.Throws<InvalidDataException>(()=>_clients.Create(_admin,Input with { Photo=new(".png",[1,2,3]) }));
        var client = _clients.Create(_admin,Input);
        _clients.Update(_admin,client.Id,Input with { Photo=null });
        Assert.NotNull(_clients.Photo(_standard,client.Id));
        Assert.Throws<UnauthorizedAccessException>(()=>_clients.Photo("unknown",client.Id));
    }

    [Fact]
    public void BothRolesCanCreateSearchAndUpdate()
    {
        var client = _clients.Create(_admin, Input);
        Assert.StartsWith("CLI-", client.Reference);
        Assert.Equal("+22670000001",client.Details.Phone1);
        Assert.Single(_clients.Search(_standard, "70000002"));
        _clients.Update(_standard, client.Id, Input with { LastName = "Diallo" });
        Assert.Single(_clients.Search(_admin, "Diallo"));
        Assert.Empty(_clients.Search(_admin, "Traore"));
    }
    [Fact]
    public void ShortReferencesAreStableSearchableAndPreserveHistoricalReferencesAndLinks()
    {
        var a=_clients.Create(_admin,Input);var b=_clients.Create(_standard,Input with {FirstName="Fatou",LastName="Diallo"});
        Assert.Equal("CLI-"+a.Id.ToString("D4",System.Globalization.CultureInfo.InvariantCulture),a.ShortReference);
        Assert.NotEqual(a.ShortReference,b.ShortReference);Assert.StartsWith("Awa Traore — ",a.DisplayName);
        Assert.Equal(a.Id,Assert.Single(_clients.Search(_admin,a.ShortReference)).Id);
        Assert.Equal(a.Id,Assert.Single(_clients.Search(_admin,"Awa Traore")).Id);
        Assert.Equal(a.Id,Assert.Single(_clients.Search(_admin,a.Reference)).Id);
        using(var db=_db.Open())
        {
            using var cmd=db.CreateCommand();cmd.CommandText="""
INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('B','M','CHASSIS-TEST',10,'2027-01-01','Reserved');
INSERT INTO contracts(reference,client_id,motorcycle_id,price,contract_date,months) VALUES('C-TEST',$id,last_insert_rowid(),10,'2027-01-01',1);
INSERT INTO payments(reference,operation_id,contract_id,amount,payment_date,method,created_by,created_at)
VALUES('P-TEST','OP-TEST',(SELECT id FROM contracts WHERE reference='C-TEST'),5,'2027-01-01','Espèces',(SELECT id FROM accounts WHERE username='admin'),'2027-01-01T00:00:00Z');
INSERT INTO document_types(name) VALUES('Fictif');
INSERT INTO documents(document_type_id,client_id) VALUES(last_insert_rowid(),$id);
""";cmd.Parameters.AddWithValue("$id",a.Id);cmd.ExecuteNonQuery();
        }
        _clients.Update(_admin,a.Id,Input with { LastName="Modifié" });
        var updated=Assert.Single(_clients.Search(_admin,a.ShortReference));Assert.Equal(a.Reference,updated.Reference);Assert.Equal(a.ShortReference,updated.ShortReference);
        using var check=_db.Open();using var c=check.CreateCommand();c.CommandText="SELECT count(*) FROM contracts WHERE client_id=$id";c.Parameters.AddWithValue("$id",a.Id);Assert.Equal(1L,c.ExecuteScalar());
        c.CommandText="SELECT count(*) FROM documents WHERE client_id=$id";Assert.Equal(1L,c.ExecuteScalar());
        c.CommandText="SELECT count(*) FROM payments p JOIN contracts k ON k.id=p.contract_id WHERE k.client_id=$id";Assert.Equal(1L,c.ExecuteScalar());Assert.True(_db.VerifyIntegrity());
    }
    [Fact]
    public void ServiceValidatesRegionsAndStoresInternationalNumbers()
    {
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with {Phone1="123"}));
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with {Phone1="+33612345678"}));
        var record=_clients.Create(_admin,Input with {Phone1="06 12 34 56 78",Phone1Region="FR"});
        Assert.Equal("+33612345678",record.Details.Phone1);
        Assert.Equal("+33612345678",Assert.Single(_clients.Search(_admin,record.Reference)).Details.Phone1);
    }
    [Fact]
    public void LegacyInvalidNumbersArePreservedDuringUnrelatedEditsAndChangedValuesMustBeValid()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('LEGACY','A','B','1','2','X','C','D','3','4')";c.ExecuteNonQuery();}
        var old=Assert.Single(_clients.Search(_admin,"LEGACY"));
        _clients.Update(_admin,old.Id,old.Details with { LastName="Updated" });
        var updated=Assert.Single(_clients.Search(_admin,"LEGACY"));Assert.Equal("Updated",updated.Details.LastName);Assert.Equal("1",updated.Details.Phone1);Assert.Equal("2",updated.Details.Phone2);
        Assert.Throws<ArgumentException>(()=>_clients.Update(_admin,old.Id,updated.Details with {Phone1="123"}));
        _clients.Update(_admin,old.Id,updated.Details with {Phone1="70000001"});
        var corrected=Assert.Single(_clients.Search(_admin,"LEGACY"));Assert.Equal("+22670000001",corrected.Details.Phone1);Assert.Equal("2",corrected.Details.Phone2);
    }
    [Fact]
    public void StaleHistoricalTelephoneCannotOverwriteAConcurrentCorrection()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('STALE','A','B','1','2','X','C','D','3','4')";c.ExecuteNonQuery();}
        var stale=Assert.Single(_clients.Search(_admin,"STALE"));
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="UPDATE clients SET phone1='+22670000001' WHERE id=$id";c.Parameters.AddWithValue("$id",stale.Id);c.ExecuteNonQuery();}
        Assert.Throws<ArgumentException>(()=>_clients.Update(_admin,stale.Id,stale.Details with {LastName="New"}));
        var after=Assert.Single(_clients.Search(_admin,"STALE"));Assert.Equal("+22670000001",after.Details.Phone1);Assert.Equal("B",after.Details.LastName);
    }
    [Theory]
    [InlineData("Alice7")]
    [InlineData("Jean@Pierre")]
    [InlineData("---")]
    [InlineData("  ")]
    public void NamesRejectInvalidCharactersEvenWhenUiIsBypassed(string invalid)
    {
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with {FirstName=invalid}));
        Assert.Throws<ArgumentException>(()=>_clients.Create(_admin,Input with {WitnessLastName=invalid}));
    }
    [Fact] public void NamesAcceptAccentsApostrophesAndHyphens()
    {
        var record=_clients.Create(_admin,Input with {FirstName="  Éléonore-Marie  ",LastName="D’Agostino"});
        Assert.Equal("Éléonore-Marie",record.Details.FirstName);Assert.Equal("D’Agostino",record.Details.LastName);
    }
    [Fact]
    public void LegacyNamesRemainByteExactAndChangedNamesMustBeValid()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('BADNAME','  Jean2  ','Doe3','1','2','X','T4','W5','3','4')";c.ExecuteNonQuery();}
        var original=Assert.Single(_clients.Search(_admin,"BADNAME"));_clients.Update(_admin,original.Id,original.Details with {Address="Nouvelle adresse"});
        var saved=Assert.Single(_clients.Search(_admin,"BADNAME"));Assert.Equal(original.Id,saved.Id);Assert.Equal("BADNAME",saved.Reference);Assert.Equal("  Jean2  ",saved.Details.FirstName);Assert.Equal("Doe3",saved.Details.LastName);Assert.Equal("T4",saved.Details.WitnessFirstName);Assert.Equal("W5",saved.Details.WitnessLastName);
        Assert.Throws<ArgumentException>(()=>_clients.Update(_admin,saved.Id,saved.Details with {FirstName="Pierre4"}));
        _clients.Update(_admin,saved.Id,saved.Details with {FirstName="Pierre"});var corrected=Assert.Single(_clients.Search(_admin,"BADNAME"));Assert.Equal("Pierre",corrected.Details.FirstName);Assert.Equal("Doe3",corrected.Details.LastName);
    }
    [Fact]
    public void StaleLegacyNameCannotOverwriteConcurrentCorrection()
    {
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="INSERT INTO clients(reference,first_name,last_name,phone1,phone2,address,witness_first_name,witness_last_name,witness_phone1,witness_phone2) VALUES('BADNAME2','Jean2','Doe','1','2','X','T','W','3','4')";c.ExecuteNonQuery();}
        var stale=Assert.Single(_clients.Search(_admin,"BADNAME2"));
        using(var db=_db.Open()){using var c=db.CreateCommand();c.CommandText="UPDATE clients SET first_name='Jean' WHERE id=$id";c.Parameters.AddWithValue("$id",stale.Id);c.ExecuteNonQuery();}
        Assert.Throws<ArgumentException>(()=>_clients.Update(_admin,stale.Id,stale.Details with {Address="Y"}));var now=Assert.Single(_clients.Search(_admin,"BADNAME2"));Assert.Equal("Jean",now.Details.FirstName);Assert.Equal("X",now.Details.Address);
    }
    [Fact]
    public void InvalidOrUnauthenticatedRequestsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => _clients.Create(_standard, Input with { WitnessPhone2 = " " }));
        Assert.Throws<UnauthorizedAccessException>(() => _clients.Create("forged", Input));
        Assert.Empty(_clients.Search(_standard, ""));
    }
}
