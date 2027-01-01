using Velopack;
using Velopack.Sources;

namespace Poe2BuildSync.Services;

/// <summary>
/// Checks the GitHub Releases of the repo (published with release.ps1) for a newer version.
/// </summary>
public static class AppUpdater
{
    private const string RepoUrl = "https://github.com/BelvedereHenrique/Poe2BuildSync";

    /// <summary>False when running from the IDE or <c>dotnet run</c>, where self-update is impossible.</summary>
    public static bool IsInstalled
    {
        get { try { return new UpdateManager(new GithubSource(RepoUrl, null, false)).IsInstalled; } catch { return false; } }
    }

    /// <summary>The installed version, or the build's own version when running from the IDE.</summary>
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
            if (!string.IsNullOrWhiteSpace(info)) return $"{info.Split('+')[0]} (dev)";
            var v = assembly.GetName().Version;
            return v is null ? "dev" : $"{v.Major}.{v.Minor}.{v.Build} (dev)";
        }
    }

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
