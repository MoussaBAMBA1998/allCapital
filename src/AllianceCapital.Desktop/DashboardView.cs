using System.Globalization;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class DashboardView : Form
{
    private static readonly CultureInfo Fr=CultureInfo.GetCultureInfo("fr-FR");
    private static readonly Color Blue=Color.FromArgb(52,120,184);
    private readonly Panel _scroll=new(){Dock=DockStyle.Fill,AutoScroll=true,BackColor=UiTheme.Page};
    private readonly FlowLayoutPanel _selector=new(){Dock=DockStyle.Top,AutoSize=true,WrapContents=true,BackColor=UiTheme.Page};
    private readonly ComboBox _mode=Choice("Type de période"),_month=Choice("Mois");
    private readonly NumericUpDown _year=new(){Minimum=2,Maximum=9999,AccessibleName="Année",Width=88};
    private readonly List<(Control[] Items,int MinWidth,int Height)> _sections=[];
    private readonly DashboardAnalytics _analytics;
    private readonly ReminderService _reminders;
    private readonly string _token;
    private readonly Action _showReminders,_approvals,_clients;
    private readonly Action<HashSet<long>,bool> _contracts;
    private readonly Action<HashSet<long>> _stock;
    private readonly Action<ContractRecord> _openContract;
    private readonly Button _urgent=new(){Text="Actions prioritaires ↓"};
    private Control? _alertHeading;
    private bool _layingOut,_ready;
    private DateOnly? _reminderDate;
    private static ComboBox Choice(string name)=>new(){DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=name};
    private static string Money(decimal n)=>n.ToString("N0",Fr)+" FCFA";
    private static string Change(decimal? n)=>n is null?"Comparaison indisponible":n.Value.ToString("+0.#;-0.#;0",Fr)+" % sur la période précédente comparable";

    public DashboardView(DashboardAnalytics analytics,ReminderService reminders,string token,Action showReminders,
        Action<HashSet<long>,bool> contracts,Action<HashSet<long>> stock,Action approvals,Action<ContractRecord> openContract,Action clients)
    {
        _analytics=analytics; _reminders=reminders; _token=token; _showReminders=showReminders;
        _contracts=contracts; _stock=stock; _approvals=approvals; _openContract=openContract; _clients=clients;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        Font=UiTheme.Body;BackColor=UiTheme.Page;
        Controls.Add(_scroll);Controls.Add(_selector);
        _mode.FlatStyle=FlatStyle.Flat; _mode.BackColor=UiTheme.OrangeLight; _mode.ForeColor=UiTheme.NavyDark;
        _mode.Items.AddRange(["Vue mensuelle","Vue annuelle"]); _mode.SelectedIndex=0; _mode.Width=156;
        _month.Items.AddRange(Fr.DateTimeFormat.MonthNames.Take(12).Cast<object>().ToArray());
        _month.SelectedIndex=DateTime.Today.Month-1; _year.Value=DateTime.Today.Year;
        UiTheme.StyleButton(_urgent);
        _urgent.Click+=(_,_)=>{if(_alertHeading!=null)_scroll.ScrollControlIntoView(_alertHeading);};
        var reload=new Button{Text="Actualiser"};UiTheme.StyleButton(reload);reload.Click+=(_,_)=>Reload(refreshReminders:true);
        _selector.Controls.AddRange([_mode,_month,_year,_urgent,reload]);
        _mode.SelectedIndexChanged+=(_,_)=>{_month.Visible=_mode.SelectedIndex==0;Reload();};
        _month.SelectedIndexChanged+=(_,_)=>Reload(); _year.ValueChanged+=(_,_)=>Reload();
        _scroll.SizeChanged+=(_,_)=>LayoutSections();
        Shown+=(_,_)=>{_ready=true;Reload();};
    }
    private void Reload(bool refreshReminders=false)
    {
        if(!_ready || IsDisposed)return;
        _scroll.SuspendLayout();
        try
        {
            _sections.Clear();_alertHeading=null; _urgent.Text="Actions prioritaires ↓";
            foreach(var control in _scroll.Controls.Cast<Control>().ToArray())control.Dispose();
            var period=new ReportingPeriod((int)_year.Value,_mode.SelectedIndex==0?_month.SelectedIndex+1:null);
            var today=DateOnly.FromDateTime(DateTime.Today);
            if(refreshReminders || _reminderDate!=today)
            {
                _reminders.List(_token);
                _reminderDate=today;
            }
            var report=_analytics.Load(_token,period,today);
            Render(report);
        }
        catch(UnauthorizedAccessException){Heading("Session expirée. Reconnectez-vous.");}
        catch(Exception){Heading("Chargement impossible. Cliquez sur Actualiser pour réessayer.");}
        finally{_scroll.ResumeLayout();LayoutSections();}
    }
    private void Section(Control[] items,int minWidth,int height)
    {
        _sections.Add((items,minWidth,height)); _scroll.Controls.AddRange(items);
    }
    private Control Heading(string text)
    {
        var label=new Label{Text=text,Font=UiTheme.Semibold,ForeColor=UiTheme.Navy,TextAlign=ContentAlignment.BottomLeft};
        Section([label],int.MaxValue,32);return label;
    }
    private void LayoutSections()
    {
        if(_layingOut || _scroll.ClientSize.Width<=0)return;
        _layingOut=true;
        try
        {
            int gap=LogicalToDeviceUnits(8),width=Math.Max(1,_scroll.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-gap);
            int y=gap,offset=_scroll.AutoScrollPosition.Y;
            foreach(var (items,min,height) in _sections)
            {
                int required=min==int.MaxValue?width:LogicalToDeviceUnits(min);
                if(items[0] is KpiCard)required=Math.Max(required,items.Cast<KpiCard>().Max(c=>c.ValueWidth));
                int columns=Math.Max(1,Math.Min(items.Length,(width+gap)/(required+gap)));
                int w=(width-(columns-1)*gap)/columns,h=LogicalToDeviceUnits(height);
                if(items[0] is KpiCard) h=Math.Max(h,items.Max(c=>c.GetPreferredSize(new Size(w,0)).Height));
                if(items.Length==1 && items[0] is Label title)
                    h=Math.Max(h,title.GetPreferredSize(new Size(width,0)).Height+gap);
                for(int i=0;i<items.Length;i++)items[i].SetBounds((i%columns)*(w+gap),y+offset+i/columns*(h+gap),w,h);
                y+=(items.Length+columns-1)/columns*(h+gap);
            }
            _scroll.AutoScrollMinSize=new Size(0,y);
        }
        finally{_layingOut=false;}
    }

    private void Render(DashboardReport r)
    {
        _urgent.Text=$"Priorités du jour · {r.Priority.Count} contrat{(r.Priority.Count>1?"s":"")} en retard ↓";
        _urgent.ForeColor=r.Priority.Count>0 ? UiTheme.Danger : UiTheme.Navy;
        string period=r.Period.Start.ToString(r.Period.Month is null?"yyyy":"MMMM yyyy",Fr);
        var active=r.Active.ToList();
        var settled=r.Settled.ToList();
        var available=r.Available.ToList();
        var assigned=r.Assigned.ToList();
        void Contracts(IEnumerable<ContractRecord> sales,bool registration=false)=>_contracts(sales.Select(c=>c.Id).ToHashSet(),registration);
        void Positions(IEnumerable<ContractPosition> rows,bool registration=false)=>Contracts(rows.Select(p=>p.Sale),registration);
        void Bikes(IEnumerable<DashboardBike> rows)=>_stock(rows.Select(b=>b.Id).ToHashSet());
        void Payments(IEnumerable<DashboardPayment> payments)=>ShowRows("Encaissements",payments.Select(p=>new
            { Date=p.Date.ToString("dd/MM/yyyy"), Contrat=AllianceCapital.Domain.Contracts.ContractRules.ShortReference(p.ContractId),
              Référence=p.Reference, Montant=Money(p.Amount), Mode=p.Method }).ToList());
        void Dues(string title,IEnumerable<DueBalance> dues)=>ShowRows(title,dues.Select(d=>new
            { Contrat=d.Sale.ShortReference,Client=d.Sale.ClientName,Échéance=d.Due.ToString("dd/MM/yyyy"),Prévu=Money(d.Amount),Impayé=Money(d.Unpaid) }).ToList());
        Heading("Performance financière · "+period);
        Section([
            Tile("Encaissements du jour",Money(r.TodayCash),8,"Aujourd’hui",()=>Payments(r.TodayPayments)),
            Tile("Encaissements de la période",Money(r.Cash),8,Change(r.CashChange),()=>Payments(r.PeriodPayments)),
            Tile("Reste total à encaisser",Money(r.Remaining),3,"Solde actuel des contrats",()=>Positions(active)),
            Tile("Montants échus impayés",Money(r.Overdue),6,"Situation actuelle",()=>Positions(r.Priority),UiTheme.Danger),
            Tile("Taux de recouvrement des échéances",r.Rate is {} rate ? rate.ToString("0.#",Fr)+" %" : "—",7,r.Rate.HasValue?"Échéances de la période au "+r.Cutoff.ToString("dd/MM/yyyy"):"Aucune échéance exigible",()=>Dues("Échéances de la période",r.PeriodDues)),
            Tile("Valeur des nouveaux contrats",Money(r.ContractValue),3,Change(r.ValueChange),()=>Contracts(r.NewContracts))
        ],235,132);
        Heading("Activité commerciale et stock");
        Section([
            Tile("Clients",r.Data.Clients.Count(c=>!c.Archived).ToString(),1,"Actuellement non archivés",_clients),
            Tile("Nouveaux clients",r.NewClients.Count.ToString(),1,r.Data.Clients.Any(c=>c.Created==null)?"Période · créations datées uniquement":"Sur la période",
                ()=>ShowRows("Nouveaux clients · "+period,r.NewClients.Select(c=>new{Client=c.Name,Référence=$"CLI-{c.Id:D4}",Téléphone=c.Phone,
                    Création=c.Created?.ToString("dd/MM/yyyy"),Statut=c.Archived?"Archivé":"Actif"}).ToList())),
            Tile("Nouveaux contrats",r.NewContracts.Count.ToString(),3,"Sur la période",()=>Contracts(r.NewContracts)),
            Tile("Contrats actifs",active.Count.ToString(),3,"Actuellement",()=>Positions(active)),
            Tile("Contrats soldés",settled.Count.ToString(),7,"Actuellement",()=>Positions(settled),UiTheme.Success),
            Tile("Contrats en retard",r.Priority.Count.ToString(),6,"Actuellement",()=>Positions(r.Priority),UiTheme.Danger),
            Tile("Motos disponibles",available.Count.ToString(),2,"Stock actuel",()=>Bikes(available)),
            Tile("Motos sous contrat actif",assigned.Count.ToString(),2,"Stock actuel",()=>Bikes(assigned))
        ],200,108);
        Heading("Évolution sur la période · "+period);
        ChartPoint[] Series(decimal[] values)=>values.Select((v,i)=>
        {
            var date=r.Period.Month==null?r.Period.Start.AddMonths(i):r.Period.Start.AddDays(i);
            return new ChartPoint(date.ToString(r.Period.Month==null?"MMMM yyyy":"d MMMM",Fr),date.ToString(r.Period.Month==null?"MMM":"%d",Fr),v,Blue);
        }).ToArray();
        Section([
            Chart("Évolution des encaissements",ChartKind.Bars,Series(r.CashSeries),"FCFA",i=>Payments(r.PeriodPayments.Where(p=>r.Period.Bucket(p.Date)==i))),
            Chart("Évolution de l’activité commerciale",ChartKind.Line,Series(r.ContractSeries),"contrats",i=>Contracts(r.NewContracts.Where(c=>r.Period.Bucket(c.ContractDate)==i)))
        ],360,225);
        Heading("Situation actuelle");
        var categories=new[]{settled,r.WithoutDelay.ToList(),r.Priority};
        var status=new[]{"Soldés","Actifs sans retard","Actifs en retard"};
        Color[] colors=[UiTheme.Success,Blue,UiTheme.Danger];
        var stockGroups=r.Data.Bikes.GroupBy(r.InventoryCategory).OrderBy(g=>g.Key).ToList();
        Color StockColor(string category)=>category switch
        {
            "Sous contrat actif"=>Blue,"Disponibles"=>UiTheme.Success,"Réservées"=>UiTheme.Navy,
            "En attente de remise"=>UiTheme.Warning,_=>UiTheme.Secondary
        };
        string[] ages=["1 à 7 jours","8 à 30 jours","31 à 60 jours","Plus de 60 jours"];
        Section([
            Chart("Situation des contrats",ChartKind.Ring,categories.Select((g,i)=>new ChartPoint(status[i],status[i],g.Count,colors[i])).ToArray(),"contrats",i=>Positions(categories[i])),
            Chart("Situation du stock",ChartKind.Ring,stockGroups.Select((g,i)=>new ChartPoint(g.Key,g.Key,g.Count(),StockColor(g.Key))).ToArray(),"motos",i=>Bikes(stockGroups[i])),
            Chart("Ancienneté des impayés · jours",ChartKind.Bars,r.Aging.Select((v,i)=>new ChartPoint(ages[i],new[]{"1–7","8–30","31–60","> 60"}[i],v,UiTheme.Danger)).ToArray(),"FCFA",
                i=>Dues(ages[i],r.Priority.SelectMany(p=>p.Late).Where(d=>d.AgeGroup(r.Today)==i)))
        ],320,235);
        _alertHeading=Heading("Actions prioritaires — Aujourd’hui");
        var plates=r.PendingPlates.ToList();
        var receipts=r.PendingReceipts.ToList();
        var alerts=new List<Control>{
            Tile("Contrats en retard",r.Priority.Count.ToString(),6,"Ouvrir les contrats",()=>Positions(r.Priority),UiTheme.Danger),
            Tile("Échéances des 7 prochains jours",r.Upcoming.Count.ToString(),6,"Consulter les échéances",()=>Dues("Échéances à venir",r.Upcoming.OrderBy(i=>i.Due)),UiTheme.Warning),
            Tile("Rappels non traités",r.Data.PendingReminders.ToString(),6,"Ouvrir les rappels",_showReminders),
            Tile("Plaques en attente",plates.Count.ToString(),3,"Contrats avec une plaque à remettre",()=>Positions(plates,true)),
            Tile("Récépissés en attente",receipts.Count.ToString(),3,"Contrats avec récépissé à remettre",()=>Positions(receipts,true))};
        alerts.Add(Tile("Corrections en attente",r.Data.PendingCorrections.ToString(),4,"Consulter les demandes",_approvals,UiTheme.Warning));
        Section(alerts.ToArray(),210,120);
        Heading("Contrats nécessitant une attention particulière");
        if(r.Priority.Count==0){Heading("Aucun contrat en retard.");return;}
        var grid=Grid();
        grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
        grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        string[] headers=["Client","Réf. client","Contrat","Téléphone","Échéance impayée","Retard (jours)","Échu impayé","Reste à payer"];
        foreach(var h in headers)grid.Columns.Add(h,h);
        grid.Columns.Add(new DataGridViewButtonColumn{HeaderText="Action",Text="Ouvrir",UseColumnTextForButtonValue=true});
        foreach(var p in r.Priority)
            grid.Rows.Add(p.Sale.ClientName,$"CLI-{p.Sale.ClientId:D4}",p.Sale.ShortReference,p.Contract.Phone,p.Late[0].Due.ToString("dd/MM/yyyy"),
                p.Late[0].Age(r.Today),Money(p.Overdue),Money(p.Remaining));
        for(int i=0;i<grid.Rows.Count;i++)grid.Rows[i].Tag=r.Priority[i].Sale;
        grid.CellContentClick+=(_,e)=>{if(e.RowIndex>=0 && e.ColumnIndex==headers.Length)OpenDetail(()=>_openContract((ContractRecord)grid.Rows[e.RowIndex].Tag!));};
        // In a narrow viewport keep the contact, dates, amounts and action on the same row.
        var summary=new DataGridViewTextBoxColumn{HeaderText="Client et suivi du contrat",Visible=false};
        grid.Columns.Add(summary);
        foreach(DataGridViewRow row in grid.Rows)
        {
            row.Cells[summary.Index].Value=$"{row.Cells[0].Value} · {row.Cells[1].Value} · {row.Cells[3].Value}\n"+
                $"{row.Cells[2].Value} · échéance du {row.Cells[4].Value} · {row.Cells[5].Value} j de retard\n"+
                $"Échu {row.Cells[6].Value} · reste {row.Cells[7].Value}";
        }
        grid.SizeChanged+=(_,_)=>
        {
            bool compact=grid.ClientSize.Width<LogicalToDeviceUnits(980);
            for(int i=0;i<headers.Length;i++)grid.Columns[i].Visible=!compact;
            summary.Visible=compact;
            if(compact){summary.DisplayIndex=0;summary.AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;}
        };
        Section([grid],int.MaxValue,Math.Min(330,100+r.Priority.Count*58));
    }

    private Control Tile(string title,string value,int icon,string note,Action open,Color? accent=null)
    {
        var card=new KpiCard(title,icon);
        card.SetValue(value,note,accent??UiTheme.Navy);
        card.TabStop=true;card.AccessibleRole=AccessibleRole.PushButton;card.AccessibleName=$"{title} · {value} · {note}";
        card.Cursor=Cursors.Hand;
        card.Click+=(_,_)=>OpenDetail(open);
        return card;
    }
    private void OpenDetail(Action open)
    {
        try
        {
            _analytics.RequireAccess(_token);
            open();
        }
        catch(UnauthorizedAccessException){MessageBox.Show("Session expirée. Reconnectez-vous.");}
        finally{if(!IsDisposed && Visible)Reload(refreshReminders:true);}
    }

    private DashboardChart Chart(string title,ChartKind kind,ChartPoint[] points,string unit,Action<int> open)
        =>new(title,kind,points,unit,i=>OpenDetail(()=>open(i)));

    private static DataGridView Grid()
    {
        var grid=new DataGridView{ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,
            SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,
            ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize,BackgroundColor=Color.White,
            BorderStyle=BorderStyle.None,GridColor=UiTheme.Border,EnableHeadersVisualStyles=false};
        grid.ColumnHeadersDefaultCellStyle.BackColor=UiTheme.Subtle;grid.ColumnHeadersDefaultCellStyle.ForeColor=UiTheme.Navy;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=UiTheme.Subtle;grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=UiTheme.Navy;
        grid.DefaultCellStyle.SelectionBackColor=UiTheme.Subtle;grid.DefaultCellStyle.SelectionForeColor=UiTheme.Text;
        return grid;
    }
    private void ShowRows<T>(string title,List<T> rows)
    {
        using var dialog=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,Size=new(850,470),Font=UiTheme.Body};
        var grid=Grid();grid.Dock=DockStyle.Fill;grid.DataSource=rows;dialog.Controls.Add(grid);
        if(rows.Count==0)dialog.Controls.Add(new Label{Text="Aucun résultat pour cette sélection.",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter});
        dialog.Controls[dialog.Controls.Count-1].BringToFront();dialog.ShowDialog(this);
    }
}
