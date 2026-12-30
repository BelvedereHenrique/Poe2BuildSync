using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using MediaBrush = System.Windows.Media.Brush;

namespace Poe2BuildSync;

internal enum ToolPage { Price, Analysis, Gear, Crafting, Tablets, Builds, Settings, Home, Inspect, Trading, Loot, Rewards, Trials, Campaign }

public sealed class ToolWheel : Canvas
{
    private const double OuterRadius = 212, InnerRadius = 67, HubRadius = 58;
    private const double LabelRadius = 144, HalfGap = 3.5;
    private const int Hub = -2;
    private static readonly StreamGeometry[] Slices = Enumerable.Range(0,8).Select(CreateSlice).ToArray();

    // Offset each edge by the same distance at both radii to keep the gutters parallel.
    private static StreamGeometry CreateSlice(int index)
    {
        Point Edge(double radius, int side)
        {
            double angle = index * Math.PI/4 + side * (Math.PI/8 - Math.Asin(HalfGap/radius));
            return new Point(radius*Math.Sin(angle),-radius*Math.Cos(angle));
        }
        var slice = new StreamGeometry();
        using (var ctx = slice.Open())
        {
            ctx.BeginFigure(Edge(OuterRadius,-1),true,true);
            ctx.ArcTo(Edge(OuterRadius,1),new System.Windows.Size(OuterRadius,OuterRadius),
                0,false,SweepDirection.Clockwise,true,false);
            ctx.LineTo(Edge(InnerRadius,1),true,false);
            ctx.ArcTo(Edge(InnerRadius,-1),new System.Windows.Size(InnerRadius,InnerRadius),
                0,false,SweepDirection.Counterclockwise,true,false);
        }
        slice.Freeze();
        return slice;
    }

    internal static readonly (ToolPage Page,string Title,string Icon)[] Tools =
    [
        (ToolPage.Price,"Price Check","\uE8EC"),(ToolPage.Analysis,"Compare","\uE8AB"),
        (ToolPage.Gear,"Gear","\uEA18"),(ToolPage.Crafting,"Crafting","\uE90F"),
        (ToolPage.Tablets,"Tablets","\uE8A1"),(ToolPage.Builds,"Build Sync","\uE895"),
        (ToolPage.Settings,"Settings","\uE713"),(ToolPage.Home,"Home","\uE80F"),
        (ToolPage.Inspect,"Inspect","\uE721"),(ToolPage.Trading,"Trading","\uE8FD"),
        (ToolPage.Loot,"Stash prices","\uE7B8"),(ToolPage.Rewards,"Remnants","\uE7C1"),
        (ToolPage.Trials,"Sekhemas","\uE8F0"),(ToolPage.Campaign,"Campaign","\uE707")
    ];
    private readonly Button[] _buttons;
    private readonly Button _cancel;
    private ToolPage[] _order = ResolveOrder(null);
    internal static ToolPage[] ResolveOrder(IEnumerable<string>? names)
    {
        // Only accept known command names. Keep the first assignment and fill gaps from defaults.
        var known = Tools.Select(t => t.Page).ToArray();
        var byName = known.ToDictionary(page => page.ToString(), StringComparer.OrdinalIgnoreCase);
        return (names ?? []).Where(n => n != null && byName.ContainsKey(n))
            .Select(n => byName[n]).Concat(known).Distinct().Take(8).ToArray();
    }

    internal static void Assign(ToolPage[] order, int index, ToolPage page)
    {
        var old = Array.IndexOf(order, page);
        if ((uint)index >= order.Length || !Tools.Any(t=>t.Page==page)) return;
        if (old < 0) { order[index]=page; return; }
        (order[old], order[index]) = (order[index], order[old]);
    }

    internal static (ToolPage Page,string Title,string Icon) Definition(ToolPage page) =>
        Tools.First(t => t.Page == page);

    private bool _preview;
    private int _hover = -1;
    private bool _list;
    private bool _forceList;
    private long? _pressedAt;
    private Point _origin;
    internal event Action<ToolPage>? Selected;
    internal event Action? Cancelled;
    internal event Action<ToolPage>? Previewed;
    public ToolWheel()
    {
        Visibility = Visibility.Collapsed;
        SetZIndex(this,30);
        Background = new SolidColorBrush(Color.FromArgb(195,0,0,0));
        KeyboardNavigation.SetTabNavigation(this,KeyboardNavigationMode.Cycle);
        _buttons = Tools.Take(8).Select((tool,i) =>
        {
            var b = new Button { Background=Brushes.Transparent, BorderThickness=new Thickness(0),
                Margin=new Thickness(0),Padding=new Thickness(0), Tag=i };
            System.Windows.Automation.AutomationProperties.SetName(b,tool.Title);
            b.Click += (_,_)=>Pick(i);
            Children.Add(b);
            return b;
        }).ToArray();
        _cancel = new Button { Content="Close",Padding=new Thickness(5), Margin=new Thickness(0) };
        _cancel.Click += (_,_)=>Pick(-1);
        Children.Add(_cancel);
        SizeChanged += (_,_)=>Layout();
        GotKeyboardFocus += (_,e) =>
        {
            if (e.NewFocus is Button button)
                Highlight(button == _cancel ? Hub : Array.IndexOf(_buttons,button));
        };
        MouseMove += (_,e) =>
        {
            if (_list) return;
            var p=e.GetPosition(this);
            double dx=p.X-ActualWidth/2, dy=p.Y-ActualHeight/2;
            Highlight(dx*dx+dy*dy<=HubRadius*HubRadius ? Hub : Sector(dx,dy,_hover));
            Cursor=_hover==-1 ? null : System.Windows.Input.Cursors.Hand;
        };
        MouseLeave += (_,_)=>Highlight(-1);
        IsVisibleChanged += (_,_)=> { if (IsVisible) Layout(); };
        MouseLeftButtonDown += (_,e)=>
        {
            var p = e.GetPosition(this);
            Pick(_list ? -1 : Sector(p.X-ActualWidth/2,p.Y-ActualHeight/2,_hover));
            e.Handled = true;
        };
    }

    private void Highlight(int index)
    {
        if (_hover==index) return;
        _hover=index;
        InvalidateVisual();
    }

    internal static int Sector(double dx,double dy,int previous=-1)
    {
        var r2=dx*dx+dy*dy;
        if (r2 < InnerRadius*InnerRadius || r2 > OuterRadius*OuterRadius) return -1;
        double angle = (Math.Atan2(dx,-dy)*180/Math.PI+360)%360;
        if (previous is >=0 and <8 && Math.Abs(Math.IEEERemainder(angle-previous*45,360))<25)
            return previous;
        return (int)Math.Floor((angle+22.5)%360/45);
    }
    private void Pick(int index)
    {
        var preview = _preview;
        Hide();
        if (index >= 0 && preview) Previewed?.Invoke(_order[index]);
        else if (index >= 0) Selected?.Invoke(_order[index]);
        else Cancelled?.Invoke();
    }
    internal void Hide()
    {
        _pressedAt=null;
        _preview=false;
        _hover=-1;
        Cursor=null;
        Visibility=Visibility.Collapsed;
    }
    internal void ReleaseSelection()
    {
        var pressed=_pressedAt;
        _pressedAt=null;
        if (!IsVisible || _list || pressed==null || Environment.TickCount64-pressed.Value<220) return;
        var point=Mouse.GetPosition(this);
        if (Window.GetWindow(this)?.IsActive!=true || (point-_origin).Length<8) { Pick(-1); return; }
        Pick(Sector(point.X-ActualWidth/2,point.Y-ActualHeight/2,_hover));
    }
    internal void Open(bool list,bool hold=false,IEnumerable<string>? order=null,bool preview=false)
    {
        _order=ResolveOrder(order);
        _preview=preview;
        _cancel.Content=preview ? "Preview" : "Close";
        System.Windows.Automation.AutomationProperties.SetName(_cancel,preview ? "Close preview" : "Close launcher");
        _forceList=list;
        Visibility=Visibility.Visible;
        UpdateLayout();
        Layout();
        _pressedAt=hold ? Environment.TickCount64 : null;
        _origin=Mouse.GetPosition(this);
        _buttons[0].Focus();
    }
    internal bool HandleKey(System.Windows.Input.KeyEventArgs e)
    {
        if (!IsVisible) return false;
        int i=Array.FindIndex(_buttons,b=>b.IsKeyboardFocused);
        switch (e.Key)
        {
            case Key.Escape: Pick(-1); break;
            case Key.Right: case Key.Down: _buttons[(i+1)%8].Focus(); break;
            case Key.Left: case Key.Up: _buttons[(i+7)%8].Focus(); break;
            case Key.Enter: if(!e.IsRepeat) Pick(i); break;
            default: return false;
        }
        return true;
    }
    private void Layout()
    {
        if(!IsVisible || ActualWidth<=0 || ActualHeight<=0) return;
        // Keep the wheel available on the 435-unit Merchant panel with space for its outline.
        _list=_forceList || Math.Min(ActualHeight,ActualWidth)<2*OuterRadius+8;
        var template=(ControlTemplate)FindResource(_list ? "ButtonTemplate" : "WheelLabel");
        foreach (var button in _buttons.Append(_cancel))
        {
            button.Template=template;
            // Only the circular hit test selects tools in wheel mode, even over text.
            button.IsHitTestVisible=_list;
            if (_list) button.ClearValue(FocusVisualStyleProperty);
            else button.FocusVisualStyle=null;
        }
        if (_list) Cursor=null;
        double x=ActualWidth/2,y=ActualHeight/2;
        double row=Math.Min(54,ActualHeight/5);
        for(int i=0;i<8;i++)
        {
            var b=_buttons[i];
            var tool=Definition(_order[i]);
            System.Windows.Automation.AutomationProperties.SetName(b,tool.Title);
            var label=new StackPanel { Orientation=_list?Orientation.Horizontal:Orientation.Vertical };
            label.Children.Add(new TextBlock { Text=tool.Icon,FontFamily=(FontFamily)FindResource("IconFont"),
                FontSize=_list?16:21,Foreground=(System.Windows.Media.Brush)FindResource("GoldBrush"),TextAlignment=TextAlignment.Center, Margin=_list?new Thickness(0,0,8,0):new Thickness(0,0,0,5) });
            label.Children.Add(new TextBlock { Text=tool.Title,FontSize=14,TextAlignment=TextAlignment.Center });
            b.Content=label;
            ButtonPresentation.SetRichContent(b,true);
            b.Background=_list?(System.Windows.Media.Brush)FindResource("PanelBrush"):Brushes.Transparent;
            b.Width=_list?Math.Clamp(x-4,1,172):102;
            b.Height=_list?Math.Max(1,row-4):60;
            SetLeft(b,x+(_list?(i%2-.5)*(b.Width+4):Math.Sin(i*Math.PI/4)*LabelRadius)-b.Width/2);
            SetTop(b,y+(_list?(i/2-2)*row:-Math.Cos(i*Math.PI/4)*LabelRadius)-b.Height/2);
        }
        _cancel.Width=84;
        _cancel.Height=Math.Max(1,Math.Min(36,row-2));
        SetLeft(_cancel,x-42);
        SetTop(_cancel,y+(_list?row*2:0)-_cancel.Height/2);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_list) return;
        var outline = new Pen((MediaBrush)FindResource("GoldDimBrush"),1) { LineJoin=PenLineJoin.Round };
        var focus = new Pen((MediaBrush)FindResource("GoldBrush"),1.5) { LineJoin=PenLineJoin.Round };
        var panel=(MediaBrush)FindResource("PanelBrush");
        var active=(MediaBrush)FindResource("NavActiveBrush");
        dc.PushTransform(new TranslateTransform(ActualWidth/2,ActualHeight/2));
        dc.DrawEllipse((MediaBrush)FindResource("InputBrush"),null,new Point(),OuterRadius,OuterRadius);
        for (int i=0;i<Slices.Length;i++)
            dc.DrawGeometry(_hover==i ? active : panel,_hover==i ? focus : outline,Slices[i]);
        dc.DrawEllipse(_hover==Hub ? active : (MediaBrush)FindResource("ContentBrush"),
            _hover==Hub ? focus : outline,new Point(),HubRadius,HubRadius);
        dc.Pop();
    }
}
