using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Poe2BuildSync.Services;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace Poe2BuildSync;

public partial class ItemAnalysisOverlay
{
    // Use window metadata only. Never activate an overlay from a layout update.
    private readonly DispatcherTimer _layoutWatch = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly record struct AnchorLayout(string Screen,Rectangle WorkArea,Rectangle Client);
    private AnchorLayout? _lastLayout;
    private AnchorLayout? _pendingLayout;
    private bool _movingOverlay;
    private bool _placing;

    private void InitializeLayoutWatch()
    {
        _layoutWatch.Tick += (_,_) => CheckLayout();
        IsVisibleChanged += (_,_) =>
        {
            if (IsVisible) _layoutWatch.Start();
            else _layoutWatch.Stop();
        };
        Closed += (_,_) => _layoutWatch.Stop();
    }

    private AnchorLayout ReadLayout(Screen screen) => new(screen.DeviceName, screen.WorkingArea,
        Preferences.FollowGameBounds && _gameWindow != IntPtr.Zero ? ClientArea(_gameWindow) : default);

    private void CheckLayout()
    {
        if (_placing || _movingOverlay || _resize != null || !IsVisible || Mouse.LeftButton==MouseButtonState.Pressed)
            return;
        if (_gameWindow != IntPtr.Zero && (!IsWindow(_gameWindow) || IsIconic(_gameWindow)))
        {
            // A minimized client must never be brought to the front by dismissal.
            _gameWindow=IntPtr.Zero;
            Dismiss();
            return;
        }
        var layout = ReadLayout(Screen.FromHandle(DashboardAnchor));
        if (layout == _lastLayout) { _pendingLayout=null; return; }
        // Wait for two matching measurements so a live resize does not fight the pointer.
        if (_pendingLayout != layout) { _pendingLayout=layout; return; }
        if (!IsActive && !ItemAnalysisHotkey.IsForeground(DashboardAnchor)) return;
        if (Wheel.IsVisible)
        {
            CloseWheel();
            if (!IsVisible) return;
        }
        Place(DashboardAnchor, ExpandedView, reposition:true);
    }

    private bool ExpandedView => ItemPanel.Visibility != Visibility.Visible && StartPanel.Visibility != Visibility.Visible &&
        Inspector.Visibility != Visibility.Visible;

    internal static System.Drawing.Point NearPointer(Rectangle bounds,int w,int h,System.Drawing.Point cursor)
    {
        int x=cursor.X+w+24<=bounds.Right ? cursor.X+24 : cursor.X-w-24;
        return new(Math.Clamp(x,bounds.Left,Math.Max(bounds.Left,bounds.Right-w)),
            Math.Clamp(cursor.Y-h/3,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-h)));
    }

    internal static Rectangle WorkBounds(Rectangle monitor, Rectangle client, int requestedInset)
    {
        var visible = Rectangle.Intersect(monitor,client);
        var bounds = visible.Width>=520 && visible.Height>=380 ? visible : monitor;
        int maximum = Math.Max(0, Math.Min(80, Math.Min(bounds.Width-520,bounds.Height-380)/2));
        int inset = Math.Clamp(requestedInset,0,maximum);
        bounds.Inflate(-inset,-inset);
        return bounds;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);
}
