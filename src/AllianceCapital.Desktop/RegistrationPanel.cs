using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Documents;

namespace AllianceCapital.Desktop;

internal sealed class RegistrationPanel : UserControl
{
    public RegistrationPanel(RegistrationService service,ContractService contracts,string token)
    {
        var fields = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20) };
        Controls.Add(fields);
        var selector = new ComboBox { Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList };
        var search = new TextBox { Dock=DockStyle.Top,PlaceholderText="Référence, client ou châssis" };
        fields.Controls.Add(new Label { Text="Rechercher un contrat",AutoSize=true });
        fields.Controls.Add(search);
        void RefreshContracts()
        {
            var selected = (selector.SelectedItem as Choice)?.Contract.Id;
            var choices = contracts.Search(token,search.Text).Select(contract=>new Choice(contract)).ToList();
            selector.BeginUpdate();
            try
            {
                selector.Items.Clear();
                selector.Items.AddRange(choices.ToArray());
                if (selected is { } id) selector.SelectedIndex = choices.FindIndex(c=>c.Contract.Id==id);
            }
            finally { selector.EndUpdate(); }
        }
        search.KeyDown += (_, e) =>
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
        fields.Controls.Add(selector);
        var dates = new Dictionary<HandoverKind,DateTimePicker>();
        void Add(HandoverKind kind,string label)
        {
            var date = new DateTimePicker { ShowCheckBox=true,Checked=false,Format=DateTimePickerFormat.Short };
            fields.Controls.Add(new Label { Text=label,AutoSize=true });
            fields.Controls.Add(date);
            dates.Add(kind,date);
        }
        fields.Controls.Add(new Label { Text="Cochez la date uniquement si le document a été remis.",AutoSize=true });
        Add(HandoverKind.TemporaryPlate,"Plaque provisoire");
        Add(HandoverKind.DepositReceipt,"Récépissé de dépôt");
        Add(HandoverKind.FinalPlate,"Plaque définitive");
        var save = new Button { Text="Enregistrer les remises",Enabled=false };
        var actions = new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,Padding=new(20,8,20,8) };
        actions.Controls.Add(save);
        Controls.Add(actions);
        Dictionary<HandoverKind,DateOnly> original = [];
        selector.SelectedIndexChanged += (_, _) =>
        {
            save.Enabled = false;
            if (selector.SelectedItem is not Choice choice) return;
            try
            {
                original = service.Handovers(token,choice.Contract.Id).ToDictionary(h=>h.Kind,h=>h.Date);
                foreach (var (kind,picker) in dates)
                {
                    bool exists = original.TryGetValue(kind,out var handover);
                    picker.Value = exists ? handover.ToDateTime(TimeOnly.MinValue) : DateTime.Today;
                    picker.Checked = exists;
                }
                save.Enabled = true;
            }
            catch (Exception) { MessageBox.Show("Impossible de lire les remises."); }
        };
        save.Click += (_, _) =>
        {
            if (selector.SelectedItem is not Choice choice) return;
            try
            {
                var changes = new Dictionary<HandoverKind,DateOnly?>();
                foreach (var (kind,picker) in dates)
                {
                    DateOnly? date = picker.Checked ? DateOnly.FromDateTime(picker.Value) : null;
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

    private sealed record Choice(ContractRecord Contract)
    {
        public override string ToString() => $"{Contract.ClientName} — {Contract.ShortReference}";
    }
}
