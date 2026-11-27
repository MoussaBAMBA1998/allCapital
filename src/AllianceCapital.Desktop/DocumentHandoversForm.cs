using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Documents;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class DocumentHandoversForm : StyledForm
{
    public DocumentHandoversForm(DocumentService service,string token,IReadOnlyList<ContractRecord> contracts)
    {
        Text = "Remises de documents";
        Size = new(640,420);
        StartPosition = FormStartPosition.CenterParent;
        var fields = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20) };
        Controls.Add(fields);
        var selector = new ComboBox { Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList };
        foreach (var contract in contracts) selector.Items.Add(new Choice(contract));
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
        UiTheme.AddBottomAction(this,save);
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
        public override string ToString() => $"{Contract.ClientName} — {Contract.Reference}";
    }
}
