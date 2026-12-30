using Poe2BuildSync.Services;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;

namespace Poe2BuildSync;

internal sealed class CampaignWindow : Window
{
    internal readonly CampaignView View = new();
    internal readonly Spotlight Guide = new();
    private readonly Rectangle _area;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(180) };
    internal bool Owns(IntPtr window) => window != IntPtr.Zero && window == new WindowInteropHelper(this).Handle;

    internal CampaignWindow(IntPtr game, Rectangle area, Models.AppSettings preferences)
    {
        _area = area;
        Opacity = Math.Clamp(preferences.OverlayOpacity, 70, 100) / 100d;
        _ = new GameTourShade(this, Guide, () => game, () => preferences.ReduceMotion);
        _bounds = ItemAnalysisOverlay.WorkBounds(area, area, preferences.OverlayInset);
        _size = preferences.InterfaceSize / 100d;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = ShowInTaskbar = false;
        Topmost = true;
        Width = 406;
        Height = 424;
        Title = "Waymark · Campaign";
        Background = (Brush)FindResource("ContentBrush");
        View.Margin = new Thickness(14, 10, 14, 12);
        Content = new Border { BorderBrush = (Brush)FindResource("GoldDimBrush"), BorderThickness = new Thickness(1),
            Child = new Viewbox { Child = new Grid { Width = Width, Height = Height, Children = { View, Guide } } } };
        PreviewKeyDown += (_, e) => { if (Guide.Active) e.Handled = Guide.HandleKey(e); };
        View.CloseRequested += Close;
        _watch.Tick += (_, _) =>
        {
            if ((!IsActive && !ItemAnalysisHotkey.IsForeground(game)) ||
                ItemAnalysisOverlay.ClientArea(game) != _area || IsIconic(game)) Close();
        };
        Closed += (_, _) => { _watch.Stop(); Guide.Stop(); View.End(); };
    }

    private readonly Rectangle _bounds;
    private readonly double _size;
    internal void Present()
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        double scale = Math.Min(_size, Math.Min(_bounds.Height * .85 / Height, Math.Max(1,_bounds.Width-28) / Width));
        int w = (int)(Width * scale), h = (int)(Height * scale);
        Show();
        if (!SetWindowPos(handle, new IntPtr(-1), _bounds.Left + 14, _bounds.Top + (_bounds.Height - h) / 2, w, h, 0x10))
            throw new InvalidOperationException("Couldn’t place the guide over PoE2.");
        _watch.Start();
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
