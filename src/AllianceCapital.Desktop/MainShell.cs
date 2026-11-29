using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Security;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class MainShell : Form
{
    private readonly ClientService _clients;private readonly MotorcycleService _bikes;private readonly ContractService _contracts;
    private readonly PaymentService _payments;private readonly ApprovalService _approvals;private readonly string _token;
    private readonly SessionService _sessions;
    private readonly DashboardAnalytics _dashboard; private readonly ReminderService _reminders;private readonly RegistrationService _registrations;
    private readonly Panel _content=new(){Dock=DockStyle.Fill,Padding=new Padding(24,8,24,24),BackColor=UiTheme.Page};
    private readonly Label _title=new(){AutoSize=true,Font=UiTheme.Heading,ForeColor=UiTheme.Text};
    private readonly Label _subtitle=new(){AutoSize=true,Font=UiTheme.Body,ForeColor=UiTheme.Secondary};
    private readonly List<NavButton> _nav=[];private Form? _current;
    public MainShell(ClientService clients,MotorcycleService bikes,ContractService contracts,PaymentService payments,ApprovalService approvals,ReminderService reminders,RegistrationService registrations,SessionService sessions,string token,DashboardAnalytics dashboard)
    {
        _clients=clients;_bikes=bikes;_contracts=contracts;_payments=payments;_approvals=approvals;_reminders=reminders;_registrations=registrations;_sessions=sessions;_token=token;
        _dashboard=dashboard;
        Text="Alliance Capital";StartPosition=FormStartPosition.CenterParent;Size=new Size(1366,768);MinimumSize=new Size(640,440);WindowState=FormWindowState.Maximized;
#if ALLIANCE_DEMO
        Text = "Alliance Capital — TEST";
#endif
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=UiTheme.Body;BackColor=UiTheme.Page;
        var sidebar=new Panel{Dock=DockStyle.Left,Width=270,BackColor=UiTheme.Navy,AutoScroll=true};
        var brand=new TableLayoutPanel{Dock=DockStyle.Top,Height=96,BackColor=UiTheme.NavyDark,Padding=new Padding(20,20,12,16),ColumnCount=1,RowCount=2};
        brand.RowStyles.Add(new RowStyle(SizeType.AutoSize));brand.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var name=new Label{Text="Alliance Capital",ForeColor=Color.White,Font=new Font("Segoe UI",14,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,0,0,4)};
        var label=new Label{Text="GESTION COMMERCIALE",ForeColor=Color.FromArgb(205,220,235),Font=new Font("Segoe UI",8.5f),AutoSize=true,Margin=Padding.Empty};
        SignatureSurface.AccentRule(brand,bottom:true);
        brand.Controls.Add(name);brand.Controls.Add(label);
        var navPanel=new Panel{Dock=DockStyle.Top,Height=288,BackColor=UiTheme.Navy};
        var entries=new (string title,int icon,string subtitle,Func<Form> create)[]
        {
            ("Tableau de bord",0,"Vue d’ensemble de l’activité",CreateDashboard),
            ("Clients",1,"Clients et témoins",()=>new ClientForm(_clients,_bikes,_contracts,_payments,_approvals,_registrations,_token,_sessions.IsAdministrator(_token),true)),
            ("Motos / Stock",2,"Consultez et gérez les motos",()=>new StockForm(_bikes,_contracts,_token)),
            ("Contrats",3,"Ventes, remises et paiements",()=>new ContractForm(_contracts,_clients,_bikes,_payments,_approvals,_registrations,_token,_sessions.IsAdministrator(_token))),
            ("Rappels",6,"Échéances et historique",()=>new ReminderForm(_reminders,_token)),
            ("Demandes",4,"Corrections et décisions",()=>new ApprovalForm(_approvals,_token,canDecide:_sessions.IsAdministrator(_token))),
        };
        foreach(var entry in entries.Reverse())
        {
            var button=new NavButton(entry.title,entry.icon);navPanel.Controls.Add(button);_nav.Add(button);
            button.Click+=(_,_)=>Navigate(button,entry.title,entry.subtitle,entry.create);
        }
        var logout=new Button{Dock=DockStyle.Bottom,Height=52,Text="Déconnexion",TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(22,0,0,0),BackColor=UiTheme.NavyDark,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        logout.FlatAppearance.BorderSize=0;logout.Click+=(_,_)=>Close();
        var password=new Button{Dock=DockStyle.Bottom,Height=52,Text="Changer le mot de passe",TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(22,0,0,0),BackColor=UiTheme.NavyDark,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        password.FlatAppearance.BorderSize=0;password.Click+=(_,_)=>{using var dialog=new PasswordChangeForm(_sessions,_token);if(dialog.ShowDialog(this)==DialogResult.OK)Close();};
        sidebar.Controls.Add(password);sidebar.Controls.Add(logout);
        if(_sessions.RequireDaily(_token).Role==Role.Administrator)
        {
            var reset=new Button{Dock=DockStyle.Bottom,Height=52,Text="Réinitialiser le compte standard",TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(22,0,0,0),BackColor=UiTheme.NavyDark,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
            reset.FlatAppearance.BorderSize=0;reset.Click+=(_,_)=>{using var dialog=new PasswordResetForm(_sessions,_token);dialog.ShowDialog(this);};sidebar.Controls.Add(reset);
        }
        sidebar.Controls.Add(navPanel);sidebar.Controls.Add(brand);
        void FitSidebar()
        {
            var actions=sidebar.Controls.OfType<Button>().ToList();
            sidebar.Width=Math.Max(LogicalToDeviceUnits(200),actions.Max(b=>
                TextRenderer.MeasureText(b.Text,b.Font).Width+b.Padding.Horizontal+LogicalToDeviceUnits(24)));
            sidebar.AutoScrollMinSize=new Size(0,brand.Height+navPanel.Height+actions.Sum(b=>b.Height));
        }
        Shown+=(_,_)=>FitSidebar();
        DpiChanged+=(_,_)=>BeginInvoke(FitSidebar);
        var header=new Panel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(24,10,16,8),BackColor=UiTheme.WarmWhite};
        var headerLayout=new FlowLayoutPanel{Dock=DockStyle.Top,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true};
        headerLayout.Controls.Add(_title);headerLayout.Controls.Add(_subtitle);header.Controls.Add(headerLayout);
        var body=new Panel{Dock=DockStyle.Fill,BackColor=UiTheme.Page};body.Controls.Add(_content);body.Controls.Add(header);
        Controls.Add(body);Controls.Add(sidebar);
        Shown+=(_,_)=>{var first=_nav.Single(b=>b.Text=="Tableau de bord");Navigate(first,"Tableau de bord","Vue d’ensemble de l’activité",CreateDashboard);};
    }
    private DashboardView CreateDashboard() => new(_dashboard,_reminders,_token,OpenReminders,
        (ids,registration)=>OpenDialog(new ContractForm(_contracts,_clients,_bikes,_payments,_approvals,_registrations,_token,_sessions.IsAdministrator(_token),ids,registration)),
        ids=>OpenDialog(new StockForm(_bikes,_contracts,_token,ids)),
        ()=>OpenDialog(new ApprovalForm(_approvals,_token,true,_sessions.IsAdministrator(_token))),
        sale=>ContractScheduleForm.ShowFor(this,_payments,_token,sale),
        ()=>_nav.Single(b=>b.Text=="Clients").PerformClick());

    private void OpenDialog(Form form)
    {
        using(form) form.ShowDialog(this);
    }
    private void OpenReminders()
    {
        var button=_nav.Single(b=>b.Text=="Rappels");
        Navigate(button,"Rappels","Échéances et historique",()=>new ReminderForm(_reminders,_token));
    }
    private void Navigate(NavButton button,string title,string subtitle,Func<Form> create)
    {
        try
        {
            var next=create();next.TopLevel=false;next.FormBorderStyle=FormBorderStyle.None;next.MinimumSize=Size.Empty;next.MaximumSize=Size.Empty;next.Dock=DockStyle.Fill;
            _content.SuspendLayout();_current?.Close();_current?.Dispose();_content.Controls.Clear();_current=next;
            _title.Text=title;_subtitle.Text=subtitle;
            foreach(var item in _nav){item.Selected=item==button;item.BackColor=item.Selected?Color.FromArgb(54,91,132):UiTheme.Navy;item.Font=item.Selected?UiTheme.Semibold:UiTheme.Body;item.Invalidate();}
            _content.Controls.Add(next);next.Show();_content.ResumeLayout();
        }
        catch(UnauthorizedAccessException){_content.ResumeLayout();MessageBox.Show("Session expirée. Reconnectez-vous.");Close();}
        catch(Exception){_content.ResumeLayout();MessageBox.Show("Impossible d’ouvrir cet écran. Veuillez réessayer.","Alliance Capital",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
}

