using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Domain.Reminders;

namespace AllianceCapital.Desktop;

internal sealed class ContractScheduleForm : StyledForm
{
    public static void ShowFor(Form owner,PaymentService payments,string token,ContractRecord contract)
    {
        using var window = new ContractScheduleForm(payments,token,contract);
        window.ShowDialog(owner);
    }

    private ContractScheduleForm(PaymentService payments,string token,ContractRecord contract)
    {
        Text = $"Paramètres du contrat — {contract.ShortReference}";
        Size = new(810,540);
        StartPosition = FormStartPosition.CenterParent;
        var grid = new DataGridView
        {
            Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill
        };
        var header = new TableLayoutPanel { Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=new(10) };
        var totals = new Label { AutoSize=true };
        var reload = new Button { Text="Actualiser",AutoSize=true };
        header.Controls.Add(totals);
        header.Controls.Add(reload);
        header.SizeChanged += (_, _) => totals.MaximumSize = new Size(Math.Max(1,header.ClientSize.Width-header.Padding.Horizontal),0);
        var tabs=WorkspaceLayout.Tabs();
        var installments=new TabPage("Échéancier");
        installments.Controls.Add(grid); installments.Controls.Add(header);
        var information=new TabPage("Détails du contrat");
        var sheet=new DetailSheet();
        sheet.AddSection("Contrat",("Référence",contract.ShortReference),("Client",contract.ClientName),
            ("Moto",contract.MotorcycleName),("Type",WorkspaceLayout.ContractType(contract)),("Durée",$"{contract.Months} mois"),
            ("Statut financier",contract.Status),("Conditions",contract.Terms));
        sheet.AddSection("Dates contractuelles",("Date du contrat",contract.ContractDate.ToString("dd/MM/yyyy")),
            ("Premier paiement",contract.FirstPaymentDate?.ToString("dd/MM/yyyy")),("Échéance finale",contract.DueDate?.ToString("dd/MM/yyyy")));
        sheet.AddSection("Remise physique",("État",contract.DeliveryDate is null ? "Non remise" : "Remise"),
            ("Date de remise",contract.DeliveryDate?.ToString("dd/MM/yyyy")),("Observation",contract.DeliveryNotes));
        information.Controls.Add(sheet);
        tabs.TabPages.AddRange([installments,information]);
        Controls.Add(tabs);
        Controls.Add(WorkspaceLayout.ContractSummary(contract));
        Controls.Add(WorkspaceLayout.Section($"{contract.ShortReference}   ·   {contract.ClientName}   ·   {contract.MotorcycleName}"));

        void RefreshSchedule()
        {
            try
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                var schedule = payments.Schedule(token,contract.Id,today);
                var rows = schedule.Rows;
                grid.DataSource = rows.Select(e=>new
                {
                    Numéro = e.Number == 0 ? "Somme initiale" : e.Number.ToString(),
                    Échéance = e.Due?.ToString("d") ?? "À déterminer",
                    MontantPrévu = e.Amount,
                    MontantPayé = e.Paid,
                    Reste = e.Unpaid,
                    Statut = Status(e,today)
                }).ToList();
                if (grid.Columns.Count >= 6)
                {
                    grid.Columns[0].HeaderText = "N°";
                    grid.Columns[1].HeaderText = "Date d’échéance";
                    grid.Columns[2].HeaderText = "Montant prévu";
                    grid.Columns[3].HeaderText = "Montant payé";
                }
                totals.Text = rows.Count == 0
                    ? "Aucun échéancier mensuel disponible pour ce contrat."
                    : $"Prévu : {rows.Sum(e=>e.Amount):N0} FCFA   •   Payé : {rows.Sum(e=>e.Paid):N0} FCFA   •   Reste : {rows.Sum(e=>e.Unpaid):N0} FCFA";
                if (rows.Count > 0 && !schedule.Fixed)
                    totals.Text += "\nÉchéancier historique calculé selon les règles d’origine.";
                else if (rows.Any(e=>e.Due is null))
                    totals.Text += "\nLe premier paiement fixera les dates des mensualités.";
            }
            catch (Exception) { MessageBox.Show("Impossible d’afficher les échéances."); }
        }
        Shown += (_, _) => RefreshSchedule();
        reload.Click += (_, _) => RefreshSchedule();
    }

    private static string Status(FixedInstallment installment,DateOnly today)
    {
        if (installment.Unpaid == 0 && installment.Amount > 0)
            return installment.SettledOn < installment.Due ? "Payée d’avance" : "Soldée";
        if (installment.Due < today)
            return installment.Paid > 0 ? "En retard · partiellement payée" : "En retard";
        return installment.Paid > 0 ? "Partiellement payée" : "À venir";
    }
}
