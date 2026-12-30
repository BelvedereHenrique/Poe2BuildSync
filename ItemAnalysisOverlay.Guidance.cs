using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Poe2BuildSync.Services;
using Brushes=System.Windows.Media.Brushes;
using Rectangle=System.Drawing.Rectangle;

namespace Poe2BuildSync;

public partial class ItemAnalysisOverlay
{
    internal static Rectangle ClientArea(IntPtr hwnd)
    {
        if (!GetClientRect(hwnd,out var rect)) return default;
        System.Drawing.Point origin=default;
        if(!ClientToScreen(hwnd,ref origin)) return default;
        return new Rectangle(origin.X,origin.Y,rect.Right,rect.Bottom);
    }

    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window,out WindowRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window,ref System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
}

// Keep the dim layer underneath the interactive window, even for the separate
// floor planner and campaign guide. Only observe the client while a tour runs.
internal sealed class GameTourShade
{
    private readonly Window _host;
    private readonly Spotlight _guide;
    private readonly Func<IntPtr> _game;
    private readonly Func<bool> _reduceMotion;
    private Window? _shade;
    private readonly DispatcherTimer _guideWatch = new() { Interval=TimeSpan.FromMilliseconds(100) };
    private Rectangle _lastClient;
    internal GameTourShade(Window host, Spotlight guide, Func<IntPtr> game, Func<bool> reduceMotion)
    {
        (_host, _guide, _game, _reduceMotion) = (host, guide, game, reduceMotion);
        _guide.IsVisibleChanged += (_,_) =>
        {
            if (_guide.IsVisible && _game()!=IntPtr.Zero)
            {
                _guideWatch.Start();
                UpdateShade();
            }
            else RemoveShade();
        };
        _guide.Ended += RemoveShade;
        _host.Closed += (_,_)=>RemoveShade();
        _guideWatch.Tick += (_,_)=>UpdateShade();
    }

    private void RemoveShade()
    {
        _guideWatch.Stop();
        _lastClient=default;
        _shade?.Close();
        _shade=null;
    }

    private void UpdateShade()
    {
        // Only window metadata is needed. Never photograph or poll the game surface.
        if (!_host.IsVisible || !_guide.Active || !_guide.IsVisible || _game()==IntPtr.Zero)
        {
            RemoveShade();
            return;
        }
        var game=ItemAnalysisOverlay.ClientArea(_game());
        if ((!_host.IsActive && !ItemAnalysisHotkey.IsForeground(_game())) ||
            IsIconic(_game()) || game.Width<1 || game.Height<1)
        {
            _guide.Stop();
            return;
        }
        if (_lastClient==game) return;
        _lastClient=game;
        var monitor=System.Windows.Forms.Screen.FromHandle(_game()).Bounds;
        var area=Rectangle.Intersect(monitor,game);
        if(area.IsEmpty) { RemoveShade(); return; }
        try
        {
            if (_shade==null)
            {
                _shade=new Window
                {
                    WindowStyle=WindowStyle.None, ShowActivated=false, ShowInTaskbar=false,
                    AllowsTransparency=true, ResizeMode=ResizeMode.NoResize, IsHitTestVisible=false,
                    Focusable=false, Topmost=true, Width=1,Height=1,Background=Brushes.Black,Opacity=0
                };
                var hwnd=new WindowInteropHelper(_shade).EnsureHandle();
                // WS_EX_NOACTIVATE + WS_EX_TRANSPARENT on a layered window.
                const int extended=-20, flags=0x08000020;
                SetWindowLongW(hwnd,extended,GetWindowLongW(hwnd,extended)|flags);
                if ((GetWindowLongW(hwnd,extended)&flags)!=flags) { RemoveShade();return; }
                _shade.Show();
            }
            // Directly below Waymark. Never cover our controls, including Skip all.
            if (!SetWindowPos(new WindowInteropHelper(_shade).Handle,new WindowInteropHelper(_host).Handle,
                area.Left,area.Top,area.Width,area.Height,0x0010))
            { RemoveShade();return; }
            if (_reduceMotion() || !SystemParameters.ClientAreaAnimation) _shade.Opacity=.70;
            else _shade.BeginAnimation(Window.OpacityProperty,new DoubleAnimation(0,.70,TimeSpan.FromMilliseconds(160)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            RemoveShade();
        }
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
}
