using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Documents;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Infrastructure.Reminders;
using AllianceCapital.Application.Clients;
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
            string directory = DemoProfile.ResolveDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            using var demoLease = DemoProfile.Acquire(directory);
            bool customAccounts = args.Contains("--init-demo", StringComparer.Ordinal);
            bool reset = customAccounts || args.Contains("--reset-demo", StringComparer.Ordinal);
            bool existing = DemoProfile.HasDatabase(directory);
            if (reset && existing && MessageBox.Show("Archiver le profil TEST actuel et créer un nouveau profil ?",
                    "Réinitialisation TEST", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (!existing && !reset)
            {
                var choice = MessageBox.Show(
                    "Oui : créer vos propres comptes de test sur une base vide.\n" +
                    "Non : démarrer avec les comptes et les exemples fictifs prédéfinis.",
                    "Démarrage Alliance Capital — TEST", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (choice == DialogResult.Cancel) return;
                customAccounts = choice == DialogResult.Yes;
            }
            string dbPath = DemoProfile.Prepare(directory,reset,seed:!customAccounts);
#else
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllianceCapital");
            string dbPath = Path.Combine(directory, "alliancecapital.db");
#endif
            var database = new Database(dbPath);
            database.Initialize();
            var accounts = new AccountService(database);
            var sessions = new SessionService(accounts);
            var renderer = new SafeDocumentRenderer();
            var clients = new ClientService(new SqliteClientRepository(database), sessions, renderer);
            var motorcycles = new MotorcycleService(new SqliteMotorcycleRepository(database), sessions);
            var contracts = new ContractService(new SqliteContractRepository(database), sessions);
            var payments = new PaymentService(new SqlitePaymentRepository(database), sessions);
            var approvals = new ApprovalService(new SqliteApprovalRepository(database), sessions);
            var reminders = new ReminderService(new SqliteReminderRepository(database), sessions);
            var dashboard = new AllianceCapital.Application.Dashboard.DashboardAnalytics(new AllianceCapital.Infrastructure.Dashboard.SqliteDashboardRepository(database),sessions);
            var registrations = new RegistrationService(new SqliteRegistrationRepository(database), sessions);
            System.Windows.Forms.Application.Run(new LoginForm(accounts, sessions, clients, motorcycles, contracts, payments, approvals, reminders, registrations, dashboard));
        }
        catch (Exception)
        {
            MessageBox.Show("Impossible de démarrer l'application ou d'ouvrir les données. Contactez l'administrateur.", "Alliance Capital", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
