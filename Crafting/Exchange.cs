using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed record LabSettings(string League = "", decimal? Budget = null, string Unit = "Divine Orb",
    string Display = "Divine Orb", decimal? BaseCost = null);
internal readonly record struct PairRatio(long A,long B)
{
    internal PairRatio Reverse => new(B,A);
    internal static PairRatio Lower(PairRatio x,PairRatio y) =>
        (Int128)x.B*y.A <= (Int128)y.B*x.A ? x : y;
}
internal sealed record PairVolume(string A, string B, long UnitsA, long UnitsB)
{
    // Market Flip reads the limits only from the two in-memory all-pairs snapshots.
    [System.Text.Json.Serialization.JsonIgnore] public PairRatio? Low { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public PairRatio? High { get; init; }
}
internal sealed record ExchangeHour(long Hour, Dictionary<string, List<PairVolume>> Markets)
{
    internal static readonly string[] Units = ["Divine Orb", "Exalted Orb", "Chaos Orb"];
    internal static long LastHour => (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 3600 - 1) * 3600;
    internal bool Current => Hour == LastHour;
    internal string Stamp => $"{DateTimeOffset.FromUnixTimeSeconds(Hour):dd MMM yyyy HH:mm} UTC";
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 24 * 1024 * 1024 };

    internal static async Task<ExchangeHour> Download(Dictionary<string,string> ids, CancellationToken token)
    {
        var hour = LastHour;
        return Parse(await DownloadHour(hour,token),hour,ids);
    }

    internal static async Task<byte[]> DownloadHour(long hour,CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://web.poecdn.com/api/currency-exchange/poe2/{hour}");
        var version = typeof(ExchangeHour).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        var identifier = Environment.GetEnvironmentVariable("POE2BUILDSYNC_CLIENT_ID") ?? "Poe2BuildSync";
        request.Headers.UserAgent.ParseAdd($"OAuth {identifier}/{version} (contact: https://github.com/BelvedereHenrique/Poe2BuildSync/issues)");
        using var response = await Client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new ExchangeDelay(response.Headers.RetryAfter?.Date ??
                DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1)));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(token);
    }

    internal static ExchangeHour Parse(byte[] data, long hour, Dictionary<string,string> ids, bool allPairs=false)
    {
        using var json = JsonDocument.Parse(data);
        var root = json.RootElement;
        var next = root.GetProperty("next_change_id").GetInt64();
        if (next == hour) throw new ExchangeDelay(DateTimeOffset.FromUnixTimeSeconds(hour+7200));
        if (next != hour + 3600 || hour % 3600 != 0 || hour > LastHour)
            throw new InvalidDataException("Unconfirmed exchange hour.");
        Dictionary<string,List<PairVolume>> markets = new();
        foreach (var m in root.GetProperty("markets").EnumerateArray())
        {
            var pair = m.GetProperty("market_pair");
            if (pair.GetArrayLength() != 2 || pair[0].GetString() is not string a || pair[1].GetString() is not string b ||
                a == b || m.GetProperty("market_id").GetString() != a + "|" + b ||
                !allPairs && (!ids.ContainsKey(a) || !ids.ContainsKey(b))) continue;
            string first=ids.GetValueOrDefault(a,a),second=ids.GetValueOrDefault(b,b);
            if (first==second || !allPairs && !Units.Contains(first) && !Units.Contains(second)) continue;
            var volume = m.GetProperty("volume_traded");
            if (!volume.TryGetProperty(a, out var x) || !volume.TryGetProperty(b, out var y) ||
                !x.TryGetUInt32(out var left) || !y.TryGetUInt32(out var right) ||
                m.GetProperty("league").GetString() is not string league) continue;
            if (!markets.TryGetValue(league, out var list)) markets[league] = list = [];
            list.Add(new(first, second, left, right) {
                Low=allPairs ? Ratio("lowest_ratio") : null,
                High=allPairs ? Ratio("highest_ratio") : null
            });

            PairRatio? Ratio(string key) =>
                m.TryGetProperty(key,out var r) && r.ValueKind==JsonValueKind.Object &&
                r.TryGetProperty(a,out var u) && u.ValueKind==JsonValueKind.Number && u.TryGetUInt32(out var give) && give>0 &&
                r.TryGetProperty(b,out var v) && v.ValueKind==JsonValueKind.Number && v.TryGetUInt32(out var get) && get>0
                ? new(give,get) : null;
        }
        if (markets.Count == 0) throw new InvalidDataException("No recognized markets in this hour.");
        return new(hour, markets);
    }

    internal decimal? Rate(string league, string material, string unit, out string reason)
    {
        reason = "unpriced";
        if (material == unit) return 1m;
        if (!Markets.TryGetValue(league, out var pairs)) return null;
        decimal? Direct(string a, string b, out bool thin)
        {
            thin = false;
            decimal? result = null;
            foreach (var p in pairs)
            {
                if (!(p.A == a && p.B == b || p.B == a && p.A == b)) continue;
                if (Math.Min(p.UnitsA,p.UnitsB) < 2) { thin = Math.Min(p.UnitsA,p.UnitsB) == 1; return null; }
                if (result != null) return null;
                result = p.A == a ? (decimal)p.UnitsB / p.UnitsA : (decimal)p.UnitsA / p.UnitsB;
            }
            return result;
        }
        if (Direct(material,unit,out var thin) is decimal direct) return direct;
        foreach (var via in Units.Where(v => v != material && v != unit))
            if (Direct(material,via,out _) is decimal x && Direct(via,unit,out _) is decimal y)
                return x * y;
        if (thin) reason = "thin market";
        return null;
    }
}

internal sealed class ExchangeDelay(DateTimeOffset retry) : IOException($"Exchange paused until {retry:HH:mm} UTC.")
{
    internal DateTimeOffset Retry { get; } = retry;
}

internal sealed record PriceStamp(long Hour, string League, Dictionary<string,decimal> Totals);
internal sealed partial class ProjectStore
{
    internal ExchangeHour? Latest()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT digest FROM ExchangeHours ORDER BY hour DESC LIMIT 1";
        return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<ExchangeHour>(json) : null;
    }

    internal void Cache(ExchangeHour snapshot)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO ExchangeHours VALUES($hour,$digest);
            DELETE FROM ExchangeHours WHERE hour < $hour-86400;
            """;
        cmd.Parameters.AddWithValue("$hour", snapshot.Hour);
        cmd.Parameters.AddWithValue("$digest", JsonSerializer.Serialize(snapshot));
        cmd.ExecuteNonQuery();
    }
}

internal sealed record Quote(decimal Known, string[] Missing)
{
    internal decimal? Total => Missing.Length == 0 ? Known : null;
    internal static decimal? Rate(ExchangeHour? prices, string league, string material, string unit) =>
        material == unit ? 1m : prices?.Rate(league, material, unit, out _);
    internal static Quote Price(IEnumerable<SpendLine> lines, ExchangeHour? prices, string league, string unit)
    {
        decimal sum = 0;
        var gaps = new List<string>();
        foreach (var line in lines)
        {
            string reason = "unpriced";
            var rate = line.Material == unit ? 1m : prices?.Rate(league, line.Material, unit, out reason);
            if (rate == null) gaps.Add($"{line.Quantity} × {line.Material} ({reason})");
            else sum += line.Quantity * rate.Value;
        }
        return new(sum, gaps.ToArray());
    }
    internal static Quote Route(CraftRoute route, LabSettings settings, ExchangeHour? prices, string unit)
    {
        var cost = Price(route.Steps.SelectMany(s => s.Method.Materials).GroupBy(m => m)
            .Select(g => new SpendLine(g.Key, g.Count())), prices, settings.League, unit);
        if (!route.Fresh) return cost;
        var acquisition = settings.BaseCost * Rate(prices, settings.League, settings.Unit, unit);
        return acquisition is decimal extra ? cost with { Known = cost.Known + extra } :
            cost with { Missing = [..cost.Missing, "starting base"] };
    }

    internal static decimal? Confirmed(IEnumerable<Attempt> history, LabSettings settings)
    {
        decimal sum = 0;
        foreach (var a in history)
        {
            if (a.Confirmation == null) return null;
            if (a.Lines.Length == 0) continue;
            if (a.Stamp is { } recorded && recorded.League == settings.League &&
                recorded.Totals.TryGetValue(settings.Unit, out var cost)) sum += cost;
            else if (a.Lines.All(l => l.Material == settings.Unit)) sum += a.Lines.Sum(l => (decimal)l.Quantity);
            else return null;
        }
        return sum;
    }
}
