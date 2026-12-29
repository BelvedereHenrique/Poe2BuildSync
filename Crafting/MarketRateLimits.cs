using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal static partial class TradeMarket
{
    private static readonly RateWindows Windows = RateWindows.Load(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Poe2BuildSync","market-windows.json"));

    // Access under PacingLock. Empty policy means there was no evidence that the limit is independent.
    internal sealed class RateWindows
    {
        private readonly Dictionary<(string Policy, string Rule, int Period, int Cap), Queue<DateTimeOffset>> history = new();
        private Dictionary<string,string> policies = new();
        private Dictionary<string,DateTimeOffset> deadlines = new();
        private sealed record Window(string Policy,string Rule,int Period,int Cap,DateTimeOffset[] Expiries);
        private sealed record Snapshot(Dictionary<string,string> Policies,Dictionary<string,DateTimeOffset> Deadlines,Window[] Windows);
        private string? file;

        internal DateTimeOffset Ready(string endpoint)
        {
            if (!policies.TryGetValue(endpoint,out var policy))
                return deadlines.Values.DefaultIfEmpty().Max();
            return Later(deadlines.GetValueOrDefault(""),deadlines.GetValueOrDefault(policy));
        }

        private void Prune(DateTimeOffset now)
        {
            foreach (var (key,queue) in history.ToArray())
            {
                while (queue.TryPeek(out var expiry) && expiry<=now) queue.Dequeue();
                if (queue.Count==0) history.Remove(key);
            }
            foreach (var (key,until) in deadlines.ToArray())
                if (until<=now) deadlines.Remove(key);
        }

        internal static RateWindows Load(string path)
        {
            try
            {
                if (File.Exists(path) && JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) is
                    { Policies: not null, Deadlines: not null, Windows: not null } snapshot)
                {
                    var restored = new RateWindows { file=path, policies=snapshot.Policies, deadlines=snapshot.Deadlines };
                    foreach (var w in snapshot.Windows)
                        if (w is { Expiries: not null, Period: >0, Cap: >0 })
                            restored.history[(w.Policy,w.Rule,w.Period,w.Cap)] = new(w.Expiries);
                    restored.Prune(DateTimeOffset.UtcNow);
                    return restored;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
            return new RateWindows { file=path };
        }

        internal bool Save()
        {
            if (file==null) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                var windows=history.Select(pair=>new Window(pair.Key.Policy,pair.Key.Rule,pair.Key.Period,
                    pair.Key.Cap,pair.Value.ToArray())).ToArray();
                File.WriteAllText(file+".tmp",JsonSerializer.Serialize(new Snapshot(policies,deadlines,windows)));
                File.Move(file+".tmp",file,true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
        }

        internal DateTimeOffset Observe(Func<string, string?> header, DateTimeOffset now,
            string fallbackPolicy = "trade", bool accepted = true, DateTimeOffset? retryAfter = null)
        {
            var next = now;
            var reported = header("X-Rate-Limit-Policy")?.Trim();
            if (!string.IsNullOrEmpty(reported)) policies[fallbackPolicy] = reported;
            var policy = policies.GetValueOrDefault(fallbackPolicy) ?? "";
            Prune(now);
            var rules = (header("X-Rate-Limit-Rules") ?? "").Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var rule in rules.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var limits = (header($"X-Rate-Limit-{rule}") ?? "").Split(',');
                var states = (header($"X-Rate-Limit-{rule}-State") ?? "").Split(',');
                for (int i = 0; i < Math.Min(limits.Length, states.Length); i++)
                {
                    var limit = limits[i].Split(':');
                    var state = states[i].Split(':');
                    if (limit.Length != 3 || state.Length != 3 ||
                        !int.TryParse(limit[0], out int cap) || cap <= 0 ||
                        !int.TryParse(limit[1], out int period) || period <= 0 ||
                        !int.TryParse(state[0], out int hits) || hits < 0 ||
                        !int.TryParse(state[2], out int penalty)) continue;

                    var key = (policy, rule.ToUpperInvariant(), period, cap);
                    if (!history.TryGetValue(key, out var expiries)) history[key] = expiries = new();
                    if (accepted && hits > 0) expiries.Enqueue(now.AddSeconds(period));
                    // Keep the newest observations when the server reports fewer hits.
                    while (expiries.Count > hits) expiries.Dequeue();

                    if (penalty > 0) next = Later(next, now.AddSeconds(penalty));
                    if (hits < cap) continue;
                    // At capacity one slot must expire. Above it we need more than one.
                    int extra = hits - cap;
                    var ready = extra < expiries.Count ? expiries.ElementAt(extra) : now.AddSeconds(period);
                    next = Later(next, ready);
                }
            }
            if (retryAfter is {} retry) next = Later(next,retry);
            if (next > now) deadlines[policy] = Later(next, deadlines.GetValueOrDefault(policy));
            return Later(now, Ready(fallbackPolicy));
        }

        private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    }


    internal static Dictionary<string,string> RateHeaders(HttpResponseMessage response) =>
        response.Headers.Where(h=>h.Key.StartsWith("X-Rate-Limit-",StringComparison.OrdinalIgnoreCase) ||
            h.Key.Equals("Retry-After",StringComparison.OrdinalIgnoreCase))
            .ToDictionary(h=>h.Key,h=>string.Join(",",h.Value),StringComparer.OrdinalIgnoreCase);
}
