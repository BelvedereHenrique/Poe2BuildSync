using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

/// <summary>Detects whether the author has published a newer version of a registered build.</summary>
public sealed class BuildUpdateChecker(MobalyticsDownloader downloader)
{
    /// <summary>
    /// Checks every synced build and returns the ones that changed since their last sync.
    /// Network or lookup errors are skipped quietly; the next check tries again.
    /// </summary>
    public async Task<List<BuildRegistration>> FindUpdatedAsync(IEnumerable<BuildRegistration> builds,
        CancellationToken cancellationToken = default)
    {
        var updated = new List<BuildRegistration>();
        foreach (var build in builds)
        {
            if (build.Status != "Success") continue; // only builds that are currently in the BuildPlanner folder
            try
            {
                var (id, stamp) = await downloader.GetVersionAsync(build.Url, build.DocumentId, cancellationToken);
                build.DocumentId = id;

                if (build.RemoteStamp is null)
                {
                    // Synced by an older app version: remember the current state as the baseline.
                    build.RemoteStamp = stamp;
                    continue;
                }

                build.LatestStamp = stamp;
                build.UpdateAvailable = stamp != build.RemoteStamp;
                if (build.UpdateAvailable) updated.Add(build);
            }
            catch (OperationCanceledException) { throw; }
            catch { /* offline or Mobalytics hiccup: try again at the next tick */ }
        }
        return updated;
    }
}
