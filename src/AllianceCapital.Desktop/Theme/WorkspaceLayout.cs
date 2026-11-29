using System.Globalization;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Domain.Contracts;

namespace AllianceCapital.Desktop.Theme;

internal static class WorkspaceLayout
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    internal static string Money(decimal value) => value.ToString("N0", French) + " FCFA";

    internal static string LocalDateTime(string? value) =>
        DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var date)
            ? date.ToLocalTime().ToString("dd/MM/yyyy HH:mm",French) : value ?? "—";

    internal static Label Section(string title)
    {
        var heading=new Label
        {
            Text=title, AutoSize=true, Font=UiTheme.Subheading, ForeColor=UiTheme.Navy,
            BackColor=UiTheme.WarmWhite, Padding=new(14,6,10,6), Dock=DockStyle.Top,
            Margin=new(0,10,0,6), UseMnemonic=false
        };
        SignatureSurface.AccentRule(heading);
        return heading;
    }

    internal static void Field(TableLayoutPanel panel, string label, Control input)
    {
        input.AccessibleName = label;
        input.Dock = DockStyle.Top;
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new(0, 8, 0, 3) });
        panel.Controls.Add(input);
    }

    // Keep short financial facts together; allow a second row when text or DPI requires it.
    internal static Control ContractSummary(ContractRecord contract)
    {
        var facts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = UiTheme.Subtle, Padding = new(8) };
        void Fact(string label, long value, bool prominent = false)
        {
            var cell = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = prominent ? UiTheme.Navy : UiTheme.Card,
                Padding = new(10, 5, 10, 5), Margin = new(4) };
            SignatureSurface.CardBorder(cell);
            cell.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = prominent ? Color.White : UiTheme.Secondary });
            cell.Controls.Add(new Label { Text = Money(value), AutoSize = true,
                ForeColor = prominent ? UiTheme.OrangeLight : UiTheme.Navy, Font = prominent ? UiTheme.Subheading : UiTheme.Semibold });
            facts.Controls.Add(cell);
        }
        Fact("Prix contractuel",contract.Price);
        Fact("Déjà versé",contract.Paid);
        Fact("Reste à payer",contract.Remaining,true);
        return facts;
    }

    internal static string ContractType(ContractRecord record) => record.Kind switch
    {
        ContractKind.Credit => "Crédit", ContractKind.Installment => "Tempérament", _ => "Historique"
    };

    internal static void Search(TextBox input, Button submit, string hint)
    {
        input.PlaceholderText = hint; input.AccessibleName = hint;
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true; submit.PerformClick();
        };
    }

    internal static Control Selection(DataGridView grid, Func<string?> description, params Button[] actions)
    {
        var label = new Label { Dock = DockStyle.Bottom, AutoSize = true, BackColor = UiTheme.Subtle,
            ForeColor = UiTheme.Navy, Font = UiTheme.Semibold, Padding = new(12, 7, 12, 7), UseMnemonic = false };
        void Update()
        {
            label.MaximumSize = new Size(Math.Max(1, grid.ClientSize.Width), 0);
            label.Text = description() ?? "Aucune sélection";
        }
        grid.SelectionChanged += (_, _) => Update();
        grid.DataBindingComplete += (_, _) => Update();
        grid.SizeChanged += (_, _) => Update();
        Update();
        var footer = new TableLayoutPanel { Dock=DockStyle.Bottom, AutoSize=true, ColumnCount=1, BackColor=UiTheme.Card };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        label.Dock=DockStyle.Top;
        footer.Controls.Add(label);
        if(actions.Length>0)
        {
            var tools=new FlowLayoutPanel { Dock=DockStyle.Top, AutoSize=true, WrapContents=true, BackColor=UiTheme.Card };
            tools.Controls.AddRange(actions);
            footer.Controls.Add(tools);
            // Keep the record and its actions together on a wide window; stack them on a laptop.
            void Arrange()
            {
                int width=footer.ClientSize.Width;
                int actionsWidth=actions.Where(b=>b.Visible).Sum(b=>b.GetPreferredSize(Size.Empty).Width+b.Margin.Horizontal)
                    + tools.Padding.Horizontal;
                bool beside=width-actionsWidth>=footer.LogicalToDeviceUnits(340);
                int columns=beside ? 2 : 1;
                if(footer.ColumnCount!=columns)
                {
                    footer.SuspendLayout();
                    if(!beside) footer.SetCellPosition(tools,new TableLayoutPanelCellPosition(0,1));
                    footer.ColumnCount=columns;
                    footer.ColumnStyles.Clear();
                    footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                    if(beside)
                    {
                        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                        footer.SetCellPosition(tools,new TableLayoutPanelCellPosition(1,0));
                    }
                    footer.ResumeLayout();
                }
                label.MaximumSize=new(Math.Max(1,beside?width-actionsWidth:width),0);
            }
            footer.SizeChanged+=(_,_)=>Arrange();
            footer.VisibleChanged+=(_,_)=>Arrange();
            grid.SelectionChanged+=(_,_)=>Arrange();
        }
        return footer;
    }

    internal static bool Confirm(Form owner,string title,string message,string action)
    {
        using var dialog=new StyledForm { Text=title,Size=new(490,270),StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false };
        var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(16) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.Controls.Add(Section(title));
        body.Controls.Add(new Label { Text=message,AutoSize=true,Dock=DockStyle.Top,UseMnemonic=false });
        var bar=new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,Padding=new(12) };
        var confirm=new Button { Text=action,DialogResult=DialogResult.OK };
        var back=new Button { Text="Revenir",DialogResult=DialogResult.Cancel };
        bar.Controls.AddRange([confirm,back]);dialog.Controls.Add(body);dialog.Controls.Add(bar);
        dialog.CancelButton=back;dialog.AcceptButton=back;dialog.Shown+=(_,_)=>back.Focus();
        return dialog.ShowDialog(owner)==DialogResult.OK;
    }

    internal static TabControl Tabs()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Multiline = true,
            DrawMode = TabDrawMode.OwnerDrawFixed, Padding = new Point(12,7) };
        tabs.DrawItem += (_, e) =>
        {
            var selected = tabs.SelectedIndex == e.Index;
            var area = e.Bounds;
            using var background = new SolidBrush(selected ? UiTheme.OrangeLight : UiTheme.Card);
            e.Graphics.FillRectangle(background, area);
            if(selected)
            {
                using var accent=new SolidBrush(UiTheme.OrangeDark);
                int line=tabs.LogicalToDeviceUnits(3);
                e.Graphics.FillRectangle(accent,area.Left,area.Bottom-line,area.Width,line);
            }
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, area,
                selected ? UiTheme.NavyDark : UiTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (tabs.Focused && selected) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(area,-3,-3),UiTheme.NavyDark,UiTheme.OrangeLight);
        };
        return tabs;
    }
}

// A scrollable detail page. Each fact has selectable text and grows with its content.
internal sealed class DetailSheet : Panel
{
    private readonly TableLayoutPanel _body = new() { Dock = DockStyle.Top, AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = UiTheme.Page };
    public DetailSheet()
    {
        Dock = DockStyle.Fill; AutoScroll = true; Padding = new(12); BackColor = UiTheme.Page;
        _body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Controls.Add(_body);
        ClientSizeChanged+=(_,_)=>FitColumns();
    }

    private void FitColumns()
    {
        int count=_body.Controls.Count>1 && ClientSize.Width>=LogicalToDeviceUnits(860) ? 2 : 1;
        if(_body.ColumnCount==count)return;
        _body.SuspendLayout();
        _body.ColumnCount=count;
        _body.ColumnStyles.Clear();
        for(int i=0;i<count;i++)_body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/count));
        _body.ResumeLayout(true);
    }

    internal void ClearSections()
    {
        foreach(var item in _body.Controls.Cast<Control>().ToArray()) item.Dispose();
    }
    internal void AddSection(string title, params (string Label,string? Value)[] facts)
    {
        var card = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White, Padding = new(12,4,12,8), Margin = new(4,0,6,12) };
        SignatureSurface.CardBorder(card);
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65));
        var heading = WorkspaceLayout.Section(title);
        card.Controls.Add(heading,0,0); card.SetColumnSpan(heading,2);
        int row = 1;
        foreach(var (label,value) in facts)
        {
            card.Controls.Add(new Label { Text = label, AutoSize = true, Dock = DockStyle.Top,
                ForeColor = UiTheme.Secondary, Margin = new(0,6,8,4), UseMnemonic = false },0,row);
            var field = new TextBox { Text = string.IsNullOrEmpty(value) ? "—" : value, AccessibleName = label,
                Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
                Dock = DockStyle.Top, BackColor = Color.White, Margin = new(0,6,0,4) };
            void Fit() => field.Height = Math.Max(field.Font.Height+4,TextRenderer.MeasureText(field.Text,field.Font,
                new Size(Math.Max(20,field.ClientSize.Width),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPrefix).Height+4);
            field.ClientSizeChanged += (_,_) => { if(field.Width>0) Fit(); };
            card.Controls.Add(field,1,row++);
        }
        _body.Controls.Add(card);
        FitColumns();
    }
}
