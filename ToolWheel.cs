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

namespace Poe2BuildSync;

internal enum ToolPage { Price, Analysis, Gear, Crafting, Tablets, Builds, Settings, Home }

public sealed class ToolWheel : Canvas
{
    internal static readonly (ToolPage Page,string Title,string Icon)[] Tools =
    [
        (ToolPage.Price,"Price Check","\uE8EC"),(ToolPage.Analysis,"Compare","\uE8AB"),
        (ToolPage.Gear,"Gear","\uEA18"),(ToolPage.Crafting,"Crafting","\uE90F"),
        (ToolPage.Tablets,"Tablets","\uE8A1"),(ToolPage.Builds,"Build Sync","\uE895"),
        (ToolPage.Settings,"Settings","\uE713"),(ToolPage.Home,"Home","\uE80F")
    ];
    private readonly Button[] _buttons;
    private readonly Button _cancel;
    private bool _list;
    private bool _forceList;
    private long? _pressedAt;
    private Point _origin;
    internal event Action<ToolPage>? Selected;
    internal event Action? Cancelled;
    public ToolWheel()
    {
        Visibility = Visibility.Collapsed;
        SetZIndex(this,30);
        Background = new SolidColorBrush(Color.FromArgb(195,0,0,0));
        KeyboardNavigation.SetTabNavigation(this,KeyboardNavigationMode.Cycle);
        _buttons = Tools.Select((tool,i) =>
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
        IsVisibleChanged += (_,_)=> { if (IsVisible) Layout(); };
        MouseLeftButtonDown += (_,e)=>
        {
            var p = e.GetPosition(this);
            Pick(_list ? -1 : Sector(p.X-ActualWidth/2,p.Y-ActualHeight/2));
            e.Handled = true;
        };
    }

    internal static int Sector(double dx,double dy)
    {
        var r2=dx*dx+dy*dy;
        return r2 < 60*60 || r2 > 212*212 ? -1 :
            (int)Math.Floor((Math.Atan2(dx,-dy)*180/Math.PI+382.5)%360/45);
    }
    private void Pick(int index)
    {
        Hide();
        if (index >= 0) Selected?.Invoke(Tools[index].Page);
        else Cancelled?.Invoke();
    }
    internal void Hide()
    {
        _pressedAt=null;
        Visibility=Visibility.Collapsed;
    }
    internal void ReleaseSelection()
    {
        var pressed=_pressedAt;
        _pressedAt=null;
        if (!IsVisible || _list || pressed==null || Environment.TickCount64-pressed.Value<220) return;
        var point=Mouse.GetPosition(this);
        if (Window.GetWindow(this)?.IsActive!=true || (point-_origin).Length<8) { Pick(-1); return; }
        Pick(Sector(point.X-ActualWidth/2,point.Y-ActualHeight/2));
    }
    internal void Open(bool list,bool hold=false)
    {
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
        _list=_forceList || Math.Min(ActualHeight,ActualWidth)<440;
        double x=ActualWidth/2,y=ActualHeight/2;
        double row=Math.Min(54,ActualHeight/5);
        for(int i=0;i<8;i++)
        {
            var b=_buttons[i];
            var tool=Tools[i];
            var label=new StackPanel { Orientation=_list?Orientation.Horizontal:Orientation.Vertical };
            label.Children.Add(new TextBlock { Text=tool.Icon,FontFamily=(FontFamily)FindResource("IconFont"),
                FontSize=_list?16:21,Foreground=(System.Windows.Media.Brush)FindResource("GoldBrush"),TextAlignment=TextAlignment.Center, Margin=_list?new Thickness(0,0,8,0):new Thickness(0,0,0,5) });
            label.Children.Add(new TextBlock { Text=tool.Title,FontSize=14,TextAlignment=TextAlignment.Center });
            b.Content=label;
            ButtonPresentation.SetRichContent(b,true);
            b.Background=_list?(System.Windows.Media.Brush)FindResource("PanelBrush"):Brushes.Transparent;
            b.Width=_list?Math.Min(172,x-4):102;
            b.Height=_list?Math.Max(1,row-4):60;
            SetLeft(b,x+(_list?(i%2-.5)*(b.Width+4):Math.Sin(i*Math.PI/4)*149)-b.Width/2);
            SetTop(b,y+(_list?(i/2-2)*row:-Math.Cos(i*Math.PI/4)*149)-b.Height/2);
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
        var center=new Point(ActualWidth/2,ActualHeight/2);
        var pen=new Pen((System.Windows.Media.Brush)FindResource("GoldDimBrush"),1);
        dc.DrawEllipse((System.Windows.Media.Brush)FindResource("PanelBrush"),pen,center,212,212);
        for(int i=0;i<8;i++)
        {
            double a=(i+.5)*Math.PI/4;
            dc.DrawLine(pen,center,new Point(center.X+212*Math.Sin(a),center.Y-212*Math.Cos(a)));
        }
        dc.DrawEllipse((System.Windows.Media.Brush)FindResource("ContentBrush"),pen,center,60,60);
    }
}
