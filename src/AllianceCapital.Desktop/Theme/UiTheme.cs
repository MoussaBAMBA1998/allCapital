using System.Drawing.Drawing2D;

namespace AllianceCapital.Desktop.Theme;

internal static class UiTheme
{
    public static readonly Color Navy=ColorTranslator.FromHtml("#183962"), NavyDark=ColorTranslator.FromHtml("#102A47"),
        Page=ColorTranslator.FromHtml("#F5F7FA"), Card=Color.White, Subtle=ColorTranslator.FromHtml("#F0F3F7"),
        Border=ColorTranslator.FromHtml("#E2E8F0"), Text=ColorTranslator.FromHtml("#172B3A"), Secondary=ColorTranslator.FromHtml("#617286"),
        Success=ColorTranslator.FromHtml("#16845B"), Warning=ColorTranslator.FromHtml("#B7791F"), Danger=ColorTranslator.FromHtml("#C83B45");
    public static readonly Color Orange=ColorTranslator.FromHtml("#E58A2B"), OrangeDark=ColorTranslator.FromHtml("#984C10"),
        OrangeLight=ColorTranslator.FromHtml("#FFF1DF"), OrangeHover=ColorTranslator.FromHtml("#F0A44F"),
        WarmWhite=ColorTranslator.FromHtml("#FFFCF7");
    public static readonly Font Body=new("Segoe UI",10f), Semibold=new("Segoe UI",10f,FontStyle.Bold), Subheading=new("Segoe UI",13f,FontStyle.Bold), Heading=new("Segoe UI",18f,FontStyle.Bold);

    public static void Apply(Form form)
    {
        form.Font=Body;form.BackColor=Page;form.ForeColor=Text;
        StyleControls(form);
    }
    private static void StyleControls(Control parent)
    {
        foreach(Control c in parent.Controls)
        {
            if(c is DetailSheet) continue;
            if(c is DataGridView grid) { StyleGrid(grid); continue; }
            else if(c is Button b) StyleButton(b);
            else if(c is TextBox tb){tb.BorderStyle=BorderStyle.FixedSingle;tb.BackColor=Card;tb.ForeColor=Text;tb.Margin=new Padding(0,4,8,8);
                if(parent is TableLayoutPanel && !tb.Multiline)tb.Dock=DockStyle.Top;
                tb.Enter+=(_,_)=>tb.BackColor=OrangeLight;tb.Leave+=(_,_)=>tb.BackColor=Card;}
            else if(c is ComboBox cb){cb.FlatStyle=FlatStyle.Flat;cb.BackColor=WarmWhite;cb.ForeColor=Navy;cb.Enter+=(_,_)=>cb.BackColor=OrangeLight;cb.Leave+=(_,_)=>cb.BackColor=WarmWhite;cb.Margin=new Padding(0,4,8,8);}
            else if(c is Label label && label.Font.Size<16 && label.BackColor!=Subtle && label.Font.Style==FontStyle.Regular && label.ForeColor==SystemColors.ControlText){label.ForeColor=Text;label.Margin=new Padding(0,8,8,4);}
            else if(c is FlowLayoutPanel flow && flow.Dock==DockStyle.Top && flow.FlowDirection==FlowDirection.LeftToRight)
            {if(flow.BackColor!=Navy)flow.BackColor=Card;flow.Padding=new Padding(16,8,16,8);flow.AutoSize=true;flow.AutoSizeMode=AutoSizeMode.GrowAndShrink;flow.WrapContents=true;}
            else if(c is FlowLayoutPanel flowPanel && !flowPanel.AutoSize){flowPanel.AutoScroll=true;}
            else if(c is TableLayoutPanel table && table.Dock==DockStyle.Fill){table.BackColor=Card;table.AutoScroll=true;}
            StyleControls(c);
        }
    }
    // A persistent action strip prevents primary actions from disappearing below a scrolling form.
    public static void AddBottomAction(Form form, Button action)
    {
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft,
            WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            MinimumSize=new Size(0,64),Padding=new Padding(20,8,20,8)};
        bar.Controls.Add(action);form.Controls.Add(bar);form.AcceptButton=action;
    }
    public static void StyleButton(Button b)
    {
        var primary=b.Text.StartsWith("Nouveau",StringComparison.OrdinalIgnoreCase)||b.Text.StartsWith("Nouvelle",StringComparison.OrdinalIgnoreCase)||
            b.Text.StartsWith("Créer",StringComparison.OrdinalIgnoreCase)||b.Text.StartsWith("Enregistrer",StringComparison.OrdinalIgnoreCase)||
            b.Text.StartsWith("Envoyer",StringComparison.OrdinalIgnoreCase)||b.Text.StartsWith("Se connecter",StringComparison.OrdinalIgnoreCase)||
            b.Text.StartsWith("Confirmer l'approbation",StringComparison.OrdinalIgnoreCase);
        var danger=b.Text.StartsWith("Annuler le contrat",StringComparison.OrdinalIgnoreCase)||b.Text.StartsWith("Confirmer le rejet",StringComparison.OrdinalIgnoreCase);
        bool signature=b.Text is "Se connecter" or "Enregistrer le paiement";
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary||danger?0:1;b.FlatAppearance.BorderColor=Border;
        b.BackColor=signature?Orange:danger?Danger:primary?Navy:Card;b.ForeColor=signature?NavyDark:primary||danger?Color.White:Navy;
        b.FlatAppearance.MouseDownBackColor=signature?OrangeLight:primary?Navy:Subtle;
        b.FlatAppearance.MouseOverBackColor=signature?OrangeHover:danger?Color.FromArgb(165,43,52):primary?NavyDark:WarmWhite;
        b.Paint-=SignatureSurface.ButtonFocus; b.Paint+=SignatureSurface.ButtonFocus;
        b.Font=Semibold;b.AutoSize=true;b.MinimumSize=new Size(0,38);b.Padding=new Padding(12,4,12,4);b.Margin=new Padding(0,2,8,2);b.UseVisualStyleBackColor=false;
    }
    private static void StyleGrid(DataGridView grid)
    {
        grid.BorderStyle=BorderStyle.None;grid.BackgroundColor=Card;grid.EnableHeadersVisualStyles=false;grid.RowHeadersVisible=false;
        grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.ColumnHeadersDefaultCellStyle.BackColor=Subtle;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Subtle;grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=Navy;
        grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(250,251,253);
        grid.ColumnHeadersDefaultCellStyle.ForeColor=Navy;grid.ColumnHeadersDefaultCellStyle.Font=Semibold;
        grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.DefaultCellStyle.BackColor=Card;grid.DefaultCellStyle.ForeColor=Text;grid.DefaultCellStyle.SelectionBackColor=OrangeLight;grid.DefaultCellStyle.SelectionForeColor=Text;
        grid.DefaultCellStyle.Padding=new Padding(8,2,8,2);grid.RowTemplate.Height=Math.Max(grid.Font.Height+8,grid.LogicalToDeviceUnits(42));grid.GridColor=Border;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        void FormatColumns()
        {
            foreach(DataGridViewColumn col in grid.Columns)
            {
                if(col.ValueType==typeof(DateOnly)) col.DefaultCellStyle.Format="dd/MM/yyyy";
                col.HeaderText=col.Name switch
                {
                    "PrixRéférence"=>"Prix de référence","ResteFCFA"=>"Reste dû","PrévuLe"=>"Rappel prévu",
                    "TraitéLe"=>"Traité le","TraitéPar"=>"Traité par","DemandéLe"=>"Demandé le","DemandéPar"=>"Demandé par",
                    "DécidéPar"=>"Décidé par","MotifDécision"=>"Motif de décision","Téléphone2"=>"Téléphone secondaire",_=>col.HeaderText
                };
                if(col.ValueType!=typeof(long) && col.ValueType!=typeof(int) && col.ValueType!=typeof(decimal))continue;
                col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
                col.DefaultCellStyle.FormatProvider=System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                bool financial=col.Name.StartsWith("Montant") || col.Name.StartsWith("Prix") || col.Name.StartsWith("Reste") || col.Name=="Versé";
                col.DefaultCellStyle.Format=financial?"#,0' FCFA'":"0";
                if(financial) col.AutoSizeMode=DataGridViewAutoSizeColumnMode.AllCells;
            }
        }
        FormatColumns();
        grid.DataBindingComplete+=(_,_)=>FormatColumns();
        grid.CellToolTipTextNeeded+=(_,e)=>
        {
            if (e.RowIndex>=0 && e.ColumnIndex>=0)
                e.ToolTipText=grid.Rows[e.RowIndex].Cells[e.ColumnIndex].FormattedValue?.ToString() ?? "";
        };
        grid.CellFormatting+=(_,e)=>
        {
            if(e.RowIndex<0||e.ColumnIndex<0||!string.Equals(grid.Columns[e.ColumnIndex].Name,"Statut",StringComparison.OrdinalIgnoreCase)||e.Value is not string status)return;
            if(status is "Soldé" or "Soldée" or "Payée d’avance" or "Traité" or "Disponible" or "Valide" or "Approuvée") { e.CellStyle!.BackColor=Color.FromArgb(232,245,239); e.CellStyle.ForeColor=Success; e.CellStyle.Font=Semibold; }
            else if(status.StartsWith("En retard") || status is "Annulé" or "Rejetée" or "Annulée") { e.CellStyle!.BackColor=Color.FromArgb(252,235,237);e.CellStyle.ForeColor=Danger; e.CellStyle.Font=Semibold; }
            else if(status is "Échéance à venir" or "Échéance aujourd’hui" or "À venir" or "Partiellement payée" or "En attente" or "Vendue, remise en attente") { e.CellStyle!.BackColor=Color.FromArgb(255,245,223);e.CellStyle.ForeColor=Navy; e.CellStyle.Font=Semibold; }
        };
        grid.CellPainting+=SignatureSurface.StatusCell;
        grid.Paint+=SignatureSurface.EmptyGrid;
    }
}

/// <summary>Applies shared tokens to existing views without moving their event handlers or business logic.</summary>
internal class StyledForm : Form
{
    public StyledForm()
    {
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
    }

    protected override void OnShown(EventArgs e)
    {
        UiTheme.Apply(this);
        if(TopLevel && Controls.OfType<TableLayoutPanel>().FirstOrDefault(panel=>
            panel.Dock==DockStyle.Fill && panel.AutoScroll && panel.ColumnCount==1) is {} fields)
        {
            // Keep the original scroll container, field order and fixed action strip.
            void FitFields()
            {
                int inset=Math.Max(fields.LogicalToDeviceUnits(16),
                    (fields.ClientSize.Width-fields.LogicalToDeviceUnits(720))/2);
                var padding=new Padding(inset,fields.Padding.Top,inset,fields.Padding.Bottom);
                if(fields.Padding!=padding)fields.Padding=padding;
            }
            fields.ClientSizeChanged+=(_,_)=>FitFields();
            FitFields();
        }
        if (TopLevel && WindowState == FormWindowState.Normal)
        {
            var area = Screen.FromControl(Owner ?? this).WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width,area.Width),Math.Min(MinimumSize.Height,area.Height));
            Size = new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
            Location = new Point(Math.Clamp(Left,area.Left,area.Right-Width),Math.Clamp(Top,area.Top,area.Bottom-Height));
        }
        base.OnShown(e);
    }
}

internal sealed class NavButton : Button
{
    private readonly int _icon;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    [System.ComponentModel.Browsable(false)]
    internal bool Selected {get;set;}
    public NavButton(string text,int icon)
    {
        _icon=icon;Text=text;AccessibleName=text;Height=48;Dock=DockStyle.Top;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        TextAlign=ContentAlignment.MiddleLeft;Padding=new Padding(48,0,12,0);Font=UiTheme.Body;ForeColor=Color.White;BackColor=UiTheme.Navy;UseVisualStyleBackColor=false;
        FlatAppearance.MouseOverBackColor=UiTheme.NavyDark;Cursor=Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        if(Selected){using var indicator=new SolidBrush(UiTheme.Orange);e.Graphics.FillRectangle(indicator,0,6,3,Height-12);}
        UiIcons.Draw(e.Graphics,_icon,new Rectangle(20,(Height-20)/2,20,20),Selected?UiTheme.Orange:Color.FromArgb(232,242,252));
        if(Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(6,4,Width-12,Height-8),ForeColor,BackColor);
    }
}
