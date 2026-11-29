using System.Drawing.Drawing2D;

namespace AllianceCapital.Desktop.Theme;

internal static class SignatureSurface
{
    internal static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d < 2) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right-d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right-d, bounds.Bottom-d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom-d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static void CardBorder(Control card)
    {
        card.Paint += (_, e) =>
        {
            var bounds=Rectangle.Inflate(card.ClientRectangle,-1,-1);
            if(bounds.Width<2 || bounds.Height<2)return;
            using var outline=Rounded(bounds,card.LogicalToDeviceUnits(8));
            using var pen=new Pen(UiTheme.Border);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.DrawPath(pen,outline);
        };
    }

    internal static void AccentRule(Control control, bool bottom=false)
    {
        control.Paint += (_, e) =>
        {
            int unit=control.LogicalToDeviceUnits(3);
            using var brush=new SolidBrush(UiTheme.Orange);
            var rect=bottom ? new Rectangle(control.Padding.Left,control.Height-unit,control.LogicalToDeviceUnits(40),unit)
                : new Rectangle(0,control.Padding.Top,unit,Math.Max(unit,control.Height-control.Padding.Vertical));
            e.Graphics.FillRectangle(brush,rect);
        };
    }

    internal static void ButtonFocus(object? sender, PaintEventArgs e)
    {
        if(sender is not Button { Focused:true, Enabled:true } button)return;
        var inner=Rectangle.Inflate(button.ClientRectangle,-3,-3);
        if(inner.Width<2 || inner.Height<2)return;
        using var pen=new Pen(button.BackColor.GetBrightness()<.45f?UiTheme.OrangeLight:UiTheme.OrangeDark);
        e.Graphics.DrawRectangle(pen,inner);
    }

    internal static void EmptyGrid(object? sender, PaintEventArgs e)
    {
        if(sender is not DataGridView grid || grid.Rows.Count!=0)return;
        var area=grid.ClientRectangle;
        int top=grid.ColumnHeadersVisible?grid.ColumnHeadersHeight:0;
        int icon=grid.LogicalToDeviceUnits(26), gap=grid.LogicalToDeviceUnits(8);
        area=Rectangle.FromLTRB(area.Left+gap,top,area.Right-gap,area.Bottom);
        if(area.Width<1 || area.Height<1)return;
        string message=grid.AccessibleDescription??"Aucun résultat à afficher.";
        var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak;
        int h=TextRenderer.MeasureText(e.Graphics,message,UiTheme.Body,new Size(area.Width,int.MaxValue),flags).Height;
        if(area.Height>=h+icon+3*gap)
        {
            int y=area.Top+(area.Height-h-icon-gap)/2;
            UiIcons.Draw(e.Graphics,0,new Rectangle(area.Left+(area.Width-icon)/2,y,icon,icon),UiTheme.Secondary);
            area=new Rectangle(area.Left,y+icon+gap,area.Width,h);
        }
        TextRenderer.DrawText(e.Graphics,message,UiTheme.Body,area,UiTheme.Secondary,flags);
    }

    internal static void StatusCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if(sender is not DataGridView grid || e.RowIndex<0 || e.ColumnIndex<0 ||
            grid.Columns[e.ColumnIndex].Name!="Statut" || e.FormattedValue is not string value || e.Graphics is not {} g)return;
        var style=e.CellStyle!;
        var text=TextRenderer.MeasureText(g,value,UiTheme.Semibold,Size.Empty,TextFormatFlags.NoPadding);
        int pad=grid.LogicalToDeviceUnits(6);
        var area=e.CellBounds;
        if(text.Width+4*pad>area.Width || text.Height+pad>area.Height)return;
        var bounds=new Rectangle(area.Left+pad,area.Top+(area.Height-text.Height-pad)/2,text.Width+2*pad,text.Height+pad);
        bool selected=(e.State&DataGridViewElementStates.Selected)!=0;
        using var baseBrush=new SolidBrush(selected?style.SelectionBackColor:UiTheme.Card);
        g.FillRectangle(baseBrush,area);
        using var fill=new SolidBrush(style.Font==UiTheme.Semibold?style.BackColor:UiTheme.Subtle);
        using var shape=Rounded(bounds,pad);
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.FillPath(fill,shape);g.Restore(state);
        TextRenderer.DrawText(g,value,UiTheme.Semibold,bounds,style.ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        e.Paint(area,DataGridViewPaintParts.Border|DataGridViewPaintParts.Focus);
        e.Handled=true;
    }
}
