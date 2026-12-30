using System.Windows.Controls.Primitives;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Poe2BuildSync.Services;
using Poe2BuildSync.Models;
using Forms = System.Windows.Forms;

namespace Poe2BuildSync;

public partial class ItemAnalysisOverlay : Window
{
    private static readonly ItemIconService Icons = new();
    private IntPtr _gameWindow;
    private ItemAnalysis.Item? _item;
    internal event Action<string, ItemAnalysis.Item>? SaveRequested;
    internal event Action? HomeRequested;
    internal event Action? CraftingRequested;
    internal event Action? SettingsRequested;
    private bool _hasItemView;
    internal IntPtr DashboardAnchor { get; private set; }

    internal GearDashboardView DashboardView => Dashboard;
    internal void SetShortcuts(Func<OverlayAction,string> key)
    {
        var scan = key(OverlayAction.Analyze);
        var gear = key(OverlayAction.Gear);
        var crafting = key(OverlayAction.Crafting);
        ToolsButton.Content = $"Tools   ·   {key(OverlayAction.Launcher)}";
        ToolsButton.ToolTip = "Open the tool launcher";
        PriceButton.ToolTip = $"Price Check ({key(OverlayAction.PriceCheck)})";
        InspectButton.ToolTip = $"Inspect ({key(OverlayAction.Inspect)})";
        TradingButton.ToolTip = $"Trading · Merchant sidebar ({key(OverlayAction.TradePanel)})";
        StashLink.Content = StashButton.ToolTip = $"Stash prices   {key(OverlayAction.Stash)}";
        RewardsLink.Content = RewardsButton.ToolTip = $"Runic Remnants   {key(OverlayAction.Rewards)}";
        TrialsLink.Content = TrialsButton.ToolTip = $"Sekhemas floor   {key(OverlayAction.TrialMap)}";
        CampaignLink.Content = CampaignButton.ToolTip = $"Campaign   {key(OverlayAction.Campaign)}";
        CompareButton.ToolTip = $"Hover over an item in PoE2 and press {scan} to compare it.";
        HomeButton.ToolTip = $"Gear dashboard ({gear})";
        CraftingButton.ToolTip = $"Crafting ({crafting})";
        Crafting.ScanKey.Text = scan;
        var hint = $"Hover over armour in PoE2 and press {scan} within 45 seconds. {crafting} cancels.";
        Crafting.StartScan.ToolTip = Crafting.ScanExisting.ToolTip = hint;
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(Crafting.StartScan, scan);
    }

    internal event Action? Opening;
    internal event Action? PageShown;
    internal AppSettings Preferences { get; set; } = new();
    private bool _wheelOnly;

    private void Tools_Click(object sender,RoutedEventArgs e) => ToggleWheel(DashboardAnchor,false);
    internal void ToggleWheel(IntPtr anchor,bool fromKey=true)
    {
        if (Wheel.IsVisible) { CloseWheel(); return; }
        Guide.Stop();
        _wheelOnly = !IsVisible;
        if (_wheelOnly)
        {
            Opening?.Invoke();
            DashboardAnchor = _gameWindow = anchor;
            Start_Click(this,new RoutedEventArgs());
            if (ActualHeight<460)
            {
                SizeToContent=SizeToContent.Manual;
                Height=Math.Min(480,MaxHeight);
                var dpi=VisualTreeHelper.GetDpi(this);
                Top=Math.Clamp(Top,_workArea.Top/dpi.DpiScaleY,
                    Math.Max(_workArea.Top/dpi.DpiScaleY,_workArea.Bottom/dpi.DpiScaleY-Height));
            }
        }
        Guide.Stop();
        Wheel.Open(Preferences.LauncherList,fromKey && Preferences.HoldLauncher,Preferences.LauncherOrder);
    }
    private void CloseWheel()
    {
        Wheel.Hide();
        if (_wheelOnly) Dismiss();
        _wheelOnly = false;
    }
    internal void Launch(ToolPage page)
    {
        _wheelOnly=false;
        switch(page)
        {
            case ToolPage.Home: Start_Click(this,new()); break;
            case ToolPage.Price: Price_Click(this,new()); break;
            case ToolPage.Inspect: Inspect_Click(this,new()); break;
            case ToolPage.Trading: Trading_Click(this,new()); break;
            case ToolPage.Gear: Home_Click(this,new()); break;
            case ToolPage.Crafting: Crafting_Click(this,new()); break;
            case ToolPage.Tablets: Tablet_Click(this,new()); break;
            case ToolPage.Analysis: Compare_Click(this,new()); break;
            case ToolPage.Builds: BuildRequested?.Invoke(); break;
            case ToolPage.Settings: SettingsRequested?.Invoke(); break;
            case ToolPage.Loot: GameToolRequested?.Invoke(OverlayAction.Stash); break;
            case ToolPage.Rewards: GameToolRequested?.Invoke(OverlayAction.Rewards); break;
            case ToolPage.Trials: GameToolRequested?.Invoke(OverlayAction.TrialMap); break;
            case ToolPage.Campaign: GameToolRequested?.Invoke(OverlayAction.Campaign); break;
        }
    }
    internal event Action<OverlayAction>? GameToolRequested;
    internal event Action? ReplayRequested;
    private void GameTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string name } && Enum.TryParse<ToolPage>(name, out var page)) Launch(page);
    }
    internal event Action? BuildRequested;
    internal event Action? PriceRequested;
    internal event Action<string>? CompareRequested;
    internal event Action? InspectRequested;
    internal event Action? TradingRequested;
    private void Trading_Click(object sender,RoutedEventArgs e)=>TradingRequested?.Invoke();
    private void Inspect_Click(object sender,RoutedEventArgs e) => InspectRequested?.Invoke();

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        Dashboard.Visibility = Crafting.Visibility = PriceCheck.Visibility = ItemPanel.Visibility = Visibility.Collapsed;
        StartPanel.Visibility = Visibility.Visible;
        EmptyRecent.Visibility = RecentChecks.HasItems ? Visibility.Collapsed : Visibility.Visible;
        Place(DashboardAnchor, false);
        if (!_wheelOnly) PageShown?.Invoke();
    }

    private void Build_Click(object sender, RoutedEventArgs e) => BuildRequested?.Invoke();

    private void Price_Click(object sender, RoutedEventArgs e)
    {
        if (PriceCheck.Visibility != Visibility.Visible) PriceRequested?.Invoke();
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        if (PriceCheck.IsVisible && PriceCheck.ItemCopy is {} raw) CompareRequested?.Invoke(raw);
        else if (_hasItemView) Back_Click(sender, e);
        else ShowShortcutWarning(CompareButton.ToolTip?.ToString() ?? "Hover over an item in PoE2 and use your Compare shortcut.");
    }

    private void Tablet_Click(object sender, RoutedEventArgs e)
    {
        if (!CraftingOpen) CraftingRequested?.Invoke();
        if (CraftingOpen) Crafting.SelectSection(true);
    }

    private bool _narrow;
    private void ConfigureToolbar()
    {
        var buttons = new Dictionary<ToolPage,System.Windows.Controls.Button>
        {
            [ToolPage.Home]=StartButton, [ToolPage.Price]=PriceButton, [ToolPage.Inspect]=InspectButton,
            [ToolPage.Trading]=TradingButton,
            [ToolPage.Analysis]=CompareButton,
            [ToolPage.Gear]=HomeButton, [ToolPage.Crafting]=CraftingButton, [ToolPage.Tablets]=TabletButton,
            [ToolPage.Builds]=BuildButton, [ToolPage.Settings]=SettingsButton
        };
        bool compact=_narrow || Preferences.CompactToolbar || Inspector.Visibility==Visibility.Visible;
        Wordmark.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        var pinned = ToolWheel.ResolveOrder(Preferences.LauncherOrder);
        var order=compact ? pinned.Union(buttons.Keys).ToArray() : buttons.Keys.ToArray();
        buttons.Add(ToolPage.Loot, StashButton);
        buttons.Add(ToolPage.Rewards, RewardsButton);
        buttons.Add(ToolPage.Trials, TrialsButton);
        buttons.Add(ToolPage.Campaign, CampaignButton);
        foreach (var b in buttons.Values) NavigationBar.Children.Remove(b);
        foreach (var page in order)
        {
            var button=buttons[page];
            var tool=ToolWheel.Definition(page);
            var title=page switch
            {
                ToolPage.Tablets => "Tablet Analysis",
                ToolPage.Builds or ToolPage.Settings => tool.Title+" ↗",
                _ => tool.Title
            };
            button.Content=compact ? new System.Windows.Controls.TextBlock
            {
                Text=tool.Icon, FontFamily=(System.Windows.Media.FontFamily)FindResource("IconFont"),
                FontSize=17, Foreground=(Brush)FindResource("TextBrush")
            } : title;
            button.Padding=compact ? new Thickness(7,6,7,6) : new Thickness(9,8,9,8);
            button.ToolTip ??= title;
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            NavigationBar.Children.Insert(NavigationBar.Children.IndexOf(BackToItem),button);
        }
    }

    private void HighlightPage()
    {
        var current = StartPanel.Visibility == Visibility.Visible ? StartButton :
            PriceCheck.Visibility == Visibility.Visible ? PriceButton :
            Inspector.Visibility == Visibility.Visible ? InspectButton :
            Trading.Visibility == Visibility.Visible ? TradingButton :
            Dashboard.Visibility == Visibility.Visible ? HomeButton :
            Crafting.Visibility != Visibility.Visible ? CompareButton :
            Crafting.Tablets.Visibility == Visibility.Visible ? TabletButton : CraftingButton;
        foreach (var button in new[] { StartButton, PriceButton, InspectButton, TradingButton, CompareButton, HomeButton, CraftingButton, TabletButton })
        {
            button.BorderBrush = button == current ? (Brush)FindResource("GoldBrush") : Brushes.Transparent;
            button.Background = button == current ? (Brush)FindResource("NavActiveBrush") : Brushes.Transparent;
        }
    }

    internal bool CraftingOpen => IsVisible && Crafting.Visibility == Visibility.Visible;

    internal void ShowShortcutWarning(string message)
    {
        ShortcutWarning.Text = message;
        ShortcutWarning.Visibility = Visibility.Visible;
    }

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

    internal void PresentDashboard(IntPtr anchor) => PresentExpanded(anchor, false);

    internal void PresentCrafting(IntPtr anchor, Models.CharacterProfile profile, string league)
    {
        Opening?.Invoke();
        Crafting.Open(profile, league);
        PresentExpanded(anchor, true);
    }

    internal void PresentScanResult(IntPtr anchor) => PresentExpanded(anchor, true);

    internal void PresentPriceCheck(IntPtr gameWindow, string? raw, string league, bool resume=false)
    {
        Opening?.Invoke();
        StartPanel.Visibility = Visibility.Collapsed;
        _gameWindow = DashboardAnchor = gameWindow;
        _hasItemView = false;
        BackToItem.Visibility = ItemPanel.Visibility = Dashboard.Visibility = Crafting.Visibility = Visibility.Collapsed;
        PriceCheck.Visibility = Visibility.Visible;
        Place(gameWindow, expanded: true);
        PriceCheck.ShowItem(raw, league, resume);
        PageShown?.Invoke();
    }

    internal void PresentTrading(Guid profile,string name,string league,IntPtr game=default,Action? ready=null,bool tour=true)
    {
        Opening?.Invoke();
        if (game!=IntPtr.Zero) DashboardAnchor=_gameWindow=game;
        Trading.InGame=ItemAnalysisHotkey.IsGameWindow(_gameWindow);
        if (ready==null) Trading.LeaveSide();
        _wheelOnly=false;
        StartPanel.Visibility=BackToItem.Visibility=ItemPanel.Visibility=Dashboard.Visibility=
            Inspector.Visibility=Crafting.Visibility=PriceCheck.Visibility=Visibility.Collapsed;
        Trading.Visibility=Visibility.Visible;
        Trading.Open(profile,name,league);
        ConfigureToolbar();
        if (ready!=null) Trading.OnReady(ready);
        Place(DashboardAnchor,true);
        if (tour) PageShown?.Invoke();
    }

    internal void ReflowTrading()
    {
        if (IsVisible && Trading.IsVisible && PageBody.Children.Contains(Trading)) Place(DashboardAnchor,true,true);
    }

    private IntPtr _hiddenMerchant;
    internal void PeekTrading(bool held)
    {
        if (held)
        {
            if (!IsVisible || !Trading.IsVisible || !Trading.Compact || !PageBody.Children.Contains(Trading) ||
                Guide.Active || Wheel.IsVisible || _gameWindow==IntPtr.Zero || !ItemAnalysisHotkey.IsForeground(_gameWindow)) return;
            _hiddenMerchant=_gameWindow;
            Hide();
            return;
        }
        var anchor=_hiddenMerchant;
        _hiddenMerchant=IntPtr.Zero;
        if (anchor!=IntPtr.Zero && !IsVisible && anchor==_gameWindow && Trading.Compact &&
            Trading.Visibility==Visibility.Visible && PageBody.Children.Contains(Trading) &&
            ItemAnalysisHotkey.IsForeground(anchor) && ItemAnalysisHotkey.IsGameWindow(anchor))
            Place(anchor,true);
    }

    internal void PresentInspector(IntPtr gameWindow,bool refresh=false)
    {
        Opening?.Invoke();
        _wheelOnly=false;
        DashboardAnchor=gameWindow;
        _gameWindow=ItemAnalysisHotkey.IsGameWindow(gameWindow) ? gameWindow : IntPtr.Zero;
        StartPanel.Visibility=BackToItem.Visibility=ItemPanel.Visibility=Dashboard.Visibility=
            Crafting.Visibility=PriceCheck.Visibility=Visibility.Collapsed;
        Inspector.Visibility=Visibility.Visible;
        ConfigureToolbar();
        Place(gameWindow,false);
        if (!refresh) PageShown?.Invoke();
    }

    private void PresentExpanded(IntPtr anchor, bool crafting)
    {
        Opening?.Invoke();
        StartPanel.Visibility = Visibility.Collapsed;
        if (anchor != DashboardAnchor)
        {
            _hasItemView = false;
        }
        _gameWindow = ItemAnalysisHotkey.IsGameWindow(anchor) ? anchor : IntPtr.Zero;
        DashboardAnchor = anchor;
        PriceCheck.Visibility = Visibility.Collapsed;
        ItemPanel.Visibility = Visibility.Collapsed;
        Dashboard.Visibility = crafting ? Visibility.Collapsed : Visibility.Visible;
        Crafting.Visibility = crafting ? Visibility.Visible : Visibility.Collapsed;
        BackToItem.Visibility = _hasItemView ? Visibility.Visible : Visibility.Collapsed;
        Place(anchor, expanded: true);
        PageShown?.Invoke();
    }

    private void Home_Click(object sender, RoutedEventArgs e) => HomeRequested?.Invoke();
    private void Crafting_Click(object sender, RoutedEventArgs e)
    {
        if (CraftingOpen) Crafting.SelectSection(false);
        else CraftingRequested?.Invoke();
    }
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Back_Click(object sender, RoutedEventArgs e)
    {
        StartPanel.Visibility = PriceCheck.Visibility = Crafting.Visibility = Visibility.Collapsed;
        Dashboard.Visibility = Visibility.Collapsed;
        ItemPanel.Visibility = Visibility.Visible;
        BackToItem.Visibility = Visibility.Collapsed;
        Place(DashboardAnchor, expanded: false);
        PageShown?.Invoke();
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
        ReplayGuide.Click += (_,_) => ReplayRequested?.Invoke();
        PageNavigation.SizeChanged += (_,e) =>
        {
            bool narrow = e.NewSize.Width < 990;
            if (narrow == _narrow || e.NewSize.Width <= 0) return;
            _narrow = narrow;
            ConfigureToolbar();
        };
        _ = new GameTourShade(this, Guide, () => _gameWindow, () => Preferences.ReduceMotion);
        InitializeLayoutWatch();
        Inspector.Pin.Click+=(_,_) =>
        {
            if (Inspector.Pinned && Inspector.IsVisible) SavePosition(_positionKey);
        };
        Deactivated+=(_,_)=> { if (Wheel.IsVisible) CloseWheel(); };
        Wheel.Selected += Launch;
        Wheel.Cancelled += CloseWheel;
        IsVisibleChanged += (_,_)=> { if (!IsVisible) { Wheel.Hide(); Guide.Stop(); _wheelOnly=false; } };
        bool suppressSpace = false;
        Crafting.SectionChanged += _ =>
        {
            if (CraftingOpen && !_placing)
                Place(DashboardAnchor,true,reposition:true);
        };
        Closed += (_, _) => CancelArtwork();
        PreviewKeyDown += (_, e) =>
        {
            if (Wheel.IsVisible || Guide.Active)
            {
                if (e.Key==Key.Space) suppressSpace=true;
                e.Handled = Wheel.IsVisible ? Wheel.HandleKey(e) : Guide.HandleKey(e);
                return;
            }
            if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                if (!e.IsRepeat) DismissTopLayer();
            }
            else if (e.Key == Key.Space && e.OriginalSource is not System.Windows.Controls.TextBox) e.Handled = true;
        };
        PreviewKeyUp += (_, e) =>
        {
            if(e.Key==Key.Space && suppressSpace) { suppressSpace=false; e.Handled=true; return; }
            if (e.Key != Key.Space || e.OriginalSource is System.Windows.Controls.TextBox) return;
            e.Handled = true;
            Dismiss();
        };
    }

    internal bool Present(IntPtr gameWindow, string title, string? variant, string? message,
        IReadOnlyList<ItemAnalysis.SlotComparison>? comparisons = null, ItemAnalysis.Item? item = null)
    {
        Opening?.Invoke();
        StartPanel.Visibility = Visibility.Collapsed;
        _gameWindow = gameWindow;
        DashboardAnchor = gameWindow;
        _hasItemView = true;
        PriceCheck.Visibility = Visibility.Collapsed;
        Crafting.Visibility = Visibility.Collapsed;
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
        var placed=Place(gameWindow, expanded: false);
        if (placed) PageShown?.Invoke();
        return placed;
    }

    private double _scale = 1.3;
    internal Dictionary<string, OverlayPosition> Positions { get; set; } = new();
    internal event Action? PositionEdited;
    private string _positionKey = "";
    private System.Drawing.Rectangle _workArea;

    private void MoveOverlay(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        var key = _positionKey;
        _movingOverlay = true;
        try { DragMove(); }
        finally { _movingOverlay=false; }
        SavePosition(key);
    }

    private void SavePosition(string key)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (!IsVisible || key != _positionKey || !GetWindowRect(handle, out var rect)) return;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var position = RelativePosition(_workArea, width, height, rect.Left, rect.Top);
        if (Positions.TryGetValue(key, out var previous))
            position = position with { Width = previous.Width, Height = previous.Height };
        Positions[key] = position;
        var point = RestorePosition(_workArea, width, height, position);
        SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        PositionEdited?.Invoke();
    }

    private (string Key, System.Drawing.Rectangle Bounds, System.Drawing.Point Pointer)? _resize;

    private void BeginResize(object sender, DragStartedEventArgs e)
    {
        if (!GetWindowRect(new WindowInteropHelper(this).Handle, out var r)) return;
        _resize = (_positionKey, System.Drawing.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom), Forms.Cursor.Position);
    }

    internal static System.Drawing.Rectangle ResizeBounds(System.Drawing.Rectangle start, System.Drawing.Rectangle area,
        bool left, bool top, int dx, int dy, int minimumWidth, int minimumHeight)
    {
        int Edge(int value, int lower, int upper) => Math.Clamp(value, lower, Math.Max(lower, upper));
        var w = Math.Min(start.Width, minimumWidth);
        var h = Math.Min(start.Height, minimumHeight);
        return System.Drawing.Rectangle.FromLTRB(
            left ? Edge(start.Left + dx, area.Left, start.Right - w) : start.Left,
            top ? Edge(start.Top + dy, area.Top, start.Bottom - h) : start.Top,
            left ? start.Right : Edge(start.Right + dx, start.Left + w, area.Right),
            top ? start.Bottom : Edge(start.Bottom + dy, start.Top + h, area.Bottom));
    }

    private void ResizeOverlay(object sender, DragDeltaEventArgs e)
    {
        if (_resize is not { } drag || drag.Key != _positionKey || sender is not Thumb grip) return;
        var cursor = Forms.Cursor.Position;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bounds = ResizeBounds(drag.Bounds, _workArea, grip.HorizontalAlignment == System.Windows.HorizontalAlignment.Left,
            grip.VerticalAlignment == VerticalAlignment.Top, cursor.X - drag.Pointer.X, cursor.Y - drag.Pointer.Y,
            (int)(520 * dpi.DpiScaleX), (int)(380 * dpi.DpiScaleY));
        SizeToContent = SizeToContent.Manual;
        MaxHeight = _workArea.Height / dpi.DpiScaleY;
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, bounds.Left, bounds.Top,
            bounds.Width, bounds.Height, 0x0004 | 0x0010);
        UpdateScrolling(bounds.Width / dpi.DpiScaleX, bounds.Height / dpi.DpiScaleY);
    }

    private void EndResize(object sender, DragCompletedEventArgs e)
    {
        var drag = _resize;
        _resize = null;
        if (drag?.Key != _positionKey || !IsVisible ||
            !GetWindowRect(new WindowInteropHelper(this).Handle, out var rect)) return;
        var w = rect.Right - rect.Left;
        var h = rect.Bottom - rect.Top;
        var dpi = VisualTreeHelper.GetDpi(this);
        Positions[_positionKey] = RelativePosition(_workArea,w,h,rect.Left,rect.Top) with
            { Width = w / dpi.DpiScaleX, Height = h / dpi.DpiScaleY };
        PositionEdited?.Invoke();
    }

    private void ResetPosition(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Positions.Remove(_positionKey);
        Place(DashboardAnchor, ExpandedView);
        PositionEdited?.Invoke();
    }

    internal static OverlayPosition RelativePosition(System.Drawing.Rectangle screen, int width, int height, int left, int top) =>
        new(Math.Clamp((left - screen.Left) / (double)Math.Max(1, screen.Width - width), 0, 1),
            Math.Clamp((top - screen.Top) / (double)Math.Max(1, screen.Height - height), 0, 1));

    internal static System.Drawing.Point RestorePosition(System.Drawing.Rectangle screen, int width, int height, OverlayPosition p) =>
        new(screen.Left + (int)Math.Round(Math.Max(0, screen.Width - width) * Math.Clamp(p.X, 0, 1)),
            screen.Top + (int)Math.Round(Math.Max(0, screen.Height - height) * Math.Clamp(p.Y, 0, 1)));

    // Reserve room on the right for the inventory, accounting for ultrawide monitors.
    internal static int CraftingWidth(int width, int height) =>
        Math.Max(1, width - (int)Math.Round(Math.Min(width * 0.42, height * 0.70)));

    internal void SetInterfaceSize(int percent)
    {
        ConfigureToolbar();
        _scale = percent / 100d;
        if (IsVisible) Place(DashboardAnchor, ExpandedView, reposition:true);
    }

    private bool Place(IntPtr anchor, bool expanded, bool reposition=false)
    {
        if (_placing) return false;
        _placing=true;
        try { return PlaceCore(anchor,expanded,reposition); }
        finally { _placing=false; }
    }

    private bool PlaceCore(IntPtr anchor,bool expanded,bool reposition)
    {
        if (Trading.Visibility==Visibility.Visible && PageBody.Children.Contains(Trading) &&
            new UIElement[]{StartPanel,Dashboard,PriceCheck,ItemPanel,Crafting,Inspector}.Any(v=>v.Visibility==Visibility.Visible))
            Trading.Visibility=Visibility.Collapsed;
        if (Inspector.Visibility==Visibility.Visible &&
            new UIElement[]{StartPanel,Dashboard,PriceCheck,ItemPanel,Crafting}.Any(v=>v.Visibility==Visibility.Visible))
        {
            Inspector.Visibility=Visibility.Collapsed;
            ConfigureToolbar();
        }
        bool inspect=Inspector.Visibility==Visibility.Visible;
        bool side=Trading.Visibility==Visibility.Visible && PageBody.Children.Contains(Trading) && Trading.Compact;
        PageNavigation.Visibility=side ? Visibility.Collapsed : Visibility.Visible;
        ReplayGuide.Visibility=side || Trading.Visibility==Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        HighlightPage();
        if (!reposition) ShortcutWarning.Visibility = Visibility.Collapsed;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        var screen = Forms.Screen.FromHandle(anchor);
        var layout=ReadLayout(screen);
        _lastLayout=layout;
        _pendingLayout=null;
        var screenArea = WorkBounds(layout.WorkArea, layout.Client, Preferences.OverlayInset);
        var crafting = Crafting.Visibility == Visibility.Visible;
        _positionKey = screen.DeviceName + (side ? Trading.PointerCard ? "/merchant-price" : "/merchant" :
            inspect ? "/inspect" : Trading.Visibility==Visibility.Visible ? "/trading" : StartPanel.Visibility == Visibility.Visible ? "/home" :
            crafting && Crafting.Tablets.Visibility == Visibility.Visible ? "/tablets" :
            crafting ? "/crafting" : PriceCheck.Visibility == Visibility.Visible
            ? "/price" : expanded ? "/gear" : "/analysis");
        var area = screenArea;
        const uint noSizeOrActivation = 0x0001 | 0x0004 | 0x0010;
        const uint placeTopmost = 0x0001 | 0x0010 | 0x0040; // NoSize, NoActivate, ShowWindow
        var topmost = new IntPtr(-1);
        if (GetWindowRect(anchor, out var gameRect))
        {
            var gameArea = System.Drawing.Rectangle.FromLTRB(gameRect.Left, gameRect.Top, gameRect.Right, gameRect.Bottom);
            var visibleGameArea = System.Drawing.Rectangle.Intersect(area, gameArea);
            if (visibleGameArea.Width >= 520 && visibleGameArea.Height >= 380) area = visibleGameArea;
        }
        _workArea=screenArea;
        Opacity=Math.Clamp(Preferences.OverlayOpacity,70,100)/100d;
        // Move the hidden window to the game's monitor first so its size reflects that monitor's DPI.
        if (!reposition || Forms.Screen.FromHandle(handle).DeviceName != screen.DeviceName)
            SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, noSizeOrActivation);
        var dpi = VisualTreeHelper.GetDpi(this);
        var sizingArea = expanded && anchor == _gameWindow ? area : screenArea;
        if (crafting)
        {
            sizingArea.Width = CraftingWidth(sizingArea.Width, sizingArea.Height);
            area = sizingArea;
        }
        SizeForViewport(sizingArea.Width / dpi.DpiScaleX, sizingArea.Height / dpi.DpiScaleY, expanded, !reposition);
        if (!side && Positions.TryGetValue(_positionKey, out var size) && size.Width > 0 && size.Height > 0)
        {
            SizeToContent = SizeToContent.Manual;
            MaxHeight = screenArea.Height / dpi.DpiScaleY;
            Width = Math.Min(screenArea.Width / dpi.DpiScaleX, Math.Max(520, size.Width));
            Height = Math.Min(MaxHeight, Math.Max(380, size.Height));
            UpdateScrolling(Width, Height);
        }
        if (!IsVisible && !reposition) Show();
        UpdateLayout();
        var measured = GetWindowRect(handle, out var rectangle);
        var width = measured ? rectangle.Right - rectangle.Left : (int)(ActualWidth * dpi.DpiScaleX);
        var height = measured ? rectangle.Bottom - rectangle.Top : (int)(ActualHeight * dpi.DpiScaleY);
        var x = Math.Clamp(area.Left + (area.Width - width) / 2, screenArea.Left, Math.Max(screenArea.Left, screenArea.Right - width));
        var y = Math.Clamp(area.Top + (area.Height - height) / 2, screenArea.Top, Math.Max(screenArea.Top, screenArea.Bottom - height));
        if (side && Trading.PointerCard)
        {
            var point=NearPointer(area,width,height,Forms.Cursor.Position);
            x=point.X;
            y=point.Y;
            if (Trading.Cuts.IsVisible && Trading.Cuts.Children.Count>0 &&
                Trading.Cuts.Children[0] is FrameworkElement first)
            {
                var price=first.TranslatePoint(new System.Windows.Point(0,first.ActualHeight/2),this);
                y=Math.Clamp(Forms.Cursor.Position.Y-(int)(price.Y*dpi.DpiScaleY),area.Top,Math.Max(area.Top,area.Bottom-height));
            }
        }
        else if (side && !Positions.ContainsKey(_positionKey))
        {
            x=Math.Max(area.Left,area.Right-width-10);
            y=Math.Max(area.Top,Math.Min(area.Top+48,area.Bottom-height));
        }
        else if (inspect && !Inspector.Pinned)
        {
            var point=NearPointer(screenArea,width,height,Forms.Cursor.Position);
            x=point.X;
            y=point.Y;
        }
        else if (Positions.TryGetValue(_positionKey, out var saved))
        {
            var point = RestorePosition(screenArea, width, height, saved);
            x = point.X;
            y = point.Y;
        }
        var positioned = SetWindowPos(handle, topmost, x, y, 0, 0, placeTopmost);
        // Space is handled by this window only. There's no global Space shortcut.
        if (!reposition && !side && (!inspect || Inspector.Pinned)) Activate();
        return positioned;
    }

    internal void SizeForViewport(double width, double height, bool expanded, bool resetScroll=true)
    {
        OverlayFrame.LayoutTransform = new ScaleTransform(_scale, _scale);
        if (Trading.Visibility==Visibility.Visible && Trading.Compact && PageBody.Children.Contains(Trading))
        {
            SizeToContent=SizeToContent.Manual;
            Width=Math.Max(1,Math.Min(435*_scale,width-16));
            MaxHeight=Math.Max(1,height-16);
            Height=Math.Min(MaxHeight,(Trading.PointerCard ? 680 : Trading.Mode==Poe2BuildSync.Trading.TradePanel.Exchange ? 700 : 610)*_scale);
            PageBody.MinHeight=0;
            PageBody.MinWidth=340;
            UpdateScrolling(Width,Height);
            if (resetScroll) PageScroll.ScrollToHome();
            return;
        }
        if (Inspector.Visibility==Visibility.Visible)
        {
            SizeToContent=SizeToContent.Manual;
            Width=Math.Max(1,Math.Min(544*_scale,width-20));
            MaxHeight=Math.Max(1,height-20);
            Height=Math.Min(MaxHeight,650*_scale);
            PageBody.MinHeight=0;
            PageBody.MinWidth=378;
            UpdateScrolling(Width,Height);
            return;
        }
        Width = Math.Min((expanded ? 1160 : 680) * _scale, Math.Max(1, width - 24));
        MaxHeight = Math.Max(1, height - 24);
        SizeToContent = expanded ? SizeToContent.Manual : SizeToContent.Height;
        Height = expanded ? Math.Min(850 * _scale, MaxHeight) : double.NaN;
        PageBody.MinWidth = Crafting.Visibility == Visibility.Visible ? 685 : expanded ? 840 : 460;
        // Price Check owns its two scroll regions. An outer vertical ScrollViewer
        // measures the listings at infinite height and puts the footer below them.
        PageBody.MinHeight = expanded && PriceCheck.Visibility != Visibility.Visible && Trading.Visibility != Visibility.Visible ? 565 : 0;
        UpdateScrolling(Width, MaxHeight);
        if (resetScroll) PageScroll.ScrollToHome();
    }

    private void UpdateScrolling(double width, double height)
    {
        var expanded = PageBody.MinHeight > 0;
        PageScroll.HorizontalScrollBarVisibility = width / _scale < PageBody.MinWidth + 76
            ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
        PageScroll.VerticalScrollBarVisibility = PriceCheck.Visibility != Visibility.Visible && Trading.Visibility != Visibility.Visible &&
            height / _scale < (expanded ? 735 : 420)
            ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
    }

    internal void Dismiss(bool forScan = false)
    {
        if (!IsVisible) return;
        if (Trading.IsVisible && PageBody.Children.Contains(Trading)) Trading.TakeRequest();
        CancelArtwork();
        if (IsActive)
        {
            var game = forScan ? ResolveGameWindow() : _gameWindow;
            if (game != IntPtr.Zero && ItemAnalysisHotkey.IsGameWindow(game)) SetForegroundWindow(game);
        }
        Hide();
        _hasItemView = false;
        _gameWindow = IntPtr.Zero;
    }

    internal void DismissTopLayer()
    {
        if (!IsVisible) return;
        if (Wheel.IsVisible) { CloseWheel(); return; }
        if (Guide.Active) { Guide.Stop(); return; }
        if (OpenPicker(this) is { } picker)
        {
            picker.IsDropDownOpen = false;
            return;
        }
        if (Crafting.Visibility == Visibility.Visible && Crafting.TryCloseTopDialog()) return;
        if (Dashboard.Visibility == Visibility.Visible && Dashboard.ProfileEditor.Visibility == Visibility.Visible)
        {
            Dashboard.CloseProfileEditor();
            return;
        }
        Dismiss();
    }

    private static System.Windows.Controls.ComboBox? OpenPicker(DependencyObject element)
    {
        if (element is System.Windows.Controls.ComboBox { IsVisible: true, IsDropDownOpen: true } picker) return picker;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
            if (OpenPicker(VisualTreeHelper.GetChild(element, index)) is { } child) return child;
        return null;
    }

    internal bool OwnsWindow(IntPtr foreground) =>
        IsVisible && new WindowInteropHelper(this).Handle == foreground;

    internal IntPtr ResolveGameWindow() => ItemAnalysisHotkey.FindGameWindow(_gameWindow);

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
