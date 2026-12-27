using System.Net.Http;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed partial class ProjectStore
{
    private static readonly object TabletLogLock = new();

    internal void LogTablet(Guid? runId, string tablet, string action, object details)
    {
        try
        {
            var entry = JsonSerializer.Serialize(new
            {
                utc = DateTimeOffset.UtcNow, runId, tablet, action, details
            });
            lock (TabletLogLock)
            {
                var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Logs");
                Directory.CreateDirectory(folder);
                var file = new FileInfo(Path.Combine(folder, "tablet-analysis.jsonl"));
                if (file.Exists && file.Length >= 4 * 1024 * 1024)
                    File.Move(file.FullName, Path.Combine(folder, "tablet-analysis.previous.jsonl"), true);
                File.AppendAllText(file.FullName, entry + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException or JsonException or ArgumentException)
        {
            // Diagnostics must never interrupt a scan or its checkpoint.
            System.Diagnostics.Debug.WriteLine($"Tablet log unavailable ({ex.GetType().Name})");
        }
    }

    internal void LogTabletError(TabletRun run, string key, Exception error, string outcome,
        DateTimeOffset? retry = null)
    {
        LogTablet(run.Id, run.Plan.Base, "search-error", new
        {
            key, outcome, retry, stage = run.Market?.Stage ?? run.Stage,
            error = error.GetType().Name,
            httpStatus = (int?)(error as HttpRequestException)?.StatusCode,
            tradeCode = (error as TradeQueryRejected)?.TradeCode,
            rejection = (error as TradeQueryRejected)?.Explanation,
            filter = (error as TabletFilterException)?.Issue
        });
    }

    internal void LogTabletState(TabletRun? previous, TabletRun run)
    {
        if (previous?.Status == run.Status && previous.Phase == run.Phase) return;
        var matches = run.Searches.Values.Where(s => !s.Skipped && s.Status == SearchStatus.Done && s.Ids.Count > 0);
        LogTablet(run.Id, run.Plan.Base, "state", new
        {
            version = typeof(ProjectStore).Assembly.GetName().Version?.ToString(),
            mode = run.FullScan ? "full-scan" : run.Market != null ? "single-search" : "local",
            status = run.Status.ToString(), run.Stage, run.FinishedEarly, run.SampleSize,
            run.Requests, run.RateLimits, run.BlockedUntil, run.Market,
            offers = run.Offers.Count, planned = run.Searches.Count, run.Done, run.Empty, run.Failed,
            matchedSingles = matches.Count(s => !s.Key.Contains('|')),
            matchedPairs = matches.Count(s => s.Key.Contains('|')),
            pricedBySize = run.Results.Values.Where(r => r.Price > 0).GroupBy(r => r.Size)
                .ToDictionary(g => g.Key, g => g.Count())
        });
    }
}
