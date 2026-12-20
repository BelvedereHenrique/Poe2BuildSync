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

    public MainWindow()
    {
        InitializeComponent();
        _sync = new BuildSyncService(_downloader);
        _checker = new BuildUpdateChecker(_downloader);
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync();
        _appUpdateTimer.Tick += async (_, _) => await CheckAppUpdateAsync(manual: false);
        _tray = CreateTrayIcon();
        Closing += MainWindow_Closing;
        System.Windows.Application.Current.SessionEnding += (_, _) => _exiting = true; // never block logoff/shutdown
        Closed += (_, _) => { _updateTimer.Stop(); _appUpdateTimer.Stop(); _tray.Dispose(); };
        StartShowListener();
        BuildsList.ItemsSource = _builds;
        _builds.CollectionChanged += (_, _) => RefreshGrid();
        SourceInitialized += (_, _) => UseDarkTitleBar();
        Loaded += MainWindow_Loaded;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (BuildsPage is null || SettingsPage is null) return; // fires during InitializeComponent
        var settings = ReferenceEquals(sender, NavSettings);
        BuildsPage.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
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
        var caption = 0x0005070A;   // content colour #0A0705
        var border = 0x00335F7A;    // dim gold #7A5F33
        var text = 0x00C3D9E6;      // text colour #E6D9C3
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));  // DWMWA_CAPTION_COLOR
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));   // DWMWA_BORDER_COLOR
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));     // DWMWA_TEXT_COLOR
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = await _configuration.LoadSettingsAsync();
        DirectoryTextBox.Text = _settings.BuildPlannerDirectory;
        foreach (var build in await _configuration.LoadBuildsAsync()) _builds.Add(build);
        RefreshGrid();

        CheckUpdatesCheck.IsChecked = _settings.CheckForUpdates;
        AutoResyncCheck.IsChecked = _settings.AutoResync;
        _loadingSettings = false;

        VersionTextBlock.Text = $"PoE2 Build Sync {AppUpdater.CurrentVersion}";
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
        try { _tray.ShowBalloonTip(8000, "PoE2 Build Sync", text, Forms.ToolTipIcon.Info); }
        catch { /* notifications are a nicety; the banner is the real signal */ }
    }

    // ---- Tray icon ---------------------------------------------------------------------------

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"))!.Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open PoE2 Build Sync", null, (_, _) => ShowFromTray());
        _restartMenuItem = new Forms.ToolStripMenuItem("Restart to update", null, (_, _) => RestartForAppUpdate()) { Visible = false };
        menu.Items.Add(_restartMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        var icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream),
            Text = "PoE2 Build Sync",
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
        if (_exiting) return;
        // The close button only hides the window; the app keeps running (and checking for updates) in the tray.
        e.Cancel = true;
        Hide();
        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray.ShowBalloonTip(4000, "PoE2 Build Sync", "Still running in the tray. Right-click the icon to exit.", Forms.ToolTipIcon.Info);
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

    private void RefreshGrid()
    {
        CountTextBlock.Text = _builds.Count == 0 ? "Your Builds" : $"Your Builds ({_builds.Count})";
        EmptyTextBlock.Visibility = _builds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetStatus(string message) => StatusTextBlock.Text = message;
}
