using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Forms = System.Windows.Forms;

namespace Poe2BuildSync;

public partial class MainWindow : Window
{
    private readonly ConfigurationService _configuration = new();
    private CharacterProfile ActiveProfile => _settings.Profiles.First(p => p.Id == _settings.ActiveProfileId);
    private EquippedGear ActiveEquipment => new(profileId: _settings.ActiveProfileId);
    private readonly MobalyticsDownloader _downloader = new();
    private readonly BuildSyncService _sync;
    private readonly ObservableCollection<BuildRegistration> _builds = [];
    private AppSettings _settings = new();
    private bool _busy;
    private bool _checking;
    private bool _loadingSettings = true;
    private readonly BuildUpdateChecker _checker;
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly Dictionary<Guid, string> _notified = [];
    private readonly Forms.NotifyIcon _tray;
    private bool _exiting;
    private (Velopack.UpdateManager Manager, Velopack.UpdateInfo Update)? _pendingAppUpdate;
    private bool _checkingApp;
    private Forms.ToolStripMenuItem? _restartMenuItem;
    private readonly System.Windows.Threading.DispatcherTimer _appUpdateTimer = new() { Interval = TimeSpan.FromHours(4) };
    private bool _trayHintShown;
    private bool _refreshingAnalysisVariants;
    private bool _analysisRequested;
    private bool _analyzeAll;
    private ItemAnalysisHotkey? _analysisHotkey;
    private ItemAnalysisOverlay? _analysisOverlay;
    private readonly CancellationTokenSource _overlayLifetime = new();
    private bool _capturingItem;
    private readonly Crafting.ScanGate _scan = new();

    private sealed record AnalysisVariant(Guid BuildId, BuildVariant Variant, string Label);

    public MainWindow()
    {
        InitializeComponent();
        InitializeGuidance();
        AttachInspector(DesktopInspect,null);
        SizePicker.ItemsSource = AppSettings.InterfaceSizes.Select(n => $"{n}%").ToArray();
        ResizeForScale(1.3);
        _sync = new BuildSyncService(_downloader);
        _checker = new BuildUpdateChecker(_downloader);
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync();
        _appUpdateTimer.Tick += async (_, _) => await CheckAppUpdateAsync(manual: false);
        _tray = CreateTrayIcon();
        Crafting.TabletAnalysis.Shared.Changed += OnTabletSaved;
        Closing += MainWindow_Closing;
        System.Windows.Application.Current.SessionEnding += (_, _) => _exiting = true; // never block logoff/shutdown
        Closed += (_, _) =>
        {
            Crafting.TabletAnalysis.Shared.Changed -= OnTabletSaved;
            _updateTimer.Stop();
            _appUpdateTimer.Stop();
            _tray.Dispose();
        };
        StartShowListener();
        BuildsList.ItemsSource = _builds;
        _builds.CollectionChanged += (_, _) => RefreshGrid();
        SourceInitialized += (_, _) => UseDarkTitleBar();
        Loaded += MainWindow_Loaded;
    }

    private void OnTabletSaved(Crafting.TabletRun run)
    {
        if (run.CompletionNotice() is not {} message) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_exiting) return;
            SetStatus(message);
            try { _tray.ShowBalloonTip(8000, "Tablet Analysis", message, Forms.ToolTipIcon.Info); }
            catch (InvalidOperationException) { /* Windows notifications may be unavailable. */ }
        });
    }

    private void ResizeForScale(double scale)
    {
        FrameContent.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        FrameContent.MinWidth = 1080;
        if (WindowState == WindowState.Normal)
        {
            var area = SystemParameters.WorkArea;
            Width = Math.Min(1240 * scale, area.Width);
            Height = Math.Min(800 * scale, area.Height);
            if (IsLoaded && area.Contains(Left, Top))
            {
                Left = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
                Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
            }
        }
        UpdateScrolling(scale);
    }

    private void Shell_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateScrolling(_settings.InterfaceSize / 100d);

    private void UpdateScrolling(double scale)
    {
        var scrollsInternally = PricePage?.Visibility == Visibility.Visible || DesktopInspect?.Visibility == Visibility.Visible ||
            NavTrading?.IsChecked==true || NavLoot?.IsChecked==true || NavTrials?.IsChecked==true || NavCampaign?.IsChecked==true;
        FrameContent.MinHeight = scrollsInternally ? 0 : 635;
        Shell.HorizontalScrollBarVisibility = Shell.ActualWidth < 1110 * scale
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Shell.VerticalScrollBarVisibility = !scrollsInternally && Shell.ActualHeight < 665 * scale
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    private void Replay_Click(object sender, RoutedEventArgs e)
    {
        Guide.Stop();
        Tour.SetKeys(Shortcut(OverlayAction.Gear),Shortcut(OverlayAction.Analyze),Shortcut(OverlayAction.Crafting));
        Shell.Visibility = Visibility.Collapsed;
        Tour.Start(_settings.InterfaceSize);
    }

    private void Tour_SizeChosen(int size) => SizePicker.SelectedItem = $"{size}%";

    private async void Tour_Dismissed(object? sender, EventArgs e)
    {
        Shell.Visibility = Visibility.Visible;
        if (_settings.WelcomeDismissed) return;
        _settings.WelcomeDismissed = true;
        await SaveAppearanceAsync();
    }

    private async void SizePicker_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SizePicker.SelectedIndex < 0) return;
        var size = AppSettings.InterfaceSizes[SizePicker.SelectedIndex];
        if (size == _settings.InterfaceSize) return;
        _settings.InterfaceSize = size;
        ResizeForScale(size / 100d);
        _analysisOverlay?.SetInterfaceSize(size);
        await SaveAppearanceAsync();
    }

    private async Task SaveAppearanceAsync()
    {
        try { await _configuration.SaveSettingsAsync(_settings); }
        catch (Exception ex) { SetStatus($"Could not save preferences: {ex.Message}"); }
    }

    private async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (BuildsPage is null || SettingsPage is null || AnalysisPage is null) return;
        SelectPage(sender);
        BuildsPage.Visibility = ReferenceEquals(sender, NavBuilds) ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = ReferenceEquals(sender, NavSettings) ? Visibility.Visible : Visibility.Collapsed;
        AnalysisPage.Visibility = ReferenceEquals(sender, NavAnalysis) ? Visibility.Visible : Visibility.Collapsed;
        if (!_loadingSettings && !_changingSection && !Guide.Navigating && !_returningTool) VisitDesktop();
        if (sender == NavSettings && !_loadingSettings) await LoadPriceLeaguesAsync();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void UseDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        // DWMWA_USE_IMMERSIVE_DARK_MODE; ignored on versions that don't support it.
        var enabled = 1;
        DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int));

        // Windows 11: tint the title bar to match the app (COLORREF is 0x00BBGGRR). Ignored on Windows 10.
        var caption = 0x00141515;   // content colour #151514
        var border = 0x00406280;    // dim gold #806240
        var text = 0x00E5ECF0;      // text colour #F0ECE5
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));  // DWMWA_CAPTION_COLOR
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));   // DWMWA_BORDER_COLOR
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));     // DWMWA_TEXT_COLOR
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = await _configuration.LoadSettingsAsync();
        var delay=new Crafting.TabletDelay(_settings.TabletDelayMin,_settings.TabletDelayMax);
        Crafting.TradeMarket.Delay=delay.Valid ? delay : new();
        _settings.EnsureActiveProfile();
        _inspection.Priorities.Use(ActiveProfile.Priorities ??= new());
        _inspection.Priorities.Changed+=SavePriorities;
        DirectoryTextBox.Text = _settings.BuildPlannerDirectory;
        SizePicker.SelectedItem = $"{_settings.InterfaceSize}%";
        ResizeForScale(_settings.InterfaceSize / 100d);
        if (!_settings.WelcomeDismissed) Replay_Click(this, e);
        foreach (var build in await _configuration.LoadBuildsAsync()) _builds.Add(build);
        RefreshGrid();
        await RefreshAnalysisVariantsAsync();

        CheckUpdatesCheck.IsChecked = _settings.CheckForUpdates;
        AutoResyncCheck.IsChecked = _settings.AutoResync;
        RecentChecks.ItemsSource = _recent;
        DesktopPrice.ItemOpened += Remember;
        Workspace.IsEnabled = true;
        _loadingSettings = false;
        RegisterAnalysisHotkey();
        LoadDisplay();
        ApplyDisplay();
        ShortcutEditors.SaveBindings = SaveBindingsAsync;
        ShortcutEditors.LoadBindings(Shortcut);

        VersionTextBlock.Text = $"Waymark {AppUpdater.CurrentVersion}";
        _appUpdateTimer.Start();
        _ = CheckAppUpdateAsync(manual: false);

        _updateTimer.Start();
        await CheckForUpdatesAsync();
    }

    private async void BrowseDirectory_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select the Path of Exile 2 BuildPlanner directory",
            UseDescriptionForTitle = true,
            SelectedPath = DirectoryTextBox.Text
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;

        DirectoryTextBox.Text = dialog.SelectedPath;
        _settings.BuildPlannerDirectory = dialog.SelectedPath;
        await _configuration.SaveSettingsAsync(_settings);
        SetStatus("BuildPlanner directory saved.");
    }

    private async void AddBuild_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var name = BuildNameTextBox.Text.Trim();
        var url = BuildUrlTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
        {
            System.Windows.MessageBox.Show("Enter both a build name and a Mobalytics URL.", "Missing information",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            return;
        }

        try { _ = BuildSyncService.MakeSafeName(name); }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message); return; }

        if (_builds.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            System.Windows.MessageBox.Show("A build with that name is already registered.", "Duplicate build",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            return;
        }

        var build = new BuildRegistration { Name = name, Url = url, Status = "Syncing" };
        _builds.Add(build);
        BuildNameTextBox.Clear();
        BuildUrlTextBox.Clear();
        await PersistBuildsAsync();
        await SyncBuildAsync(build);
    }

    private async void ResyncAll_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _builds.Count == 0) return;
        foreach (var build in _builds.ToList())
            await SyncBuildAsync(build);
        SetStatus("Resync all completed.");
    }

    private async void SyncOne_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || sender is not System.Windows.Controls.Button { Tag: Guid id }) return;
        var build = _builds.FirstOrDefault(x => x.Id == id);
        if (build is not null) await SyncBuildAsync(build);
    }

    private async Task SyncBuildAsync(BuildRegistration build, bool silent = false)
    {
        if (_busy) return;
        var directory = DirectoryTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            if (!silent) System.Windows.MessageBox.Show("Choose the BuildPlanner directory first.");
            return;
        }

        _busy = true;
        build.Status = "Syncing";
        build.LastError = null;
        RefreshGrid();
        SetStatus($"Downloading {build.Name}…");

        try
        {
            Directory.CreateDirectory(directory);
            _settings.BuildPlannerDirectory = directory;
            await _configuration.SaveSettingsAsync(_settings);
            await _sync.SyncAsync(build, directory);
            SetStatus($"{build.Name}: synchronization successful.");
        }
        catch (Exception ex)
        {
            build.Status = "Failed";
            build.LastError = ex.Message;
            SetStatus($"{build.Name}: {ex.Message}");
            if (!silent)
                System.Windows.MessageBox.Show($"Could not synchronize '{build.Name}'.\n\n{ex.Message}",
                    "Synchronization failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            await PersistBuildsAsync();
            RefreshGrid();
            await RefreshAnalysisVariantsAsync();
            if (!_builds.Any(b => b.UpdateAvailable)) UpdateBanner.Visibility = Visibility.Collapsed;
        }
    }

    private async void DeleteOne_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || sender is not System.Windows.Controls.Button { Tag: Guid id }) return;
        var build = _builds.FirstOrDefault(x => x.Id == id);
        if (build is null) return;

        var answer = System.Windows.MessageBox.Show(
            $"Remove '{build.Name}' and delete its synced .build files from the BuildPlanner folder?\n\nThis does not delete unrelated files.",
            "Confirm deletion", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);

        if (answer != System.Windows.MessageBoxResult.Yes) return;

        try
        {
            BuildSyncService.DeleteBuildFiles(build, DirectoryTextBox.Text.Trim());
            _builds.Remove(build);
            await PersistBuildsAsync();
            await RefreshAnalysisVariantsAsync();
            SetStatus($"Removed {build.Name}.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not fully remove the build files:\n{ex.Message}",
                "Delete failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    // ---- Build update detection -------------------------------------------------------------

    private async Task CheckForUpdatesAsync()
    {
        if (_checking || _busy || !_settings.CheckForUpdates || _builds.Count == 0) return;
        _checking = true;
        try
        {
            await _checker.FindUpdatedAsync(_builds.ToList());
            await PersistBuildsAsync();

            var pending = _builds.Where(b => b.UpdateAvailable).ToList();
            if (pending.Count == 0) { UpdateBanner.Visibility = Visibility.Collapsed; return; }

            if (_settings.AutoResync)
            {
                foreach (var build in pending) await SyncBuildAsync(build, silent: true);
                SetStatus($"Updated automatically: {string.Join(", ", pending.Select(b => b.Name))}.");
                return;
            }

            // Only announce a given version of a build once, so a dismissed banner stays dismissed.
            var fresh = pending.Where(b => !_notified.TryGetValue(b.Id, out var seen) || seen != b.LatestStamp).ToList();
            if (fresh.Count == 0) return;
            foreach (var build in fresh) _notified[build.Id] = build.LatestStamp ?? "";

            var text = pending.Count == 1
                ? $"An update was detected for \u201C{pending[0].Name}\u201D. Resync it now?"
                : $"Updates were detected for {pending.Count} builds ({string.Join(", ", pending.Select(b => b.Name))}). Resync them now?";
            UpdateBannerText.Text = text;
            UpdateBanner.Visibility = Visibility.Visible;
            SetStatus(text);
            NotifyInBackground(text);
        }
        finally { _checking = false; }
    }

    /// <summary>A passive Windows notification, only when the window is not in front. It never takes focus.</summary>
    private void NotifyInBackground(string text)
    {
        if (IsVisible && IsActive && WindowState != WindowState.Minimized) return;
        try { _tray.ShowBalloonTip(8000, "Waymark", text, Forms.ToolTipIcon.Info); }
        catch { /* notifications are a nicety; the banner is the real signal */ }
    }

    // ---- Tray icon ---------------------------------------------------------------------------

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"))!.Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Tool launcher",null,(_,_)=>{ ShowFromTray(); Wheel_Click(this,new RoutedEventArgs()); });
        menu.Items.Add("Reset overlay positions",null,(_,_)=>RestoreWindows_Click(this,new RoutedEventArgs()));
        menu.Items.Add("Open Waymark", null, (_, _) => ShowFromTray());
        _restartMenuItem = new Forms.ToolStripMenuItem("Restart to update", null, (_, _) => RestartForAppUpdate()) { Visible = false };
        menu.Items.Add(_restartMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        var icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream),
            Text = "Waymark",
            ContextMenuStrip = menu,
            Visible = true
        };
        icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowFromTray(); };
        icon.BalloonTipClicked += (_, _) => ShowFromTray();
        return icon;
    }

    // ---- App (self) updates ------------------------------------------------------------------

    private async Task CheckAppUpdateAsync(bool manual)
    {
        if (_pendingAppUpdate is not null)
        {
            if (manual) { ShowAppUpdateBanner(); }
            return;
        }
        if (_checkingApp) return;
        _checkingApp = true;
        if (manual && !AppUpdater.IsInstalled)
        {
            SetStatus("Self-update only works in the installed version of the app.");
            _checkingApp = false;
            return;
        }
        if (manual) { CheckAppUpdateButton.IsEnabled = false; SetStatus("Checking for a new version…"); }
        try
        {
            var ready = await AppUpdater.CheckAndDownloadAsync();
            if (ready is not { } r)
            {
                if (manual) SetStatus("You are on the latest version.");
                return;
            }

            _pendingAppUpdate = r;
            if (_restartMenuItem is not null) _restartMenuItem.Visible = true;
            ShowAppUpdateBanner();
            NotifyInBackground($"Version {r.Update.TargetFullRelease.Version} is ready. Restart the app to update.");
        }
        finally
        {
            _checkingApp = false;
            CheckAppUpdateButton.IsEnabled = true;
        }
    }

    private void ShowAppUpdateBanner()
    {
        if (_pendingAppUpdate is not { } r) return;
        var text = $"Version {r.Update.TargetFullRelease.Version} is ready. Restart to update?";
        AppUpdateBannerText.Text = text;
        AppUpdateBanner.Visibility = Visibility.Visible;
        SetStatus(text);
    }

    private void RestartForAppUpdate()
    {
        if (_pendingAppUpdate is not { } r) return;
        _exiting = true;
        PrepareForExit();
        r.Manager.ApplyUpdatesAndRestart(r.Update);
    }

    private void AppUpdateRestart_Click(object sender, RoutedEventArgs e) => RestartForAppUpdate();
    private void AppUpdateLater_Click(object sender, RoutedEventArgs e) => AppUpdateBanner.Visibility = Visibility.Collapsed;
    private async void CheckAppUpdate_Click(object sender, RoutedEventArgs e) => await CheckAppUpdateAsync(manual: true);

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _exiting = true;
        PrepareForExit();
        Close();
    }

    /// <summary>Removes the tray icon right away so no ghost icon is left behind when the process ends.</summary>
    public void PrepareForExit() => _tray.Visible = false;

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting)
        {
            _analysisHotkey?.Dispose();
            CloseLoot();
            DesktopLoot.End();
            CloseTrials();
            DesktopTrials.End();
            ResetCampaign();
            _overlayLifetime.Cancel();
            _analysisOverlay?.Close();
            return;
        }
        // The close button only hides the window; the app keeps running (and checking for updates) in the tray.
        e.Cancel = true;
        if (NavCampaign.IsChecked == true && _campaign is { Held: true })
        {
            Guide.Stop();
            OpenDesktopCampaign();
        }
        Hide();
        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray.ShowBalloonTip(4000, "Waymark", "Still running in the tray. Right-click the icon to exit.", Forms.ToolTipIcon.Info);
    }

    /// <summary>Lets a second launch bring this already-running instance to the front.</summary>
    private void StartShowListener()
    {
        if (Program.ShowSignal is not { } signal) return;
        var thread = new Thread(() =>
        {
            while (signal.WaitOne())
                Dispatcher.BeginInvoke(ShowFromTray);
        }) { IsBackground = true };
        thread.Start();
    }

    private async void BannerResync_Click(object sender, RoutedEventArgs e)
    {
        if (AutoResyncPromptCheck.IsChecked == true)
        {
            _settings.AutoResync = true;
            await _configuration.SaveSettingsAsync(_settings);
            _loadingSettings = true;
            AutoResyncCheck.IsChecked = true;
            _loadingSettings = false;
            AutoResyncPromptCheck.IsChecked = false;
        }

        UpdateBanner.Visibility = Visibility.Collapsed;
        foreach (var build in _builds.Where(b => b.UpdateAvailable).ToList())
            await SyncBuildAsync(build);
    }

    private void BannerDismiss_Click(object sender, RoutedEventArgs e) =>
        UpdateBanner.Visibility = Visibility.Collapsed;

    private async void UpdateSettings_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _settings.CheckForUpdates = CheckUpdatesCheck.IsChecked == true;
        _settings.AutoResync = AutoResyncCheck.IsChecked == true;
        await _configuration.SaveSettingsAsync(_settings);
        if (_settings.CheckForUpdates) await CheckForUpdatesAsync();
        else UpdateBanner.Visibility = Visibility.Collapsed;
    }

    private async Task PersistBuildsAsync() =>
        await _configuration.SaveBuildsAsync(_builds);

    private async Task RefreshAnalysisVariantsAsync()
    {
        var profile = ActiveProfile;
        var choices = _builds.SelectMany(build => build.Variants.Select((variant, index) =>
        {
            var name = build.Variants.Count(other => other.Name == variant.Name) > 1
                ? $"{variant.Name} ({index + 1})"
                : variant.Name;
            return new AnalysisVariant(build.Id, variant, $"{build.Name} — {name}");
        })).ToList();
        var selected = choices.FirstOrDefault(choice =>
            choice.BuildId == profile.BuildId && choice.Variant.Id == profile.VariantId);

        _refreshingAnalysisVariants = true;
        try
        {
            AnalysisVariantBox.ItemsSource = choices;
            AnalysisVariantBox.SelectedItem = selected;
        }
        finally
        {
            _refreshingAnalysisVariants = false;
        }

        var selectionRemoved = selected is null && profile.VariantId is not null;
        AnalysisResyncButton.Visibility = choices.Count == 0 && _builds.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        AnalysisVariantHint.Text = choices.Count == 0
            ? _builds.Count == 0
                ? "Open Build Sync to add a Mobalytics guide and load its variants."
                : "Resync your registered builds to load their variants."
            : selectionRemoved
                ? "The previously selected variant is unavailable. Choose a variant to continue."
                : $"Choose the active variant for {profile.Name}. Switch characters in Gear.";
        CompareBuilds.Visibility = _builds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_analysisRequested) ShowAnalysis();
        if (selectionRemoved) await SaveActiveVariantAsync(null);
        else RefreshDashboard();
    }

    private async void AnalysisVariant_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingAnalysisVariants || AnalysisVariantBox.SelectedItem is not AnalysisVariant selected) return;
        _analyzeAll = false;
        if (_analysisRequested) ShowAnalysis();
        await SaveActiveVariantAsync(selected);
    }

    private async Task SaveActiveVariantAsync(AnalysisVariant? selected)
    {
        var profile = ActiveProfile;
        profile.BuildId = selected?.BuildId;
        profile.VariantId = selected?.Variant.Id;
        if (profile.Id == Guid.Empty)
        {
            _settings.ActiveBuildId = profile.BuildId;
            _settings.ActiveVariantId = profile.VariantId;
        }
        RefreshDashboard();
        try
        {
            await _configuration.SaveSettingsAsync(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Could not save the active variant: {ex.Message}");
        }
    }

    private void AnalyzeActive_Click(object sender, RoutedEventArgs e)
    {
        _analysisRequested = true;
        _analyzeAll = false;
        ShowAnalysis();
    }

    private void RefreshDashboard()
    {
        try { _analysisOverlay?.UpdateDashboard(_builds, _settings, ActiveEquipment); }
        catch (Exception ex) { SetStatus($"Could not refresh gear dashboard: {ex.Message}"); }
    }

    private void Dashboard_Click(object sender, RoutedEventArgs e) =>
        NavGear.IsChecked = true;

    private void MoveFromHeader(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Navigation buttons handle their own presses before the event reaches the header.
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        e.Handled = true;
        DragMove();
    }

    private void OpenCrafting(IntPtr anchor)
    {
        var overlay = GetOverlay();
        var league = _settings.EffectiveLeague;
        overlay.PresentCrafting(anchor, ActiveProfile, league);
        if (league.Length == 0) _ = RefreshCraftingLeagueAsync(overlay);
    }

    private void OpenDashboard(IntPtr anchor)
    {
        _scan.Cancel();
        if (_settings.Profiles.Count == 0) return;
        try
        {
            var overlay = GetOverlay();
            overlay.UpdateDashboard(_builds, _settings, ActiveEquipment);
            overlay.PresentDashboard(anchor);
        }
        catch (Exception ex) { SetStatus($"Could not open gear dashboard: {ex.Message}"); }
    }

    private ItemAnalysisOverlay GetOverlay()
    {
        if (_analysisOverlay is { } existing) return existing;
        var overlay = new ItemAnalysisOverlay();
        ConnectWaymark(overlay);
        overlay.Positions = _settings.OverlayPositions;
        overlay.PositionEdited += async () => await SaveAppearanceAsync();
        overlay.SetShortcuts(Shortcut);
        overlay.SetInterfaceSize(_settings.InterfaceSize);
        overlay.SetSaveProfile(ActiveProfile.Name);
        overlay.Crafting.Tablets.DelayChanged=async delay=>
        {
            _settings.TabletDelayMin=delay.Minimum;
            _settings.TabletDelayMax=delay.Maximum;
            await SaveAppearanceAsync();
        };
        overlay.Crafting.Guides = () => _builds.SelectMany(build => build.Variants.SelectMany(variant =>
            variant.ReferenceGear.Where(item => Crafting.Armour.GuideSlot(item.Slot) != null).Select(item =>
                Crafting.GuideSnapshot.From(build, variant, item, 1)))).ToArray();
        overlay.DashboardView.CraftRequested += guide =>
        {
            if (DesktopHost.Children.Contains(overlay.Dashboard)) NavCrafting.IsChecked = true;
            else OpenCrafting(overlay.DashboardAnchor);
            overlay.Crafting.ShowPlanner();
            overlay.Crafting.Import(guide);
        };
        overlay.Crafting.Profit.LastCheck=()=>_recent.FirstOrDefault()?.Raw ?? DesktopPrice.ItemCopy;
        overlay.Crafting.Profit.LastInspection=()=>_inspection.Current?.Raw;
        overlay.Crafting.ScanRequested += () =>
        {
            if (_capturingItem) return;
            _scan.Arm(overlay.Crafting.Session, Environment.TickCount64);
            if (DesktopHost.Children.Contains(overlay.Crafting)) WindowState = WindowState.Minimized;
            else overlay.Dismiss(forScan: true);
            SetStatus($"Hover your item in PoE2 and press {Shortcut(OverlayAction.Analyze)} within 45 seconds. {Shortcut(OverlayAction.Crafting)} cancels.");
        };
        overlay.DashboardView.ProfileSelected += async id => await SelectProfileAsync(overlay, id);
        overlay.DashboardView.ProfileSaved += async (name, rename) => await SaveProfileAsync(overlay, name, rename);
        overlay.DashboardView.VariantSelected += (build, variant) =>
        {
            var selection = AnalysisVariantBox.Items.OfType<AnalysisVariant>()
                .FirstOrDefault(candidate => candidate.BuildId == build && candidate.Variant.Id == variant);
            if (selection is null) return;
            // Use the same selection and persistence path as the desktop picker.
            AnalysisVariantBox.SelectedItem = selection;
        };
        overlay.SaveRequested += (slot, item) =>
        {
            ActiveEquipment.Save(slot, item);
            RefreshDashboard();
        };
        overlay.HomeRequested += () => OpenDashboard(overlay.DashboardAnchor);
        overlay.CraftingRequested += () => OpenCrafting(overlay.DashboardAnchor);
        overlay.SettingsRequested += () =>
        {
            overlay.Dismiss();
            NavSettings.IsChecked = true;
            ShowFromTray();
        };
        _analysisOverlay = overlay;
        overlay.Closed += (_, _) => { _scan.Cancel(); _analysisOverlay = null; };
        return overlay;
    }

    private bool _changingProfile;

    private async Task SelectProfileAsync(ItemAnalysisOverlay overlay, Guid id, CharacterProfile? created=null)
    {
        if (_changingProfile || id == _settings.ActiveProfileId ||
            (created==null && !_settings.Profiles.Any(p => p.Id == id))) return;
        _changingProfile=true;
        overlay.DashboardView.IsEnabled=false;
        var previousId = _settings.ActiveProfileId;
        if (created!=null) _settings.Profiles.Add(created);
        _settings.ActiveProfileId = id;
        try { await _configuration.SaveSettingsAsync(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.ActiveProfileId = previousId;
            if (created!=null) _settings.Profiles.Remove(created);
            RefreshDashboard();
            overlay.DashboardView.ShowProfileStatus($"Could not switch profiles. {ex.Message}");
            return;
        }
        finally
        {
            overlay.DashboardView.IsEnabled=true;
            _changingProfile=false;
        }
        _scan.Cancel();
        _recent.Clear();
        UseRecentCheck.Visibility = Visibility.Collapsed;
        _inspection.Clear();
        CloseLoot();
        DesktopLoot.End();
        ResetTrials();
        ResetCampaign();
        overlay.Trading.Forget();
        _inspection.Priorities.Use(ActiveProfile.Priorities ??= new());
        _desktopItem = _desktopLeague = null;
        if (!Guide.Navigating) Guide.Stop();
        DesktopPrice.BindItem(null,"");
        overlay.PriceCheck.BindItem(null,"");
        UpdateHome();
        if (SettingsPage.IsVisible) _ = LoadPriceLeaguesAsync();
        overlay.ClearItemView();
        overlay.SetSaveProfile(ActiveProfile.Name);
        _analyzeAll = false;
        await RefreshAnalysisVariantsAsync();
    }

    private async Task SaveProfileAsync(ItemAnalysisOverlay overlay, string name, bool rename)
    {
        name = name.Trim();
        var current = ActiveProfile;
        if (name.Length == 0 || _settings.Profiles.Any(profile =>
            (!rename || profile.Id != current.Id) && profile.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            overlay.DashboardView.ShowProfileStatus(name.Length == 0 ? "Enter a character name." : "That name is already in use.");
            return;
        }

        overlay.DashboardView.CloseProfileEditor();
        if (rename)
        {
            int index=_settings.Profiles.IndexOf(current);
            _settings.Profiles[index] = current with { Name = name, NeedsReview=false };
            try { await _configuration.SaveSettingsAsync(_settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _settings.Profiles[index]=current;
                overlay.DashboardView.ShowProfileStatus($"Could not rename this character. {ex.Message}");
                return;
            }
            overlay.SetSaveProfile(ActiveProfile.Name);
            UpdateHome();
            RefreshDashboard();
        }
        else
        {
            var profile = new CharacterProfile(Guid.NewGuid(), name);
            await SelectProfileAsync(overlay, profile.Id,profile);
        }
    }

    private void ClearGear_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Profiles.Count == 0) return;
        var equipment = ActiveEquipment;
        if (System.Windows.MessageBox.Show(this, $"Clear all saved equipment for {ActiveProfile.Name}?",
            "Clear saved gear", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            equipment.Clear();
            RefreshDashboard();
            SetStatus("Saved equipment cleared.");
        }
        catch (Exception ex) { SetStatus($"Could not clear gear: {ex.Message}"); }
    }

    private void RegisterAnalysisHotkey()
    {
        if (_analysisHotkey==null)
        {
            _analysisHotkey=new ItemAnalysisHotkey(Dispatcher,IsOverlayShortcutTarget,HandleOverlayShortcut);
            _analysisHotkey.LauncherReleased+=()=>_analysisOverlay?.Wheel.ReleaseSelection();
            _analysisHotkey.StashReleased+=()=>{if(_openingStash || _loot?.View.IsRewards==false) CloseLoot();};
            _analysisHotkey.TradeReleased+=(target,held)=>{ _campaignWindow?.Close();CloseTrials();CloseLoot();OpenTradeShortcut(target,true,held); };
            _analysisHotkey.TradePeek+=held=>_analysisOverlay?.PeekTrading(held);
        }
        var entries = OverlayShortcut.Defaults.Keys.ToDictionary(action => action, Shortcut);
        foreach (var action in new[]{ OverlayAction.Launcher,OverlayAction.Inspect,OverlayAction.TradePanel,OverlayAction.TradeItem,OverlayAction.Stash,OverlayAction.Rewards,OverlayAction.TrialRelic,OverlayAction.TrialMap,OverlayAction.Campaign })
        {
            if (_settings.OverlayShortcuts.ContainsKey(action.ToString())) continue;
            // Migrate old bindings without taking over a key the player already uses.
            var free = Enumerable.Range(1,24).Select(n=>"F"+n).Prepend(OverlayShortcut.Defaults[action])
                .First(k=>!entries.Any(p=>p.Key!=action && string.Equals(p.Value.Trim(),k,StringComparison.OrdinalIgnoreCase)));
            entries[action] = free;
            _settings.OverlayShortcuts[action.ToString()] = free;
        }
        if (!OverlayShortcut.TryBuild(entries, out var bindings, out _))
        {
            _settings.OverlayShortcuts = new();
            OverlayShortcut.TryBuild(OverlayShortcut.Defaults, out bindings, out _);
        }
        UpdateHome();
        _analysisHotkey.UpdateBindings(bindings);
        Tour.SetKeys(Shortcut(OverlayAction.Gear),Shortcut(OverlayAction.Analyze),Shortcut(OverlayAction.Crafting));
        NavTrading.ToolTip = $"Open Merchant with {Shortcut(OverlayAction.TradePanel)}. Tap {Shortcut(OverlayAction.TradeItem)} over a listing to reprice or hold to track.";
        NavLoot.ToolTip = $"Stash prices ({Shortcut(OverlayAction.Stash)}) or Runic Remnants ({Shortcut(OverlayAction.Rewards)})";
        NavAnalysis.ToolTip = $"Compare a drop in game with {Shortcut(OverlayAction.Analyze)}";
        NavGear.ToolTip = $"Gear ({Shortcut(OverlayAction.Gear)})";
        NavCrafting.ToolTip = $"Crafting ({Shortcut(OverlayAction.Crafting)})";
        if (_analysisOverlay!=null) SetTradingKeys(_analysisOverlay.Trading);
        LauncherButton.Content = $"Tools   ·   {Shortcut(OverlayAction.Launcher)}";
        DesktopInspect.SetKey(Shortcut(OverlayAction.Inspect));
        _analysisOverlay?.Inspector.SetKey(Shortcut(OverlayAction.Inspect));
        NavInspect.ToolTip=$"Inspect a drop in game with {Shortcut(OverlayAction.Inspect)}";
        NavTrials.ToolTip=$"Hover a relic and press {Shortcut(OverlayAction.TrialRelic)} or open the floor map and press {Shortcut(OverlayAction.TrialMap)}.";
        NavCampaign.ToolTip = $"Toggle the campaign guide in game with {Shortcut(OverlayAction.Campaign)}.";
        var shortcut = Shortcut(OverlayAction.Analyze);
        var crafting = Shortcut(OverlayAction.Crafting);
        var dashboardShortcut = Shortcut(OverlayAction.Gear);
        _analysisOverlay?.SetShortcuts(Shortcut);
        if (_analysisOverlay != null) _analysisOverlay.EmptyRecent.Text = HistoryHint.Text;
        AnalysisShortcutHint.Text = _analysisHotkey.Register()
            ? $"In PoE2, use {shortcut} to analyze, {Shortcut(OverlayAction.PriceCheck)} to check prices, {crafting} for Crafting or {dashboardShortcut} for gear. Use Windowed or Windowed Fullscreen."
            : $"Windows could not start the overlay shortcuts (error {_analysisHotkey.RegistrationError}).";
    }

    private bool IsOverlayShortcutTarget(OverlayAction action, IntPtr foreground) =>
        !_exiting && !_changingProfile && (action != OverlayAction.Dismiss || _analysisOverlay?.IsVisible == true || _loot!=null || _trialWindow!=null || _campaignWindow!=null) &&
        (_analysisOverlay?.OwnsWindow(foreground) == true || ItemAnalysisHotkey.IsGameWindow(foreground) ||
            (action is OverlayAction.Dismiss or OverlayAction.Launcher or OverlayAction.TrialRelic or OverlayAction.TrialMap && _trialWindow?.Owns(foreground)==true) ||
            (action is OverlayAction.Dismiss or OverlayAction.Launcher or OverlayAction.Campaign && _campaignWindow?.Owns(foreground)==true) ||
            (action is OverlayAction.Dismiss or OverlayAction.Launcher or OverlayAction.Stash or OverlayAction.Rewards && _loot?.Owns(foreground)==true));

    private void OpenFromShortcut(IntPtr foreground, bool crafting)
    {
        if (_exiting || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        _scan.Cancel();
        if (crafting && _analysisOverlay is { CraftingOpen: true } visible)
        {
            visible.Dismiss();
            return;
        }
        var anchor = _analysisOverlay is { } overlay && overlay.OwnsWindow(foreground)
            ? overlay.DashboardAnchor : foreground;
        if (crafting) OpenCrafting(anchor);
        else OpenDashboard(anchor);
    }

    private void PresentAnalysisOverlay(IntPtr gameWindow, string title, string? variant, string? message, string status,
        IReadOnlyList<ItemAnalysis.SlotComparison>? comparisons = null, ItemAnalysis.Item? item = null)
    {
        var positioned = _analysisOverlay!.Present(gameWindow, title, variant, message, comparisons, item);
        SetStatus(positioned ? status : "Windows could not place the item analysis overlay above the game.");
    }

    private async void AnalyzeHoveredItem(IntPtr foreground, OverlayAction action)
    {
        if (_exiting || _capturingItem || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        var overlay = _analysisOverlay;
        var fromOverlay = overlay?.OwnsWindow(foreground) == true;
        var gameWindow = fromOverlay ? overlay!.ResolveGameWindow() : foreground;
        if (!ItemAnalysisHotkey.IsGameWindow(gameWindow))
        {
            var message = $"Focus your PoE2 window and press {Shortcut(action)} again.";
            if (fromOverlay) overlay!.ShowShortcutWarning(message);
            SetStatus(message);
            return;
        }

        overlay ??= GetOverlay();
        var profileId = _settings.ActiveProfileId;
        var inspectionRevision = _inspection.Revision;
        var visible = overlay.IsVisible;
        var request = action == OverlayAction.Analyze
            ? _scan.Take(overlay.Crafting.Session, profileId, Environment.TickCount64, overlay.CraftingOpen) : null;

        _capturingItem = true;
        try
        {
            if (fromOverlay && !await ItemAnalysisHotkey.FocusGameAsync(foreground, gameWindow, _overlayLifetime.Token))
            {
                var focusWarning = $"Windows couldn't focus PoE2. Click the game and press {Shortcut(action)} again.";
                if (overlay.IsVisible) overlay.ShowShortcutWarning(focusWarning);
                SetStatus(focusWarning);
                return;
            }

            if (_exiting || _analysisOverlay != overlay || overlay.IsVisible != visible ||
                !ItemAnalysisHotkey.IsForeground(gameWindow)) return;
            if (visible)
            {
                overlay.Dismiss();
                // Give PoE2 a frame to show the hovered tooltip after the overlay moves out of the way.
                await Task.Delay(60, _overlayLifetime.Token);
                if (_exiting || _analysisOverlay != overlay || overlay.IsVisible ||
                    profileId != _settings.ActiveProfileId || !ItemAnalysisHotkey.IsForeground(gameWindow)) return;
            }

            if (action is OverlayAction.PriceCheck or OverlayAction.CraftOfExile or OverlayAction.Inspect)
            {
                var raw = await ItemAnalysisHotkey.CopyItemTextAsync(gameWindow, _overlayLifetime.Token,
                    advanced: action is OverlayAction.PriceCheck or OverlayAction.Inspect);
                if (_exiting || _analysisOverlay != overlay || overlay.IsVisible || profileId!=_settings.ActiveProfileId ||
                    !ItemAnalysisHotkey.IsForeground(gameWindow)) return;
                if (action == OverlayAction.Inspect)
                {
                    bool refresh=_inspection.Pinned && _inspection.Current!=null;
                    if (!_inspection.CompleteCopy(inspectionRevision,raw)) return;
                    overlay.PresentInspector(gameWindow,refresh);
                }
                else if (action == OverlayAction.PriceCheck)
                    overlay.PresentPriceCheck(gameWindow, raw, _settings.EffectiveLeague);
                else if (raw != null && raw.Length <= 32768 && ItemAnalysis.ParseItem(raw) != null)
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Crafting.PriceItem.CraftOfExileUrl(raw))
                            { UseShellExecute = true });
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                    {
                        PresentAnalysisOverlay(gameWindow, "Craft of Exile 2", null, "Windows couldn't open your browser.", ex.Message);
                    }
                }
                else PresentAnalysisOverlay(gameWindow, "Craft of Exile 2", null,
                    "No English item text was copied. Hover over the item and try again.", "No item imported.");
                return;
            }

            if (request is { } session)
            {
                var raw = await ItemAnalysisHotkey.CopyItemTextAsync(gameWindow, _overlayLifetime.Token, advanced:session.Profit);
                if (_exiting || _analysisOverlay != overlay || profileId != _settings.ActiveProfileId ||
                    session != overlay.Crafting.Session || overlay.IsVisible) return;
                if (!ItemAnalysisHotkey.IsForeground(gameWindow))
                {
                    SetStatus($"Craft scan cancelled after focus changed. {Shortcut(OverlayAction.Crafting)} reopens the project.");
                    return;
                }
                overlay.PresentScanResult(gameWindow);
                if (session == overlay.Crafting.Session) overlay.Crafting.ReviewScan(raw);
                return;
            }
            if (AnalysisVariantBox.SelectedItem is not AnalysisVariant)
            {
                PresentAnalysisOverlay(gameWindow, "Choose an active variant", null,
                    "Open Poe2BuildSync from the tray and select a synced variant on the Analyze page.",
                    "Overlay shortcut received. Select a synced variant on the Analyze page.");
                return;
            }

            var text = await ItemAnalysisHotkey.CopyItemTextAsync(gameWindow, _overlayLifetime.Token);
            var item = text == null ? null : ItemAnalysis.ParseItem(text);
            if (_exiting || _analysisOverlay != overlay || overlay.IsVisible || profileId != _settings.ActiveProfileId ||
                !ItemAnalysisHotkey.IsForeground(gameWindow)) return;

            if (AnalysisVariantBox.SelectedItem is not AnalysisVariant target)
            {
                PresentAnalysisOverlay(gameWindow, "Active variant unavailable", null, "Choose another variant on the Analyze page.",
                    "The active variant changed while the item was being copied.");
                return;
            }

            if (item is null)
            {
                PresentAnalysisOverlay(gameWindow, "Item analysis", target.Label,
                    "No English item text was copied. Hover over an item and try again.",
                    "Overlay shortcut received, but no English item text was copied.");
                return;
            }

            var comparisons = ItemAnalysis.Compare(item, target.Variant);
            var message = comparisons.Count == 0 ? ItemAnalysis.NoRecommendations(item, target.Variant) : null;
            PresentAnalysisOverlay(gameWindow, item.Name, target.Label, message,
                $"Item analyzed against {target.Label}.", comparisons, item);
        }
        catch (OperationCanceledException) when (_overlayLifetime.IsCancellationRequested)
        {
            // The app is closing.
        }
        finally
        {
            _capturingItem = false;
        }
    }

    private void AnalyzeAll_Click(object sender, RoutedEventArgs e)
    {
        _analysisRequested = true;
        _analyzeAll = true;
        ShowAnalysis();
    }

    private void ShowAnalysis()
    {
        var targets = _analyzeAll
            ? AnalysisVariantBox.Items.OfType<AnalysisVariant>().ToArray()
            : AnalysisVariantBox.SelectedItem is AnalysisVariant selected ? [selected] : [];
        if (targets.Length == 0)
        {
            AnalysisResult.Text = AnalysisVariantBox.Items.Count == 0
                ? "Sync a build before analyzing an item."
                : "Choose the build variant you want to compare against.";
            return;
        }

        var item = ItemAnalysis.ParseItem(AnalysisItemText.Text);
        AnalysisResult.Text = item is null
            ? "Paste the complete English item text copied from PoE2."
            : string.Join("\n\n", targets.Select(target =>
                $"{target.Label}\n{ItemAnalysis.Describe(item, target.Variant)}"));
    }

    private void RefreshGrid()
    {
        CountTextBlock.Text = _builds.Count == 0 ? "Your Builds" : $"Your Builds ({_builds.Count})";
        EmptyTextBlock.Visibility = _builds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetStatus(string message) => StatusTextBlock.Text = message;
}
