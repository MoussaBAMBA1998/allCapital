using System.Drawing.Drawing2D;

namespace AllianceCapital.Desktop.Theme;

/// <summary>Small, consistent line icons rendered with GDI+ and no external font.</summary>
internal static class UiIcons
{
    public static void Draw(Graphics g,int icon,Rectangle bounds,Color color)
    {
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.X,bounds.Y);g.ScaleTransform(bounds.Width/24f,bounds.Height/24f);
        using var p=new Pen(color,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        switch(icon)
        {
            case 0: g.DrawRectangle(p,3,3,7,7);g.DrawRectangle(p,14,3,7,7);g.DrawRectangle(p,3,14,7,7);g.DrawRectangle(p,14,14,7,7);break;
            case 1: g.DrawEllipse(p,8,3,8,8);g.DrawArc(p,3,11,18,11,190,160);break;
            case 2: g.DrawEllipse(p,2,15,6,6);g.DrawEllipse(p,16,15,6,6);g.DrawLines(p,[new(5,18),new(9,9),new(14,9),new(19,18),new(10,18),new(7,12)]);g.DrawLine(p,13,7,17,7);break;
            case 3: g.DrawRectangle(p,5,3,14,18);g.DrawLine(p,8,8,16,8);g.DrawLine(p,8,12,16,12);g.DrawLine(p,8,16,13,16);break;
            case 4: g.DrawRectangle(p,4,4,16,16);g.DrawLines(p,[new(7,12),new(10,15),new(17,8)]);break;
            case 5: g.DrawRectangle(p,3,6,18,14);g.DrawLine(p,3,10,21,10);g.DrawLine(p,15,15,18,15);break;
            case 6: g.DrawArc(p,5,4,14,14,185,170);g.DrawLine(p,5,11,5,16);g.DrawLine(p,19,11,19,16);g.DrawLine(p,4,18,20,18);g.DrawArc(p,10,18,4,4,0,180);g.DrawLine(p,12,2,12,4);break;
            case 7: g.DrawEllipse(p,3,3,18,18);g.DrawLines(p,[new(7,12),new(11,16),new(17,9)]);break;
            case 8: g.DrawRectangle(p,3,6,18,13);g.DrawEllipse(p,9,9,6,6);g.DrawLine(p,6,12,6,13);g.DrawLine(p,18,12,18,13);break;
        }
        g.Restore(state);
    }
}

internal sealed class KpiCard : Panel
{
    private readonly Label _value;
    private readonly Label _title;
    public KpiCard(string title,int icon)
    {
        BackColor=UiTheme.Page;Margin=Padding.Empty;Padding=new Padding(18,16,18,16);DoubleBuffered=true;
        var iconView=new IconView(icon){Dock=DockStyle.Right,Width=40};
        _title=new Label{Text=title,Dock=DockStyle.Fill,Font=UiTheme.Semibold,ForeColor=UiTheme.Secondary,TextAlign=ContentAlignment.MiddleLeft};
        var top=new Panel{Dock=DockStyle.Top,Height=40,BackColor=Color.White};top.Controls.Add(_title);top.Controls.Add(iconView);
        _value=new Label{Text="—",Dock=DockStyle.Fill,Font=new Font("Segoe UI",18,FontStyle.Bold),ForeColor=UiTheme.Text,BackColor=Color.White,TextAlign=ContentAlignment.MiddleRight,AutoEllipsis=false};
        Controls.Add(_value);Controls.Add(top);
    }
    public void SetValue(string value){_value.Text=value;AccessibleDescription=$"{value}";}
    public int RequiredWidth => Math.Max(220,Math.Max(
        TextRenderer.MeasureText(_value.Text,_value.Font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width+56,
        TextRenderer.MeasureText(_title.Text,_title.Font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width+88));
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(UiTheme.Page);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=Rounded(ClientRectangle,12);using var brush=new SolidBrush(Color.White);using var pen=new Pen(UiTheme.Border);
        e.Graphics.FillPath(brush,path);e.Graphics.DrawPath(pen,path);
    }
    private static GraphicsPath Rounded(Rectangle r,int radius)
    {
        var p=new GraphicsPath();int d=radius*2; r.Width--;r.Height--;
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    private sealed class IconView(int icon):Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var bg=new SolidBrush(ColorTranslator.FromHtml("#EAF0F7"));e.Graphics.FillEllipse(bg,0,0,38,38);
            UiIcons.Draw(e.Graphics,icon,new Rectangle(8,8,22,22),UiTheme.Navy);
        }
    }
}
