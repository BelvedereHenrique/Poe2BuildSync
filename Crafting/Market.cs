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
    internal string? ListingId { get; init; }
    internal int? Quantity { get; init; } = 1;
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

internal sealed class TradeQueryRejected : HttpRequestException
{
    internal int? TradeCode { get; }
    internal bool TooComplex { get; }

    internal TradeQueryRejected(string response)
        : base("Trade rejected the search.", null, HttpStatusCode.BadRequest)
    {
        try
        {
            using var json=JsonDocument.Parse(response);
            if (json.RootElement.ValueKind!=JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("error",out var error) || error.ValueKind!=JsonValueKind.Object) return;
            if (error.TryGetProperty("code",out var code) && code.ValueKind==JsonValueKind.Number && code.TryGetInt32(out var value))
                TradeCode=value;
            TooComplex=error.TryGetProperty("message",out var message) && message.ValueKind==JsonValueKind.String &&
                message.GetString()!.Contains("query is too complex",StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException) { } // A proxy can return an HTML error page.
    }

    internal string Explanation => TooComplex
        ? "Trade rejected the search because it used too many filters (HTTP 400)."
        : "Trade rejected the search (HTTP 400). Check the filters and league.";
}

internal sealed class MarketDelay(DateTimeOffset retry)
    : IOException($"Trade rate limit. Try again after {retry.ToLocalTime():HH:mm:ss}.")
{
    internal DateTimeOffset Retry { get; } = retry;
}

// The trade site has no documented API for tools. Like other community tools, this uses the site's own
// search endpoints. It searches only when the player asks, sends an identifiable User-Agent and obeys
// the rate limits the site returns.
internal static partial class TradeMarket
{
    private const string Site = "https://www.pathofexile.com";
    private static readonly HttpClient Client = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
    private static Dictionary<string, TradeStat[]>? _priceStats;
    private static (string[] Names, DateTimeOffset Fetched) _leagues;
    private static readonly SemaphoreSlim SearchGate = new(1);
    private static readonly object PacingLock = new();
    internal static readonly TimeSpan SearchCooldown = TimeSpan.FromSeconds(2.5);
    private static DateTimeOffset _cooldown;

    internal static string CurrencyName(string id) => id switch
    {
        "exalted" => "Exalted Orb", "divine" => "Divine Orb", "chaos" => "Chaos Orb", "regal" => "Regal Orb",
        "alch" => "Orb of Alchemy", "annul" => "Orb of Annulment", "vaal" => "Vaal Orb", "aug" => "Orb of Augmentation",
        "transmute" => "Orb of Transmutation", "mirror" => "Mirror of Kalandra", _ => id
    };

    // Trade templates can use "# second" for rolls displayed as "8 seconds".
    // Keep literal numbers, signs and all words outside the counted noun intact.
    private static readonly Regex CountedPlural = new(
        @"(?<=[#\d] )(?<noun>(?:additional )?(?:second|metre|time|charge|stack|remnant|hit|soul|target|modifier|projectile|attack|curse|arrow|charm slot|skill slot|cooldown use|wind blade|(?:chaos|cold|fire) surge|socket|barya|wave|rare monster))s\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static string NormalizeCounts(string text) => CountedPlural.Replace(text, "${noun}");

    internal static string Normalize(string text) => NormalizeCounts(Regex.Replace(Regex.Replace(
        Regex.Replace(text, @"\(?[+-]?\d+(\.\d+)?(\s*[-–—]\s*\d+(\.\d+)?)?\)?", "#"), @"[+-](?=#)", ""), @"\s+", " ")
        .Trim().ToLowerInvariant());

    // Each target becomes one filter per stat line at the lowest roll of its tier, so higher tiers also match.
    internal static string Query(IEnumerable<Affix> targets, IReadOnlyDictionary<string, TradeStat[]> stats, ArmourSlot slot = ArmourSlot.Boots)
    {
        var filters = new List<object>();
        var category = slot == ArmourSlot.BodyArmour ? "armour.chest" : "armour." + slot.ToString().ToLowerInvariant();
        foreach (var target in targets)
        foreach (var line in target.Text.Split(" · "))
        {
            var number = Regex.Match(line, @"\(?(\d+(?:\.\d+)?)");
            if (!number.Success) throw new NotSupportedException($"No trade filter for {target.Text}.");
            var minimum = decimal.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture);
            var shape = Normalize(line);
            var source = target.Special == "Desecration" ? "desecrated" : "explicit";
            var scope = target.Family.StartsWith("Local", StringComparison.Ordinal) ? PriceStatScope.Local : PriceStatScope.Global;
            var id = VerifiedTradeStats.Resolve(stats, source, shape, scope, category,
                knownId: target.Natural ? VerifiedTradeStats.EquipmentSpiritId(source, shape, category) : null);
            if (id != null)
                filters.Add(new { id, value = new { min = minimum } });
            else if (shape.Contains(" reduced ") &&
                VerifiedTradeStats.Resolve(stats, source, shape.Replace(" reduced ", " increased "), scope, category) is { } increased)
                filters.Add(new { id = increased, value = new { max = -minimum } });
            else throw new NotSupportedException($"No trade filter for {target.Text}.");
        }
        if (filters.Count == 0) throw new NotSupportedException("Choose a target first.");
        return JsonSerializer.Serialize(new
        {
            query = new
            {
                status = new { option = "online" },
                stats = new[] { new { type = "and", filters } },
                filters = new { type_filters = new { filters = new { category = new { option = category } } } }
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
                ListingId = row.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null,
                Quantity = item.TryGetProperty("stackSize", out var stack) &&
                    (stack.ValueKind != JsonValueKind.Number || !stack.TryGetInt32(out var count) || count != 1) ||
                    price.TryGetProperty("exchange", out _) || price.TryGetProperty("item", out _) ? null : 1,
                Details = TradeItemDetails.Parse(item),
                FrameType = item.TryGetProperty("frameType", out var frame) && frame.TryGetInt32(out var type) ? type : 0,
                Seller = listing.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.Object &&
                    account.TryGetProperty("name", out var seller) && seller.ValueKind == JsonValueKind.String
                    ? seller.GetString() : null
            });
        }
        return result.ToArray();
    }

    private static async Task<string> Send(HttpMethod method, string path, string? body, CancellationToken token,
        Action? sending = null)
    {
        using var request = new HttpRequestMessage(method, Site + path);
        var version = typeof(TradeMarket).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        var identifier = Environment.GetEnvironmentVariable("POE2BUILDSYNC_CLIENT_ID") ?? "Poe2BuildSync";
        request.Headers.UserAgent.ParseAdd($"OAuth {identifier}/{version} (contact: https://github.com/BelvedereHenrique/Poe2BuildSync/issues)");
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        var endpoint = path.Contains("/search/") ? "search" : path.Contains("/fetch/") ? "fetch" :
            path.EndsWith("/stats") ? "stats" : "leagues";
        bool listingRequest = endpoint is "search" or "fetch";
        lock (PacingLock)
        {
            var ready=Windows.Ready(endpoint);
            if (ready>DateTimeOffset.UtcNow) throw new MarketDelay(ready);
            if (listingRequest) _cooldown = DateTimeOffset.UtcNow + SearchCooldown;
        }
        token.ThrowIfCancellationRequested();
        sending?.Invoke();
        using var response = await Client.SendAsync(request, token);
        var now = DateTimeOffset.UtcNow;
        var headers = RateHeaders(response);
        bool limited=response.StatusCode==HttpStatusCode.TooManyRequests;
        DateTimeOffset? retry=response.Headers.RetryAfter?.Date;
        if (response.Headers.RetryAfter?.Delta is {} seconds) retry=now.Add(seconds);
        if (limited) retry ??= now.AddMinutes(1);
        DateTimeOffset until;
        bool persisted;
        lock (PacingLock)
        {
            if (listingRequest || headers.Count>0) _cooldown = now + SearchCooldown;
            until=Windows.Observe(key=>headers.GetValueOrDefault(key),now,endpoint,response.IsSuccessStatusCode,retry);
            persisted=Windows.Save();
        }
        ProjectStore.Tablets.LogTablet(null,"","market-rate",new
        {
            endpoint,status=(int)response.StatusCode,headers,retryAfter=retry,allowedAt=until,persisted
        });
        if (limited) throw new MarketDelay(until);
        if (response.StatusCode==HttpStatusCode.BadRequest && path.Contains("/search/"))
        {
            var rejected=new TradeQueryRejected(await response.Content.ReadAsStringAsync(token));
            ProjectStore.Tablets.LogTablet(null,"","market-rejection",new { rejected.TradeCode,rejected.TooComplex });
            throw rejected;
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token);
    }

    // The user explicitly starts each search. Waiting never starts an additional search on its own.
    internal static async Task<MarketCheck> Check(string league, Affix[] targets, CancellationToken token,
        ArmourSlot slot = ArmourSlot.Boots, Action<DateTimeOffset>? waiting = null)
        => await Search(league, string.Join("|", targets.Select(t => t.Id)), 3, async () =>
        {
            _priceStats ??= ParsePriceStats(await Send(HttpMethod.Get, "/api/trade2/data/stats", null, token));
            return Query(targets, _priceStats, slot);
        }, token, waiting);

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

    // Trade and the hourly exchange use different prefixes for hardcore leagues.
    // Permanent leagues can have a hardcore counterpart in the same snapshot.
    internal static string[] SeasonCandidates(IReadOnlyCollection<string> leagues)
    {
        var seasonal = leagues.Where(name => !string.IsNullOrWhiteSpace(name) &&
            !name.Equals("Standard", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("Early Access", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("HC", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("HC ", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Hardcore", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("SSF", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Solo Self-Found", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("Ruthless", StringComparison.OrdinalIgnoreCase) &&
            !Regex.IsMatch(name, @"\(PL[0-9]+\)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();
        var paired = seasonal.Where(name => leagues.Contains($"HC {name}", StringComparer.OrdinalIgnoreCase) ||
            leagues.Contains($"Hardcore {name}", StringComparer.OrdinalIgnoreCase)).ToArray();
        return paired.Length > 0 ? paired : seasonal;
    }

    internal static string? DefaultLeague(IReadOnlyCollection<string> leagues) =>
        SeasonCandidates(leagues).FirstOrDefault()
        ?? leagues.FirstOrDefault(name => name.Equals("Early Access", StringComparison.OrdinalIgnoreCase))
        ?? leagues.FirstOrDefault(name => name.Equals("Standard", StringComparison.OrdinalIgnoreCase));

    internal static Dictionary<string,TradeStat[]> ParsePriceStats(string text)
    {
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("result").EnumerateArray().SelectMany(group =>
            group.GetProperty("entries").EnumerateArray().Select(entry =>
                (Group: group.GetProperty("id").GetString(), Stat: new TradeStat(entry.GetProperty("id").GetString()!,
                 entry.GetProperty("text").GetString() ?? ""))))
            .GroupBy(entry => $"{entry.Group}:{Normalize(entry.Stat.Template)}")
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Stat).Distinct().ToArray());
    }

    internal static Task<MarketCheck> CheckItem(string league, PriceFilter[] selected, string seller, string? currency,
        CancellationToken token, Action<DateTimeOffset>? waiting = null) =>
        Search(league, "", 10, async () =>
        {
            if (selected.Any(filter => filter.Group.StartsWith("stat:", StringComparison.Ordinal)))
                _priceStats ??= ParsePriceStats(await Send(HttpMethod.Get, "/api/trade2/data/stats", null, token));
            return PriceItem.Query(selected, _priceStats ?? [], seller, currency);
        }, token, waiting);

    internal static Task<MarketCheck> CheckTablet(TabletPlan plan, string key,
        Action<TabletTraffic> progress, CancellationToken token) =>
        Search(plan.League,key,10,async () =>
        {
            _priceStats ??= ParsePriceStats(await SendTablet(HttpMethod.Get,"/api/trade2/data/stats",null,token,
                () => progress(new("Loading trade filters", Sent:true))));
            return TabletMarket.Query(plan,key,_priceStats,
                issue=>progress(new("Trade filters",FilterIssue:issue)));
        },token,until => progress(new("Waiting for trade",Until:until)),progress);

    private static async Task<MarketCheck> Search(string league, string targets, int maximum,
        Func<Task<string>> makeQuery, CancellationToken token, Action<DateTimeOffset>? waiting,
        Action<TabletTraffic>? progress = null)
    {
        if (league.Length == 0) throw new NotSupportedException("Choose a league first.");
        Task<string> Paced(Func<Task<string>> request,string endpoint) =>
            SendWhenAllowed(request,()=>Ready(endpoint,progress!=null),TimeProvider.System,token,waiting,SearchGate);
        Task<string> Request(HttpMethod method,string path,string? body,TabletTraffic state) => progress==null
            ? Send(method,path,body,token)
            : SendTablet(method,path,body,token,()=>progress(state));
        var query = await Paced(makeQuery,_priceStats==null ? "stats" : "search");
        var (id, total, hashes) = ParseSearch(await Paced(() => Request(HttpMethod.Post,
            $"/api/trade2/search/poe2/{Uri.EscapeDataString(league)}", query,
            new("Searching trade", Sent:true)),"search"), maximum);
        var listings = hashes.Length == 0 ? [] : ParseListings(await Paced(() => Request(HttpMethod.Get,
            $"/api/trade2/fetch/{string.Join(",", hashes)}?query={Uri.EscapeDataString(id)}", null,
            new($"Fetching {hashes.Length} listings", Sent:true,Total:total)),"fetch"));
        return new(league, targets,
            $"{Site}/trade2/search/poe2/{Uri.EscapeDataString(league)}/{id}", total, listings, DateTimeOffset.UtcNow);
    }

    private static DateTimeOffset Ready(string endpoint,bool tablet)
    {
        lock (PacingLock)
        {
            var until=Windows.Ready(endpoint);
            if ((tablet || endpoint!="fetch") && _cooldown>until) until=_cooldown;
            return tablet && _tabletNext>until ? _tabletNext : until;
        }
    }

    internal static async Task<T> SendWhenAllowed<T>(Func<Task<T>> send, Func<DateTimeOffset> nextAllowed,
        TimeProvider time, CancellationToken token, Action<DateTimeOffset>? waiting = null, SemaphoreSlim? gate = null)
    {
        var retry = DateTimeOffset.MinValue;
        int attempt=0;
        while (true)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var allowed = nextAllowed();
                if (retry > allowed) allowed = retry;
                var delay = allowed - time.GetUtcNow();
                if (delay <= TimeSpan.Zero) break;
                waiting?.Invoke(allowed);
                await Task.Delay(delay, time, token);
            }
            if (gate!=null) await gate.WaitAsync(token);
            try
            {
                // A concurrent request may have changed the deadline while we queued.
                if (gate!=null && nextAllowed()>time.GetUtcNow()) continue;
                return await send();
            }
            catch (MarketDelay ex) when (attempt++ == 0) { retry = ex.Retry; }
            finally { gate?.Release(); }
        }
    }

    internal static void Open(string link)
    {
        if (!link.StartsWith(Site + "/trade2/", StringComparison.Ordinal)) return;
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }
}
