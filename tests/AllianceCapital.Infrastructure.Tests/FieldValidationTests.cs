using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class FieldValidationTests
{
    private static readonly DateOnly Date=new(2027,1,1);
    [Fact] public void ContractDurationPriceTermsAndDueDateAreBounded()
    {
        var input=new ContractInput(1,2,1,Date,1,null);
        Assert.Equal(input,ContractService.Validate(input));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {Months=0}));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {Months=1201}));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {Price=0}));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {ClientId=0}));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {Terms=new string('x',4001)}));
        Assert.Throws<ArgumentException>(()=>ContractService.Validate(input with {ContractDate=DateOnly.MaxValue}));
        Assert.Throws<ArgumentException>(()=>ContractService.ValidateDeliveryDate(Date.AddDays(-1),Date,1));
        Assert.Throws<ArgumentException>(()=>ContractService.ValidateDeliveryDate(DateOnly.MaxValue,Date,1));
        ContractService.ValidateDeliveryDate(Date,Date,1);
    }
    [Fact]public void MotorcycleExpenseAndPaymentRejectInvalidInputsWithoutUi()
    {
        var moto=new MotorcycleInput("Honda","CG","ABC",1,Date,null);
        Assert.Throws<ArgumentException>(()=>MotorcycleService.Validate(moto with {Brand="  "}));
        Assert.Throws<ArgumentException>(()=>MotorcycleService.Validate(moto with {Chassis=new string('x',201)}));
        Assert.Throws<ArgumentException>(()=>MotorcycleService.Validate(moto with {ReferencePrice=0}));
        Assert.Throws<ArgumentException>(()=>MotorcycleService.Validate(moto with {Notes=new string('x',2001)}));
        var expense=new ExpenseInput(Date,"Transport",1,"Frais",null,null);
        Assert.Throws<ArgumentException>(()=>ExpenseService.Validate(expense with {Amount=-1}));
        Assert.Throws<ArgumentException>(()=>ExpenseService.Validate(expense with {Category="Non existant"}));
        Assert.Throws<ArgumentException>(()=>ExpenseService.Validate(expense with {Description=new string('x',2001)}));
        Assert.Throws<ArgumentException>(()=>ExpenseService.Validate(expense with {MotorcycleId=1,ContractId=1}));
        var payment=new PaymentRequest("op",1,1,Date,"Espèces",null,null);
        Assert.Throws<ArgumentException>(()=>PaymentService.Validate(payment with {Amount=0}));
        Assert.Throws<ArgumentException>(()=>PaymentService.Validate(payment with {Method="  "}));
        Assert.Throws<ArgumentException>(()=>PaymentService.Validate(payment with {ContractId=0}));
        Assert.Equal("Espèces",PaymentService.Validate(payment with {Method=" Espèces "}).Method);
    }
    [Fact]public void DocumentMetadataAndSizeBoundsAreCheckedBeforeImport()
    {
        var doc=new DocumentInput("Carte","file.pdf",1,null,null,false,null,null);
        Assert.Equal(doc,DocumentService.ValidateMetadata(doc));
        DocumentService.ValidateContentLength(1);DocumentService.ValidateContentLength(DocumentService.MaximumBytes);
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateContentLength(0));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateContentLength(DocumentService.MaximumBytes+1L));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {Name="  "}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {Name=new string('x',201)}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {FileName="file.exe"}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {FileName="../file.pdf"}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {ClientId=null}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {MotorcycleId=2}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {Notes=new string('x',2001)}));
        Assert.Throws<ArgumentException>(()=>DocumentService.ValidateMetadata(doc with {HandedOverDate=Date}));
        foreach(var ext in new[]{".pdf",".jpg",".jpeg",".png",".PDF"})Assert.NotNull(DocumentService.ValidateMetadata(doc with {FileName="file"+ext}));
    }
    [Fact]public void ExistingSchemaDoesNotGuaranteeIntegerStorageAgainstDirectSql()
    {
        string dir=Path.Combine(Path.GetTempPath(),"ac-field-"+Guid.NewGuid());Directory.CreateDirectory(dir);
        try
        {
            var db=new Database(Path.Combine(dir,"db"));db.Initialize();using var cn=db.Open();using var tx=cn.BeginTransaction();using var cmd=cn.CreateCommand();cmd.Transaction=tx;
            // Characterization, not an endorsement: SQLite v4 affinity accepts a REAL despite CHECK > 0.
            cmd.CommandText="INSERT INTO motorcycles(brand,model,chassis,reference_price,stock_date,status) VALUES('A','B','X',1.5,'2027-01-01','Available'); SELECT typeof(reference_price) FROM motorcycles WHERE chassis='X'";
            Assert.Equal("real",cmd.ExecuteScalar());tx.Rollback();
        }
        finally{SqliteConnection.ClearAllPools();Directory.Delete(dir,true);}
    }
}
