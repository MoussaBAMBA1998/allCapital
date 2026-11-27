using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Documents;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class ClientDossier(ClientService clients, ContractService contracts, PaymentService payments,
    ApprovalService approvals, DocumentService documents, string token, ClientRecord initial) : StyledForm
{
    private ClientRecord _client = initial;
    private readonly TextBox _details = new() { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
    private readonly Label _totals = new() { AutoSize=true,Dock=DockStyle.Top };
    private readonly TextBox _documents = new() { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
    private readonly DataGridView _contracts = new()
    {
        Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,MultiSelect=false,
        SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders
    };

    protected override void OnLoad(EventArgs e)
    {
        StartPosition = FormStartPosition.CenterParent;
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        Size = new(Math.Min(980,area.Width),Math.Min(650,area.Height));
        var tabs = new TabControl { Dock=DockStyle.Fill };
        var identity = new TabPage("Client et témoin");
        var portfolio = new TabPage("Contrats et paiements");
        var actions = new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,WrapContents=true };
        var edit = new Button { Text="Mettre à jour les informations" };
        var photo = new Button { Text="Voir la photo du domicile" };
        actions.Controls.AddRange([edit,photo]);
        identity.Controls.Add(_details);
        identity.Controls.Add(actions);
        var ledger = new Button { Text="Ouvrir les paiements du contrat",AutoSize=true,Dock=DockStyle.Bottom };
        _contracts.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        portfolio.Controls.Add(_contracts);
        portfolio.Controls.Add(ledger);
        portfolio.Controls.Add(_totals);
        var paperwork = new TabPage("Documents");
        paperwork.Controls.Add(_documents);
        tabs.TabPages.AddRange([identity,portfolio,paperwork]);
        Controls.Add(tabs);
        edit.Click += (_, _) => Edit();
        photo.Click += (_, _) => ShowPhoto();
        ledger.Click += (_, _) =>
        {
            if (_contracts.CurrentRow?.DataBoundItem is not ContractRow selected) return;
            using var window = new PaymentForm(payments,approvals,token,selected.Record);
            window.ShowDialog(this);
            RefreshDetails();
        };
        RefreshDetails();
        base.OnLoad(e);
    }

    private void RefreshDetails()
    {
        _client = clients.Search(token,_client.Reference).Single(c=>c.Id==_client.Id);
        Text = _client.DisplayName;
        var c = _client.Details;
        _details.Lines =
        [
            _client.DisplayName,$"Téléphones : {c.Phone1} / {c.Phone2}",$"Adresse : {c.Address}",
            $"CNIB : {c.Cnib ?? "—"}",$"Localisation : {c.Location ?? "—"}","",
            $"Témoin : {c.WitnessFirstName} {c.WitnessLastName}",$"Téléphones : {c.WitnessPhone1} / {c.WitnessPhone2}",
            $"CNIB : {c.WitnessCnib ?? "—"}",$"Localisation : {c.WitnessLocation ?? "—"}"
        ];
        var records = contracts.Search(token,"").Where(c=>c.ClientId==_client.Id).ToArray();
        _contracts.DataSource = records.Select(c=>new ContractRow(c)).ToList();
        var active = records.Where(c=>!c.Cancelled).ToArray();
        _totals.Text = $"Versé : {active.Sum(c=>(decimal)c.Paid):N0} FCFA   •   Reste : {active.Sum(c=>(decimal)c.Remaining):N0} FCFA";
        var lines = new List<string>();
        foreach (var contract in records)
        {
            lines.Add(contract.Reference);
            var dates = documents.Handovers(token,contract.Id).ToDictionary(h=>h.Kind,h=>h.Date);
            string Status(HandoverKind kind) => dates.TryGetValue(kind,out var date) ? $"Remis le {date:d}" : "Non remis";
            lines.Add($"Plaque provisoire : {Status(HandoverKind.TemporaryPlate)}");
            lines.Add($"Récépissé de dépôt : {Status(HandoverKind.DepositReceipt)}");
            lines.Add($"Plaque définitive : {Status(HandoverKind.FinalPlate)}");
            lines.Add("");
        }
        var contractIds = records.Select(c=>c.Id).ToHashSet();
        foreach (var document in documents.List(token,"").Where(d=>d.ClientId==_client.Id ||
            (d.ContractId is { } id && contractIds.Contains(id))))
            lines.Add($"{document.Name} — {document.Association} — {document.FileName}");
        _documents.Lines = lines.Count == 0 ? ["Aucun document associé."] : lines.ToArray();
    }

    private void Edit()
    {
        using var editor = new ClientEditor(_client.Details);
        while (editor.ShowDialog(this) == DialogResult.OK)
        {
            try { clients.Update(token,_client.Id,editor.Value); RefreshDetails(); return; }
            catch (ArgumentException error) { MessageBox.Show(error.Message); }
            catch (Exception) { MessageBox.Show("Impossible de mettre à jour le dossier."); return; }
        }
    }

    private void ShowPhoto()
    {
        try
        {
            var preview = clients.Photo(token,_client.Id);
            if (preview is null) { MessageBox.Show("Aucune photo enregistrée."); return; }
            using var stream = new MemoryStream(preview.Png);
            using var image = Image.FromStream(stream);
            using var dialog = new Form { Text="Photo du domicile",Size=Size,StartPosition=FormStartPosition.CenterParent };
            dialog.Controls.Add(new PictureBox { Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=image });
            dialog.ShowDialog(this);
        }
        catch (Exception) { MessageBox.Show("Impossible d’afficher la photo."); }
    }

    private sealed class ContractRow(ContractRecord record)
    {
        [System.ComponentModel.Browsable(false)] public ContractRecord Record => record;
        public string Référence => record.Reference;
        public string Moto => record.MotorcycleName;
        public long Prix => record.Price;
        public long Versé => record.Paid;
        public long Reste => record.Remaining;
        public string Statut => record.Status;
        public string Remise => record.DeliveryDate?.ToString("d") ?? "—";
    }
}
