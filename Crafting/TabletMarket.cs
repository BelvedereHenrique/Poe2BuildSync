using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal record TabletTraffic(string Stage, bool Sent=false, int? Total=null, DateTimeOffset? Until=null);
internal delegate Task<MarketCheck> TabletLookup(TabletPlan plan,string key,Action<TabletTraffic> progress,CancellationToken token);
internal record TabletLookupState(string Key,string Stage="Queued for trade",int? Total=null,
    int? Returned=null,int Matched=0,DateTimeOffset? Checked=null);

internal static class TabletMarket
{
    // A blank key requests any one perfect roll for the single-search mode.
    // A selected row requires every line in that single or pair.
    internal static string Query(TabletPlan plan,string key,Dictionary<string,TradeStat[]> stats)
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
        var index=stats.Where(kv=>kv.Key.StartsWith("explicit:",StringComparison.Ordinal))
            .SelectMany(kv=>kv.Value).DistinctBy(stat=>stat.Id)
            .ToLookup(stat=>Shape(stat.Template));
        foreach (var affix in plan.Affixes.Where(a=>ids.Length==0 || ids.Contains(a.Id)))
        {
            foreach (var line in affix.Lines)
            {
                var candidates=index[Shape(line)].ToArray();
                if (candidates.Length!=1)
                {
                    if (ids.Length==0) continue;
                    throw new NotSupportedException($"Trade has no unambiguous filter for {line}. Select another row.");
                }
                var stat=candidates[0];
                var filter=new JsonObject { ["id"]=stat.Id };
                var numbers=Regex.Matches(line,@"[+-]?\d+(?:\.\d+)?");
                // Presence alone for fixed and multi-number descriptions. Verify all
                // rolls on the returned item, including negative underlying stats.
                if (stat.Template.Count(c=>c=='#')==1 && numbers.Count==1 && !affix.LowerIsBetter &&
                    decimal.TryParse(numbers[0].Value,NumberStyles.Number,CultureInfo.InvariantCulture,out var roll))
                    filter["value"]=new JsonObject { ["min"]=roll,["max"]=roll };
                filters.Add(filter);
            }
        }
        if (filters.Count==0) throw new NotSupportedException("No matching Tablet filters in the trade catalog.");
        if (ids.Length==0)
            groups.Add(new JsonObject { ["type"]="count",["value"]=new JsonObject { ["min"]=1 },["filters"]=filters });
        else
            groups.Add(new JsonObject { ["type"]="and",["filters"]=filters });
        return root.ToJsonString();
    }

    private static string Shape(string text)=>TradeMarket.Normalize(TabletPlan.Canonical(text));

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

internal static partial class TradeMarket
{
    private static DateTimeOffset _tabletNext;
    internal static DateTimeOffset TabletDeadline(DateTimeOffset now,DateTimeOffset earliest,Random random)
    {
        var drawn=now.AddMilliseconds(random.Next(3000,6001));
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
                _tabletNext=TabletDeadline(DateTimeOffset.UtcNow,_tabletNext,Random.Shared);
        }
    }
    internal record TabletCursor(string Query,string[] Remaining);

    // Spread the remaining budget over a full window. Pause() handles exhausted windows.
    internal static TimeSpan HeaderSpacing(Func<string,string?> header)
    {
        double seconds=SearchCooldown.TotalSeconds;
        foreach (var rule in (header("X-Rate-Limit-Rules")??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var limits=(header($"X-Rate-Limit-{rule}")??"").Split(',');
            var states=(header($"X-Rate-Limit-{rule}-State")??"").Split(',');
            for (int i=0;i<Math.Min(limits.Length,states.Length);i++)
            {
                var limit=limits[i].Split(':');
                var state=states[i].Split(':');
                if (limit.Length<2 || !int.TryParse(limit[0],out int cap) || cap<=0 ||
                    !int.TryParse(limit[1],out int period) || period<=0 || !int.TryParse(state[0],out int hits)) continue;
                seconds=Math.Max(seconds,(double)period/Math.Max(1,cap-Math.Clamp(hits,0,cap)));
            }
        }
        return TimeSpan.FromSeconds(seconds);
    }

    private static DateTimeOffset TabletReady()
    {
        lock(PacingLock) return new[]{_next,_cooldown,_tabletNext}.Max();
    }

    // One HTTP request per checkpoint. Never hold the shared gate while sleeping.
    internal static async Task<TabletPage> FetchTabletPage(TabletPlan plan,TabletSearch search,CancellationToken token)
    {
        if (search.Key.Length==0 || search.Key.Count(c=>c=='|')>1)
            throw new NotSupportedException("Trade accepts only singles and pairs.");
        await SearchGate.WaitAsync(token);
        try
        {
            var ready=TabletReady();
            if (ready>DateTimeOffset.UtcNow)
                return new([],search.Cursor,Ready:ready,Prepared:true,Sent:false);
            if (search.Cursor==null && _priceStats==null)
            {
                _priceStats=ParsePriceStats(await SendTablet(HttpMethod.Get,"/api/trade2/data/stats",null,token));
                return new([],Prepared:true,Ready:TabletReady());
            }
            var result=await ReadTabletPage(plan,search,_priceStats??[],
                (method,path,body)=>SendTablet(method,path,body,token));
            return result with { Ready=TabletReady() };
        }
        catch (MarketDelay) { throw new MarketDelay(TabletReady()); }
        finally { SearchGate.Release(); }
    }

    internal static async Task<TabletPage> ReadTabletPage(TabletPlan plan,TabletSearch search,
        Dictionary<string,TradeStat[]> stats,Func<HttpMethod,string,string?,Task<string>> send)
    {
        if (search.Cursor==null)
        {
            var body=TabletMarket.Query(plan,search.Key,stats);
            var reply=await send(HttpMethod.Post,$"/api/trade2/search/poe2/{Uri.EscapeDataString(plan.League)}",body);
            var (query,total,ids)=ParseSearch(reply,int.MaxValue);
            var cursor=ids.Length==0?null:JsonSerializer.Serialize(new TabletCursor(query,ids));
            return new([],cursor,total>ids.Length,Total:total);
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
