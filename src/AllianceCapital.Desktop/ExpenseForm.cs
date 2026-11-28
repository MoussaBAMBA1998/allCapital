using AllianceCapital.Application.Approvals;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Expenses;
using AllianceCapital.Application.Stock;

namespace AllianceCapital.Desktop;

internal sealed class ExpenseForm : StyledForm
{
    private readonly ApprovalService _approvals;private readonly ExpenseService _service;private readonly MotorcycleService _bikes;private readonly ContractService _contracts;private readonly string _token;
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,AllowUserToAddRows=false,BackgroundColor=Color.White,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    public ExpenseForm(ExpenseService service,MotorcycleService bikes,ContractService contracts,ApprovalService approvals,string token)
    {
        _approvals=approvals;_service=service;_bikes=bikes;_contracts=contracts;_token=token;Text="Dépenses — développement";Size=new(900,560);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true};var add=new Button{Text="Nouvelle dépense"};var correct=new Button{Text="Demander une correction"};bar.Controls.AddRange([add,correct]);Controls.Add(_grid);Controls.Add(bar);add.Click+=(_,_)=>Create();correct.Click+=(_,_)=>Correct();Shown+=(_,_)=>RefreshList();
    }
    private void RefreshList(){try{_grid.DataSource=_service.List(_token).Select(r=>new Row(r)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les dépenses.");}}
    private sealed class Row(ExpenseRecord r)
    {
        [System.ComponentModel.Browsable(false)] public ExpenseRecord Record {get;}=r;
        public long Numéro=>Record.Id;public DateOnly Date=>Record.Details.Date;public string Catégorie=>Record.Details.Category;public long MontantFCFA=>Record.Details.Amount;public string Description=>Record.Details.Description;public long? Moto=>Record.Details.MotorcycleId;public long? Contrat=>Record.Details.ContractId;
    }
    private void Correct()
    {
        var record=(_grid.CurrentRow?.DataBoundItem as Row)?.Record;if(record is null){MessageBox.Show("Sélectionnez une dépense.");return;}
        try{using var editor=new ExpenseEditor(_bikes.Search(_token,""),_contracts.Search(_token,""),record.Details);if(editor.ShowDialog(this)!=DialogResult.OK)return;
            using var reason=new ExpenseReasonEditor();if(reason.ShowDialog(this)!=DialogResult.OK)return;
            _approvals.RequestExpense(_token,new(record.Id,editor.Value,reason.Reason));MessageBox.Show("Demande envoyée à l’administrateur. La dépense originale reste inchangée jusqu’à la décision.");}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");}catch(Exception){MessageBox.Show("Demande non enregistrée. Une demande est peut-être déjà en attente.");}
    }
    private void Create()
    {
        try
        {
            using var editor=new ExpenseEditor(_bikes.Search(_token,""),_contracts.Search(_token,""));if(editor.ShowDialog(this)!=DialogResult.OK)return;
            _service.Create(_token,editor.Value);MessageBox.Show("Dépense enregistrée.");RefreshList();
        }
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible d'enregistrer la dépense.");}
    }
}
internal sealed class ExpenseEditor : StyledForm
{
    private sealed record Option(long? Id,string Label){public override string ToString()=>Label;}
    private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};private readonly ComboBox _category=new(){DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly TextBox _amount=new(),_description=new();private readonly ComboBox _bike=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=350},_contract=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=350};
    public ExpenseInput Value=>new(DateOnly.FromDateTime(_date.Value),_category.SelectedItem!.ToString()!,long.Parse(_amount.Text),_description.Text,((_bike.SelectedItem as Option)?.Id),((_contract.SelectedItem as Option)?.Id));
    public ExpenseEditor(IReadOnlyList<MotorcycleRecord> bikes,IReadOnlyList<ContractRecord> contracts,ExpenseInput? initial=null)
    {
        Text=initial is null?"Nouvelle dépense":"Proposer une correction";Size=new(500,570);StartPosition=FormStartPosition.CenterParent;var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(24)};Controls.Add(p);
        void Field(string text,Control control){p.Controls.Add(new Label{Text=text,AutoSize=true,Margin=new(0,7,0,3)});p.Controls.Add(control);}
        foreach(var category in ExpenseService.Categories)_category.Items.Add(category);_bike.Items.Add(new Option(null,"Aucune"));_contract.Items.Add(new Option(null,"Aucun"));
        foreach(var b in bikes)_bike.Items.Add(new Option(b.Id,$"{b.Details.Brand} {b.Details.Model} — {b.Details.Chassis}"));foreach(var c in contracts)_contract.Items.Add(new Option(c.Id,$"{c.ShortReference} — {c.ClientName}"));_bike.SelectedIndex=0;_contract.SelectedIndex=0;
        if(initial is not null){_date.Value=initial.Date.ToDateTime(TimeOnly.MinValue);_category.SelectedItem=initial.Category;_amount.Text=initial.Amount.ToString();_description.Text=initial.Description;for(int i=0;i<_bike.Items.Count;i++)if((_bike.Items[i] as Option)?.Id==initial.MotorcycleId)_bike.SelectedIndex=i;for(int i=0;i<_contract.Items.Count;i++)if((_contract.Items[i] as Option)?.Id==initial.ContractId)_contract.SelectedIndex=i;}
        Field("Date *",_date);Field("Catégorie *",_category);Field("Montant entier FCFA *",_amount);Field("Description *",_description);Field("Moto associée (facultatif)",_bike);Field("Ou contrat associé (facultatif)",_contract);
        var save=new Button{Text="Enregistrer la dépense",AutoSize=true};save.Click+=(_,_)=>{if(_category.SelectedItem is null||!long.TryParse(_amount.Text,out var amount)||amount<=0||string.IsNullOrWhiteSpace(_description.Text)||((_bike.SelectedItem as Option)?.Id is not null&&(_contract.SelectedItem as Option)?.Id is not null)){MessageBox.Show("Renseignez les champs et choisissez au plus une association.");return;}try{_ = ExpenseService.Validate(Value);}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,save);
    }
}

internal sealed class ExpenseReasonEditor:StyledForm
{
    private readonly TextBox _reason=new(){Width=420,Multiline=true,Height=80};public string Reason=>_reason.Text;
    public ExpenseReasonEditor(){Text="Motif de la correction";Size=new(510,260);StartPosition=FormStartPosition.CenterParent;var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,AutoScroll=true,WrapContents=false,Padding=new(20)};Controls.Add(p);p.Controls.Add(new Label{Text="Expliquez la correction demandée *",AutoSize=true});p.Controls.Add(_reason);var send=new Button{Text="Envoyer la demande",AutoSize=true};UiTheme.AddBottomAction(this,send);send.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_reason.Text)||_reason.Text.Trim().Length>2000){MessageBox.Show("Indiquez le motif (2000 caractères maximum).");return;}DialogResult=DialogResult.OK;Close();};}
}
