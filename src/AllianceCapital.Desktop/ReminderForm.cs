using AllianceCapital.Application.Reminders;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class ReminderForm:StyledForm
{
    private readonly ReminderService _service;private readonly string _token;
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly ComboBox _filter=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=200};
    private readonly Label _queue=WorkspaceLayout.Section("Rappels à traiter");
    private IReadOnlyList<ReminderRecord> _records=[];
    public ReminderForm(ReminderService service,string token)
    {
        _service=service;_token=token;Text="Rappels et historique";
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true};var handle=new Button{Text="Marquer comme traité",AutoSize=true};var refresh=new Button{Text="Actualiser",AutoSize=true};
        _filter.Items.AddRange(["À traiter","En retard","Traités","Tous"]);_filter.SelectedIndex=0;bar.Controls.AddRange([_filter,refresh]);Controls.Add(_grid);Controls.Add(bar);
        _grid.AccessibleDescription="Aucun rappel dans cette vue.";
        Controls.Add(_queue);
        _filter.AccessibleName="Statut des rappels";
        Controls.Add(WorkspaceLayout.Selection(_grid,()=>_grid.CurrentRow?.DataBoundItem is Row r
            ? $"{r.Client}   ·   {r.Téléphone}   ·   {r.Contrat}   ·   Échéance du {r.Échéance:dd/MM/yyyy}   ·   {WorkspaceLayout.Money(r.ResteFCFA)}" : null,handle));
        _grid.SelectionChanged+=(_,_)=>handle.Enabled=_grid.CurrentRow?.DataBoundItem is Row row && row.Record.HandledAt is null;
        handle.Enabled=false;
        _filter.SelectedIndexChanged+=(_,_)=>Display();handle.Click+=(_,_)=>HandleSelected();refresh.Click+=(_,_)=>LoadRows();Shown+=(_,_)=>LoadRows();
    }
    private void LoadRows(){try{_records=_service.List(_token);Display();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les rappels.");}}
    private void Display(){var today=DateOnly.FromDateTime(DateTime.Today);var rows=_records.Where(r=>_filter.SelectedIndex switch{0=>r.HandledAt is null,1=>r.HandledAt is null&&r.IsRelevant&&r.DueDate<today,2=>r.HandledAt is not null,_=>true});var visible=rows.Select(r=>new Row(r,today)).ToList();
        _grid.DataSource=visible;
        _queue.Text=$"{_filter.SelectedItem}    ·    {visible.Count} rappel(s)";
    }
    private void HandleSelected(){var r=(_grid.CurrentRow?.DataBoundItem as Row)?.Record;if(r is null||r.HandledAt is not null){MessageBox.Show("Sélectionnez un rappel à traiter.");return;}
        if(!WorkspaceLayout.Confirm(this,"Traitement du rappel",$"{r.Client} · {r.ContractReference}\nConfirmer le traitement du rappel du {r.ScheduledDate:dd/MM/yyyy} ?","Marquer comme traité"))return;
        try{_service.MarkHandled(_token,r.Id);LoadRows();}catch(Exception){MessageBox.Show("Le rappel n’a pas été traité. Actualisez et réessayez.");}}
    private sealed class Row(ReminderRecord r,DateOnly today)
    {
        [System.ComponentModel.Browsable(false)]public ReminderRecord Record{get;}=r;
        public string Client=>Record.Client;
        public string Téléphone=>Record.Telephone;
        public string Statut=>Record.HandledAt is not null?"Traité":!Record.IsRelevant?"À traiter (relance close)":
            Record.DueDate<today?"En retard":Record.DueDate==today?"Échéance aujourd’hui":"Échéance à venir";
        public DateOnly Échéance=>Record.DueDate;
        public long ResteFCFA=>Record.Remaining;
        public string Contrat=>Record.ContractReference;
        public DateOnly PrévuLe=>Record.ScheduledDate;
        public string Type=>Record.Kind switch
        {
            "FifteenDaysBefore"=>"15 jours avant échéance","SevenDaysBefore"=>"7 jours avant échéance",
            "TwoDaysBefore"=>"2 jours avant échéance","DueDate"=>"Jour de l’échéance","Overdue"=>"Relance hebdomadaire",_=>Record.Kind
        };
        public string Moto=>Record.Motorcycle;
        public string TraitéLe=>WorkspaceLayout.LocalDateTime(Record.HandledAt);
        public string TraitéPar=>Record.HandledBy??"—";
        public long Numéro=>Record.Id;
    }
}
