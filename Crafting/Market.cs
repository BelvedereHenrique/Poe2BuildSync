using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record MarketListing(decimal Amount, string Currency, DateTimeOffset Indexed, string Name, string Base, int Level)
{
    internal string CurrencyName => TradeMarket.CurrencyName(Currency);
    internal string? Icon { get; init; }
    internal int FrameType { get; init; }
    internal string? Rarity { get; init; }
    internal string? BaseType { get; init; }
    internal string? Seller { get; init; }
    internal TradeItemDetails Details { get; init; } = TradeItemDetails.Empty;
}

// One search of the official trade site for items carrying every target at its tier or better.
internal sealed record MarketCheck(string League, string Targets, string Link, int Total, MarketListing[] Listings, DateTimeOffset Checked)
{
    // The cheapest listing that converts to the player's unit is the price to beat.
    internal (MarketListing Listing, decimal Price)? Cheapest(ExchangeHour? prices, string unit) => Listings
        .Select(l => (Listing: l, Price: l.Amount * Quote.Rate(prices, League, l.CurrencyName, unit)))
        .Where(l => l.Price != null).OrderBy(l => l.Price).Select(l => ((MarketListing, decimal)?)(l.Listing, l.Price!.Value))
        .FirstOrDefault();

    // Buying leads when it fits the budget and costs less than the expected spend of crafting.
    internal bool BuyWins(decimal price, decimal? budget, double? craft, bool verifiedMatch = false) =>
        verifiedMatch && price > 0 && (budget == null || price <= budget) && craft is > 0 && (double)price < craft;
}

internal sealed class MarketDelay(DateTimeOffset retry) : IOException($"The trade site asks for a pause until {retry.ToLocalTime():HH:mm:ss}.")
{
    internal DateTimeOffset Retry { get; } = retry;
}

// The trade site has no documented API for tools. Like other community tools, this uses the site's own
// search endpoints. It searches only when the player asks, sends an identifiable User-Agent and obeys
// the rate limits the site returns.
internal static class TradeMarket
{
    private const string Site = "https://www.pathofexile.com";
    private static readonly HttpClient Client = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
    private static Dictionary<string, string>? _stats;
    private static Dictionary<string, string>? _priceStats;
    private static (string[] Names, DateTimeOffset Fetched) _leagues;
    private static readonly SemaphoreSlim SearchGate = new(1);
    private static DateTimeOffset _next;

    internal static string CurrencyName(string id) => id switch
    {
        "exalted" => "Exalted Orb", "divine" => "Divine Orb", "chaos" => "Chaos Orb", "regal" => "Regal Orb",
        "alch" => "Orb of Alchemy", "annul" => "Orb of Annulment", "vaal" => "Vaal Orb", "aug" => "Orb of Augmentation",
        "transmute" => "Orb of Transmutation", "mirror" => "Mirror of Kalandra", _ => id
    };

    internal static string Normalize(string text) => Regex.Replace(Regex.Replace(
        Regex.Replace(text, @"\(?[+-]?\d+(\.\d+)?(\s*[-–—]\s*\d+(\.\d+)?)?\)?", "#"), @"\+(?=#)", ""), @"\s+", " ")
        .Trim().ToLowerInvariant();

    internal static Dictionary<string, string> ParseStats(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, string>();
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            if (group.GetProperty("id").GetString() != "explicit") continue;
            foreach (var entry in group.GetProperty("entries").EnumerateArray())
                result.TryAdd(Normalize(entry.GetProperty("text").GetString() ?? ""), entry.GetProperty("id").GetString()!);
        }
        if (result.Count == 0) throw new InvalidDataException("The trade site returned no searchable stats.");
        return result;
    }

    // Each target becomes one filter per stat line at the lowest roll of its tier, so higher tiers also match.
    internal static string Query(IEnumerable<Affix> targets, IReadOnlyDictionary<string, string> stats, ArmourSlot slot = ArmourSlot.Boots)
    {
        var filters = new List<object>();
        foreach (var target in targets)
        foreach (var line in target.Text.Split(" · "))
        {
            var number = Regex.Match(line, @"\(?(\d+(?:\.\d+)?)");
            if (!number.Success) throw new NotSupportedException($"No trade filter for {target.Text}.");
            var minimum = decimal.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture);
            var shape = Normalize(line);
            if (stats.TryGetValue(shape + " (local)", out var id) || stats.TryGetValue(shape, out id))
                filters.Add(new { id, value = new { min = minimum } });
            else if (shape.Contains(" reduced ") && stats.TryGetValue(shape.Replace(" reduced ", " increased "), out id))
                filters.Add(new { id, value = new { max = -minimum } });
            else throw new NotSupportedException($"No trade filter for {target.Text}.");
        }
        if (filters.Count == 0) throw new NotSupportedException("Choose a target first.");
        return JsonSerializer.Serialize(new
        {
            query = new
            {
                status = new { option = "online" },
                stats = new[] { new { type = "and", filters } },
                filters = new { type_filters = new { filters = new { category = new { option = slot == ArmourSlot.BodyArmour ? "armour.chest" : "armour." + slot.ToString().ToLowerInvariant() } } } }
            },
            sort = new { price = "asc" }
        });
    }

    internal static (string Id, int Total, string[] Hashes) ParseSearch(string json, int maximum = 3)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return (root.GetProperty("id").GetString() ?? throw new InvalidDataException("Search returned no identifier."),
            root.GetProperty("total").GetInt32(),
            root.GetProperty("result").EnumerateArray().Select(h => h.GetString()!).Take(maximum).ToArray());
    }

    internal static MarketListing[] ParseListings(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new List<MarketListing>();
        foreach (var row in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("listing", out var listing) ||
                !listing.TryGetProperty("price", out var price) || price.ValueKind != JsonValueKind.Object ||
                !price.TryGetProperty("amount", out var amount) || !amount.TryGetDecimal(out var value) || value <= 0 ||
                price.GetProperty("currency").GetString() is not { } currency) continue;
            if (!row.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object) continue;
            string? Text(string name) => item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            result.Add(new(value, currency,
                listing.TryGetProperty("indexed", out var indexed) && indexed.TryGetDateTimeOffset(out var when) ? when : default,
                Text("name") ?? "", Text("typeLine") ?? Text("type") ?? Text("baseType") ?? "",
                item.TryGetProperty("ilvl", out var level) && level.TryGetInt32(out var l) ? l : 0)
            {
                Icon = Text("icon"), Rarity = Text("rarity"), BaseType = Text("baseType"),
                Details = TradeItemDetails.Parse(item),
                FrameType = item.TryGetProperty("frameType", out var frame) && frame.TryGetInt32(out var type) ? type : 0,
                Seller = listing.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.Object &&
                    account.TryGetProperty("name", out var seller) && seller.ValueKind == JsonValueKind.String
                    ? seller.GetString() : null
            });
        }
        return result.ToArray();
    }

    // Reads "hits:period:penalty" windows. A full window or an active penalty sets the earliest next request.
    internal static DateTimeOffset Pause(Func<string, string?> header, DateTimeOffset now)
    {
        var next = now.AddSeconds(6);
        foreach (var rule in (header("X-Rate-Limit-Rules") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var limits = (header($"X-Rate-Limit-{rule}") ?? "").Split(',');
            var states = (header($"X-Rate-Limit-{rule}-State") ?? "").Split(',');
            for (int i = 0; i < Math.Min(limits.Length, states.Length); i++)
            {
                var limit = limits[i].Split(':');
                var state = states[i].Split(':');
                if (limit.Length != 3 || state.Length != 3 || !int.TryParse(limit[0], out var max) || !int.TryParse(limit[1], out var period) ||
                    !int.TryParse(state[0], out var hits) || !int.TryParse(state[2], out var penalty)) continue;
                if (penalty > 0) next = Max(next, now.AddSeconds(penalty));
                else if (hits >= max) next = Max(next, now.AddSeconds(period));
            }
        }
        return next;
        static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    }

    private static async Task<string> Send(HttpMethod method, string path, string? body, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, Site + path);
        var version = typeof(TradeMarket).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        var identifier = Environment.GetEnvironmentVariable("POE2BUILDSYNC_CLIENT_ID") ?? "Poe2BuildSync";
        request.Headers.UserAgent.ParseAdd($"OAuth {identifier}/{version} (contact: https://github.com/BelvedereHenrique/Poe2BuildSync/issues)");
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await Client.SendAsync(request, token);
        var now = DateTimeOffset.UtcNow;
        string? Header(string name) => response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
        if (path.Contains("/search/") || path.Contains("/fetch/"))
        {
            var until = Pause(Header, now);
            if (until > _next) _next = until;
        }
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var until = response.Headers.RetryAfter?.Date ?? now.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
            if (until > _next) _next = until;
            throw new MarketDelay(_next);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token);
    }

    // One search and one fetch per call. Never called in the background.
    internal static async Task<MarketCheck> Check(string league, Affix[] targets, CancellationToken token, ArmourSlot slot = ArmourSlot.Boots)
        => await Search(league, string.Join("|", targets.Select(t => t.Id)), 3, async () =>
        {
            _stats ??= ParseStats(await Send(HttpMethod.Get, "/api/trade2/data/stats", null, token));
            return Query(targets, _stats, slot);
        }, token);

    internal static async Task<string[]> Leagues(CancellationToken token)
    {
        if (_leagues.Names is { } cached && DateTimeOffset.UtcNow - _leagues.Fetched < TimeSpan.FromMinutes(5))
            return cached;
        using var doc = JsonDocument.Parse(await Send(HttpMethod.Get, "/api/trade2/data/leagues", null, token));
        var names = doc.RootElement.GetProperty("result").EnumerateArray()
            .Select(entry => entry.GetProperty("id").GetString()).OfType<string>()
            .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _leagues = (names, DateTimeOffset.UtcNow);
        return names;
    }

    internal static string? DefaultLeague(IReadOnlyCollection<string> leagues)
    {
        var seasonal = leagues.Where(name => !name.Equals("Standard", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Hardcore", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("SSF", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Solo Self-Found", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Ruthless", StringComparison.OrdinalIgnoreCase)).ToArray();
        return seasonal.FirstOrDefault(name => leagues.Contains($"Hardcore {name}", StringComparer.OrdinalIgnoreCase))
            ?? seasonal.FirstOrDefault()
            ?? leagues.FirstOrDefault(name => name.Equals("Standard", StringComparison.OrdinalIgnoreCase));
    }

    internal static Dictionary<string,string> ParsePriceStats(string text)
    {
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("result").EnumerateArray().SelectMany(group =>
            group.GetProperty("entries").EnumerateArray().Select(entry =>
                (Group: group.GetProperty("id").GetString(), Id: entry.GetProperty("id").GetString()!,
                 Text: Normalize(entry.GetProperty("text").GetString() ?? ""))))
            .GroupBy(entry => $"{entry.Group}:{entry.Text}")
            // Preserve an ambiguous key so the resolver cannot fall back to the opposite scope.
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Id).Distinct().Take(2).Count() == 1
                ? group.First().Id : "");
    }

    internal static Task<MarketCheck> CheckItem(string league, PriceFilter[] selected, string seller, string? currency, CancellationToken token) =>
        Search(league, "", 10, async () =>
        {
            if (selected.Any(filter => filter.Group.StartsWith("stat:", StringComparison.Ordinal)))
                _priceStats ??= ParsePriceStats(await Send(HttpMethod.Get, "/api/trade2/data/stats", null, token));
            return PriceItem.Query(selected, _priceStats ?? [], seller, currency);
        }, token);

    private static async Task<MarketCheck> Search(string league, string targets, int maximum,
        Func<Task<string>> makeQuery, CancellationToken token)
    {
        if (league.Length == 0) throw new NotSupportedException("Choose a league first.");
        await SearchGate.WaitAsync(token);
        try
        {
            if (DateTimeOffset.UtcNow < _next) throw new MarketDelay(_next);
            var query = await makeQuery();
            var (id, total, hashes) = ParseSearch(await Send(HttpMethod.Post,
                $"/api/trade2/search/poe2/{Uri.EscapeDataString(league)}", query, token), maximum);
            var listings = hashes.Length == 0 ? [] : ParseListings(await Send(HttpMethod.Get,
                $"/api/trade2/fetch/{string.Join(",", hashes)}?query={Uri.EscapeDataString(id)}", null, token));
            return new(league, targets,
                $"{Site}/trade2/search/poe2/{Uri.EscapeDataString(league)}/{id}", total, listings, DateTimeOffset.UtcNow);
        }
        finally { SearchGate.Release(); }
    }

    internal static void Open(string link)
    {
        if (!link.StartsWith(Site + "/trade2/", StringComparison.Ordinal)) return;
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }
}
