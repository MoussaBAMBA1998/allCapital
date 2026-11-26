using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Infrastructure.Reminders;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Infrastructure.Expenses;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Infrastructure.Approvals;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Payments;
using AllianceCapital.Infrastructure.Payments;
using AllianceCapital.Infrastructure.Contracts;
using AllianceCapital.Infrastructure.Stock;
using AllianceCapital.Application.Security;
using AllianceCapital.Infrastructure.Clients;
using AllianceCapital.Infrastructure.Persistence;
using AllianceCapital.Infrastructure.Security;

namespace AllianceCapital.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
#if ALLIANCE_DEMO
            using var demoMutex = new Mutex(true, @"Local\AllianceCapitalV1DocumentsDemoSingleInstance", out bool ownsMutex);
            if (!ownsMutex) { MessageBox.Show("Fermez d'abord l'autre instance de test.", "Alliance Capital — TEST"); return; }
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllianceCapital-V1-DOCUMENTS-TEST");
            Directory.CreateDirectory(directory);
            string dbPath = Path.Combine(directory, "alliancecapital.db");
            bool reset = args.Contains("--reset-demo", StringComparer.Ordinal);
            if (reset && MessageBox.Show("Effacer les données de test et restaurer l'échantillon fictif ? Les modifications de test seront perdues. Les données de développement ne seront pas touchées.", "Réinitialisation TEST", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (reset || !File.Exists(dbPath))
            {
                string seed = Path.Combine(AppContext.BaseDirectory, "testdata", "sample.db");
                if (!File.Exists(seed)) throw new FileNotFoundException("Base de démonstration introuvable.");
                string staged = Path.Combine(directory, "sample-new.tmp");
                File.Copy(seed, staged, true);
                foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
                    if (File.Exists(dbPath + suffix)) File.Delete(dbPath + suffix);
                File.Move(staged, dbPath, true);
            }
#else
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllianceCapital");
#endif
            var database = new Database(Path.Combine(directory, "alliancecapital.db"));
            database.Initialize();
            var accounts = new AccountService(database);
            var sessions = new SessionService(accounts);
            var clients = new ClientService(new SqliteClientRepository(database), sessions);
            var motorcycles = new MotorcycleService(new SqliteMotorcycleRepository(database), sessions);
            var contracts = new ContractService(new SqliteContractRepository(database), sessions);
            var payments = new PaymentService(new SqlitePaymentRepository(database), sessions);
            var approvals = new ApprovalService(new SqliteApprovalRepository(database), sessions);
            var reminders = new ReminderService(new SqliteReminderRepository(database), sessions);
            var documents = new DocumentService(new SqliteDocumentRepository(database, directory), new SafeDocumentRenderer(), sessions);
            var expenses = new ExpenseService(new SqliteExpenseRepository(database), sessions);
            System.Windows.Forms.Application.Run(new LoginForm(accounts, sessions, clients, motorcycles, contracts, payments, approvals, expenses, reminders, documents));
        }
        catch (Exception)
        {
            MessageBox.Show("Impossible de démarrer l'application ou d'ouvrir les données. Contactez l'administrateur.", "Alliance Capital", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
