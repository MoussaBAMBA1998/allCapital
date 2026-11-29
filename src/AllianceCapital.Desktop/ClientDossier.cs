using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Documents;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class ClientDossier(ClientService clients, ContractService contracts, PaymentService payments,
    ApprovalService approvals, RegistrationService registrations, string token, ClientRecord initial) : StyledForm
{
    private ClientRecord _client = initial;
    private readonly DetailSheet _details = new();
    private readonly Label _name = new() { Dock=DockStyle.Top,AutoSize=true,Font=UiTheme.Heading,ForeColor=Color.White,Padding=new(0,2,0,4),UseMnemonic=false };
    private readonly Label _totals = WorkspaceLayout.Section("");
    private readonly DetailSheet _registrationStatus = new();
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
        var tabs = WorkspaceLayout.Tabs();
        var identity = new TabPage("Client et témoin");
        var portfolio = new TabPage("Contrats et paiements");
        var actions = new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,WrapContents=true };
        var edit = new Button { Text="Mettre à jour les informations" };
        var photo = new Button { Text="Voir la photo du domicile" };
        actions.Controls.AddRange([edit,photo]);
        identity.Controls.Add(_details);

        var ledger = new Button { Text="Ouvrir les paiements du contrat",AutoSize=true,Dock=DockStyle.Bottom };
        _contracts.AccessibleDescription="Aucun contrat associé à ce client.";
        _contracts.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        portfolio.Controls.Add(_contracts);
        portfolio.Controls.Add(ledger);
        portfolio.Controls.Add(_totals);
        var paperwork = new TabPage("Plaque et récépissé");
        paperwork.Controls.Add(_registrationStatus);
        tabs.TabPages.AddRange([identity,portfolio,paperwork]);
        var masthead=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=1,
            BackColor=UiTheme.NavyDark, Padding=new(20,10,20,8) };
        masthead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        masthead.Controls.Add(new Label { Text=_client.ShortReference, AutoSize=true,
            Font=UiTheme.Semibold, ForeColor=UiTheme.OrangeLight, Margin=Padding.Empty });
        masthead.Controls.Add(_name);
        SignatureSurface.AccentRule(masthead,bottom:true);
        Controls.Add(tabs); Controls.Add(actions); Controls.Add(masthead);
        SizeChanged+=(_,_)=>_name.MaximumSize=new(Math.Max(1,ClientSize.Width),0);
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
        _name.Text = $"{c.FirstName} {c.LastName}";
        _details.ClearSections();
        _details.AddSection("Identité du client", ("Prénom",c.FirstName),("Nom",c.LastName),
            ("Référence",_client.ShortReference),("CNIB",c.Cnib));
        _details.AddSection("Coordonnées et domicile",("Téléphone principal",c.Phone1),("Téléphone secondaire",c.Phone2),
            ("Adresse ou localité",c.Address),("Localisation",c.Location));
        _details.AddSection("Témoin",("Prénom",c.WitnessFirstName),("Nom",c.WitnessLastName),
            ("Téléphone principal",c.WitnessPhone1),("Téléphone secondaire",c.WitnessPhone2),
            ("CNIB",c.WitnessCnib),("Localisation",c.WitnessLocation));
        var records = contracts.Search(token,"").Where(c=>c.ClientId==_client.Id).ToArray();
        _contracts.DataSource = records.Select(c=>new ContractRow(c)).ToList();
        var active = records.Where(c=>!c.Cancelled).ToArray();
        _totals.Text = $"Versé : {active.Sum(c=>(decimal)c.Paid):N0} FCFA   •   Reste : {active.Sum(c=>(decimal)c.Remaining):N0} FCFA";
        _registrationStatus.ClearSections();
        foreach (var contract in records)
        {

            var dates = registrations.Handovers(token,contract.Id).ToDictionary(h=>h.Kind,h=>h.Date);
            string Status(HandoverKind kind) => dates.TryGetValue(kind,out var date) ? $"Remis le {date:d}" : "Non remis";
            _registrationStatus.AddSection(contract.ShortReference,("Plaque provisoire",Status(HandoverKind.TemporaryPlate)),
                ("Récépissé de dépôt",Status(HandoverKind.DepositReceipt)),("Plaque définitive",Status(HandoverKind.FinalPlate)));
        }
        if(records.Length==0) _registrationStatus.AddSection("Aucun contrat associé");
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
        public string Référence => record.ShortReference;
        public string Moto => record.MotorcycleName;
        public long Prix => record.Price;
        public long Versé => record.Paid;
        public long Reste => record.Remaining;
        public string Statut => record.Status;
        public string Remise => record.DeliveryDate?.ToString("d") ?? "—";
    }
}
