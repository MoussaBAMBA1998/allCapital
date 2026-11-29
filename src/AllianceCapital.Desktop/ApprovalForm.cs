using AllianceCapital.Domain.Contracts;
using AllianceCapital.Desktop.Theme;
using System.Text.Json;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Payments;

namespace AllianceCapital.Desktop;

internal sealed class ApprovalForm : StyledForm
{
    private readonly ApprovalService _service;private readonly string _token;
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AllowUserToAddRows=false,BackgroundColor=Color.White,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly bool _pendingCorrections;
    public ApprovalForm(ApprovalService service,string token,bool pendingCorrections=false,bool canDecide=false)
    {
        _pendingCorrections=pendingCorrections;_service=service;_token=token;Text="Demandes et décisions";Size=new(1100,650);StartPosition=FormStartPosition.CenterParent;
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,Padding=new(5)};var details=new Button{Text="Détails",AutoSize=true};var approve=new Button{Text="Approuver",AutoSize=true};var reject=new Button{Text="Rejeter",AutoSize=true};
        top.Controls.Add(WorkspaceLayout.Section(_pendingCorrections?"Corrections en attente":"Historique des demandes"));approve.Visible=reject.Visible=canDecide;Controls.Add(_grid);Controls.Add(top);details.Click+=(_,_)=>Details();approve.Click+=(_,_)=>Decide(true);reject.Click+=(_,_)=>Decide(false);Shown+=(_,_)=>RefreshList();
        _grid.AccessibleDescription="Aucune demande dans cette vue.";
        Controls.Add(WorkspaceLayout.Selection(_grid,()=>_grid.CurrentRow?.DataBoundItem is Row row
            ? $"Demande {row.Numéro}    ·    {row.Contrat}    ·    {row.Type}    ·    {row.Statut}" : null,details,approve,reject));
        approve.Enabled=reject.Enabled=false;
        _grid.SelectionChanged+=(_,_)=>approve.Enabled=reject.Enabled=canDecide && Selected()?.Status=="Pending";
    }
    private void RefreshList(){try{_grid.DataSource=_service.List(_token).Where(r=>r.Kind!="ExpenseCorrection" && (!_pendingCorrections || (r.Status=="Pending" && r.Kind is "PaymentCorrection" or "DeliveryCorrection"))).Select(r=>new Row(r)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les demandes.");}}
    private ApprovalRecord? Selected()=> (_grid.CurrentRow?.DataBoundItem as Row)?.Record;
    private void Details(){var record=Selected();if(record is null){MessageBox.Show("Sélectionnez une demande.");return;}using var view=new RequestDetails(record);view.ShowDialog(this);}
    private void Decide(bool approve)
    {
        var record=Selected();if(record is null){MessageBox.Show("Sélectionnez une demande.");return;}
        if(record.Status!="Pending"){MessageBox.Show("Cette demande est déjà traitée.");return;}
        using var confirm=new DecisionEditor(record,approve);if(confirm.ShowDialog(this)!=DialogResult.OK)return;
        try{_service.Decide(_token,record.Id,approve,confirm.Reason);MessageBox.Show(approve?"Correction approuvée.":"Demande rejetée.");RefreshList();}
        catch(UnauthorizedAccessException){MessageBox.Show("Seul l'administrateur peut décider.");}
        catch(ArgumentOutOfRangeException){MessageBox.Show("La correction dépasserait le solde du contrat. Aucune modification effectuée.");}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(InvalidOperationException e){MessageBox.Show(e.Message);}catch(Exception){MessageBox.Show("Décision non enregistrée.");}
    }
    private sealed class Row(ApprovalRecord r)
    {
        [System.ComponentModel.Browsable(false)]public ApprovalRecord Record{get;}=r;
        public long Numéro=>Record.Id;public string Type=>Record.Kind switch {"PaymentCorrection"=>"Paiement","ExpenseCorrection"=>"Dépense",_=>"Remise"};public string Contrat=>Record.ContractId is { } id ? ContractRules.ShortReference(id) : "—";
        public long? Paiement=>Record.Kind=="PaymentCorrection" ? Record.TargetId : null;
        public string DemandéPar=>Record.RequestedBy;public string DemandéLe=>WorkspaceLayout.LocalDateTime(Record.RequestedAt);public string Statut=>Record.Status switch {"Pending"=>"En attente","Approved"=>"Approuvée","Rejected"=>"Rejetée",_=>Record.Status};public string DécidéPar=>Record.DecidedBy??"";public string MotifDécision=>Record.DecisionReason??"";
    }
}
internal sealed class RequestDetails : StyledForm
{
    public RequestDetails(ApprovalRecord r)
    {
        Text=$"Demande n° {r.Id}";Size=new(650,650);StartPosition=FormStartPosition.CenterParent;
        var sheet=new DetailSheet();
        Controls.Add(sheet);
        var fields=new Dictionary<string,string>{{"ContractId","Contrat"},{"OldAmount","Ancien montant FCFA"},{"OldDate","Ancienne date"},{"OldMethod","Ancien mode"},{"OldReference","Ancienne référence"},{"OldNotes","Ancienne observation"},{"Amount","Nouveau montant FCFA"},{"Date","Nouvelle date"},{"Method","Nouveau mode"},{"Reference","Nouvelle référence"},{"Notes","Nouvelle observation"}};
        using var doc=JsonDocument.Parse(r.ProposedData);
        sheet.AddSection("Demande",("Type",r.Kind switch {"PaymentCorrection"=>"Correction de paiement","ExpenseCorrection"=>"Correction de dépense",_=>"Correction de remise"}),
            ("Contrat",r.ContractId is {} id ? ContractRules.ShortReference(id) : null),("Demandé par",r.RequestedBy),
            ("Date",WorkspaceLayout.LocalDateTime(r.RequestedAt)),("Motif",r.Reason));
        var previous=new List<(string,string?)>();
        var proposed=new List<(string,string?)>();
        if(r.Kind=="PaymentCorrection") previous.Add(("Paiement",$"N° {r.TargetId}"));
        foreach(var prop in doc.RootElement.EnumerateObject())
        {
            if(prop.Name=="ContractId") continue;
            var target=prop.Name.StartsWith("Old",StringComparison.Ordinal) || prop.Name=="Original" ? previous : proposed;
            if(prop.Value.ValueKind==JsonValueKind.Object)
            {
                foreach(var item in prop.Value.EnumerateObject())
                    target.Add((fields.GetValueOrDefault(item.Name,item.Name),item.Value.ToString()));
            }
            else
            {
                string value=prop.Name is "Amount" or "OldAmount" && prop.Value.TryGetInt64(out var amount)
                    ? WorkspaceLayout.Money(amount) : prop.Value.ToString();
                target.Add((fields.GetValueOrDefault(prop.Name,prop.Name),value));
            }
        }
        if(previous.Count>0)sheet.AddSection("Valeurs enregistrées",previous.ToArray());
        if(proposed.Count>0)sheet.AddSection("Modification demandée",proposed.ToArray());
        sheet.AddSection("Décision",("Statut",r.Status switch {"Pending"=>"En attente","Approved"=>"Approuvée","Rejected"=>"Rejetée",_=>r.Status}),
            ("Décidé par",r.DecidedBy),("Date",WorkspaceLayout.LocalDateTime(r.DecidedAt)),("Motif",r.DecisionReason));
    }
}
internal sealed class DecisionEditor : StyledForm
{
    private readonly TextBox _reason=new(){Width=420};public string Reason=>_reason.Text;
    public DecisionEditor(ApprovalRecord record,bool approve)
    {
        Text=approve?"Approuver la correction":"Rejeter la demande";Size=new(530,250);StartPosition=FormStartPosition.CenterParent;
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,AutoScroll=true,WrapContents=false,Padding=new(20)};Controls.Add(panel);
        panel.Controls.Add(new Label{Text=$"Demande n° {record.Id} — {(approve?"appliquer la correction":"rejeter sans modification")}",AutoSize=true});
        panel.Controls.Add(new Label{Text=approve?"Motif de décision (facultatif)":"Motif du rejet (obligatoire)",AutoSize=true});panel.Controls.Add(_reason);
        var details=new Button{Text="Voir les détails",AutoSize=true};details.Click+=(_,_)=>{using var view=new RequestDetails(record);view.ShowDialog(this);};panel.Controls.Add(details);
        var save=new Button{Text=approve?"Confirmer l'approbation":"Confirmer le rejet",AutoSize=true};save.Click+=(_,_)=>{if((!approve&&string.IsNullOrWhiteSpace(_reason.Text))||_reason.Text.Trim().Length>2000){MessageBox.Show("Le motif est obligatoire pour un rejet et limité à 2000 caractères.");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,save);
    }
}
internal sealed class PaymentCorrectionEditor : StyledForm
{
    private readonly TextBox _amount=new(),_method=new(),_reference=new(),_notes=new(),_reason=new();private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};
    public long Amount=>long.Parse(_amount.Text);public DateOnly Date=>DateOnly.FromDateTime(_date.Value);public string Method=>_method.Text;public string Reference=>_reference.Text;public string Notes=>_notes.Text;public string Reason=>_reason.Text;
    public PaymentCorrectionEditor(PaymentHistoryItem payment)
    {
        Text="Demander une correction de paiement";Size=new(480,570);StartPosition=FormStartPosition.CenterParent;
        var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(24)};Controls.Add(p);
        void Field(string label,Control c)=>WorkspaceLayout.Field(p,label,c);
        p.Controls.Add(WorkspaceLayout.Section($"Paiement enregistré · {WorkspaceLayout.Money(payment.Amount)} · {payment.Date:dd/MM/yyyy}"));
        _amount.Text=payment.Amount.ToString();_date.Value=payment.Date.ToDateTime(TimeOnly.MinValue);_method.Text=payment.Method;_reference.Text=payment.TransactionReference;_notes.Text=payment.Notes;
        Field("Montant corrigé FCFA *",_amount);Field("Date corrigée *",_date);Field("Mode *",_method);Field("Référence",_reference);Field("Observation",_notes);p.Controls.Add(WorkspaceLayout.Section("Justification"));Field("Motif de la demande *",_reason);
        var send=new Button{Text="Envoyer la demande",AutoSize=true};send.Click+=(_,_)=>{if(!long.TryParse(_amount.Text,out var n)||n<=0||string.IsNullOrWhiteSpace(_method.Text)||string.IsNullOrWhiteSpace(_reason.Text)){MessageBox.Show("Renseignez un montant positif, le mode et le motif.");return;}if(_method.Text.Trim().Length>200||_reference.Text.Length>200||_notes.Text.Length>2000||_reason.Text.Trim().Length>2000){MessageBox.Show("Mode et référence : 200 caractères maximum ; observation et motif : 2000 maximum.");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,send);
    }
}
internal sealed class DeliveryCorrectionEditor : StyledForm
{
    private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};private readonly TextBox _notes=new(),_reason=new();
    public DateOnly Date=>DateOnly.FromDateTime(_date.Value);public string Notes=>_notes.Text;public string Reason=>_reason.Text;
    public DeliveryCorrectionEditor(DateOnly oldDate,string? oldNotes,DateOnly contractDate,int months)
    {
        Text="Demander une correction de remise";Size=new(470,350);StartPosition=FormStartPosition.CenterParent;_date.Value=oldDate.ToDateTime(TimeOnly.MinValue);_notes.Text=oldNotes;
        var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,AutoScroll=true,WrapContents=false,Padding=new(20)};Controls.Add(p);
        p.Controls.Add(WorkspaceLayout.Section($"Remise enregistrée le {oldDate:dd/MM/yyyy}"));
        p.Controls.Add(new Label{Text="Nouvelle date de remise",AutoSize=true});p.Controls.Add(_date);p.Controls.Add(new Label{Text="Nouvelle observation",AutoSize=true});p.Controls.Add(_notes);p.Controls.Add(new Label{Text="Motif de la demande *",AutoSize=true});p.Controls.Add(_reason);
        var send=new Button{Text="Envoyer la demande",AutoSize=true};send.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_reason.Text)||_reason.Text.Trim().Length>2000||_notes.Text.Length>4000){MessageBox.Show("Motif obligatoire (2000 caractères maximum) ; observation : 4000 caractères maximum.");return;}try{AllianceCapital.Application.Contracts.ContractService.ValidateDeliveryDate(Date,contractDate,months);}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,send);
    }
}
