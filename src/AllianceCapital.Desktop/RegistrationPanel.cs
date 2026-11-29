using AllianceCapital.Application.Contracts;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Documents;

namespace AllianceCapital.Desktop;

internal sealed class RegistrationPanel : UserControl
{
    private readonly ComboBox _selector = new() { Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Client et contrat" };
    private readonly TextBox _search = new() { Dock=DockStyle.Top,PlaceholderText="Référence, client ou châssis",AccessibleName="Rechercher un contrat" };

    public RegistrationPanel(RegistrationService service,ContractService contracts,string token,IReadOnlySet<long>? ids=null)
    {
        var fields = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20) };
        Controls.Add(fields);
        fields.Controls.Add(WorkspaceLayout.Section("Rechercher et sélectionner un contrat"));
        fields.Controls.Add(new Label { Text="Rechercher un contrat",AutoSize=true });
        fields.Controls.Add(_search);
        void RefreshContracts()
        {
            var selected = (_selector.SelectedItem as Choice)?.Contract.Id;
            var choices = contracts.Search(token,_search.Text).Where(c=>ids?.Contains(c.Id)??true).Select(contract=>new Choice(contract)).ToList();
            _selector.BeginUpdate();
            try
            {
                _selector.Items.Clear();
                _selector.Items.AddRange(choices.ToArray());
                if (selected is { } id) _selector.SelectedIndex = choices.FindIndex(c=>c.Contract.Id==id);
                else if(ids is not null && choices.Count>0) _selector.SelectedIndex=0;
            }
            finally { _selector.EndUpdate(); }
        }
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            TryRefresh();
        };
        var find = new Button { Text="Rechercher",AutoSize=true };
        fields.Controls.Add(find);
        find.Click += (_, _) => TryRefresh();
        bool loaded = false;
        void TryRefresh()
        {
            try
            {
                RefreshContracts();
                loaded = true;
            }
            catch (Exception) { MessageBox.Show("Impossible de charger les contrats."); }
        }
        VisibleChanged += (_, _) => { if (Visible && !loaded) TryRefresh(); };
        fields.Controls.Add(new Label { Text="Client et contrat",AutoSize=true });
        fields.Controls.Add(_selector);
        var dates = new Dictionary<HandoverKind,(CheckBox Remis,DateTimePicker Date)>();
        void Add(HandoverKind kind,string label)
        {
            var piece=new TableLayoutPanel { Dock=DockStyle.Top,ColumnCount=1,AutoSize=true,Padding=new(8),Margin=new(0,6,0,4),BackColor=UiTheme.Card };
            piece.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            piece.Controls.Add(WorkspaceLayout.Section(label));
            var handedOver = new CheckBox { Text="Remis",AutoSize=true,AccessibleName=$"{label} remis" };
            var date = new DateTimePicker { Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy",Enabled=false,AccessibleName=$"Date de remise : {label}" };
            handedOver.CheckedChanged += (_, _) => date.Enabled = handedOver.Checked;
            var row = new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,WrapContents=true };
            row.Controls.AddRange([handedOver,new Label{Text="Date de remise",AutoSize=true,Anchor=AnchorStyles.Left},date]);
            piece.Controls.Add(row);
            fields.Controls.Add(piece);
            dates.Add(kind,(handedOver,date));
        }
        fields.Controls.Add(new Label { Text="Cochez « Remis » puis indiquez la date pour chaque pièce remise.",AutoSize=true });
        Add(HandoverKind.TemporaryPlate,"Plaque provisoire");
        Add(HandoverKind.DepositReceipt,"Récépissé de dépôt");
        Add(HandoverKind.FinalPlate,"Plaque définitive");
        var save = new Button { Text="Enregistrer les remises",Enabled=false };
        var actions = new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,Padding=new(20,8,20,8) };
        actions.Controls.Add(save);
        Controls.Add(actions);
        Dictionary<HandoverKind,DateOnly> original = [];
        foreach (var field in dates.Values) field.Remis.Enabled = false;
        _selector.SelectedIndexChanged += (_, _) =>
        {
            save.Enabled = false;
            foreach (var field in dates.Values) { field.Remis.Checked = false; field.Remis.Enabled = false; }
            if (_selector.SelectedItem is not Choice choice) return;
            try
            {
                original = service.Handovers(token,choice.Contract.Id).ToDictionary(h=>h.Kind,h=>h.Date);
                foreach (var (kind,field) in dates)
                {
                    bool exists = original.TryGetValue(kind,out var handover);
                    field.Date.Value = exists ? handover.ToDateTime(TimeOnly.MinValue) : DateTime.Today;
                    field.Remis.Checked = exists;
                    field.Remis.Enabled = true;
                }
                save.Enabled = true;
            }
            catch (Exception) { MessageBox.Show("Impossible de lire les remises."); }
        };
        save.Click += (_, _) =>
        {
            if (_selector.SelectedItem is not Choice choice) return;
            try
            {
                var changes = new Dictionary<HandoverKind,DateOnly?>();
                foreach (var (kind,field) in dates)
                {
                    DateOnly? date = field.Remis.Checked ? DateOnly.FromDateTime(field.Date.Value) : null;
                    DateOnly? previous = original.TryGetValue(kind,out var recorded) ? recorded : null;
                    if (date != previous) changes.Add(kind,date);
                }
                service.SaveHandovers(token,choice.Contract.Id,changes);
                foreach (var (kind,date) in changes)
                {
                    if (date is { } recorded) original[kind] = recorded;
                    else original.Remove(kind);
                }
                MessageBox.Show("Remises enregistrées.");
            }
            catch (ArgumentException error) { MessageBox.Show(error.Message); }
            catch (Exception) { MessageBox.Show("Impossible d’enregistrer les remises."); }
        };
    }

    public void SelectContract(ContractRecord contract)
    {
        for (int i = 0; i < _selector.Items.Count; i++)
        {
            if (_selector.Items[i] is not Choice choice || choice.Contract.Id != contract.Id) continue;
            _selector.SelectedIndex = i;
            return;
        }

        _search.Clear();
        _selector.SelectedIndex = _selector.Items.Add(new Choice(contract));
    }

    private sealed record Choice(ContractRecord Contract)
    {
        public override string ToString() => $"{Contract.ClientName} — {Contract.ShortReference}";
    }
}
