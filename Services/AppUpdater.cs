using Velopack;
using Velopack.Sources;

namespace Poe2BuildSync.Services;

/// <summary>
/// Checks the GitHub Releases of the repo (published with release.ps1) for a newer version.
/// </summary>
public static class AppUpdater
{
    private const string RepoUrl = "https://github.com/BelvedereHenrique/Poe2BuildSync";

    /// <summary>Returns the version that was downloaded and is ready to apply, or null.</summary>
    public static async Task<(UpdateManager Manager, UpdateInfo Update)?> CheckAndDownloadAsync()
    {
        try
        {
            var manager = new UpdateManager(new GithubSource(RepoUrl, null, false));
            if (!manager.IsInstalled) return null; // running from dotnet run / IDE

            var update = await manager.CheckForUpdatesAsync();
            if (update is null) return null;

            await manager.DownloadUpdatesAsync(update);
            return (manager, update);
        }
        catch
        {
            return null; // never block the app over an update problem
        }
    }
}
