using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Poe2BuildSync.Loot;
using Poe2BuildSync.Services;
using Brushes=System.Windows.Media.Brushes;
using Brush=System.Windows.Media.Brush;
using Color=System.Windows.Media.Color;

namespace Poe2BuildSync;

// The labels never receive input. Only the small card beside the game panel is interactive.
internal sealed class LootWindow : Window
{
    internal readonly LootView View=new();
    internal readonly OverlayToolbar Toolbar=new();
    internal readonly Spotlight Guide=new();
    internal readonly IntPtr Game;
    private readonly Rectangle _area;
    private readonly DispatcherTimer _watch=new(){Interval=TimeSpan.FromMilliseconds(150)};
    private readonly Canvas _canvas=new(){ClipToBounds=true};
    private readonly Window _labels=new()
    {
        WindowStyle=WindowStyle.None, ShowActivated=false, ShowInTaskbar=false, Width=1,Height=1,
        AllowsTransparency=true, ResizeMode=ResizeMode.NoResize, IsHitTestVisible=false,
        Focusable=false, Topmost=true,Background=Brushes.Transparent
    };
    internal bool Owns(IntPtr window)=>window!=IntPtr.Zero && window==new WindowInteropHelper(this).Handle;
    private readonly Rectangle _bounds;
    private readonly double _size;
    internal LootWindow(IntPtr game,Rectangle area,Models.AppSettings preferences)
    {
        Game=game;
        _area=area;
        Opacity = Math.Clamp(preferences.OverlayOpacity,70,100) / 100d;
        _bounds = ItemAnalysisOverlay.WorkBounds(area,area,preferences.OverlayInset);
        _size = preferences.InterfaceSize / 100d;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowActivated=ShowInTaskbar=false;
        Topmost=true;
        Width=440;
        Height=710;
        Title="Waymark · Stash & rewards";
        Background=(Brush)FindResource("ContentBrush");
        View.Margin=new Thickness(14);
        Toolbar.Mount(this, View, Guide, preferences, ToolPage.Loot);
        View.TabChanged+=()=>Toolbar.Highlight(View.IsRewards ? ToolPage.Rewards : ToolPage.Loot);
        _canvas.Width=area.Width;
        _canvas.Height=area.Height;
        _labels.Content=new Viewbox {Child=_canvas,Stretch=Stretch.Fill};
        View.CloseRequested+=Close;
        View.ReplayRequested+=()=>View.StartTour(Guide,preferences.ReduceMotion);
        View.Changed+=()=>Badges.Draw(_canvas,View);
        PreviewKeyDown+=(_,e)=>{if(Guide.Active)e.Handled=Guide.HandleKey(e);};
        Guide.IsVisibleChanged+=(_,_)=>_canvas.Background=Guide.IsVisible
            ? new SolidColorBrush(Color.FromArgb(174,0,0,0)) : Brushes.Transparent;
        _watch.Tick+=(_,_)=>{
            if((!IsActive && !ItemAnalysisHotkey.IsForeground(Game)) ||
               ItemAnalysisOverlay.ClientArea(Game)!=_area || IsIconic(Game))
                Close();
        };
        Closed+=(_,_)=>{
            _watch.Stop();
            Guide.Stop();
            View.End();
            _labels.Close();
        };
    }

    internal void Present()
    {
        var labels=new WindowInteropHelper(_labels).EnsureHandle();
        const int ext=-20,flags=0x08000020;
        SetWindowLongW(labels,ext,GetWindowLongW(labels,ext)|flags);
        if((GetWindowLongW(labels,ext)&flags)!=flags)
            throw new InvalidOperationException("Couldn’t create click-through labels.");
        var card=new WindowInteropHelper(this).EnsureHandle();
        // Scale the card alone. Slot labels always follow the original game pixels.
        int left = Math.Max(_bounds.Left, _area.Left + (int)(_area.Height*.617));
        double scale = Math.Min(_size * GetDpiForWindow(Game) / 96d, Math.Min((_bounds.Right-left)/Width,_bounds.Height/Height));
        int width=(int)(Width*scale),height=(int)(Height*scale);
        int x=Math.Min(_bounds.Right-width,Math.Max(left,_area.X+(int)(_area.Height*.635)));
        int y=_area.Y+(_area.Height-height)/2;
        _labels.Show();
        Show();
        if(!SetWindowPos(card,new IntPtr(-1),x,y,width,height,0x10) ||
           !SetWindowPos(labels,card,_area.Left,_area.Top,_area.Width,_area.Height,0x10))
            throw new InvalidOperationException("Couldn’t align the labels with PoE2.");
        _watch.Start();
    }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
}
