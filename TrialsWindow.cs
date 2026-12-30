using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Poe2BuildSync.Services;
using Brush=System.Windows.Media.Brush;

namespace Poe2BuildSync;

internal sealed class TrialsWindow : Window
{
    internal readonly TrialsView View=new();
    internal readonly Spotlight Guide=new();
    internal readonly IntPtr Game;
    private readonly Rectangle _area;
    private readonly DispatcherTimer _watch=new(){Interval=TimeSpan.FromMilliseconds(150)};
    internal bool Owns(IntPtr window)=>window!=IntPtr.Zero && window==new WindowInteropHelper(this).Handle;

    private readonly Rectangle _bounds;
    internal TrialsWindow(IntPtr game,Rectangle area, Models.AppSettings? preferences = null)
    {
        Game=game;
        _area=area;
        preferences ??= new();
        Opacity = Math.Clamp(preferences.OverlayOpacity,70,100) / 100d;
        _bounds = ItemAnalysisOverlay.WorkBounds(area,area,preferences.OverlayInset);
        _ = new GameTourShade(this, Guide, () => Game, () => preferences.ReduceMotion);
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowActivated=ShowInTaskbar=false;
        Topmost=true;
        Width=1180;
        Height=720;
        Title="Waymark · Trial of the Sekhemas";
        Background=(Brush)FindResource("ContentBrush");
        View.Margin=new Thickness(18,14,18,14);
        Content=new Border {BorderBrush=(Brush)FindResource("GoldDimBrush"),BorderThickness=new Thickness(1),
            Child=new Viewbox {Child=new Grid {Width=Width,Height=Height,Children={View,Guide}}}};
        View.CloseRequested+=Close;
        PreviewKeyDown+=(_,e)=>{if(Guide.Active)e.Handled=Guide.HandleKey(e);};
        _watch.Tick+=(_,_)=>{
            if((!IsActive && !ItemAnalysisHotkey.IsForeground(Game)) ||
               ItemAnalysisOverlay.ClientArea(Game)!=_area || IsIconic(Game))
                Close();
        };
        Closed+=(_,_)=>{
            _watch.Stop();
            Guide.Stop();
            View.End();
        };
    }

    internal void Present()
    {
        var handle=new WindowInteropHelper(this).EnsureHandle();
        double scale=Math.Min(_bounds.Width*.91/Width,_bounds.Height*.90/Height);
        int w=(int)(Width*scale), h=(int)(Height*scale);
        Show();
        if(!SetWindowPos(handle,new IntPtr(-1),_area.Left+(_area.Width-w)/2,_area.Top+(_area.Height-h)/2,w,h,0x10))
            throw new InvalidOperationException("Couldn’t place the planner over PoE2.");
        _watch.Start();
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
}
