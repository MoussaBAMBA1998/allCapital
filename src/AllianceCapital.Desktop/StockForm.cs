using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Stock;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Desktop;

internal sealed class StockForm : StyledForm
{
    private readonly MotorcycleService _service; private readonly string _token;
    private readonly TextBox _search=new(){Width=200};
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AllowUserToAddRows=false,BackgroundColor=Color.White};
    private readonly IReadOnlySet<long>? _ids;
    public StockForm(MotorcycleService service,string token,IReadOnlySet<long>? ids=null)
    {
        _ids=ids;_service=service;_token=token;Text="Motos et stock — développement";Size=new(1000,650);StartPosition=FormStartPosition.CenterParent;Font=new("Segoe UI",10);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new(8),WrapContents=true};
        var find=new Button{Text="Rechercher",AutoSize=true};var add=new Button{Text="Nouvelle moto",AutoSize=true};var edit=new Button{Text="Modifier",AutoSize=true};
        bar.Controls.AddRange([_search,find,add,edit]);Controls.Add(_grid);Controls.Add(bar);
        find.Click+=(_,_)=>RefreshList();add.Click+=(_,_)=>Edit(null);edit.Click+=(_,_)=>{if(_grid.CurrentRow?.DataBoundItem is Row r)Edit(r.Record);else MessageBox.Show("Sélectionnez une moto.");};Shown+=(_,_)=>RefreshList();
    }
    private void RefreshList(){try{_grid.DataSource=_service.Search(_token,_search.Text).Where(r=>_ids?.Contains(r.Id)??true).Select(r=>new Row(r)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger le stock.");}}
    private void Edit(MotorcycleRecord? record)
    {
        using var editor=new MotorcycleEditor(record?.Details);
        while(editor.ShowDialog(this)==DialogResult.OK)
        {
            try{if(record is null)_service.Create(_token,editor.Value);else _service.Update(_token,record.Id,editor.Value);RefreshList();return;}
            catch(SqliteException){MessageBox.Show("Enregistrement impossible. Vérifiez notamment l'unicité du numéro de châssis.");}
            catch(ArgumentException e){MessageBox.Show(e.Message);}
            catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();return;}
            catch(Exception){MessageBox.Show("Impossible d'enregistrer la moto.");return;}
        }
    }
    private sealed class Row(MotorcycleRecord record)
    {
        [System.ComponentModel.Browsable(false)] public MotorcycleRecord Record {get;}=record;
        public long Id=>Record.Id;public string Marque=>Record.Details.Brand;public string Modèle=>Record.Details.Model;public string Châssis=>Record.Details.Chassis;
        public long PrixRéférence=>Record.Details.ReferencePrice; public string Statut=>Record.Status switch {"Available"=>"Disponible","Reserved"=>"Réservée","SoldAwaitingDelivery"=>"Vendue, remise en attente","Delivered"=>"Remise",_=>Record.Status};
    }
}
internal sealed class MotorcycleEditor : StyledForm
{
    private readonly TextBox _brand=new(),_model=new(),_chassis=new(),_price=new(),_notes=new();private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};
    public MotorcycleInput Value=>new(_brand.Text,_model.Text,_chassis.Text,long.Parse(_price.Text),DateOnly.FromDateTime(_date.Value),_notes.Text);
    public MotorcycleEditor(MotorcycleInput? input)
    {
        Text="Fiche moto";Size=new(500,550);StartPosition=FormStartPosition.CenterParent;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(24)};Controls.Add(panel);
        void Field(string label,Control control){panel.Controls.Add(new Label{Text=label,AutoSize=true,Margin=new(0,8,0,3)});control.Width=350;panel.Controls.Add(control);}
        Field("Marque *",_brand);Field("Modèle *",_model);Field("Numéro de châssis *",_chassis);Field("Prix de référence FCFA *",_price);Field("Date d'entrée *",_date);Field("Observation",_notes);
        if(input is not null){_brand.Text=input.Brand;_model.Text=input.Model;_chassis.Text=input.Chassis;_price.Text=input.ReferencePrice.ToString();_date.Value=input.StockDate.ToDateTime(TimeOnly.MinValue);_notes.Text=input.Notes;}
        var save=new Button{Text="Enregistrer",AutoSize=true,Margin=new(0,16,0,0)};save.Click+=(_,_)=>{if(string.IsNullOrWhiteSpace(_brand.Text)||string.IsNullOrWhiteSpace(_model.Text)||string.IsNullOrWhiteSpace(_chassis.Text)||!long.TryParse(_price.Text,out var n)||n<=0){MessageBox.Show("Renseignez les champs obligatoires et un prix entier positif.");return;}try{_ = MotorcycleService.Validate(Value);}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Hide();};UiTheme.AddBottomAction(this,save);
    }
}
