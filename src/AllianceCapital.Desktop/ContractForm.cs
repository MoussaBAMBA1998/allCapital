using AllianceCapital.Domain.Reminders;
using AllianceCapital.Application.Documents;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Payments;

namespace AllianceCapital.Desktop;

internal sealed class ContractForm : StyledForm
{
    private readonly ContractService _service; private readonly ClientService _clients;private readonly MotorcycleService _bikes;private readonly string _token;private readonly PaymentService _payments;private readonly ApprovalService _approvals;
    private readonly TextBox _search=new(){Width=200};
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AllowUserToAddRows=false,BackgroundColor=Color.White,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly IReadOnlySet<long>? _ids;
    public ContractForm(ContractService service,ClientService clients,MotorcycleService bikes,PaymentService payments,ApprovalService approvals,RegistrationService registrations,string token,bool administrator,IReadOnlySet<long>? ids=null,bool showRegistration=false)
    {
        _ids=ids;_service=service;_clients=clients;_bikes=bikes;_payments=payments;_approvals=approvals;_token=token;Text="Contrats";Size=new(1200,680);StartPosition=FormStartPosition.CenterParent;Font=new("Segoe UI",10);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new(8),WrapContents=true};
        var find=new Button{Text="Rechercher",AutoSize=true};var create=new Button{Text="Nouveau contrat",AutoSize=true};var delivery=new Button{Text="Remise moto",AutoSize=true};var cancel=new Button{Text="Annuler le contrat",AutoSize=true};var payment=new Button{Text="Paiements",AutoSize=true};
        var openRegistration = new Button { Text="Plaque et récépissé",AutoSize=true };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is Row row)
                ContractScheduleForm.ShowFor(this,_payments,_token,row.Record);
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || Selected() is not { } contract) return;
            e.SuppressKeyPress = true;
            ContractScheduleForm.ShowFor(this,_payments,_token,contract);
        };
        _grid.AccessibleDescription="Aucun contrat pour cette sélection.";
        cancel.Visible=administrator;
        WorkspaceLayout.Search(_search,find,"Client, châssis ou référence");
        bar.Controls.AddRange([_search,find,create]);
        var tabs = WorkspaceLayout.Tabs();
        var contracts = new TabPage("Contrats");
        contracts.Controls.Add(_grid);
        contracts.Controls.Add(bar);
        contracts.Controls.Add(WorkspaceLayout.Selection(_grid,()=> Selected() is {} c
            ? $"{c.ShortReference}    ·    {c.ClientName}    ·    Reste à payer {WorkspaceLayout.Money(c.Remaining)}" : null,payment,delivery,openRegistration,cancel));
        var registration = new TabPage("Plaque et récépissé");
        var registrationPanel = new RegistrationPanel(registrations,service,token,ids) { Dock=DockStyle.Fill };
        registration.Controls.Add(registrationPanel);
        openRegistration.Click += (_, _) =>
        {
            var contract = Selected();
            tabs.SelectedTab = registration;
            if (contract is not null) registrationPanel.SelectContract(contract);
        };
        tabs.TabPages.AddRange([contracts,registration]);
        Controls.Add(tabs);
        if(showRegistration) tabs.SelectedTab=registration;
        find.Click+=(_,_)=>RefreshList();create.Click+=(_,_)=>CreateContract();delivery.Click+=(_,_)=>ManageDelivery();cancel.Click+=(_,_)=>Cancel();payment.Click+=(_,_)=>Payments();Shown+=(_,_)=>RefreshList();
    }
    private void RefreshList(){try{_grid.DataSource=_service.Search(_token,_search.Text).Where(c=>_ids?.Contains(c.Id)??true).Select(c=>new Row(c)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les contrats.");}}
    private ContractRecord? Selected()=> (_grid.CurrentRow?.DataBoundItem as Row)?.Record;
    private void CreateContract()
    {
        try
        {
            var customers=_clients.Search(_token,"");var bikes=_bikes.Search(_token,"").Where(x=>x.Status=="Available").ToList();
            if(customers.Count==0||bikes.Count==0){MessageBox.Show("Un client et une moto disponible sont nécessaires.");return;}
            using var editor=new ContractEditor(customers,bikes);
            while(editor.ShowDialog(this)==DialogResult.OK)
            {
                try{_service.Create(_token,editor.Value);RefreshList();return;}
                catch(ArgumentException e){MessageBox.Show(e.Message);}
                catch(InvalidOperationException e){MessageBox.Show(e.Message);return;}
            }
        }
        catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de créer le contrat.");}
    }
    private void Payments()
    {
        var c=Selected();if(c is null){MessageBox.Show("Sélectionnez un contrat.");return;}
        try{using var window=new PaymentForm(_payments,_approvals,_token,c);window.ShowDialog(this);RefreshList();}
        catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les paiements.");}
    }
    private void ManageDelivery()
    {
        if (Selected() is not { } contract)
        {
            MessageBox.Show("Sélectionnez un contrat.");
            return;
        }
        if (contract.Cancelled)
        {
            MessageBox.Show("Ce contrat est annulé.");
            return;
        }
        if (contract.DeliveryDate is { } deliveryDate) RequestDeliveryCorrection(contract,deliveryDate);
        else Deliver(contract);
    }

    private void RequestDeliveryCorrection(ContractRecord c,DateOnly deliveryDate)
    {
        using var editor=new DeliveryCorrectionEditor(deliveryDate,c.DeliveryNotes,c.ContractDate,c.Months) { Text=$"Corriger la remise — {c.ShortReference}" };if(editor.ShowDialog(this)!=DialogResult.OK)return;
        try{_approvals.RequestDelivery(_token,new(c.Id,editor.Date,editor.Notes,editor.Reason));MessageBox.Show("Demande transmise à l'administrateur.");}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(InvalidOperationException e){MessageBox.Show(e.Message);}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Demande non enregistrée. Vérifiez qu'aucune demande n'est déjà en attente.");}
    }
    private void Deliver(ContractRecord c)
    {
        using var editor=new DeliveryEditor(c.ContractDate,c.Months) { Text=$"Remise de la moto — {c.ShortReference}" };if(editor.ShowDialog(this)!=DialogResult.OK)return;
        try{_service.Deliver(_token,c.Id,editor.Date,editor.Notes);RefreshList();}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(InvalidOperationException e){MessageBox.Show(e.Message);}
        catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible d'enregistrer la remise.");}
    }
    private void Cancel()
    {
        var c=Selected();if(c is null){MessageBox.Show("Sélectionnez un contrat.");return;}
        using var editor=new CancellationEditor(c.DeliveryDate is not null);if(editor.ShowDialog(this)!=DialogResult.OK)return;
        if(!WorkspaceLayout.Confirm(this,"Annulation du contrat",$"{c.ShortReference} · {c.ClientName}\nL’annulation sera conservée dans l’historique.","Annuler le contrat"))return;
        try{_service.Cancel(_token,c.Id,editor.ReturnVerified,editor.Reason);RefreshList();}
        catch(UnauthorizedAccessException){MessageBox.Show("Seul l'administrateur peut annuler un contrat.");}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(InvalidOperationException e){MessageBox.Show(e.Message);}catch(Exception){MessageBox.Show("Annulation impossible.");}
    }
    private sealed class Row(ContractRecord r)
    {
        [System.ComponentModel.Browsable(false)]public ContractRecord Record{get;}=r;
        public string Référence=>Record.ShortReference;public string Client=>Record.ClientName;public string Moto=>Record.MotorcycleName;
        public string Type=>Record.Kind switch { ContractKind.Credit=>"Crédit", ContractKind.Installment=>"Tempérament", _=>"Historique" };
        public long Prix=>Record.Price;public long Versé=>Record.Paid;public long Reste=>Record.Remaining;public int Mois=>Record.Months;
        public string Remise=>Record.DeliveryDate?.ToString("dd/MM/yyyy")??"—";public string Échéance=>Record.DueDate?.ToString("dd/MM/yyyy")??"—";public string Statut=>Record.Status;
    }
}
internal sealed class ContractEditor : StyledForm
{
    private readonly ComboBox _client=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=400};private readonly ComboBox _bike=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=400};
    private readonly TextBox _price=new(),_initial=new(),_terms=new();
    private readonly NumericUpDown _months=new(){Minimum=1,Maximum=12,Value=3};
    private readonly ComboBox _installmentMonths=new(){DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly ComboBox _kind=new(){DropDownStyle=ComboBoxStyle.DropDownList};
    private ContractKind Kind => _kind.SelectedIndex == 0 ? ContractKind.Credit : ContractKind.Installment;private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};
    private sealed record Option(long Id,string Label){public override string ToString()=>Label;}
    private sealed record BikeOption(MotorcycleRecord Record)
    {
        public override string ToString() => $"{Record.Details.Brand} {Record.Details.Model} — {Record.Details.Chassis}";
    }
    private int Months => Kind==ContractKind.Credit ? (int)_months.Value : (int)_installmentMonths.SelectedItem!;
    public ContractInput Value=>new(((Option)_client.SelectedItem!).Id,((BikeOption)_bike.SelectedItem!).Record.Id,long.Parse(_price.Text),DateOnly.FromDateTime(_date.Value),Months,_terms.Text,Kind,
        Kind==ContractKind.Credit ? long.Parse(_initial.Text) : 0);
    public ContractEditor(IReadOnlyList<ClientRecord> clients,IReadOnlyList<MotorcycleRecord> bikes)
    {
        Text="Nouveau contrat";Size=new(520,570);StartPosition=FormStartPosition.CenterParent;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(24)};Controls.Add(panel);
        void Field(string label,Control control)=>WorkspaceLayout.Field(panel,label,control);
        _client.Dock=DockStyle.Top;
        var customerSearch=new TextBox{PlaceholderText="Nom ou référence client"};
        void FilterCustomers()
        {
            var selected=(_client.SelectedItem as Option)?.Id;var query=customerSearch.Text.Trim();
            _client.BeginUpdate();try
            {
                _client.Items.Clear();
                foreach(var c in clients.Where(c => query.Length==0 || c.DisplayName.Contains(query,StringComparison.CurrentCultureIgnoreCase) ||
                    c.Reference.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                    $"{c.Details.LastName} {c.Details.FirstName}".Contains(query,StringComparison.CurrentCultureIgnoreCase)))
                    _client.Items.Add(new Option(c.Id,c.DisplayName));
                if(selected is not null)for(int i=0;i<_client.Items.Count;i++)if(_client.Items[i] is Option option && option.Id==selected){_client.SelectedIndex=i;break;}
            }
            finally{_client.EndUpdate();}
        }
        customerSearch.TextChanged+=(_,_)=>FilterCustomers();FilterCustomers();
        _client.DropDown+=(_,_)=>
        {
            int width=_client.Items.Cast<object>().Select(item=>TextRenderer.MeasureText(item.ToString(),_client.Font).Width+45).DefaultIfEmpty(_client.Width).Max();
            _client.DropDownWidth=Math.Max(_client.Width,Math.Min(width,Screen.FromControl(_client).WorkingArea.Width-40));
        };
        foreach (var bike in bikes) _bike.Items.Add(new BikeOption(bike));
        _bike.SelectedIndexChanged += (_, _) =>
        {
            _price.Text = _bike.SelectedItem is BikeOption bike
                ? bike.Record.Details.ReferencePrice.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
        };
        panel.Controls.Add(WorkspaceLayout.Section("Client et moto"));
        Field("Rechercher un client",customerSearch);Field("Client *",_client);Field("Moto disponible *",_bike);Field("Prix de la moto (FCFA) *",_price);Field("Date du contrat *",_date);_kind.Items.AddRange(["Crédit","Tempérament"]);_kind.SelectedIndex=0;
        _installmentMonths.Items.AddRange([6,12]);_installmentMonths.SelectedIndex=0;
        panel.Controls.Add(WorkspaceLayout.Section("Modalités de paiement"));
        Field("Type de contrat *",_kind);
        var duration=new FlowLayoutPanel{AutoSize=true};
        duration.Controls.AddRange([_months,_installmentMonths]);
        Field("Durée en mois *",duration);
        var initialLabel=new Label{Text="Somme initiale en FCFA *",AutoSize=true};
        panel.Controls.Add(initialLabel);panel.Controls.Add(_initial);
        void ShowType()
        {
            bool credit=Kind==ContractKind.Credit;
            _months.Visible=credit;
            _installmentMonths.Visible=!credit;
            initialLabel.Visible=_initial.Visible=credit;
        }
        _kind.SelectedIndexChanged+=(_,_)=>ShowType();
        ShowType();
        var estimate = new Label { AutoSize=true };
        panel.Controls.Add(estimate);
        void EstimatePayment()
        {
            estimate.Text = "";
            if (!long.TryParse(_price.Text,out long price) || price <= 0) return;
            long initial = 0;
            if (Kind==ContractKind.Credit &&
                (!long.TryParse(_initial.Text,out initial) || initial <= 0 || initial > price)) return;
            long financed = price - initial;
            if (financed == 0) { estimate.Text = "Aucune mensualité après la somme initiale."; return; }
            if (financed < Months) { estimate.Text = "Le montant doit permettre au moins 1 FCFA par échéance."; return; }
            var amounts = FixedSchedule.Amounts(financed,Months);
            estimate.Text = amounts[0] == amounts[^1]
                ? $"{Months} échéance(s) de {amounts[0]:N0} FCFA"
                : $"Première échéance : {amounts[0]:N0} FCFA\nPuis : {amounts[1]:N0} FCFA par échéance";
            if (amounts.Length > 2 && amounts[1] != amounts[^1])
                estimate.Text = $"Première échéance : {amounts[0]:N0} FCFA\nPuis : de {amounts[^1]:N0} à {amounts[1]:N0} FCFA";
        }
        _kind.SelectedIndexChanged+=(_,_)=>EstimatePayment();
        _price.TextChanged+=(_,_)=>EstimatePayment();
        _initial.TextChanged+=(_,_)=>EstimatePayment();
        _months.ValueChanged+=(_,_)=>EstimatePayment();
        _installmentMonths.SelectedIndexChanged+=(_,_)=>EstimatePayment();
        EstimatePayment();
        Field("Conditions",_terms);
        var save=new Button{Text="Créer le contrat",AutoSize=true,Margin=new(0,16,0,0)};save.Click+=(_,_)=>{if(_client.SelectedItem is null||_bike.SelectedItem is null||!long.TryParse(_price.Text,out var p)||p<=0||(Kind==ContractKind.Credit && !long.TryParse(_initial.Text,out _))){MessageBox.Show("Sélectionnez le client, la moto, et saisissez un prix et une durée valides.");return;}try{_ = ContractService.Validate(Value);}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Hide();};UiTheme.AddBottomAction(this,save);
    }
}
internal sealed class DeliveryEditor : StyledForm
{
    private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};private readonly TextBox _notes=new();
    public DateOnly Date=>DateOnly.FromDateTime(_date.Value);public string Notes=>_notes.Text;
    public DeliveryEditor(DateOnly contractDate,int months)
    {
        Text="Remise de la moto";Size=new(440,320);MinimumSize=new(360,260);StartPosition=FormStartPosition.CenterParent;
        var fields=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20)};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new(0,64),Padding=new(20,8,20,8)};
        Controls.Add(fields);Controls.Add(actions);
        fields.Controls.Add(WorkspaceLayout.Section("Remise physique de la moto"));
        fields.Controls.Add(new Label{Text="Date effective de remise",AutoSize=true});fields.Controls.Add(_date);
        fields.Controls.Add(new Label{Text="Observation",AutoSize=true});fields.Controls.Add(_notes);
        var save=new Button{Text="Enregistrer la remise",AutoSize=true};save.Click+=(_,_)=>{try{ContractService.ValidateDeliveryDate(Date,contractDate,months);if(_notes.Text.Length>4000)throw new ArgumentException("Observation : 4000 caractères maximum.");}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Close();};actions.Controls.Add(save);AcceptButton=save;
    }
}
internal sealed class CancellationEditor : StyledForm
{
    private readonly TextBox _reason=new(){Width=300};private readonly CheckBox _returned=new(){Text="Je confirme avoir vérifié le retour physique de la moto",AutoSize=true};
    public bool ReturnVerified=>_returned.Checked;public string Reason=>_reason.Text;
    public CancellationEditor(bool delivered){Text="Annulation — administrateur";Size=new(500,250);StartPosition=FormStartPosition.CenterParent;var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,AutoScroll=true,WrapContents=false,Padding=new(20)};Controls.Add(p);p.Controls.Add(new Label{Text="Motif obligatoire",AutoSize=true});p.Controls.Add(_reason);if(delivered)p.Controls.Add(_returned);var save=new Button{Text="Continuer",AutoSize=true};save.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_reason.Text)||_reason.Text.Trim().Length>2000||(delivered&&!_returned.Checked)){MessageBox.Show("Renseignez le motif (2000 caractères maximum) et vérifiez le retour physique si nécessaire.");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,save);}
}
