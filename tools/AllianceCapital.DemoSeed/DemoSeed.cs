using AllianceCapital.Domain.Contracts;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Security;
using AllianceCapital.Application.Stock;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;
using AllianceCapital.Infrastructure.Stock;

namespace AllianceCapital.Demo;

internal static class DemoSeed
{
    public static void Create(string path)
    {
        using (File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { }
        var db=new Database(path);db.Initialize();var accounts=new AccountService(db);
        accounts.Initialize("Test-Admin-2027!","Test-Standard-2027!");
        var sessions=new SessionService(accounts);var token=sessions.Login("admin","Test-Admin-2027!")!;
        var clients=new ClientService(new SqliteClientRepository(db),sessions,new SafeDocumentRenderer());
        var bikes=new MotorcycleService(new SqliteMotorcycleRepository(db),sessions);
        var contracts=new ContractService(new SqliteContractRepository(db),sessions);
        var payments=new PaymentService(new SqlitePaymentRepository(db),sessions);
        var today=DateOnly.FromDateTime(DateTime.Today);
        var photo = new ClientPhoto(".png",Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGD4DwABBAEAX+XDSwAAAABJRU5ErkJggg=="));
        var c1=clients.Create(token,new("Awa","Exemple","70000001","70000002","Ouagadougou — données fictives","Moussa","Exemple","70000003","70000004",Cnib:"DEMO-01",Location:"12.36,-1.53",Photo:photo));
        var c2=clients.Create(token,new("Idrissa","Démonstration","70000011","70000012","Bobo-Dioulasso — données fictives","Mariam","Démonstration","70000013","70000014",Cnib:"DEMO-02",Location:"11.18,-4.30",Photo:photo));
        var m1=bikes.Create(token,new("Honda","CG démo","DEMO-CHASSIS-001",850000,today.AddMonths(-2),"Donnée fictive"));
        var m2=bikes.Create(token,new("Yamaha","YBR démo","DEMO-CHASSIS-002",750000,today.AddMonths(-1),"Donnée fictive"));
        bikes.Create(token,new("Suzuki","AX démo","DEMO-CHASSIS-003",650000,today,"Disponible pour essai"));
        bikes.Create(token,new("Honda","Wave démo","DEMO-CHASSIS-004",600000,today,"Disponible pour essai"));
        var sale1=contracts.Create(token,new(c1.Id,m1.Id,900000,today.AddMonths(-1),3,"Données de démonstration",ContractKind.Credit,200000));
        payments.Record(token,new(Guid.NewGuid().ToString("N"),sale1.Id,200000,today.AddDays(-7),"Espèces",null,"Versement fictif"));
        contracts.Deliver(token,sale1.Id,today.AddDays(-7),"Remise fictive");
        contracts.Create(token,new(c2.Id,m2.Id,800000,today.AddDays(-14),6,"Contrat sans paiement, pour tester l'annulation",ContractKind.Installment));
        if(!db.VerifyIntegrity())throw new InvalidOperationException("Demo database failed integrity verification.");
        sessions.Logout(token);
    }
}
