extern alias desktop;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Documents;
using AllianceCapital.Infrastructure.Approvals;
using AllianceCapital.Infrastructure.Documents;
using DesktopForms = desktop::AllianceCapital.Desktop;

namespace AllianceCapital.Infrastructure.Tests;

public sealed partial class ContractTests
{
    // WinForms requires a single-threaded apartment, including when driven by the test runner.
    private static void OnDesktop(Action test)
    {
        ExceptionDispatchInfo? failure=null;
        var thread=new Thread(()=>
        {
            try { test(); }
            catch(Exception error) { failure=ExceptionDispatchInfo.Capture(error); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child=>Descendants(child).Prepend(child));

    [Fact]
    public void CustomerDossierShowsSelectableIdentityWitnessAndRegistrationDetails()
    {
        var client=Assert.Single(_clients.Search(_standard,""));
        var approvals=new ApprovalService(new SqliteApprovalRepository(_db),_sessions);
        var registration=new RegistrationService(new SqliteRegistrationRepository(_db),_sessions);
        var contract=Create();
        OnDesktop(()=>
        {
            using var window=new DesktopForms.ClientDossier(_clients,_contracts,_payments,approvals,registration,_standard,client);
            window.Show();
            System.Windows.Forms.Application.DoEvents();
            var tabs=Assert.Single(Descendants(window).OfType<TabControl>());
            var values=Descendants(tabs.TabPages[0]).OfType<TextBox>().ToList();
            Assert.Contains(values,t=>t.ReadOnly && t.Text==client.ShortReference);
            Assert.Contains(values,t=>t.Text==client.Details.Phone1);
            Assert.Contains(values,t=>t.Text==client.Details.WitnessPhone1);
            tabs.SelectedIndex=1;
            Assert.Single(Descendants(tabs.SelectedTab!).OfType<DataGridView>().Single().Rows.Cast<DataGridViewRow>());
            tabs.SelectedIndex=2;
            Assert.Contains(Descendants(tabs.SelectedTab!),c=>c.Text==contract.ShortReference);
            Assert.Equal(3,Descendants(tabs.SelectedTab!).OfType<TextBox>().Count(c=>c.Text=="Non remis"));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContractSelectionKeepsPaymentsAccessibleAndRestrictsCancellation(bool administrator)
    {
        Create();
        var approvals=new ApprovalService(new SqliteApprovalRepository(_db),_sessions);
        var registration=new RegistrationService(new SqliteRegistrationRepository(_db),_sessions);
        OnDesktop(()=>
        {
            using var window=new DesktopForms.ContractForm(_contracts,_clients,_motorcycles,_payments,approvals,registration,
                administrator?_admin:_standard,administrator);
            window.Show();
            System.Windows.Forms.Application.DoEvents();
            var buttons=Descendants(window).OfType<Button>().ToList();
            Assert.True(buttons.Single(b=>b.Text=="Paiements").Visible);
            Assert.Equal(administrator,buttons.Single(b=>b.Text=="Annuler le contrat").Visible);
            Assert.DoesNotContain(buttons,b=>b.Text=="Paramètres du contrat");
        });
    }

    [Theory]
    [InlineData(500,400)]
    [InlineData(900,650)]
    public void PaymentEntryKeepsSummaryAndSaveActionAccessible(int width,int height)
    {
        var contract=Create();
        OnDesktop(()=>
        {
            using var window=new DesktopForms.PaymentEditor(contract);
            window.Show();
            window.ClientSize=new(width,height);
            System.Windows.Forms.Application.DoEvents();
            var controls=Descendants(window).ToList();
            Assert.Contains(controls,c=>c.Text=="Reste à payer");
            Assert.Contains(controls,c=>c.Text.Contains(contract.ShortReference));
            var save=Assert.IsType<Button>(window.AcceptButton);
            Assert.Equal("Enregistrer le paiement",save.Text);
            Assert.True(window.RectangleToScreen(window.ClientRectangle).Contains(save.RectangleToScreen(save.ClientRectangle)));
            Assert.True(controls.OfType<TextBox>().Single(c=>c.AccessibleName=="Montant FCFA *").CanFocus);
        });
    }
}
