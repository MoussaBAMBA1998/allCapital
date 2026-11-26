using System.Globalization;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

/// <summary>Presentation only: the existing services remain the source of every displayed value.</summary>
internal sealed class DashboardView : Form
{
    private readonly DashboardService _service;private readonly ReminderService _reminders;private readonly string _token;
    private readonly Panel _viewport=new(){Dock=DockStyle.Fill,AutoScroll=true,BackColor=UiTheme.Page};
    private readonly Panel _canvas=new(){BackColor=UiTheme.Page};
    private readonly FlowLayoutPanel _cards=new(){WrapContents=true,BackColor=UiTheme.Page};
    private readonly KpiCard[] _metrics=[new("Clients",1),new("Motos disponibles",2),new("Contrats actifs",3),new("Contrats soldés",7),new("Reste à encaisser",8)];
    private readonly Label _reminderSummary=new(){Dock=DockStyle.Top,Height=40,ForeColor=UiTheme.Secondary,Padding=new Padding(20,8,20,0),Font=UiTheme.Body};
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,AutoGenerateColumns=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly Panel _reminderPanel=new(){BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle};
    private readonly Label _empty=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=UiTheme.Secondary,BackColor=Color.White,Text="Chargement des rappels…",Font=UiTheme.Body};
    private bool _reflowing;
    public DashboardView(DashboardService service,ReminderService reminders,string token,Action openReminders)
    {
        _service=service;_reminders=reminders;_token=token;BackColor=UiTheme.Page;Font=UiTheme.Body;
        Controls.Add(_viewport);_viewport.Controls.Add(_canvas);_canvas.Controls.Add(_cards);_canvas.Controls.Add(_reminderPanel);
        foreach(var card in _metrics){card.Height=142;_cards.Controls.Add(card);}
        var header=new Panel{Dock=DockStyle.Top,Height=64,Padding=new Padding(20,12,20,4),BackColor=Color.White};
        var title=new Label{Text="Rappels à traiter",Dock=DockStyle.Fill,Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=UiTheme.Text,TextAlign=ContentAlignment.MiddleLeft};
        var open=new Button{Text="Voir tous les rappels",Dock=DockStyle.Right,Width=180,AccessibleName="Voir tous les rappels"};UiTheme.StyleButton(open);open.AutoSize=false;open.Click+=(_,_)=>openReminders();
        header.Controls.Add(title);header.Controls.Add(open);
        _grid.EnableHeadersVisualStyles=false;_grid.ColumnHeadersDefaultCellStyle.BackColor=UiTheme.Subtle;_grid.ColumnHeadersDefaultCellStyle.ForeColor=UiTheme.Secondary;_grid.ColumnHeadersDefaultCellStyle.Font=UiTheme.Semibold;
        _grid.ColumnHeadersHeight=38;_grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;_grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
        _grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;_grid.GridColor=UiTheme.Border;_grid.RowTemplate.Height=40;
        _grid.DefaultCellStyle.SelectionBackColor=ColorTranslator.FromHtml("#EAF0F7");_grid.DefaultCellStyle.SelectionForeColor=UiTheme.Text;_grid.DefaultCellStyle.ForeColor=UiTheme.Text;
        _grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Client",HeaderText="Client",DataPropertyName="Client",FillWeight=30,MinimumWidth=120});
        _grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Contrat",HeaderText="Contrat",DataPropertyName="Contrat",FillWeight=30,MinimumWidth=125});
        _grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Prévu",HeaderText="Prévu le",DataPropertyName="Prévu",FillWeight=20,MinimumWidth=95});
        _grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Échéance",HeaderText="Échéance",DataPropertyName="Échéance",FillWeight=20,MinimumWidth=95});
        var gridArea=new Panel{Dock=DockStyle.Fill,Padding=new Padding(20,0,20,16),BackColor=Color.White};gridArea.Controls.Add(_grid);gridArea.Controls.Add(_empty);
        _reminderPanel.Controls.Add(gridArea);_reminderPanel.Controls.Add(_reminderSummary);_reminderPanel.Controls.Add(header);
        _viewport.Resize+=(_,_)=>Reflow();Shown+=(_,_)=>{LoadSummary();Reflow();};
    }
    private void LoadSummary()
    {
        try
        {
            var s=_service.GetSummary(_token);var pending=_reminders.List(_token).Where(r=>r.HandledAt is null).OrderBy(r=>r.ScheduledDate).ThenBy(r=>r.Id).ToList();
            var fr=CultureInfo.GetCultureInfo("fr-FR");
            _metrics[0].SetValue(s.Clients.ToString("N0",fr));_metrics[1].SetValue(s.AvailableMotorcycles.ToString("N0",fr));
            _metrics[2].SetValue(s.ActiveContracts.ToString("N0",fr));_metrics[3].SetValue(s.PaidContracts.ToString("N0",fr));
            _metrics[4].SetValue(s.RemainingAmount.ToString("N0",fr)+" FCFA");
            int overdue=pending.Count(r=>r.DueDate<DateOnly.FromDateTime(DateTime.Today));
            _reminderSummary.Text=$"{pending.Count:N0} à traiter  •  {overdue:N0} pour des contrats en retard";
            _grid.DataSource=pending.Take(4).Select(r=>new {r.Client,Contrat=r.ContractReference,Prévu=r.ScheduledDate.ToString("dd/MM/yyyy"),Échéance=r.DueDate.ToString("dd/MM/yyyy")}).ToList();
            _empty.Text="Aucun rappel à traiter pour le moment.";_empty.Visible=pending.Count==0;_grid.Visible=pending.Count>0;
        }
        catch(UnauthorizedAccessException){_reminderSummary.Text="Session expirée. Déconnectez-vous puis reconnectez-vous.";_empty.Text="Les données ne sont pas disponibles.";_empty.Visible=true;_grid.Visible=false;}
        catch(Exception){_reminderSummary.Text="Impossible de charger les indicateurs. Rouvrez le tableau de bord pour réessayer.";_empty.Text="Les données ne sont pas disponibles.";_empty.Visible=true;_grid.Visible=false;}
    }
    private void Reflow()
    {
        if(_reflowing||_viewport.ClientSize.Width<=0)return;_reflowing=true;
        try
        {
            const int gap=16, cardHeight=142, reminderHeight=310;
            int minCard=_metrics.Max(c=>c.RequiredWidth);int available=Math.Max(1,_viewport.ClientSize.Width-4);
            int columns=Math.Min(5,Math.Max(1,(available+gap)/(minCard+gap)));
            if(columns==4)columns=3; // avoid an isolated fifth card
            int width=Math.Max(available,columns*minCard+(columns-1)*gap);
            int cardWidth=(width-(columns-1)*gap)/columns;int rows=(5+columns-1)/columns;
            _canvas.Size=new Size(width,rows*(cardHeight+gap)+24+reminderHeight);
            _cards.SetBounds(0,0,width,rows*(cardHeight+gap));
            for(int i=0;i<_metrics.Length;i++)
            {
                _metrics[i].Width=cardWidth;_metrics[i].Height=cardHeight;
                _metrics[i].Margin=new Padding(0,0,(i%columns==columns-1)?0:gap,gap);
            }
            _reminderPanel.SetBounds(0,rows*(cardHeight+gap)+8,width,reminderHeight);
        }
        finally{_reflowing=false;}
    }
}
