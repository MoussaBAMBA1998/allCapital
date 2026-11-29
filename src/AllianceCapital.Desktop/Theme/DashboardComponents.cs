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

internal sealed class KpiCard : Button
{
    private readonly string _title;
    private readonly int _icon;
    private string _value="—", _note="";
    private Color _accent=UiTheme.Navy;

    public KpiCard(string title,int icon)
    {
        _title=title; _icon=icon; AccessibleName=title; DoubleBuffered=true;
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; TabStop=false;
    }

    public void SetValue(string value,string note,Color accent)
    {
        _value=value; _note=note; _accent=accent;
        AccessibleDescription=$"{value} · {note}";
    }

    public int ValueWidth => TextRenderer.MeasureText(_value,UiTheme.Heading).Width+LogicalToDeviceUnits(24);

    private const TextFormatFlags Flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix;
    private int TextHeight(string text,Font font,int width)=>
        TextRenderer.MeasureText(text,font,new Size(Math.Max(1,width),int.MaxValue),Flags).Height;

    public override Size GetPreferredSize(Size proposedSize)
    {
        int pad=LogicalToDeviceUnits(10),width=proposedSize.Width-2*pad;
        int height=TextHeight(_title,UiTheme.Semibold,width-3*pad)+TextHeight(_value,UiTheme.Heading,width)+TextHeight(_note,UiTheme.Body,width);
        return new(proposedSize.Width,height+4*pad);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(UiTheme.Page);g.SmoothingMode=SmoothingMode.AntiAlias;
        int pad=LogicalToDeviceUnits(10), width=Width-2*pad, d=2*pad;
        if(Width<=d||Height<=d)return;
        using var path=new GraphicsPath();
        path.AddArc(0,0,d,d,180,90);path.AddArc(Width-1-d,0,d,d,270,90);
        path.AddArc(Width-1-d,Height-1-d,d,d,0,90);path.AddArc(0,Height-1-d,d,d,90,90);path.CloseFigure();
        using var border=new Pen(Focused || (TabStop && ClientRectangle.Contains(PointToClient(MousePosition))) ? UiTheme.OrangeDark:UiTheme.Border);
        g.FillPath(Brushes.White,path);g.DrawPath(border,path);
        int y=pad;
        void Draw(string text,Font font,int w,Color color)
        {
            int h=TextHeight(text,font,w);
            TextRenderer.DrawText(g,text,font,new Rectangle(pad,y,w,h),color,Flags);
            y+=h+pad/2;
        }
        UiIcons.Draw(g,_icon,new(Width-pad-d,pad,d,d),_accent);
        Draw(_title,UiTheme.Semibold,width-3*pad,UiTheme.Secondary);
        Draw(_value,UiTheme.Heading,width,_accent);
        Draw(_note,UiTheme.Body,width,UiTheme.Secondary);
    }
}
