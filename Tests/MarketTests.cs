using System.Text.Json;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class MarketTests
{
    private readonly BootCatalog _catalog = new();

    // Trimmed copies of what the trade site returned on 21 December 2026, with account details removed.
    private const string Stats = """
        {"result":[{"id":"pseudo","entries":[{"id":"pseudo.pseudo_total_life","text":"# to maximum Life","type":"pseudo"}]},
        {"id":"explicit","entries":[
        {"id":"explicit.stat_2250533757","text":"#% increased Movement Speed","type":"explicit"},
        {"id":"explicit.stat_3299347043","text":"# to maximum Life","type":"explicit"},
        {"id":"explicit.stat_4052037485","text":"# to maximum Energy Shield (Local)","type":"explicit"},
        {"id":"explicit.stat_3489782002","text":"# to maximum Energy Shield","type":"explicit"},
        {"id":"explicit.stat_4015621042","text":"#% increased Energy Shield","type":"explicit"},
        {"id":"explicit.stat_915769802","text":"# to Stun Threshold","type":"explicit"},
        {"id":"explicit.stat_3639275092","text":"#% increased Attribute Requirements","type":"explicit"}]}]}
        """;
    private const string Search = """{"id":"H4sIAAAA","complexity":11,"result":["a1","b2","c3","d4"],"total":1231}""";
    private const string Fetch = """
        {"result":[
        {"id":"a1","listing":{"indexed":"2026-12-20T17:51:42Z","account":{"online":{"league":"League"}},"price":{"type":"~price","amount":1,"currency":"exalted"}},
         "item":{"name":"Miracle Goad","typeLine":"Quickslip Shoes","ilvl":81}},
        {"id":"b2","listing":{"indexed":"2026-12-17T04:41:45Z","account":{},"price":{"type":"~price","amount":0.5,"currency":"divine"}},
         "item":{"name":"Brood Stride","typeLine":"Quickslip Shoes","ilvl":80}},
        {"id":"c3","listing":{"indexed":"2026-12-19T19:35:37Z","account":{},"price":null},"item":{"name":"No Price","typeLine":"Cinched Boots","ilvl":65}},
        null]}
        """;

    [Fact]
    public void QueryAsksForEveryTargetAtItsLowestRollOnAnyBoots()
    {
        var stats = TradeMarket.ParsePriceStats(Stats);
        Assert.Equal("explicit.stat_3299347043", Assert.Single(stats["explicit:# to maximum life"]).Id);
        var hybrid = _catalog.Mods.Values.First(a => a.Family == "LocalEnergyShieldAndStunThreshold" && a.Text.Contains(" · "));
        var requirement = _catalog.Mods.Values.First(a => a.Family == "LocalAttributeRequirements" && a.Natural);
        var targets = new[] { _catalog.Mods["MovementVelocity5"], _catalog.Mods["IncreasedLife7"],
            _catalog.Mods["LocalIncreasedEnergyShield7"], hybrid, requirement };
        using var query = JsonDocument.Parse(TradeMarket.Query(targets, stats));
        var root = query.RootElement.GetProperty("query");
        Assert.Equal("online", root.GetProperty("status").GetProperty("option").GetString());
        Assert.Equal("armour.boots", root.GetProperty("filters").GetProperty("type_filters").GetProperty("filters")
            .GetProperty("category").GetProperty("option").GetString());
        Assert.Equal("asc", query.RootElement.GetProperty("sort").GetProperty("price").GetString());
        var filters = root.GetProperty("stats")[0].GetProperty("filters").EnumerateArray()
            .Select(f => (Id: f.GetProperty("id").GetString(), Value: f.GetProperty("value"))).ToArray();
        Assert.Equal(6, filters.Length);
        Assert.Equal(30, filters.Single(f => f.Id == "explicit.stat_2250533757").Value.GetProperty("min").GetDecimal());
        Assert.Equal(100, filters.Single(f => f.Id == "explicit.stat_3299347043").Value.GetProperty("min").GetDecimal());
        // Armour defences use the local stat. A reduced requirement is searched as a negative increase.
        Assert.Contains(filters, f => f.Id == "explicit.stat_4052037485");
        Assert.DoesNotContain(filters, f => f.Id == "explicit.stat_3489782002");
        Assert.Contains(filters, f => f.Id == "explicit.stat_915769802");
        Assert.True(filters.Single(f => f.Id == "explicit.stat_3639275092").Value.GetProperty("max").GetDecimal() < 0);
        Assert.Throws<NotSupportedException>(() => TradeMarket.Query([_catalog.Mods["ColdResist8"]], stats));
        Assert.Throws<NotSupportedException>(() => TradeMarket.Query([], stats));
    }

    [Fact]
    public void ListingsConvertToTheBudgetUnitAndBuyingMustBeatCraftingWithinBudget()
    {
        var (id, total, hashes) = TradeMarket.ParseSearch(Search);
        Assert.Equal(("H4sIAAAA", 1231), (id, total));
        Assert.Equal(new[] { "a1", "b2", "c3" }, hashes);
        var listings = TradeMarket.ParseListings(Fetch);
        Assert.Equal(2, listings.Length);
        Assert.Equal(("Miracle Goad", "Quickslip Shoes", 81, "Exalted Orb"),
            (listings[0].Name, listings[0].Base, listings[0].Level, listings[0].CurrencyName));
        var check = new MarketCheck("League", "x", "https://www.pathofexile.com/trade2/search/poe2/League/H4sIAAAA", total, listings, DateTimeOffset.UtcNow);
        var prices = new ExchangeHour(ExchangeHour.LastHour, new() { ["League"] = [new("Divine Orb", "Exalted Orb", 10, 2000)] });
        var cheapest = check.Cheapest(prices, "Exalted Orb")!.Value;
        Assert.Equal((1m, "Miracle Goad"), (cheapest.Price, cheapest.Listing.Name));
        // In Divine Orbs the first listing is 0.005 and the second 0.5.
        Assert.Equal(0.005m, check.Cheapest(prices, "Divine Orb")!.Value.Price);
        Assert.Null(check.Cheapest(null, "Chaos Orb"));
        Assert.True(check.BuyWins(1, 40, 25, verifiedMatch:true));
        Assert.False(check.BuyWins(1, 40, 25));
        Assert.False(check.BuyWins(1, null, null, verifiedMatch:true));
        Assert.False(check.BuyWins(50, 40, 200, true));
        Assert.False(check.BuyWins(30, 40, 25, true));
    }

    [Fact]
    public void RateLimitHeadersSetTheEarliestNextSearch()
    {
        var now = DateTimeOffset.UnixEpoch;
        DateTimeOffset Next(string limits, string state) => new TradeMarket.RateWindows().Observe(name => name switch
        {
            "X-Rate-Limit-Rules" => "Ip", "X-Rate-Limit-Ip" => limits, "X-Rate-Limit-Ip-State" => state, _ => null
        }, now);
        Assert.Equal(now, Next("5:10:60,15:60:300", "1:10:0,1:60:0"));
        Assert.Equal(now.AddSeconds(60), Next("5:10:60,15:60:300", "2:10:0,15:60:0"));
        Assert.Equal(now.AddSeconds(300), Next("5:10:60,15:60:300", "5:10:0,15:60:300"));
        Assert.Equal(now, new TradeMarket.RateWindows().Observe(_ => null, now));
        Assert.StartsWith("Trade rate limit", new MarketDelay(now.AddSeconds(60)).Message);
    }

    [Fact]
    public async Task QueuedSearchResumesAfterBothCooldownAndServerRetry()
    {
        Assert.Equal(TimeSpan.FromSeconds(2.5), TradeMarket.SearchCooldown);
        var first = DateTimeOffset.UtcNow.AddMilliseconds(25);
        var retry = first;
        var status = new List<DateTimeOffset>();
        var calls = 0;
        var result = await TradeMarket.SendWhenAllowed(() =>
        {
            Assert.True(DateTimeOffset.UtcNow >= retry);
            if (++calls == 1)
            {
                retry = DateTimeOffset.UtcNow.AddMilliseconds(25);
                throw new MarketDelay(retry);
            }
            return Task.FromResult("searched");
        }, () => first, TimeProvider.System, CancellationToken.None, status.Add);
        Assert.Equal("searched", result);
        Assert.Equal(2, calls);
        Assert.Contains(retry, status);
    }

    [Fact]
    public async Task CancellingAQueuedSearchSendsNoRequest()
    {
        using var request = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TradeMarket.SendWhenAllowed<string>(
            () => throw new InvalidOperationException("The queued search was sent after cancellation."),
            () => DateTimeOffset.UtcNow.AddSeconds(3), TimeProvider.System, request.Token,
            _ => request.Cancel()));
    }

    [Fact]
    public void CraftingUsesTheSameVerifiedSpiritFilter()
    {
        var catalog = new BootCatalog(slot: ArmourSlot.BodyArmour);
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_2704225257","text":"# to Spirit"},
                {"id":"explicit.stat_3981240776","text":"# to Spirit"}
            ]}]}
            """);
        var result = TradeMarket.Query([catalog.Mods["IncreasedSpirit6"]], stats, ArmourSlot.BodyArmour);
        Assert.Contains("explicit.stat_3981240776", result);
        Assert.DoesNotContain("explicit.stat_2704225257", result);
    }
}
