using Poe2BuildSync.Services;

namespace Poe2BuildSync;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        var ready = await AppUpdater.CheckAndDownloadAsync();
        if (ready is not { } r) return;

        var answer = System.Windows.MessageBox.Show(
            $"Version {r.Update.TargetFullRelease.Version} has been downloaded. Restart now to update?",
            "Update available", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Information);
        if (answer == System.Windows.MessageBoxResult.Yes)
            r.Manager.ApplyUpdatesAndRestart(r.Update);
    }
}
