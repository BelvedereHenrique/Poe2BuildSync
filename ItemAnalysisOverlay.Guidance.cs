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
    private Window? _shade;
    private readonly DispatcherTimer _guideWatch = new() { Interval=TimeSpan.FromMilliseconds(100) };
    private Rectangle _lastClient;
    private void InitializeShade()
    {
        Guide.IsVisibleChanged += (_,_) =>
        {
            if (Guide.IsVisible && _gameWindow!=IntPtr.Zero)
            {
                _guideWatch.Start();
                UpdateShade();
            }
            else RemoveShade();
        };
        Guide.Ended += RemoveShade;
        Closed += (_,_)=>RemoveShade();
        _guideWatch.Tick += (_,_)=>UpdateShade();
    }

    private void RemoveShade()
    {
        _guideWatch.Stop();
        _lastClient=default;
        _shade?.Close();
        _shade=null;
    }

    internal static Rectangle ClientArea(IntPtr hwnd)
    {
        if (!GetClientRect(hwnd,out var rect)) return default;
        System.Drawing.Point origin=default;
        if(!ClientToScreen(hwnd,ref origin)) return default;
        return new Rectangle(origin.X,origin.Y,rect.Right,rect.Bottom);
    }

    private void UpdateShade()
    {
        // Only window metadata is needed. Never photograph or poll the game surface.
        if (!IsVisible || !Guide.Active || !Guide.IsVisible || _gameWindow==IntPtr.Zero)
        {
            RemoveShade();
            return;
        }
        var game=ClientArea(_gameWindow);
        if ((!IsActive && !ItemAnalysisHotkey.IsForeground(_gameWindow)) ||
            IsIconic(_gameWindow) || game.Width<1 || game.Height<1)
        {
            Guide.Stop();
            return;
        }
        if (_lastClient==game) return;
        _lastClient=game;
        var monitor=System.Windows.Forms.Screen.FromHandle(_gameWindow).Bounds;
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
            if (!SetWindowPos(new WindowInteropHelper(_shade).Handle,new WindowInteropHelper(this).Handle,
                area.Left,area.Top,area.Width,area.Height,0x0010))
            { RemoveShade();return; }
            if (Preferences.ReduceMotion || !SystemParameters.ClientAreaAnimation) _shade.Opacity=.70;
            else _shade.BeginAnimation(OpacityProperty,new DoubleAnimation(0,.70,TimeSpan.FromMilliseconds(160)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            RemoveShade();
        }
    }

    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window,out WindowRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window,ref System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
}
