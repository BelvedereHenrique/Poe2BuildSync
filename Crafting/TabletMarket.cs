using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal record TabletFilterIssue(string Affix, string Line, string[] CandidateIds);
internal sealed class TabletFilterException(TabletFilterIssue issue) : NotSupportedException(
    $"No trade filter matches {issue.Line}.")
{
    internal TabletFilterIssue Issue { get; } = issue;
}
internal record TabletTraffic(string Stage, bool Sent=false, int? Total=null, DateTimeOffset? Until=null,
    TabletFilterIssue? FilterIssue=null);
internal delegate Task<MarketCheck> TabletLookup(TabletPlan plan,string key,Action<TabletTraffic> progress,CancellationToken token);
internal record TabletLookupState(string Key,string Stage="Queued for trade",int? Total=null,
    int? Returned=null,int Matched=0,DateTimeOffset? Checked=null);

internal static class TabletMarket
{
    // Keep anonymous quick searches small even when a label expands to several IDs.
    internal const int QuickFilterBudget = 18;

    // A blank key samples a subset of filters. Prioritize this tablet's mechanics.
    // A selected row requires every line in that single or pair.
    internal static string Query(TabletPlan plan,string key,Dictionary<string,TradeStat[]> stats,
        Action<TabletFilterIssue>? reportFilter=null)
    {
        if (plan.Platform!="PC") throw new NotSupportedException("Trade lookup requires the PC market.");
        var ids=key.Length==0 ? [] : key.Split('|');
        if (ids.Length>2 || ids.Length>0 && !plan.Combinations(ids.Length).Contains(key))
            throw new NotSupportedException("Select a compatible single or pair.");

        PriceFilter[] common=[
            new(plan.Base,"identity","type",plan.Base),
            new("Tablet","type_filters","category",new PriceOption("map.tablet")),
            PriceItem.Numeric("Remaining uses","pseudo","pseudo.pseudo_number_of_uses_remaining",new(plan.Uses,plan.Uses))
        ];
        var root=JsonNode.Parse(PriceItem.Query(common,stats))!;
        var groups=root["query"]!["stats"]!.AsArray();
        var filters=new JsonArray();
        var broadIds=new HashSet<string>();
        // A single ID can have both Area and Map templates. Keep both until the text matches.
        var index=stats.Where(kv=>kv.Key.StartsWith("explicit:",StringComparison.Ordinal))
            .SelectMany(kv=>kv.Value)
            .ToLookup(stat=>Shape(stat.Template));
        var targets=ids.Length==0
            ? plan.Affixes.OrderBy(a=>a.Tag=="default")
            : plan.Affixes.Where(a=>ids.Contains(a.Id));
        foreach (var affix in targets)
        {
            if (ids.Length==0 && filters.Count>=QuickFilterBudget) break;
            foreach (var line in affix.Lines)
            {
                var candidates=index[Shape(line)].DistinctBy(stat=>stat.Id).ToArray();
                if (candidates.Length!=1)
                {
                    var issue=new TabletFilterIssue(affix.Id,line,candidates.Select(c=>c.Id).ToArray());
                    if (ids.Length>0 && candidates.Length==0) throw new TabletFilterException(issue);
                    reportFilter?.Invoke(issue);
                    if (candidates.Length==0) continue;
                }

                // For a targeted pair, each ambiguous line must independently match
                // at least one ID. Every returned listing is still checked locally.
                var alternatives=ids.Length>0 && candidates.Length>1 ? new JsonArray() : filters;
                foreach (var stat in candidates)
                {
                    if (ids.Length==0 && (filters.Count>=QuickFilterBudget || !broadIds.Add(stat.Id))) continue;
                    // A shared ID may cover multiple target rolls on the same base.
                    bool presenceOnly=affix.LowerIsBetter || ids.Length==0 && candidates.Length>1;
                    alternatives.Add(Filter(stat,line,presenceOnly));
                }
                if (alternatives!=filters) groups.Add(AnyOf(alternatives));
            }
        }
        if (ids.Length==0)
        {
            if (filters.Count==0) throw new NotSupportedException("No matching Tablet filters in the trade catalog.");
            groups.Add(AnyOf(filters));
        }
        else if (filters.Count>0)
            groups.Add(new JsonObject { ["type"]="and",["filters"]=filters });
        return root.ToJsonString();
    }

    private static JsonObject AnyOf(JsonArray filters) => new()
    {
        ["type"]="count", ["value"]=new JsonObject { ["min"]=1 }, ["filters"]=filters
    };

    private static JsonObject Filter(TradeStat stat,string line,bool presenceOnly)
    {
        var filter=new JsonObject { ["id"]=stat.Id };
        var numbers=Regex.Matches(line,@"[+-]?\d+(?:\.\d+)?");
        if (stat.Template.Count(c=>c=='#')==1 && numbers.Count==1 && !presenceOnly &&
            decimal.TryParse(numbers[0].Value,NumberStyles.Number,CultureInfo.InvariantCulture,out var roll))
            filter["value"]=new JsonObject { ["min"]=roll,["max"]=roll };
        return filter;
    }

    // Trade sometimes displays a singular example or the positive form of a negative stat.
    // Resolve only the filter here. Perfect rolls are checked against the actual listing.
    internal static string Shape(string text) => TradeMarket.Normalize(TabletPlan.Canonical(text)) switch
    {
        "the first unearthed runic monster will be a rare monster in map" =>
            "the first # unearthed runic monster will be rare monster in map",
        "delirium fog in map dissipates #% faster" => "delirium fog in map dissipates #% slower",
        "rerolling favours at ritual altars in map costs #% increased tribute" =>
            "rerolling favours at ritual altars in map costs #% reduced tribute",
        "deferring favours at ritual altars in map costs #% increased tribute" =>
            "deferring favours at ritual altars in map costs #% reduced tribute",
        var shape => shape
    };

    internal static TabletOffer? Offer(TabletPlan plan, MarketListing listing,DateTimeOffset at)
    {
        if ((listing.BaseType ?? listing.Base)!=plan.Base || listing.FrameType is not (1 or 2) ||
            string.IsNullOrEmpty(listing.ListingId) || listing.Rarity?.Equals("unique", StringComparison.OrdinalIgnoreCase)==true)
            return null;
        var mods=listing.Details.Modifiers;
        var uses=Regex.Match(string.Join(" ",mods.Where(m=>m.Source=="Implicit").Select(m=>m.Text)
            .Concat(listing.Details.Properties)),@"\b(\d+) uses? remaining\b",RegexOptions.IgnoreCase);
        if (!int.TryParse(uses.Groups[1].Value,out var remaining) || remaining!=plan.Uses) return null;
        var match=plan.Match(mods.Where(m=>m.Source is "Explicit" or "Fractured").Select(m=>m.Text));
        return new TabletOffer(listing.ListingId,listing.Seller,plan.Base,remaining,mods.Select(m=>m.Text).ToArray(),
            plan.Perfect(match.Rolls),listing.Amount,listing.CurrencyName,listing.Quantity,at);
    }
}

internal sealed record TabletDelay(double Minimum=3,double Maximum=6)
{
    internal bool Valid => Minimum>=TradeMarket.SearchCooldown.TotalSeconds && Minimum<=Maximum && Maximum<=600;
    internal TimeSpan Draw(Random random) => TimeSpan.FromSeconds(Minimum+(Maximum-Minimum)*random.NextDouble());
}

internal static partial class TradeMarket
{
    private static DateTimeOffset _tabletNext;
    internal static volatile TabletDelay Delay = new();
    internal static DateTimeOffset TabletDeadline(DateTimeOffset now,DateTimeOffset earliest,Random random,TabletDelay delay)
    {
        var drawn=now+delay.Draw(random);
        return drawn>earliest ? drawn : earliest;
    }

    // Sample exactly once per HTTP attempt, never on a timer tick or queue recheck.
    private static async Task<string> SendTablet(HttpMethod method,string path,string? body,CancellationToken token,
        Action? sending=null)
    {
        token.ThrowIfCancellationRequested();
        try { return await Send(method,path,body,token,sending); }
        finally
        {
            lock (PacingLock)
                _tabletNext=TabletDeadline(DateTimeOffset.UtcNow,_tabletNext,Random.Shared,Delay);
        }
    }
    internal record TabletCursor(string Query,string[] Remaining);

    private static DateTimeOffset TabletSpacing()
    {
        lock(PacingLock) return _cooldown>_tabletNext ? _cooldown : _tabletNext;
    }

    // One HTTP request per checkpoint. Never hold the shared gate while sleeping.
    internal static async Task<TabletPage> FetchTabletPage(TabletPlan plan,TabletSearch search,CancellationToken token)
    {
        if (search.Key.Length==0 || search.Key.Count(c=>c=='|')>1)
            throw new NotSupportedException("Trade accepts only singles and pairs.");
        await SearchGate.WaitAsync(token);
        try
        {
            var endpoint=search.Cursor!=null ? "fetch" : _priceStats==null ? "stats" : "search";
            var ready=Ready(endpoint,true);
            if (ready>DateTimeOffset.UtcNow)
                return new([],search.Cursor,Ready:ready,Prepared:true,Sent:false);
            if (search.Cursor==null && _priceStats==null)
            {
                _priceStats=ParsePriceStats(await SendTablet(HttpMethod.Get,"/api/trade2/data/stats",null,token));
                return new([],Prepared:true,Ready:Ready("search",true));
            }
            var result=await ReadTabletPage(plan,search,_priceStats??[],
                (method,path,body)=>SendTablet(method,path,body,token));
            // The worker decides whether the next operation is another fetch or a new search.
            return result with { Ready=TabletSpacing() };
        }
        catch (MarketDelay delay) { throw new MarketDelay(new[]{delay.Retry,TabletSpacing()}.Max()); }
        finally { SearchGate.Release(); }
    }

    internal static async Task<TabletPage> ReadTabletPage(TabletPlan plan,TabletSearch search,
        Dictionary<string,TradeStat[]> stats,Func<HttpMethod,string,string?,Task<string>> send)
    {
        if (search.Cursor==null)
        {
            var alternatives=new List<TabletFilterIssue>();
            var body=TabletMarket.Query(plan,search.Key,stats,alternatives.Add);
            var reply=await send(HttpMethod.Post,$"/api/trade2/search/poe2/{Uri.EscapeDataString(plan.League)}",body);
            var (query,total,ids)=ParseSearch(reply,int.MaxValue);
            var cursor=ids.Length==0?null:JsonSerializer.Serialize(new TabletCursor(query,ids));
            return new([],cursor,total>ids.Length,Total:total,Alternatives:alternatives.ToArray());
        }
        var page=JsonSerializer.Deserialize<TabletCursor>(search.Cursor)??throw new InvalidDataException("Invalid trade cursor.");
        var chunk=page.Remaining.Take(10).Select(Uri.EscapeDataString);
        var json=await send(HttpMethod.Get,$"/api/trade2/fetch/{string.Join(",",chunk)}?query={Uri.EscapeDataString(page.Query)}",null);
        var listings=ParseListings(json);
        var at=DateTimeOffset.UtcNow;
        var offers=listings.Select(l=>TabletMarket.Offer(plan,l,at)).OfType<TabletOffer>().ToArray();
        var rest=page.Remaining.Skip(10).ToArray();
        return new(offers,rest.Length==0?null:JsonSerializer.Serialize(page with { Remaining=rest }),
            offers.Length<Math.Min(10,page.Remaining.Length));
    }
}
