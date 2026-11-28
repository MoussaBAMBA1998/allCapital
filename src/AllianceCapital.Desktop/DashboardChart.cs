using System.Drawing.Drawing2D;
using System.Globalization;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal enum ChartKind { Bars, Line, Ring }
internal sealed record ChartPoint(string Label, string Tick, decimal Value, Color Color);

internal sealed class DashboardChart : Control
{
    private readonly ChartKind _kind;
    private readonly ChartPoint[] _points;
    private readonly string _unit;
    private readonly Action<int> _open;
    private readonly ToolTip _tip=new();
    private readonly List<(RectangleF Area,int Index)> _targets=[];
    private Rectangle _ring;
    private int _hover=-1;
    private static readonly CultureInfo French=CultureInfo.GetCultureInfo("fr-FR");

    public DashboardChart(string title,ChartKind kind,ChartPoint[] points,string unit,Action<int> open)
    {
        Text=title; AccessibleName=title; BackColor=Color.White; Font=UiTheme.Body;
        _kind=kind; _points=points; _unit=unit; _open=open;
        DoubleBuffered=true; TabStop=true; SetStyle(ControlStyles.Selectable,true);
        AccessibleDescription=string.Join(", ",points.Select(Description));
        MouseMove+=(_,e)=>SelectPoint(Hit(e.Location));
        MouseLeave+=(_,_)=>SelectPoint(-1);
        MouseClick+=(_,_)=>{if(_hover>=0)_open(_hover);};
        KeyDown+=(_,e)=>
        {
            if(points.Length>0 && e.KeyCode is (Keys.Left or Keys.Right))
            {
                SelectPoint((_hover+(e.KeyCode==Keys.Right?1:-1)+points.Length)%points.Length);
                e.Handled=true;
            }
            else if(e.KeyCode==Keys.Enter && _hover>=0) _open(_hover);
        };
    }
    private int Hit(Point location)
    {
        foreach(var (area,index) in _targets) if(area.Contains(location)) return index;
        if(_kind!=ChartKind.Ring || _ring.Width<=0)return -1;
        double dx=location.X-(_ring.Left+_ring.Width/2.0),dy=location.Y-(_ring.Top+_ring.Height/2.0);
        double radius=Math.Sqrt(dx*dx+dy*dy)/(_ring.Width/2.0);
        if(radius<0.6 || radius>1)return -1;
        var fraction=(Math.Atan2(dy,dx)/(2*Math.PI)+1.25)%1;
        decimal value=(decimal)fraction*_points.Sum(p=>p.Value);
        for(int i=0;i<_points.Length;i++){value-=_points[i].Value;if(value<0)return i;}
        return -1;
    }
    protected override bool IsInputKey(Keys key)=>key is Keys.Left or Keys.Right || base.IsInputKey(key);
    private string Description(ChartPoint point)=>$"{point.Label} · {point.Value.ToString("N0",French)} {_unit}".TrimEnd();
    private void SelectPoint(int index)
    {
        if(index==_hover)return;
        _hover=index;Cursor=index<0?Cursors.Default:Cursors.Hand;
        _tip.SetToolTip(this,index<0?null:Description(_points[index])); Invalidate();
    }
    protected override void Dispose(bool disposing){if(disposing)_tip.Dispose();base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        int pad=LogicalToDeviceUnits(12), line=Font.Height+LogicalToDeviceUnits(4);
        _targets.Clear();
        ControlPaint.DrawBorder(g,ClientRectangle,UiTheme.Border,ButtonBorderStyle.Solid);
        void Label(string text,Rectangle area,Font font,Color color,TextFormatFlags align=TextFormatFlags.Left)
            =>TextRenderer.DrawText(g,text,font,area,color,align|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
        Label(Text,new(pad,pad,Width-2*pad,line*2),UiTheme.Semibold,UiTheme.Text,TextFormatFlags.WordBreak);
        var body=new Rectangle(pad,pad+2*line,Width-2*pad,Height-2*pad-3*line);
        if(body.Width<=0 || body.Height<=0)return;
        decimal total=_points.Sum(p=>p.Value);
        if(total==0)
        {
            Label("Aucune donnée pour cet indicateur.",body,Font,UiTheme.Secondary,TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak);
            return;
        }
        if(_kind==ChartKind.Ring)
        {
            int diameter=Math.Min(body.Height,body.Width/3);
            var ring=new Rectangle(body.X,body.Y+(body.Height-diameter)/2,diameter,diameter);
            _ring=ring;
            float angle=-90;
            for(int i=0;i<_points.Length;i++)
            {
                var point=_points[i]; float sweep=(float)(360*point.Value/total);
                using var brush=new SolidBrush(point.Color);
                if(sweep>0)g.FillPie(brush,ring,angle,sweep);
                angle+=sweep;
                int left=ring.Right+pad, top=body.Top+i*body.Height/_points.Length;
                var item=new Rectangle(left,top,body.Right-left,body.Height/_points.Length);
                g.FillRectangle(brush,left,top+item.Height/2-4,8,8);
                Label($"{point.Tick}  {point.Value:N0}",new(left+12,top,item.Width-12,item.Height),Font,UiTheme.Text,TextFormatFlags.WordBreak);
                _targets.Add((item,i));
            }
            var hole=Rectangle.Inflate(ring,-diameter/5,-diameter/5);
            g.FillEllipse(Brushes.White,hole);Label(total.ToString("N0",French),hole,UiTheme.Semibold,UiTheme.Navy,TextFormatFlags.HorizontalCenter);
        }
        else
        {
            decimal max=_points.Max(p=>p.Value);
            Label(max.ToString("N0",French)+" "+_unit,new(body.X,body.Y,body.Width,line),Font,UiTheme.Secondary);
            var plot=new Rectangle(body.X,body.Y+line,body.Width,Math.Max(1,body.Height-2*line));
            using var axis=new Pen(UiTheme.Border);
            g.DrawLine(axis,plot.Left,plot.Bottom,plot.Right,plot.Bottom);
            float step=(float)plot.Width/_points.Length;
            PointF? previous=null;
            int stride=Math.Max(1,(int)Math.Ceiling(LogicalToDeviceUnits(_points.Length<=4?52:32)/step));
            for(int i=0;i<_points.Length;i++)
            {
                var p=_points[i];float x=plot.Left+(i+.5f)*step,y=plot.Bottom-(float)(p.Value/max)*plot.Height;
                using var brush=new SolidBrush(p.Color);
                if(_kind==ChartKind.Bars && p.Value>0)g.FillRectangle(brush,x-step*.32f,y,step*.64f,Math.Max(1,plot.Bottom-y));
                if(_kind==ChartKind.Line)
                {
                    using var pen=new Pen(p.Color,LogicalToDeviceUnits(2));
                    if(previous is {} last)g.DrawLine(pen,last,new PointF(x,y));
                    g.FillEllipse(brush,x-2,y-2,4,4);previous=new(x,y);
                }
                if(i%stride==0)
                    Label(p.Tick,new((int)(x-step*stride/2),plot.Bottom+2,(int)(step*stride),line),Font,UiTheme.Secondary,TextFormatFlags.HorizontalCenter);
                _targets.Add((new RectangleF(plot.Left+i*step,plot.Top,step,plot.Height+line),i));
            }
        }
        Label(_hover>=0?Description(_points[_hover]):_kind==ChartKind.Ring?"Sélectionnez une catégorie":_unit=="FCFA"?"Montants en FCFA":"Nombre de contrats",
            new(pad,Height-line-pad,Width-2*pad,line),Font,UiTheme.Secondary);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-3,-3));
    }
}
