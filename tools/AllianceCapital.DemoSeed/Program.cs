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

if(args.Length != 1) { Console.Error.WriteLine("Usage: DemoSeed <new-db-path>"); return 1; }
var path=Path.GetFullPath(args[0]);
if(File.Exists(path)){Console.Error.WriteLine("Refusing to overwrite an existing file.");return 1;}
var db=new Database(path);db.Initialize();var accounts=new AccountService(db);
accounts.Initialize("Test-Admin-2027!","Test-Standard-2027!");
var sessions=new SessionService(accounts);var token=sessions.Login("admin","Test-Admin-2027!")!;
var clients=new ClientService(new SqliteClientRepository(db),sessions);
var bikes=new MotorcycleService(new SqliteMotorcycleRepository(db),sessions);
var contracts=new ContractService(new SqliteContractRepository(db),sessions);
var payments=new PaymentService(new SqlitePaymentRepository(db),sessions);
var today=DateOnly.FromDateTime(DateTime.Today);
var c1=clients.Create(token,new("Awa","Exemple","0700000001","0700000002","Ouagadougou — données fictives","Moussa","Exemple","0700000003","0700000004"));
var c2=clients.Create(token,new("Idrissa","Démonstration","0700000011","0700000012","Bobo-Dioulasso — données fictives","Mariam","Démonstration","0700000013","0700000014"));
var m1=bikes.Create(token,new("Honda","CG démo","DEMO-CHASSIS-001",850000,today.AddMonths(-2),"Donnée fictive"));
var m2=bikes.Create(token,new("Yamaha","YBR démo","DEMO-CHASSIS-002",750000,today.AddMonths(-1),"Donnée fictive"));
bikes.Create(token,new("Suzuki","AX démo","DEMO-CHASSIS-003",650000,today,"Disponible pour essai"));
bikes.Create(token,new("Honda","Wave démo","DEMO-CHASSIS-004",600000,today,"Disponible pour essai"));
var sale1=contracts.Create(token,new(c1.Id,m1.Id,900000,today.AddMonths(-1),3,"Données de démonstration"));
contracts.Deliver(token,sale1.Id,today.AddMonths(-1),"Remise fictive");
payments.Record(token,new(Guid.NewGuid().ToString("N"),sale1.Id,200000,today.AddDays(-7),"Espèces",null,"Versement fictif"));
var sale2=contracts.Create(token,new(c2.Id,m2.Id,800000,today.AddDays(-14),4,"Contrat sans paiement, pour tester l'annulation"));
contracts.Deliver(token,sale2.Id,today.AddDays(-10),"Remise fictive");
if(!db.VerifyIntegrity())throw new InvalidOperationException("Demo database failed integrity verification.");
sessions.Logout(token); Console.WriteLine("Demo database generated and integrity verified.");return 0;
