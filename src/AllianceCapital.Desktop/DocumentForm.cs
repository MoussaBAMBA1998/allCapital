using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class DocumentForm:StyledForm
{
    private readonly DocumentService _service;private readonly ClientService _clients;private readonly MotorcycleService _bikes;private readonly ContractService _contracts;private readonly string _token;
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly TextBox _search=new(){Width=220,PlaceholderText="Nom, référence, châssis…"};
    public DocumentForm(DocumentService service,ClientService clients,MotorcycleService bikes,ContractService contracts,string token)
    {
        _service=service;_clients=clients;_bikes=bikes;_contracts=contracts;_token=token;Text="Documents";
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};var add=new Button{Text="Nouveau document"};var view=new Button{Text="Aperçu et détails"};var status=new Button{Text="Modifier le statut"};var find=new Button{Text="Rechercher"};
        var handovers = new Button { Text="Plaques et récépissé" };
        handovers.Click += (_, _) =>
        {
            try
            {
                using var form = new DocumentHandoversForm(_service,_token,_contracts.Search(_token,""));
                form.ShowDialog(this);
            }
            catch (Exception) { MessageBox.Show("Impossible d’ouvrir le suivi des remises."); }
        };
        bar.Controls.AddRange([handovers,add,view,status,_search,find]);Controls.Add(_grid);Controls.Add(bar);add.Click+=(_,_)=>Import();view.Click+=(_,_)=>Preview();status.Click+=(_,_)=>UpdateStatus();find.Click+=(_,_)=>RefreshList();_search.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;RefreshList();}};_grid.CellDoubleClick+=(_,_)=>Preview();Shown+=(_,_)=>RefreshList();
    }
    private sealed class Row(DocumentRecord r)
    {
        [System.ComponentModel.Browsable(false)]public DocumentRecord Record{get;}=r;
        public long Numéro=>Record.Id;public string Document=>Record.Name;public string Fichier=>Record.FileName;public string Association=>Record.Association;public string Statut=>Record.HandedOver?"Remis":"Non remis";public string DateRemise=>Record.HandedOverDate?.ToString("dd/MM/yyyy")??"—";public string Observation=>Record.Notes??"";
    }
    private DocumentRecord? Selected()=> (_grid.CurrentRow?.DataBoundItem as Row)?.Record;
    private void RefreshList(){try{_grid.DataSource=_service.List(_token,_search.Text).Select(x=>new Row(x)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les documents. Vérifiez l'accès aux données.");}}
    private void Import()
    {
        try
        {
            using var open=new OpenFileDialog{Title="Sélectionner un document",Filter="Documents autorisés|*.pdf;*.jpg;*.jpeg;*.png",CheckFileExists=true,Multiselect=false};if(open.ShowDialog(this)!=DialogResult.OK)return;
            using var file=new FileStream(open.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);DocumentService.ValidateContentLength(file.Length);var data=new byte[(int)file.Length];file.ReadExactly(data);
            using var editor=new DocumentEditor(Path.GetFileName(open.FileName),_clients.Search(_token,""),_bikes.Search(_token,""),_contracts.Search(_token,""));if(editor.ShowDialog(this)!=DialogResult.OK)return;
            _service.Import(_token,editor.Input,data);MessageBox.Show("Document enregistré dans le dossier privé.","Alliance Capital",MessageBoxButtons.OK,MessageBoxIcon.Information);RefreshList();
        }
        catch(UnauthorizedAccessException){MessageBox.Show("Accès refusé ou session expirée.");}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");}catch(InvalidDataException e){MessageBox.Show(e.Message,"Fichier invalide");}catch(Exception){MessageBox.Show("Import impossible. Vérifiez le fichier et l'association ; aucune modification n'a été confirmée.");}
    }
    private void Preview()
    {
        var row=Selected();if(row is null){MessageBox.Show("Sélectionnez un document.");return;}
        try{using var form=new DocumentPreviewForm(_service,_token,row);form.ShowDialog(this);}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");}catch(FileNotFoundException){MessageBox.Show("Le fichier associé est introuvable. L'enregistrement est conservé.");}catch(InvalidDataException){MessageBox.Show("Le fichier associé est invalide ou a été modifié.");}catch(Exception){MessageBox.Show("Impossible de consulter ce document.");}
    }
    private void UpdateStatus()
    {
        var row=Selected();if(row is null){MessageBox.Show("Sélectionnez un document.");return;}using var editor=new DocumentStatusEditor(row);if(editor.ShowDialog(this)!=DialogResult.OK)return;
        try{_service.UpdateStatus(_token,row.Id,editor.HandedOver,editor.HandedOverDate,editor.Notes);RefreshList();MessageBox.Show("Statut enregistré.");}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");}catch(Exception){MessageBox.Show("Statut non enregistré.");}
    }
}
internal sealed class DocumentEditor:StyledForm
{
    private sealed record Option(long Id,string Label){public override string ToString()=>Label;}
    private readonly string _fileName;private readonly TextBox _name=new(),_notes=new();private readonly ComboBox _kind=new(){DropDownStyle=ComboBoxStyle.DropDownList},_association=new(){DropDownStyle=ComboBoxStyle.DropDownList};private readonly CheckBox _handed=new(){Text="Document remis",AutoSize=true};private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short,ShowCheckBox=true};
    private readonly IReadOnlyList<ClientRecord> _clients;private readonly IReadOnlyList<MotorcycleRecord> _bikes;private readonly IReadOnlyList<ContractRecord> _contracts;
    public DocumentInput Input{get;private set;}=null!;
    public DocumentEditor(string fileName,IReadOnlyList<ClientRecord> clients,IReadOnlyList<MotorcycleRecord> bikes,IReadOnlyList<ContractRecord> contracts)
    {
        _fileName=fileName;_clients=clients;_bikes=bikes;_contracts=contracts;Text="Importer un document";Size=new(560,650);StartPosition=FormStartPosition.CenterParent;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new Padding(24)};Controls.Add(panel);
        void Field(string label,Control control){panel.Controls.Add(new Label{Text=label,AutoSize=true});control.Width=440;panel.Controls.Add(control);}
        panel.Controls.Add(new Label{Text="Enregistrer une pièce",AutoSize=true,Font=new Font("Segoe UI",15,FontStyle.Bold)});panel.Controls.Add(new Label{Text=$"Fichier : {fileName}",AutoSize=true,MaximumSize=new Size(460,0)});
        _association.DropDown+=(_,_)=>
        {
            int width=_association.Items.Cast<object>().Select(item=>TextRenderer.MeasureText(item.ToString(),_association.Font).Width+45).DefaultIfEmpty(_association.Width).Max();
            _association.DropDownWidth=Math.Max(_association.Width,Math.Min(width,Screen.FromControl(_association).WorkingArea.Width-40));
        };
        _kind.Items.AddRange(["Client","Moto","Contrat"]);_kind.SelectedIndexChanged+=(_,_)=>LoadAssociations();_kind.SelectedIndex=0;
        Field("Nom du document *",_name);Field("Type d'association *",_kind);Field("Enregistrement associé *",_association);panel.Controls.Add(_handed);Field("Date de remise (facultative)",_date);_date.Checked=false;Field("Observation",_notes);
        var save=new Button{Text="Enregistrer le document",AutoSize=true};UiTheme.AddBottomAction(this,save);save.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_name.Text)||_association.SelectedItem is not Option option||(!_handed.Checked&&_date.Checked)){MessageBox.Show("Indiquez le nom et l'association. La date suppose un document remis.");return;}try{Input=DocumentService.ValidateMetadata(new(_name.Text,_fileName,_kind.SelectedIndex==0?option.Id:null,_kind.SelectedIndex==1?option.Id:null,_kind.SelectedIndex==2?option.Id:null,_handed.Checked,_date.Checked?DateOnly.FromDateTime(_date.Value):null,_notes.Text));}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Close();};
    }
    private void LoadAssociations()
    {
        _association.Items.Clear();if(_kind.SelectedIndex==0)foreach(var x in _clients)_association.Items.Add(new Option(x.Id,x.DisplayName));
        if(_kind.SelectedIndex==1)foreach(var x in _bikes)_association.Items.Add(new Option(x.Id,$"{x.Details.Brand} {x.Details.Model} — {x.Details.Chassis}"));
        if(_kind.SelectedIndex==2)foreach(var x in _contracts)_association.Items.Add(new Option(x.Id,$"{x.Reference} — {x.ClientName}"));
        if(_association.Items.Count>0)_association.SelectedIndex=0;
    }
}
internal sealed class DocumentStatusEditor:StyledForm
{
    private readonly CheckBox _status=new(){Text="Document remis",AutoSize=true};private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short,ShowCheckBox=true};private readonly TextBox _notes=new(){Width=400};
    public bool HandedOver=>_status.Checked;public DateOnly? HandedOverDate=>_date.Checked?DateOnly.FromDateTime(_date.Value):null;public string Notes=>_notes.Text;
    public DocumentStatusEditor(DocumentRecord r)
    {
        Text="Statut du document";Size=new(500,320);StartPosition=FormStartPosition.CenterParent;var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,Padding=new(24)};Controls.Add(p);p.Controls.Add(new Label{Text=r.Name,AutoSize=true,Font=new Font("Segoe UI",13,FontStyle.Bold)});_status.Checked=r.HandedOver;p.Controls.Add(_status);p.Controls.Add(new Label{Text="Date de remise (facultative)",AutoSize=true});p.Controls.Add(_date);_date.Checked=r.HandedOverDate is not null;if(r.HandedOverDate is not null)_date.Value=r.HandedOverDate.Value.ToDateTime(TimeOnly.MinValue);p.Controls.Add(new Label{Text="Observation",AutoSize=true});_notes.Text=r.Notes;p.Controls.Add(_notes);var save=new Button{Text="Enregistrer le statut",AutoSize=true};p.Controls.Add(save);save.Click+=(_,_)=>{if(!_status.Checked&&_date.Checked){MessageBox.Show("La date suppose un document remis.");return;}if(_notes.Text.Length>2000){MessageBox.Show("Observation : 2000 caractères maximum.");return;}DialogResult=DialogResult.OK;Close();};
    }
}
internal sealed class DocumentPreviewForm:StyledForm
{
    private readonly DocumentService _service;private readonly string _token;private readonly DocumentRecord _record;private readonly PictureBox _picture=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White};private readonly Label _pages=new(){AutoSize=true};private int _page;
    public DocumentPreviewForm(DocumentService service,string token,DocumentRecord record)
    {
        _service=service;_token=token;_record=record;Text="Aperçu du document";Size=new(1000,750);MinimumSize=new(650,500);StartPosition=FormStartPosition.CenterParent;
        var info=new Label{Dock=DockStyle.Top,Height=82,Padding=new(16),Text=$"{record.Name}  ·  {record.FileName}\n{record.Association}  ·  {(record.HandedOver?"Remis":"Non remis")}  ·  {record.SizeBytes:N0} octets",BackColor=Color.White};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=64};var previous=new Button{Text="Page précédente"};var next=new Button{Text="Page suivante"};bar.Controls.AddRange([previous,_pages,next]);Controls.Add(_picture);Controls.Add(info);Controls.Add(bar);
        previous.Click+=(_,_)=>Change(_page-1);next.Click+=(_,_)=>Change(_page+1);LoadPage(0);
    }
    private void Change(int page){if(page<0)return;try{LoadPage(page);}catch(ArgumentOutOfRangeException){}catch(Exception){MessageBox.Show("Impossible d'afficher cette page.");}}
    private void LoadPage(int page){var result=_service.Preview(_token,_record.Id,page);using var stream=new MemoryStream(result.Png);using var source=Image.FromStream(stream);var old=_picture.Image;_picture.Image=new Bitmap(source);old?.Dispose();_page=page;_pages.Text=$"Page {page+1} / {result.Pages}";}
    protected override void Dispose(bool disposing){if(disposing)_picture.Image?.Dispose();base.Dispose(disposing);}
}
