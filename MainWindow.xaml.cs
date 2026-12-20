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

    public MainWindow()
    {
        InitializeComponent();
        _sync = new BuildSyncService(_downloader);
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
        // DWMWA_USE_IMMERSIVE_DARK_MODE; ignored on versions that don't support it.
        var enabled = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref enabled, sizeof(int));
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = await _configuration.LoadSettingsAsync();
        DirectoryTextBox.Text = _settings.BuildPlannerDirectory;
        foreach (var build in await _configuration.LoadBuildsAsync()) _builds.Add(build);
        RefreshGrid();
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

    private async Task SyncBuildAsync(BuildRegistration build)
    {
        if (_busy) return;
        var directory = DirectoryTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            System.Windows.MessageBox.Show("Choose the BuildPlanner directory first.");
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
            System.Windows.MessageBox.Show($"Could not synchronize '{build.Name}'.\n\n{ex.Message}",
                "Synchronization failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            await PersistBuildsAsync();
            RefreshGrid();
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

    private async Task PersistBuildsAsync() =>
        await _configuration.SaveBuildsAsync(_builds);

    private void RefreshGrid()
    {
        CountTextBlock.Text = _builds.Count == 0 ? "Your Builds" : $"Your Builds ({_builds.Count})";
        EmptyTextBlock.Visibility = _builds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetStatus(string message) => StatusTextBlock.Text = message;
}
