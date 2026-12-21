using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using Poe2BuildSync.Services;
using Forms = System.Windows.Forms;

namespace Poe2BuildSync;

public partial class ItemAnalysisOverlay : Window
{
    private static readonly ItemIconService Icons = new();
    private IntPtr _gameWindow;
    private ItemAnalysis.Item? _item;
    internal event Action<string, ItemAnalysis.Item>? SaveRequested;
    internal event Action? HomeRequested;
    internal event Action? SettingsRequested;
    private bool _hasItemView;
    internal IntPtr DashboardAnchor { get; private set; }

    internal GearDashboardView DashboardView => Dashboard;

    internal void UpdateDashboard(IEnumerable<Models.BuildRegistration> builds, Models.AppSettings settings,
        EquippedGear equipment) => Dashboard.Update(builds, settings, equipment);

    internal void SetSaveProfile(string name) => SaveProfileText.Text = $"Character · {name}";

    internal void ClearItemView()
    {
        _hasItemView = false;
        _item = null;
        SavePanel.Visibility = Visibility.Collapsed;
        BackToItem.Visibility = Visibility.Collapsed;
    }

    internal void PresentDashboard(IntPtr anchor)
    {
        if (anchor != DashboardAnchor)
        {
            _hasItemView = false;
        }
        _gameWindow = ItemAnalysisHotkey.IsGameWindow(anchor) ? anchor : IntPtr.Zero;
        DashboardAnchor = anchor;
        ItemPanel.Visibility = Visibility.Collapsed;
        Dashboard.Visibility = Visibility.Visible;
        BackToItem.Visibility = _hasItemView ? Visibility.Visible : Visibility.Collapsed;
        Place(anchor, expanded: true);
    }

    private void Home_Click(object sender, RoutedEventArgs e) => HomeRequested?.Invoke();
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Back_Click(object sender, RoutedEventArgs e)
    {
        Dashboard.Visibility = Visibility.Collapsed;
        ItemPanel.Visibility = Visibility.Visible;
        BackToItem.Visibility = Visibility.Collapsed;
        Place(DashboardAnchor, expanded: false);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_item is null || SaveSlot.SelectedValue is not string slot) return;
        try
        {
            SaveRequested?.Invoke(slot, _item);
            SaveStatus.Text = $"Saved · {EquippedGear.Label(slot)}";
        }
        catch (Exception ex) { SaveStatus.Text = $"Could not save equipment: {ex.Message}"; }
    }
    private CancellationTokenSource? _artworkRequest;

    private sealed class Artwork(string title, string? subtitle, string? baseType, string? uniqueName)
        : INotifyPropertyChanged
    {
        public string Title { get; } = title;
        public string? Subtitle { get; } = subtitle;
        public ImageSource? Image { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public async Task LoadAsync(CancellationToken cancellationToken)
        {
            Image = await Icons.GetAsync(baseType, uniqueName, cancellationToken);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
        }
    }

    private sealed record ArtworkComparison(ItemAnalysis.SlotComparison Comparison, Artwork Suggested, Artwork Detected);

    public ItemAnalysisOverlay()
    {
        InitializeComponent();
        Closed += (_, _) => CancelArtwork();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Space) e.Handled = true;
        };
        PreviewKeyUp += (_, e) =>
        {
            if (e.Key != Key.Space) return;
            e.Handled = true;
            Dismiss();
        };
    }

    internal bool Present(IntPtr gameWindow, string title, string? variant, string? message,
        IReadOnlyList<ItemAnalysis.SlotComparison>? comparisons = null, ItemAnalysis.Item? item = null)
    {
        _gameWindow = gameWindow;
        DashboardAnchor = gameWindow;
        _hasItemView = true;
        Dashboard.Visibility = Visibility.Collapsed;
        ItemPanel.Visibility = Visibility.Visible;
        BackToItem.Visibility = Visibility.Collapsed;
        _item = item;
        var slots = item is null ? [] : ItemAnalysis.SaveSlots(item);
        SavePanel.Visibility = slots.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SaveSlot.ItemsSource = slots.Select(slot => new { Slot = slot, Label = EquippedGear.Label(slot) }).ToArray();
        SaveSlot.SelectedIndex = 0;
        SaveStatus.Text = "";
        ItemText.Text = title;
        VariantText.Text = variant;
        VariantText.Visibility = string.IsNullOrEmpty(variant) ? Visibility.Collapsed : Visibility.Visible;
        MessageText.Text = message;
        MessageText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        ShowArtwork(comparisons, item);
        ResultsScroll.ScrollToTop();
        return Place(gameWindow, expanded: false);
    }

    private bool Place(IntPtr anchor, bool expanded)
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        var screenArea = Forms.Screen.FromHandle(anchor).WorkingArea;
        var area = screenArea;
        const uint noSizeOrActivation = 0x0001 | 0x0004 | 0x0010;
        const uint placeTopmost = 0x0001 | 0x0010 | 0x0040; // NoSize, NoActivate, ShowWindow
        var topmost = new IntPtr(-1);
        if (GetWindowRect(anchor, out var gameRect))
        {
            var gameArea = System.Drawing.Rectangle.FromLTRB(gameRect.Left, gameRect.Top, gameRect.Right, gameRect.Bottom);
            var visibleGameArea = System.Drawing.Rectangle.Intersect(area, gameArea);
            if (visibleGameArea.Width > 0 && visibleGameArea.Height > 0) area = visibleGameArea;
        }

        // Move the hidden window to the game's monitor first so its size reflects that monitor's DPI.
        SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, noSizeOrActivation);
        var dpi = VisualTreeHelper.GetDpi(this);
        var sizingArea = expanded && anchor == _gameWindow ? area : screenArea;
        Width = Math.Min(expanded ? 1160 : 680, Math.Max(1, sizingArea.Width / dpi.DpiScaleX - 24));
        MaxHeight = Math.Max(1, sizingArea.Height / dpi.DpiScaleY - 24);
        SizeToContent = expanded ? SizeToContent.Manual : SizeToContent.Height;
        Height = expanded ? Math.Min(850, MaxHeight) : double.NaN;
        Show();
        UpdateLayout();
        var measured = GetWindowRect(handle, out var rectangle);
        var width = measured ? rectangle.Right - rectangle.Left : (int)(ActualWidth * dpi.DpiScaleX);
        var height = measured ? rectangle.Bottom - rectangle.Top : (int)(ActualHeight * dpi.DpiScaleY);
        var x = Math.Clamp(area.Left + (area.Width - width) / 2, screenArea.Left, Math.Max(screenArea.Left, screenArea.Right - width));
        var y = Math.Clamp(area.Top + (area.Height - height) / 2, screenArea.Top, Math.Max(screenArea.Top, screenArea.Bottom - height));
        var positioned = SetWindowPos(handle, topmost, x, y, 0, 0, placeTopmost);
        // Space is handled by this window only. There's no global Space shortcut.
        Activate();
        return positioned;
    }

    internal void Dismiss()
    {
        if (!IsVisible) return;
        CancelArtwork();
        if (IsActive && _gameWindow != IntPtr.Zero) SetForegroundWindow(_gameWindow);
        Hide();
        _hasItemView = false;
        _gameWindow = IntPtr.Zero;
    }

    internal bool OwnsWindow(IntPtr foreground) =>
        IsVisible && new WindowInteropHelper(this).Handle == foreground;

    internal IntPtr GameWindowFor(IntPtr foreground) => OwnsWindow(foreground) ? _gameWindow : IntPtr.Zero;

    internal async Task<bool> ReturnFocusForRefreshAsync(IntPtr overlayWindow, IntPtr gameWindow,
        CancellationToken cancellationToken)
    {
        if (!ItemAnalysisHotkey.IsForeground(overlayWindow) || !SetForegroundWindow(gameWindow)) return false;

        // Windows can complete cross-process activation asynchronously. Stop if focus goes elsewhere.
        for (var attempt = 0; attempt < 12 && ItemAnalysisHotkey.IsForeground(overlayWindow); attempt++)
            await Task.Delay(20, cancellationToken);

        return ItemAnalysisHotkey.IsForeground(gameWindow);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Dismiss();

    private void ShowArtwork(IReadOnlyList<ItemAnalysis.SlotComparison>? comparisons, ItemAnalysis.Item? item)
    {
        CancelArtwork();
        Comparisons.ItemsSource = null;
        StandaloneArtwork.Content = null;
        StandaloneArtwork.Visibility = Visibility.Collapsed;
        if (item is null) return;

        var detected = new Artwork(item.Name, item.BaseType, item.BaseType, item.UniqueName);
        var rows = comparisons?.Select(comparison => new ArtworkComparison(comparison,
            comparison.Reference is { } reference
                ? new Artwork(reference.Name, "Guide example", reference.IsUnique ? null : reference.Name,
                    reference.IsUnique ? reference.Name : null)
                : comparison.UniqueName is { } unique
                ? new Artwork(unique, "Guide recommendation", null, unique)
                : new Artwork("No specific item", "Guide priorities below", null, null),
            detected)).ToArray() ?? [];
        Comparisons.ItemsSource = rows;
        if (rows.Length == 0)
        {
            StandaloneArtwork.Content = detected;
            StandaloneArtwork.Visibility = Visibility.Visible;
        }

        _artworkRequest = new CancellationTokenSource();
        _ = LoadArtworkAsync(rows.Select(row => row.Suggested).Append(detected), _artworkRequest.Token);
    }

    private static async Task LoadArtworkAsync(IEnumerable<Artwork> artwork, CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(artwork.Select(icon => icon.LoadAsync(cancellationToken)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The overlay was closed or moved on to another item.
        }
    }

    private void CancelArtwork()
    {
        _artworkRequest?.Cancel();
        _artworkRequest?.Dispose();
        _artworkRequest = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out WindowRect rectangle);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
