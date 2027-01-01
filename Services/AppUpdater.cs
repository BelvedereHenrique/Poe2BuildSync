using Velopack;
using Velopack.Sources;

namespace Poe2BuildSync.Services;

public static class AppUpdater
{
    private const string RepoUrl = "https://github.com/BelvedereHenrique/Poe2BuildSync";
    internal const string ReleasesUrl = RepoUrl + "/releases/latest";

    public static bool IsInstalled
    {
        get { try { return new UpdateManager(new GithubSource(RepoUrl, null, false)).IsInstalled; } catch { return false; } }
    }

    public static string CurrentVersion
    {
        get
        {
            try
            {
                var installed = new UpdateManager(new GithubSource(RepoUrl, null, false)).CurrentVersion;
                if (installed is not null) return installed.ToString();
            }
            catch { }
            var assembly = typeof(AppUpdater).Assembly;
            var info = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info)) return info.Split('+')[0];
            var v = assembly.GetName().Version;
            return v is null ? "local" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    // Let the caller distinguish a failed check from a successful one with no update.
    public static async Task<(UpdateManager Manager, UpdateInfo Update)?> CheckAndDownloadAsync()
    {
        var manager = new UpdateManager(new GithubSource(RepoUrl, null, false));
        if (!manager.IsInstalled) throw new InvalidOperationException("Updates require an installed copy.");
        var update = await manager.CheckForUpdatesAsync();
        if (update is null) return null;
        await manager.DownloadUpdatesAsync(update);
        return (manager, update);
    }
}
