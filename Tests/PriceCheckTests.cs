using System.Text.Json;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public class PriceCheckTests
{
    [Fact]
    public void FullSizeArtUsesExactAssetFromTradeThumbnail()
    {
        var ring = new Uri("https://web.poecdn.com/gen/image/WzI1LDE0LHsiZiI6IjJESXRlbXMvUmluZ3MvQmFzZXR5cGVzL0FtZXRoeXN0UmluZyIsInciOjEsImgiOjEsInNjYWxlIjoxLCJyZWFsbSI6InBvZTIifV0/352427171d/AmethystRing.png");
        Assert.Equal("https://cdn.poe2db.tw/image/Art/2DItems/Rings/Basetypes/AmethystRing.webp",
            ItemIconService.OriginalArtwork(ring)?.AbsoluteUri);
        Assert.Equal("https://cdn.poe2db.tw/image/Art/2DItems/Rings/BlackFlameChaos.webp",
            ItemIconService.OriginalArtwork(new Uri("https://web.poecdn.com/image/Art/2DItems/Rings/BlackFlameChaos.png"))?.AbsoluteUri);
        Assert.Null(ItemIconService.OriginalArtwork(new Uri("https://web.poecdn.com/gen/image/bad/hash/Ring.png")));
        Assert.Null(ItemIconService.OriginalArtwork(new Uri("https://example.com/image/Art/2DItems/Item.png")));
        Assert.Null(ItemIconService.OriginalArtwork(new Uri("https://web.poecdn.com/image/Art/2DItems/Rings%2FItem.png")));
    }

    [Theory]
    [InlineData("Map contains 3 additional Rare Chests", "Map contains an additional Rare Chest", 3)]
    [InlineData("32% increased Gold found in Map", "#% increased Gold found in Map (Gold Piles)", 32)]
    [InlineData("Ritual Altars in Map allow rerolling Favours 3 additional times", "Ritual Altars in Map allow rerolling Favours an additional time", 3)]
    [InlineData("Expeditions contain 2 buried Strongboxes in Map", "Expeditions contain 1 buried Strongbox in Map", 2)]
    public void TabletExampleWordingPreservesPriceBounds(string line, string template, int min)
    {
        var stats = TradeMarket.ParsePriceStats($$$"""
            {"result":[{"id":"explicit","entries":[{"id":"target","text":"{{{template}}}"}]}]}
            """);
        var item = PriceItem.Parse($"Item Class: Tablets\nRarity: Rare\nLegendary Judgment\nRitual Tablet\n--------\nItem Level: 80\n--------\n{{ Prefix Modifier }}\n{line}")!;
        var mod = Assert.Single(item.Filters, f => f.Group == "stat:explicit");
        using var doc = JsonDocument.Parse(PriceItem.Query([mod with {Value = new PriceRange(min, min+1)}], stats));
        var result = doc.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters")[0];
        Assert.Equal("target", result.GetProperty("id").GetString());
        Assert.Equal(min, result.GetProperty("value").GetProperty("min").GetDecimal());
        Assert.Equal(min+1, result.GetProperty("value").GetProperty("max").GetDecimal());
    }

    [Theory]
    [InlineData("Jewels", "Fractured Suffix", "fractured", "Jewel")]
    [InlineData("Time-Lost Jewels", "Desecrated Prefix", "desecrated", "Jewel")]
    [InlineData("Abyss Jewels", "Prefix", "explicit", "Jewel")]
    [InlineData("Skill Gems", "Prefix", "explicit", "Gem")]
    [InlineData("Support Gems", "Suffix", "explicit", "Gem")]
    [InlineData("Amulets", "Prefix", "explicit", "Jewellery")]
    [InlineData("Boots", "Suffix", "explicit", "Armour")]
    [InlineData("Bows", "Suffix", "explicit", "Weapons")]
    public void ClassSpecificStatsWinWithoutIdentityFilters(string type, string header, string source, string qualifier)
    {
        var stats = TradeMarket.ParsePriceStats($$$"""
            {"result":[{"id":"{{{source}}}","entries":[
                {"id":"generic","text":"#% increased Damage"},
                {"id":"specific","text":"#% increased Damage ({{{qualifier}}})"}]}]}
            """);
        var item = PriceItem.Parse($"Item Class: {type}\nRarity: Rare\nSample\nBase\n--------\nItem Level: 80\n--------\n{{ {header} Modifier }}\n12% increased Damage")!;
        var mod = Assert.Single(item.Filters, f => f.Group == "stat:" + source);
        Assert.Contains("specific", PriceItem.Query([mod], stats));
    }

    [Fact]
    public void SapphireUsesJewelManaRecoveryAndGenericCastSpeedWithoutBaseFilter()
    {
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_1030153674","text":"Recover #% of maximum Mana on Kill"},
                {"id":"explicit.stat_1604736568","text":"Recover #% of maximum Mana on Kill (Jewel)"},
                {"id":"explicit.stat_2891184298","text":"#% increased Cast Speed"}]}]}
            """);
        var item = PriceItem.Parse("""
            Item Class: Jewels
            Rarity: Rare
            Sol Eye
            Sapphire
            --------
            Item Level: 80
            --------
            { Suffix Modifier }
            Recover 2(1-2)% of maximum Mana on Kill
            { Suffix Modifier }
            4(2-4)% increased Cast Speed
            """)!;
        using var doc = JsonDocument.Parse(PriceItem.Query(item.Filters.Where(f => f.Default), stats));
        var query = doc.RootElement.GetProperty("query");
        Assert.False(query.TryGetProperty("type", out _));
        var mods = query.GetProperty("stats")[0].GetProperty("filters").EnumerateArray()
            .ToDictionary(m => m.GetProperty("id").GetString()!, m => m.GetProperty("value").GetProperty("min").GetDecimal());
        Assert.Equal(2, mods.Count);
        Assert.Equal(2, mods["explicit.stat_1604736568"]);
        Assert.Equal(4, mods["explicit.stat_2891184298"]);
    }

    [Theory]
    [InlineData("Jewels", "Rare", "Blight Star\nEmerald")]
    [InlineData("Jewel", "Magic", "Precise Emerald of Ailing")]
    public void JewelSearchStartsWithOnlyAffixes(string itemClass, string rarity, string name)
    {
        var item = PriceItem.Parse($$"""
            Item Class: {{itemClass}}
            Rarity: {{rarity}}
            {{name}}
            --------
            Item Level: 80
            --------
            { Prefix Modifier }
            12(10-12)% increased Accuracy Rating with Bows
            { Suffix Modifier }
            10(8-12)% increased chance to inflict Ailments
            --------
            Place into an allocated Jewel Socket on the Passive Skill Tree. Right click to remove from the Socket.
            """)!;
        Assert.DoesNotContain(item.Filters, f => f.Label.Contains("Jewel Socket"));
        var selected = item.Filters.Where(f => f.Default).ToArray();
        Assert.Equal(2, selected.Length);
        Assert.All(selected, f => Assert.Equal("stat:explicit", f.Group));
        if (rarity == "Rare") Assert.Contains(item.Filters, f => f.Field == "type" && !f.Default);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(10, 110)]
    [InlineData(20, 120)]
    public void HeaderProjectsExistingQualityAndTracksAdvancedAffixes(int quality, int es)
    {
        var item = PriceItem.Parse($$"""
            Item Class: Boots
            Rarity: Rare
            Dusk Urge
            Sekhema Sandals
            --------
            Quality: +{{quality}}% (augmented)
            Energy Shield: {{es}} (augmented)
            Evasion Rating: {{es * 2}}
            Armour: {{es * 3}}
            --------
            Item Level: 80
            --------
            { Prefix Modifier "Hybrid" }
            +45 to maximum Energy Shield
            +12 to maximum Life
            { Fractured Suffix Modifier "of Wisdom" }
            +28 to Intelligence
            --------
            +8 to Strength (rune)
            """)!;
        Assert.Equal(new decimal[] {120,240,360}, item.Defences().Select(d => d.AtTwenty));
        Assert.Equal(new string?[] {"Prefix","Prefix","Suffix",null},
            item.Filters.Where(f => f.Group.StartsWith("stat:")).Select(f => f.AffixSide));
    }

    [Theory]
    [InlineData("Charms", "15% increased Duration", "charm", 15)]
    [InlineData("Mana Flasks", "15% increased Duration", "flask", 15)]
    [InlineData("Life Flasks", "15% increased Duration", "flask", 15)]
    [InlineData("Belts", "Has 2 Charm Slots (implicit)", "slots", 2)]
    [InlineData("Relics", "Zarokh, the Temporal takes 75% less Damage", "relic", -75)]
    [InlineData("Gloves", "Require 3 fewer enemies to be Surrounded", "surrounded", -3)]
    [InlineData("Boots", "-12% to amount of Damage Prevented by Deflection", "deflect", -12)]
    [InlineData("Rings", "Right ring slot: Projectiles from Spells Chain +1 times", "ring", 1)]
    [InlineData("Wands", "The next 2 Fire Spells you cast after gaining a Fire Infusion are Ancestrally Boosted", "spell", 2)]
    [InlineData("Helmets", "Lose 10 Life per enemy killed", "loss", -10)]
    public void UniqueModifiersUseTheCorrectSourceAndSignedRoll(string type, string line, string id, int expected)
    {
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"charm","text":"#% increased Duration (Charm)"},
                {"id":"flask","text":"#% increased Duration (Flask)"},
                {"id":"surrounded","text":"Require # additional enemies to be Surrounded"},
                {"id":"deflect","text":"Prevent #% of Damage from Deflected Hits"},
                {"id":"ring","text":"Right ring slot: Projectiles from Spells Chain +# times"},
                {"id":"spell","text":"The next # Fire Spell you cast after gaining a Fire Infusion is Ancestrally Boosted"},
                {"id":"loss","text":"Gain # Life per enemy killed"}]},
                {"id":"implicit","entries":[{"id":"slots","text":"Has # Charm Slot"}]},
                {"id":"sanctum","entries":[{"id":"relic","text":"Zarokh, the Temporal takes #% more Damage"}]}]}
            """);
        var item = PriceItem.Parse($"Item Class: {type}\nRarity: Unique\nSample\nBase\n--------\nItem Level: 80\n--------\n{line}")!;
        var filter = Assert.Single(item.Filters, f => f.Group.StartsWith("stat:"));
        using var doc = JsonDocument.Parse(PriceItem.Query([filter], stats));
        var stat = doc.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters")[0];
        Assert.Equal(id, stat.GetProperty("id").GetString());
        Assert.Equal(expected, stat.GetProperty("value").GetProperty("min").GetDecimal());
    }

    [Fact]
    public void UniqueAliasesRequireTheNameSourceAndLiveId()
    {
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[{"id":"explicit.stat_1509134228","text":"#% increased Physical Damage"}]}]}
            """);
        var filters = PriceItem.Parse("Item Class: Bows\nRarity: Unique\nThe Sentry\nBow\n--------\nItem Level: 75\n--------\nNo Physical Damage")!.Filters;
        var name = filters.Single(f => f.Field == "name");
        var mod = filters.Single(f => f.Group == "stat:explicit");
        Assert.Contains("explicit.stat_1509134228", PriceItem.Query([name,mod],stats));
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([mod],stats));
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([name,mod with { Group = "stat:implicit" }],stats));
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([name with { Value = "Other" },mod],stats));
        stats.Clear();
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([name,mod],stats));
    }

    [Theory]
    [InlineData(-5,"<1 min")]
    [InlineData(59,"<1 min")]
    [InlineData(60,"1 min")]
    [InlineData(3599,"59 min")]
    [InlineData(3600,"1h")]
    [InlineData(86399,"23h")]
    [InlineData(86400,"1d")]
    [InlineData(259200,"3d")]
    public void ListingAgeUsesTradeIndexTime(int seconds, string expected)
    {
        var indexed = new DateTimeOffset(2026,12,20,11,0,0,TimeSpan.FromHours(-3));
        var now = indexed.ToUniversalTime().AddSeconds(seconds);
        Assert.Equal(expected, PriceListingCard.FormatAge(indexed,now));
        Assert.Null(PriceListingCard.FormatAge(default,now));
    }

    [Fact]
    public void DragUsesIndependentStartingValueAndPrecision()
    {
        Assert.Equal(12m, PriceCheckView.DragValue(10m,16));
        Assert.Equal(1.3m, PriceCheckView.DragValue(1.5m,-16));
        Assert.Equal(-4m, PriceCheckView.DragValue(-5m,8));
        Assert.Equal(20m, PriceCheckView.DragValue(20m,2));
    }

    [Fact]
    public void SummaryOnlyComparesPricesInTheSameCurrency()
    {
        MarketListing[] rows = [new(10,"chaos",default,"","Gloves",58),new(2,"chaos",default,"","Gloves",58)];
        var summary = PriceListingCard.Summarize(rows);
        Assert.Contains("2 Chaos",summary);
        Assert.Contains("6 Chaos",summary);
        rows[0] = new(1,"divine",default,"","Gloves",58);
        Assert.Contains("Mixed currencies",PriceListingCard.Summarize(rows));
    }

    [Fact]
    public void QuillRainUsesSignedMoreAttackDamage()
    {
        const string raw = """
            Item Class: Bows
            Rarity: Unique
            Quill Rain
            Shortbow
            --------
            Physical Damage: 7-14
            Attacks per Second: 2.50
            --------
            Item Level: 74
            --------
            100% increased Attack Speed
            +18 to Dexterity
            57% increased Arrow Speed
            40% less Attack Damage
            """;
        var filters = PriceItem.Parse(raw)!.Filters;
        var less = filters.Single(f => f.Label == "40% less Attack Damage");
        Assert.Equal(new PriceRange(-40), less.Value);
        const string fixture = """
            {"result":[{"id":"explicit","entries":[{"id":"explicit.stat_412462523","text":"#% more Attack Damage"}]}]}
            """;
        var catalog = Environment.GetEnvironmentVariable("PRICE_CHECK_TEST_CATALOG");
        var stats = TradeMarket.ParsePriceStats(catalog == null ? fixture : System.IO.File.ReadAllText(catalog));
        var selected = catalog == null ? [less] : filters.Where(f => f.Group is "stat:explicit" or "identity").ToArray();
        using var doc = JsonDocument.Parse(PriceItem.Query(selected,stats));
        var mods = doc.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters");
        Assert.Equal(catalog == null ? 1 : 4, mods.GetArrayLength());
        var damage = mods.EnumerateArray().Single(m => m.GetProperty("id").GetString() == "explicit.stat_412462523");
        Assert.Equal(-40,damage.GetProperty("value").GetProperty("min").GetDecimal());
    }

    [Theory]
    [InlineData("30% reduced Attack Speed","#% increased Attack Speed (Local)",-35,-25)]
    [InlineData("30% reduced Attack Speed","#% reduced Attack Speed",25,35)]
    [InlineData("30% less Attack Damage","#% less Attack Damage",25,35)]
    [InlineData("-30% to Fire Resistance","#% to Fire Resistance",-35,-25)]
    public void SignedRollsRespectCatalogDirection(string line,string template,int min,int max)
    {
        var item = PriceItem.Parse("Item Class: Bows\nRarity: Unique\nExample\nShortbow\n--------\nAttacks per Second: 2.50\n--------\nItem Level: 74\n--------\n" + line)!;
        var filter = item.Filters.Single(f => f.Group=="stat:explicit");
        Assert.Equal(new PriceRange(-30),filter.Value);
        var stats = TradeMarket.ParsePriceStats(JsonSerializer.Serialize(new {result=new[]{
            new {id="explicit",entries=new[]{new {id="explicit.example",text=template}}}
        }}));
        using var doc = JsonDocument.Parse(PriceItem.Query([filter with { Value = new PriceRange(-35,-25) }],stats));
        var range = doc.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value");
        Assert.Equal(min,range.GetProperty("min").GetDecimal());
        Assert.Equal(max,range.GetProperty("max").GetDecimal());
    }

    private const string ScopeStats = """
        {"result":[{"id":"explicit","entries":[
          {"id":"explicit.stat_210067635","text":"#% increased Attack Speed (Local)"},
          {"id":"explicit.stat_681332047","text":"#% increased Attack Speed"},
          {"id":"explicit.stat_691932474","text":"# to Accuracy Rating (Local)"},
          {"id":"explicit.stat_803737631","text":"# to Accuracy Rating"},
          {"id":"explicit.stat_2481353198","text":"#% increased Block chance (Local)"},
          {"id":"explicit.stat_4147897060","text":"#% increased Block chance"},
          {"id":"explicit.stat_1062208444","text":"#% increased Armour (Local)"},
          {"id":"explicit.stat_2866361420","text":"#% increased Armour"},
          {"id":"explicit.stat_4080418644","text":"# to Strength"},
          {"id":"explicit.stat_915769802","text":"# to Stun Threshold"},
          {"id":"explicit.stat_265561984","text":"Enemies in your Presence have double Power"},
          {"id":"explicit.stat_2949855061","text":"Gain Redblade Ferocity for # second when your Warcry counts at least # Power"},
          {"id":"explicit.local_es","text":"# to maximum Energy Shield (Local)"},
          {"id":"explicit.global_es","text":"# to maximum Energy Shield"}
        ]}]}
        """;

    [Fact]
    public void GreentuskUsesOneTradeStatForAnySelectionOfItsThreeFixedLines()
    {
        const string raw="""
            Item Class: One Hand Swords
            Rarity: Unique
            Greentusk
            Sanctuary Sword
            --------
            Item Level: 78
            --------
            Parried lasts for an additional +1 second (implicit)
            --------
            Adds 10 to 18 Physical Damage
            13% increased Attack Speed
            +17 to Dexterity
            Engage applies Parried on Hit while in Off-hand
            Hits do not remove the Parried Debuff while in your Main Hand
            All Hits count as Consuming the Parried Debuff while in your Main Hand
            """;
        const string template="Engage applies Parried on Hit while in Off-hand\n Hits do not remove the Parried Debuff while in your Main Hand\n All Hits count as Consuming the Parried Debuff while in your Main Hand";
        var stats=TradeMarket.ParsePriceStats(JsonSerializer.Serialize(new {result=new[]{
            new {id="explicit",entries=new[]{new {id="explicit.stat_1811098987",text=template}}}
        }}));
        var filters=PriceItem.Parse(raw)!.Filters;
        var lines=filters.Where(f=>f.Group=="stat:explicit").TakeLast(3).ToArray();
        Assert.Equal(3,lines.Length);
        for(int mask=1;mask<8;mask++)
        {
            var selected=filters.Where(f=>f.Field is "name" or "type").Concat(lines.Where((_,i)=>(mask&(1<<i))!=0));
            using var doc=JsonDocument.Parse(PriceItem.Query(selected,stats));
            var query=doc.RootElement.GetProperty("query");
            Assert.Equal("Greentusk",query.GetProperty("name").GetString());
            Assert.Equal("Sanctuary Sword",query.GetProperty("type").GetString());
            var stat=Assert.Single(query.GetProperty("stats")[0].GetProperty("filters").EnumerateArray());
            Assert.Equal("explicit.stat_1811098987",stat.GetProperty("id").GetString());
            Assert.False(stat.TryGetProperty("value",out _));
        }
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([lines[0] with { ModifierLines=[lines[0].Label] }],stats));
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([lines[1] with { Group="stat:implicit" }],stats));
        var key=stats.Keys.Single();
        stats[key]=[..stats[key],new TradeStat("explicit.ambiguous",template)];
        using var duplicate=JsonDocument.Parse(PriceItem.Query(lines,stats));
        var either=Assert.Single(duplicate.RootElement.GetProperty("query").GetProperty("stats").EnumerateArray());
        Assert.Equal("count",either.GetProperty("type").GetString());
        Assert.Equal(1,either.GetProperty("value").GetProperty("min").GetInt32());
        Assert.Equal(2,either.GetProperty("filters").GetArrayLength());
    }

    [Fact]
    public void MultilineStatKeepsOnlyTheVariableBoundAndRespectsModifierBoundaries()
    {
        const string raw="""
            Item Class: Body Armours
            Rarity: Rare
            Test Mantle
            Scoundrel Jacket
            --------
            Item Level: 80
            --------
            { Prefix Modifier }
            Every 5 seconds
            Recover 17% of Life
            """;
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.timed","text":"Every 5 seconds\nRecover #% of Life"},
                {"id":"explicit.other","text":"Every 6 seconds\nRecover #% of Life"},
                {"id":"explicit.standalone","text":"Recover #% of Life"}
            ]}]}
            """);
        PriceFilter[] Mods(string text)=>PriceItem.Parse(text)!.Filters.Where(f=>f.Group=="stat:explicit").ToArray();
        var pair=Mods(raw);
        Assert.Equal(2,pair.Length);
        Assert.DoesNotContain("\"min\"",PriceItem.Query([pair[0]],stats));
        var query=PriceItem.Query([pair[1] with { Value=new PriceRange(10,20) },pair[0]],stats);
        Assert.Contains("explicit.timed",query);
        Assert.DoesNotContain("standalone",query);
        Assert.Contains("\"min\":10",query);
        Assert.Contains("\"max\":20",query);
        var separate=Mods(raw.Replace("Recover","{ Suffix Modifier }\nRecover"));
        Assert.Contains("explicit.standalone",PriceItem.Query([separate[1]],stats));
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([separate[0]],stats));
    }

    [Fact]
    public void EquivalentStatIdsStayWithinBaseScopeAndPreserveBounds()
    {
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.first","text":"# to all Attributes"},
                {"id":"explicit.second","text":"# to all Attributes"},
                {"id":"explicit.local","text":"# to all Attributes (Local)"}
            ]}]}
            """);
        var roll=new PriceFilter("Attributes","stat:explicit","# to all attributes",new PriceRange(15))
            { RolledText="+15 to all Attributes", Scope=PriceStatScope.Global };
        var basis=new PriceFilter("Ring","identity","type","Gold Ring");
        using var doc=JsonDocument.Parse(PriceItem.Query([roll,basis],stats));
        var group=Assert.Single(doc.RootElement.GetProperty("query").GetProperty("stats").EnumerateArray());
        Assert.Equal("count",group.GetProperty("type").GetString());
        var options=group.GetProperty("filters").EnumerateArray().ToArray();
        Assert.Equal(["explicit.first","explicit.second"],options.Select(o=>o.GetProperty("id").GetString()));
        Assert.All(options,o=>Assert.Equal(15,o.GetProperty("value").GetProperty("min").GetInt32()));
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([basis,roll with { Scope=PriceStatScope.Unknown }],stats));
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([basis,roll with { KnownTradeId="explicit.missing" }],stats));
    }

    [Fact]
    public void FixedNegativeStatRequiresTheCorrectSign()
    {
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
              {"id":"explicit.stat_123","text":"-# second to base Energy Shield Recharge delay"}
            ]}]}
            """);
        var raw="Item Class: Rings\nRarity: Unique\nTest\nGold Ring\n--------\nItem Level: 80\n--------\n-1 second to base Energy Shield Recharge delay";
        PriceFilter Read(string text)=>PriceItem.Parse(text)!.Filters.Single(f=>f.Group=="stat:explicit");
        Assert.Contains("explicit.stat_123",PriceItem.Query([Read(raw)],stats));
        Assert.Throws<NotSupportedException>(()=>PriceItem.Query([Read(raw.Replace("-1 second","+1 second"))],stats));
    }

    [Fact]
    public void RequiresInModifierTextIsNotAnItemRequirement()
    {
        var raw="Item Class: Rings\nRarity: Unique\nTest\nGold Ring\n--------\nItem Level: 80\n--------\nRequires no charge to use\nCannot be used more than once per second";
        var filters=PriceItem.Parse(raw)!.Filters.Where(f=>f.Group=="stat:explicit").ToArray();
        Assert.Equal(2,filters.Length);
    }

    [Fact]
    public void CommanderSwordUsesLocalSpeedAndCombinedLocalAccuracy()
    {
        var item = PriceItem.Parse("""
            Item Class: One Hand Swords
            Rarity: Rare
            Dread Beak
            Commander Sword
            --------
            Physical Damage: 56-76 (augmented)
            Critical Hit Chance: 5.00%
            Attacks per Second: 1.64 (augmented)
            --------
            Requires: Level 54, 44 (unmet) Str, 62 Dex
            --------
            Item Level: 73
            --------
            { Prefix Modifier "Consistent" (Tier: 5) — Attack }
            +139(124-167) to Accuracy Rating
            { Prefix Modifier "Mercenary's" (Tier: 5) — Damage, Physical, Attack }
            41(35-44)% increased Physical Damage
            +87(73-97) to Accuracy Rating
            { Suffix Modifier "of Mastery" (Tier: 6) — Attack, Speed }
            13(11-13)% increased Attack Speed
            """)!;
        var speed = Assert.Single(item.Filters, filter => filter.Field == "#% increased attack speed");
        var accuracy = Assert.Single(item.Filters, filter => filter.Field == "# to accuracy rating");
        Assert.True(speed.Perfect);
        Assert.Equal("+226 to Accuracy Rating · combined", accuracy.Label);
        // Scope travels with each affix even if the player clears the base and class filters.
        AssertTradeStats([speed,accuracy], ("explicit.stat_210067635",13),("explicit.stat_691932474",226));
    }

    [Theory]
    [InlineData("Shields","Block chance: 32% (augmented)")]
    [InlineData("Shields","")]
    [InlineData("Tower Shields","")]
    [InlineData("Shield","")]
    public void RedbladeBannerUsesTheListedLocalRolls(string itemClass, string block)
    {
        var item = PriceItem.Parse($"""
            Item Class: {itemClass}
            Rarity: Unique
            Redblade Banner
            Heraldric Tower Shield
            --------
            Tower Shield
            {block}
            Armour: 215 (augmented)
            --------
            Item Level: 82
            --------
            21% increased Block chance
            109% increased Armour
            +28 to Strength
            +115 to Stun Threshold
            Enemies in your Presence have double Power
            Gain Redblade Ferocity for 8 seconds when your Warcry counts at least 20 Power
            """)!;
        var roll = item.Filters.Single(f => f.Label == "21% increased Block chance");
        var selected = item.Filters.Where(f => f.Group == "identity").Append(roll with { Value = new PriceRange(10) }).ToArray();
        AssertTradeStats(selected, ("explicit.stat_2481353198", 10));
        AssertTradeStats([item.Filters.Single(f => f.Label == "109% increased Armour")], ("explicit.stat_1062208444", 109));
        if (block.Length == 0) return;

        var catalog = Environment.GetEnvironmentVariable("PRICE_CHECK_TEST_CATALOG");
        var stats = TradeMarket.ParsePriceStats(catalog == null ? ScopeStats : System.IO.File.ReadAllText(catalog));
        var mods = item.Filters.Where(f => f.Group == "stat:explicit").ToArray();
        string[] ids = ["explicit.stat_2481353198", "explicit.stat_1062208444", "explicit.stat_4080418644",
            "explicit.stat_915769802", "explicit.stat_265561984", "explicit.stat_2949855061"];
        Assert.Equal(ids.Length, mods.Length);
        for (int mask = 1; mask < 1 << mods.Length; mask++)
        {
            var inputs = item.Filters.Where(f => f.Group == "identity")
                .Concat(mods.Where((_, i) => (mask & (1 << i)) != 0));
            using var doc = JsonDocument.Parse(PriceItem.Query(inputs, stats));
            var filters = doc.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters");
            Assert.Equal(ids.Where((_, i) => (mask & (1 << i)) != 0),
                filters.EnumerateArray().Select(f => f.GetProperty("id").GetString()));
            foreach (var filter in filters.EnumerateArray().Where(f => f.GetProperty("id").GetString() == ids[^1]))
                Assert.False(filter.TryGetProperty("value", out _));
        }
    }

    [Theory]
    [InlineData("# metre to Dodge Roll distance", "2.5 metres to Dodge Roll distance")]
    [InlineData("Repeat # times", "Repeat 1 time")]
    [InlineData("Gain # Charge every 5 seconds", "Gain 3 Charges every 5 seconds")]
    public void CountedUnitsMatchWithoutIgnoringFixedNumbers(string template, string line)
    {
        var stats = TradeMarket.ParsePriceStats(JsonSerializer.Serialize(new { result = new[] {
            new { id = "explicit", entries = new[] { new { id = "explicit.example", text = template } } }
        }}));
        string? Resolve(string text) => VerifiedTradeStats.Resolve(stats, "explicit", TradeMarket.Normalize(text),
            PriceStatScope.Global, null, text);
        Assert.Equal("explicit.example", Resolve(line));
        Assert.Null(Resolve(line + " on Kill"));
        if (line.Contains("5 seconds")) Assert.Null(Resolve(line.Replace("5 seconds", "6 seconds")));
    }

    [Theory]
    [InlineData("Amulets","Amber Amulet","","10% increased Block chance","explicit.stat_4147897060")]
    [InlineData("Bucklers","Wooden Buckler","","10% increased Block chance","explicit.stat_2481353198")]
    [InlineData("Gloves","Goldcast Cuffs","Armour: 58","13% increased Attack Speed","explicit.stat_681332047")]
    [InlineData("Rings","Topaz Ring","","+226 to Accuracy Rating","explicit.stat_803737631")]
    [InlineData("Amulets","Amber Amulet","","+22 to maximum Energy Shield","explicit.global_es")]
    [InlineData("Helmets","Noble Circlet","Energy Shield: 75","+22 to maximum Energy Shield","explicit.local_es")]
    public void ScopeRespectsTheItemContext(string itemClass,string basis,string property,string mod,string expected)
    {
        var item = PriceItem.Parse($"Item Class: {itemClass}\nRarity: Rare\nSample\n{basis}\n--------\n{property}\n--------\nItem Level: 73\n--------\n{mod}")!;
        var filter = Assert.Single(item.Filters, entry => entry.Group == "stat:explicit");
        AssertTradeStats([filter], (expected, ((PriceRange)filter.Value!).Min!.Value));
    }

    private static void AssertTradeStats(PriceFilter[] filters,params (string Id, decimal Min)[] expected)
    {
        using var search = JsonDocument.Parse(PriceItem.Query(filters,TradeMarket.ParsePriceStats(ScopeStats)));
        var actual = search.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters")
            .EnumerateArray().Select(entry => (entry.GetProperty("id").GetString()!,entry.GetProperty("value").GetProperty("min").GetDecimal()));
        Assert.Equal(expected,actual);
    }

    internal const string DetailedListing = """
        {"result":[{"listing":{"price":{"amount":1,"currency":"exalted"},"account":{"name":"MarketSeller"}},
          "item":{"name":"Cataclysm Carapace","typeLine":"Runeforged Scoundrel Jacket","frameType":2,"ilvl":48,
            "corrupted":true,
            "properties":[{"name":"[Evasion Rating]","values":[["406",1]],"displayMode":0},
              {"name":"Energy Shield","values":[["129",1]],"displayMode":0},{"name":"Runic Ward","values":[["102",1]],"displayMode":0}],
            "requirements":[{"name":"[Intelligence|Int]","values":[["41",0]]}],
            "implicitMods":["+5% to [Cold Resistance]"],
            "runeMods":[{"description":"+18% to Lightning Resistance"},{"description":"Bonded: +20 to maximum Life"}],
            "sockets":[{"type":"rune"},{"type":"rune","item":"rune"}],
            "socketedItems":[{"socket":1,"typeLine":"Storm Rune","socketedIcon":"https://web.poecdn.com/gen/image/rune/Storm.png"}],
            "explicitMods":[{"description":"+16% to Cold Resistance","flags":{"fractured":true},"mods":[{"tier":"S5"}]},
              {"description":"+71 to maximum Life","mods":[{"tier":"P4"},{"tier":"P8"}]},
              {"description":"+15% to Lightning Resistance","flags":["desecrated"],"mods":[{"tier":"S6"}]},
              {"description":"Unrevealed modifier","domain":"forgemarked"}]}}]}
        """;

    [Fact]
    public void ListingDividersOnlyAppearBetweenPopulatedGroups()
    {
        for (int mask=0;mask<8;mask++)
        {
            var mods=new List<TradeModifier>();
            if ((mask&1)!=0) mods.AddRange([new("Implicit","A"),new("Enchant","B")]);
            if ((mask&2)!=0) mods.AddRange([new("Rune","C"),new("Socketed","D")]);
            if ((mask&4)!=0) mods.AddRange([new("Fractured","E"),new("Explicit","F")]);
            var card=new PriceListingCard(new(1,"exalted",default,"","",80)
            {
                Details=TradeItemDetails.Empty with { Modifiers=mods.ToArray() }
            });
            Assert.Equal(mods,card.Implicits.Concat(card.SocketEffects).Concat(card.Modifiers));
            Assert.Equal(mask is 3 or 7,card.DivideAugments);
            Assert.Equal(mask is 5 or 6 or 7,card.DivideAffixes);
        }
    }

    [Fact]
    public void ListingKeepsPropertiesAndSpecialAffixesSeparate()
    {
        var listing = Assert.Single(TradeMarket.ParseListings(DetailedListing));
        var details = listing.Details;
        Assert.Equal(new[]{ "Evasion Rating · 406", "Energy Shield · 129", "Runic Ward · 102" }, details.Properties);
        Assert.Equal("Int · 41", Assert.Single(details.Requirements));
        Assert.Contains("Corrupted",details.States);
        Assert.Contains(new TradeModifier("Explicit","+71 to maximum Life","Prefix","P4 + P8"),details.Modifiers);
        Assert.Contains(new TradeModifier("Implicit","+5% to Cold Resistance"),details.Modifiers);
        Assert.Contains(new TradeModifier("Fractured","+16% to Cold Resistance","Suffix","S5"),details.Modifiers);
        Assert.Contains(new TradeModifier("Desecrated","+15% to Lightning Resistance","Suffix","S6"),details.Modifiers);
        Assert.Contains(new TradeModifier("Forgemarked","Unrevealed modifier"),details.Modifiers);
        var card = new PriceListingCard(listing);
        Assert.Equal("Implicit",Assert.Single(card.Implicits).Source);
        Assert.DoesNotContain(card.Modifiers,mod=>mod.Source=="Implicit");
        Assert.Equal(new[]{ "P4 + P8", "S5", "S6" },card.Modifiers.Where(mod=>mod.Tier.Length>0).Select(mod=>mod.Tier));
        Assert.Equal(2,card.SocketEffects.Length);
        Assert.DoesNotContain(card.Modifiers,mod=>mod.IsSocketEffect);
        Assert.Equal(new TradeSocket(0,null,null),details.Sockets[0]);
        Assert.Equal(new TradeSocket(1,"Storm Rune","https://web.poecdn.com/gen/image/rune/Storm.png",true),details.Sockets[1]);
    }

    [Fact]
    public void ScannedForgemarkStaysVisibleWithoutInventingATradeFilter()
    {
        var raw = Ring + "\n--------\n{ Forgemark Prefix Modifier }\nUnrevealed modifier";
        var price = PriceItem.Parse(raw)!;
        Assert.Contains("Forgemarked",price.States);
        Assert.Contains(new TradeModifier("Forgemarked","Unrevealed modifier"),price.Unsearchable);
        Assert.DoesNotContain(price.Filters,filter=>filter.Label=="Unrevealed modifier");
    }

    [Fact]
    public void ScreamcatcherKeepsModifiersAndSkillsOutOfTheFlavourBlock()
    {
        var item = PriceItem.Parse("""
            Item Class: Staves
            Rarity: Unique
            Screamcatcher
            Roaring Staff
            --------
            Requires: Level 49, 87 Int
            --------
            Item Level: 74
            --------
            Grants Skill: Level 17 Unleash
            Grants Skill: Level 17 Eternal Screams
            --------
            { Unique Modifier }
            86(83-97)% more Spell Damage
            { Unique Modifier }
            +30 to Intelligence
            { Unique Modifier — Elemental }
            Deal no Elemental Damage — Unscalable Value
            { Unique Modifier }
            Trigger Eternal Screams when you Pin a target — Unscalable Value
            --------
            "Capture their fear, their agony... their screams. No method is forbidden.
            We are to forge a weapon without equal for his Gemling Legion."
            - Inquisitor Maligaro
            """)!;

        Assert.Equal(new[] { "Grants Skill: Level 17 Unleash", "Grants Skill: Level 17 Eternal Screams" }, item.GrantedSkills);
        Assert.Empty(item.Unsearchable);
        var mods = item.Filters.Where(filter => filter.Group == "stat:explicit").ToArray();
        Assert.Equal(new[] { "86% more Spell Damage", "+30 to Intelligence", "Deal no Elemental Damage",
            "Trigger Eternal Screams when you Pin a target" }, mods.Select(filter => filter.Label));
        Assert.Equal(new PriceRange(86), mods[0].Value);
        Assert.False(mods[2].Numeric);
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
              {"id":"explicit.stat_2998305364","text":"Deal no Elemental Damage"},
              {"id":"explicit.stat_2127869466","text":"Trigger Eternal Screams when you Pin a target"}
            ]}]}
            """);
        using var search = JsonDocument.Parse(PriceItem.Query(mods[2..], stats));
        var filters = search.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters");
        Assert.Equal(new[] { "explicit.stat_2998305364", "explicit.stat_2127869466" },
            filters.EnumerateArray().Select(filter => filter.GetProperty("id").GetString()));
        Assert.All(filters.EnumerateArray(), filter => Assert.False(filter.TryGetProperty("value", out _)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DevouringDiademKeepsRuneAndAffixesButSkipsUnquotedFlavour(bool advanced)
    {
        var header = advanced ? "{ Unique Modifier }\n" : "";
        var item = PriceItem.Parse($"""
            Item Class: Helmets
            Rarity: Unique
            The Devouring Diadem
            Wicker Tiara
            --------
            Energy Shield: 56 (augmented)
            --------
            Item Level: 74
            --------
            +18% to Lightning Resistance (rune)
            --------
            {header}93{(advanced ? "(60-100)" : "")}% increased Energy Shield
            {header}+59 to maximum Life
            {header}Every 3 seconds, Consume a nearby Corpse to Recover 20% of maximum Life
            --------
            The spirit hungers for the flesh.
            --------
            Corrupted
            """)!;

        Assert.Empty(item.Unsearchable);
        Assert.Contains("Corrupted", item.States);
        Assert.Single(item.Filters, filter => filter.Group == "stat:rune");
        var mods = item.Filters.Where(filter => filter.Group == "stat:explicit").ToArray();
        Assert.Equal(new[] { "93% increased Energy Shield", "+59 to maximum Life",
            "Every 3 seconds, Consume a nearby Corpse to Recover 20% of maximum Life" },
            mods.Select(filter => filter.Label));
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
              {"id":"explicit.stat_3764198549","text":"Every 3 seconds, Consume a nearby Corpse to Recover #% of maximum Life"}
            ]}]}
            """);
        using var search = JsonDocument.Parse(PriceItem.Query([mods[2]], stats));
        Assert.Equal("explicit.stat_3764198549", search.RootElement.GetProperty("query").GetProperty("stats")[0]
            .GetProperty("filters")[0].GetProperty("id").GetString());
    }

    [Fact]
    public void ListingRollRangesAreSeparateFromTheAffixText()
    {
        var json = DetailedListing.Replace("""{"tier":"P4"},{"tier":"P8"}""",
            """{"tier":"P4","magnitudes":[{"min":"60","max":"79"}]},{"tier":"P8","magnitudes":[{"min":10,"max":20},{"min":3,"max":3}]}""");
        var details = Assert.Single(TradeMarket.ParseListings(json)).Details;
        var life = Assert.Single(details.Modifiers, modifier => modifier.Text == "+71 to maximum Life");
        Assert.Equal("P4 · 60–79\nP8 · 10–20  /  3",life.RollTooltip);
        Assert.Null(Assert.Single(details.Modifiers, modifier => modifier.Source == "Fractured").RollTooltip);
    }

    [Fact]
    public void PerfectRollRequiresEveryVariableValueInTheAffixToBeAtItsMaximum()
    {
        var item = PriceItem.Parse("""
            Item Class: Body Armours
            Rarity: Rare
            Blight Suit
            Scoundrel Jacket
            --------
            Item Level: 47
            --------
            { Prefix Modifier "Life" (Tier: 4) }
            +79(60-79) to maximum Life
            { Prefix Modifier "Hybrid" (Tier: 3) }
            +30(20-30) to maximum Energy Shield
            +24(20-30) to Stun Threshold
            { Suffix Modifier "Fire Resistance" }
            +25% to Fire Resistance
            { Suffix Modifier "Cold Resistance" }
            +25(25-25)% to Cold Resistance
            """)!;
        var perfect = Assert.Single(item.Filters, filter => filter.Perfect);
        Assert.True(perfect.Default);
        Assert.Equal("+79 to maximum Life",perfect.Label);
        Assert.Equal(new PriceRange(79),perfect.Value);
        Assert.DoesNotContain(item.Filters,filter => filter.Label.Contains("maximum Energy Shield") && filter.Default);
        Assert.DoesNotContain(item.Filters,filter => filter.Label.Contains("Fire Resistance") && filter.Default);
        Assert.DoesNotContain(item.Filters,filter => filter.Label.Contains("Cold Resistance") && filter.Default);
    }

    [Theory]
    [InlineData(1, "Embroidered Gloves of the Philosopher", "Magic")]
    [InlineData(2, "Embroidered Gloves", "Rare")]
    [InlineData(3, "Ringmail Gauntlets", "Unique")]
    [InlineData(2, "Runeforged Scoundrel Jacket", "Runeforged")]
    public void ListingArtworkAndBannerFollowTradeData(int frame, string basis, string banner)
    {
        var price = Assert.Single(TradeMarket.ParseListings($$$"""
            {"result":[{"listing":{"price":{"amount":1,"currency":"exalted"},"account":{"name":"Seller"}},
            "item":{"typeLine":"{{{basis}}}","frameType":{{{frame}}},"ilvl":50,
            "icon":"https://web.poecdn.com/gen/image/example/BodyDexInt07.png"}}]}
            """));
        Assert.Equal("Exalted Orb",price.CurrencyName);
        Assert.Equal("Seller",price.Seller);
        Assert.Equal(banner,PriceListingCard.BannerTreatment(price));
        if (banner == "Runeforged") Assert.Equal("Rare",new PriceListingCard(price).RarityTreatment);
        Assert.True(ItemIconService.IsGameIcon(new Uri(price.Icon!)));
        Assert.False(ItemIconService.IsGameIcon(new Uri("https://example.com/gen/image/Item.png")));
    }

    [Fact]
    public void LeagueDefaultFollowsTheSeasonAcrossResets()
    {
        Assert.Equal("New season", TradeMarket.DefaultLeague(["Standard", "Hardcore", "Hardcore New season", "New season"]));
        Assert.Equal("Next season", TradeMarket.DefaultLeague(["Standard", "Next season", "Hardcore"]));
        Assert.Equal("Main season", TradeMarket.DefaultLeague(["Bonus event", "Main season", "Hardcore Main season", "Standard"]));
        Assert.Equal("Spring", TradeMarket.DefaultLeague(["Early Access", "HC Early Access", "HC Spring", "Spring"]));
        Assert.Equal("Early Access", TradeMarket.DefaultLeague(["Standard", "HC Early Access", "Early Access"]));
        Assert.Equal("Standard", TradeMarket.DefaultLeague(["Hardcore", "Standard"]));
        Assert.Null(TradeMarket.DefaultLeague([]));
        var migrated = JsonSerializer.Deserialize<Poe2BuildSync.Models.AppSettings>("""{"PriceCheckLeague":"Standard"}""");
        Assert.Equal("", migrated!.PriceCheckLeagueOverride);
    }

    private const string Ring = """
        Item Class: Rings
        Rarity: Rare
        Brood Grip
        Topaz Ring
        --------
        Item Level: 79
        --------
        { Implicit Modifier — Elemental, Lightning, Resistance }
        +22(20-30)% to Lightning Resistance
        --------
        { Suffix Modifier "of Legerdemain" (Tier: 1) — Caster, Speed }
        20(19-20)% increased Cast Speed
        { Prefix Modifier "Arcing" (Tier: 4) — Lightning, Attack }
        Adds 2(1-2) to 36(33-40) Lightning damage to Attacks
        """;

    [Fact]
    public void QueryUsesCopiedRollsAndPreservesStatSources()
    {
        var item = PriceItem.Parse(Ring)!;
        Assert.Contains(item.Filters, filter => filter.Label == "Adds 2 to 36 Lightning damage to Attacks");
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[
              {"id":"implicit","entries":[{"id":"implicit.light","text":"+#% to Lightning Resistance"}]},
              {"id":"explicit","entries":[{"id":"explicit.cast","text":"#% increased Cast Speed"},
                {"id":"explicit.attack","text":"Adds # to # Lightning Damage to Attacks"}]}
            ]}
            """);
        using var search = JsonDocument.Parse(PriceItem.Query(item.Filters.Where(f => f.Default || f.Group.StartsWith("stat:")), stats));
        var query = search.RootElement.GetProperty("query");
        Assert.Equal("Topaz Ring", query.GetProperty("type").GetString());
        var modifiers = query.GetProperty("stats")[0].GetProperty("filters");
        Assert.Equal("implicit.light", modifiers[0].GetProperty("id").GetString());
        Assert.Equal(22, modifiers[0].GetProperty("value").GetProperty("min").GetInt32());
        Assert.Equal(20, modifiers[1].GetProperty("value").GetProperty("min").GetInt32());
        Assert.False(modifiers[2].TryGetProperty("value",out _));
        Assert.Throws<NotSupportedException>(() => PriceItem.Query(item.Filters, new Dictionary<string,TradeStat[]>()));
        var link = new Uri(PriceItem.CraftOfExileUrl(Ring));
        Assert.Equal("beta.craftofexile.com", link.Host);
        Assert.Equal("?game=poe2&eimport=" + Ring, Uri.UnescapeDataString(link.Query));
    }

    [Fact]
    public void MagicDaggerDefaultsToItsTradeClassWhenTheClipboardHasNoSeparateBase()
    {
        var item = PriceItem.Parse("""
            Item Class: Daggers
            Rarity: Magic
            Reaver's Cinquedea of the Arid
            --------
            Critical Hit Chance: 15.00%
            Attacks per Second: 1.75
            --------
            Item Level: 73
            --------
            { Prefix Modifier }
            30(25-34)% increased Physical Damage
            """)!;
        var selected = Assert.Single(item.Filters, filter => filter.Default);
        Assert.Equal("category", selected.Field);
        using var search = JsonDocument.Parse(PriceItem.Query([selected], new Dictionary<string, TradeStat[]>()));
        Assert.Equal("weapon.dagger", search.RootElement.GetProperty("query").GetProperty("filters")
            .GetProperty("type_filters").GetProperty("filters").GetProperty("category").GetProperty("option").GetString());
        var ring = PriceItem.Parse(Ring)!;
        Assert.Contains(ring.Filters, filter => filter.Field == "type" && filter.Default);
        Assert.Contains(ring.Filters, filter => filter.Field == "category" && !filter.Default);
    }

    [Theory]
    [InlineData(true, 10)]
    [InlineData(false, 1)]
    public void DeliriumTabletCombinesTheEncounterAndRemainingUses(bool advanced, int remaining)
    {
        var implicitHeader = advanced ? "{ Implicit Modifier }\n" : "";
        var suffix = advanced ? "" : " (implicit)";
        var item = PriceItem.Parse($$"""
            Item Class: Tablets
            Rarity: Magic
            Brimming Delirium Tablet of the Cartographer
            --------
            Item Level: 73
            --------
            {{implicitHeader}}Adds a Mirror of Delirium to a Map{{suffix}}
            {{remaining}} {{(remaining == 1 ? "use" : "uses")}} remaining{{suffix}}
            --------
            { Prefix Modifier }
            Map has 26(25-30)% increased number of Rare Monsters
            { Suffix Modifier }
            40(35-40)% increased Quantity of Waystones found in Map
            --------
            Can be used in a personal Map Device to add modifiers to a Map.
            """)!;
        var encounter = Assert.Single(item.Filters, filter => filter.Group == "stat:implicit");
        Assert.Equal(new PriceRange(remaining), encounter.Value);
        Assert.Equal("Delirium Tablet", item.BaseType);
        Assert.Contains(item.Filters, filter => filter.Field == "type" && filter.Default);
        Assert.DoesNotContain(item.Filters, filter => filter.Label.StartsWith("Can be used") || filter.Group == "pseudo");
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"implicit","entries":[
                {"id":"implicit.stat_3879011313","text":"Adds a Mirror of Delirium to a Map \n# use remaining"}
            ]},{"id":"explicit","entries":[
                {"id":"explicit.stat_3793155082","text":"Map has #% increased number of Rare Monsters"},
                {"id":"explicit.stat_2777224821","text":"#% increased Quantity of Waystones found in Map"}
            ]}]}
            """);
        using var search = JsonDocument.Parse(PriceItem.Query(item.Filters.Where(f =>
            f.Default || f.Field == "category" || f.Group.StartsWith("stat:")), stats));
        var query = search.RootElement.GetProperty("query");
        Assert.Equal("Delirium Tablet", query.GetProperty("type").GetString());
        Assert.Equal("map.tablet", query.GetProperty("filters").GetProperty("type_filters").GetProperty("filters")
            .GetProperty("category").GetProperty("option").GetString());
        var modifiers = query.GetProperty("stats")[0].GetProperty("filters");
        Assert.Equal(new[] { ("implicit.stat_3879011313", remaining), ("explicit.stat_3793155082", 26), ("explicit.stat_2777224821", 40) },
            modifiers.EnumerateArray().Select(filter => (filter.GetProperty("id").GetString()!,
                filter.GetProperty("value").GetProperty("min").GetInt32())));
    }

    [Fact]
    public void ExquisiteVestUsesTheVerifiedSpiritStatWhenTheCatalogHasTwoMatches()
    {
        const string vest = """
            Item Class: Body Armours
            Rarity: Rare
            Doom Ward
            Exquisite Vest
            --------
            Evasion Rating: 459 (augmented)
            --------
            Item Level: 72
            --------
            { Prefix Modifier "Duchess'" (Tier: 3) }
            +52(51-53) to Spirit
            """;
        const string otherId = "explicit.stat_2704225257";
        const string expectedId = "explicit.stat_3981240776";
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
              {"id":"explicit.stat_2704225257","text":"# to Spirit"},
              {"id":"explicit.stat_3981240776","text":"# to Spirit"}
            ]}]}
            """);
        var spirit = Assert.Single(PriceItem.Parse(vest)!.Filters, f => f.Field == "# to spirit");
        AssertTradeIdAndMinimum(spirit);
        var amulet = vest.Replace("Body Armours", "Amulets").Replace("Exquisite Vest", "Amber Amulet")
            .Replace("+52(51-53)", "+48(47-50)");
        AssertTradeIdAndMinimum(Assert.Single(PriceItem.Parse(amulet)!.Filters, f => f.Field == "# to spirit"));
        var sceptre = vest.Replace("Body Armours", "Sceptres").Replace("Exquisite Vest", "Rattling Sceptre");
        var unknown = Assert.Single(PriceItem.Parse(sceptre)!.Filters, f => f.Field == "# to spirit");
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([unknown], stats));
        stats["explicit:# to spirit"] = [new(otherId, "# to Spirit")];
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([spirit], stats));

        void AssertTradeIdAndMinimum(PriceFilter filter)
        {
            using var search = JsonDocument.Parse(PriceItem.Query([filter], stats));
            var stat = search.RootElement.GetProperty("query").GetProperty("stats")[0].GetProperty("filters")[0];
            Assert.Equal(expectedId, stat.GetProperty("id").GetString());
            Assert.Equal(Assert.IsType<PriceRange>(filter.Value).Min, stat.GetProperty("value").GetProperty("min").GetDecimal());
        }
    }

    [Theory]
    [InlineData("Staves", "Screamcatcher", "Roaring Staff", "explicit.stat_2886964002")]
    [InlineData("Foci", "Spell Focus", "Twig Focus", "explicit.stat_3217704906")]
    [InlineData("Wands", "Spell Wand", "Bone Wand", "explicit.stat_586295982")]
    public void TradeCatalogResolvesMoreSpellDamageByVerifiedItemClass(string itemClass, string name, string basis, string id)
    {
        var raw = $"Item Class: {itemClass}\nRarity: Unique\n{name}\n{basis}\n--------\nItem Level: 80\n--------\n{{ Unique Modifier }}\n86% more Spell Damage";
        var modifier = Assert.Single(PriceItem.Parse(raw)!.Filters, f => f.Group == "stat:explicit");
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_586295982","text":"#% more Spell Damage"},
                {"id":"explicit.stat_3217704906","text":"#% more Spell Damage"},
                {"id":"explicit.stat_2886964002","text":"#% more Spell Damage"}
            ]}]}
            """);
        Assert.Contains(id, PriceItem.Query([modifier], stats));
        stats["explicit:#% more spell damage"] = [..stats["explicit:#% more spell damage"],
            new("explicit.stat_unverified", "#% more Spell Damage")];
        Assert.Throws<NotSupportedException>(() => PriceItem.Query([modifier], stats));
    }

    [Fact]
    public void MatchingTradeTemplatesKeepsLiteralNumbers()
    {
        var stats = TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_720908147","text":"#% increased Attack Speed per 20 Dexterity"},
                {"id":"explicit.stat_2241560081","text":"#% increased Attack Speed per 25 Dexterity"}
            ]}]}
            """);
        const string shape = "#% increased attack speed per # dexterity";
        Assert.Equal("explicit.stat_2241560081", VerifiedTradeStats.Resolve(stats, "explicit", shape, PriceStatScope.Unknown,
            "armour.chest", "3% increased Attack Speed per 25 Dexterity"));
        Assert.Null(VerifiedTradeStats.Resolve(stats, "explicit", shape, PriceStatScope.Unknown,
            "armour.chest", "3% increased Attack Speed per 30 Dexterity"));
    }

    [Fact]
    public void RuneforgedArmourOffersSidekickStyleFilters()
    {
        const string jacket = """
            Item Class: Body Armours
            Rarity: Rare
            Blight Suit
            Runeforged Scoundrel Jacket
            --------
            Evasion Rating: 406 (augmented)
            Energy Shield: 129 (augmented)
            Runic Ward: 102 (augmented)
            --------
            Requires: Level 45, 41 Dex, 41 Int
            --------
            Item Level: 47
            --------
            { Prefix Modifier }
            +71(60-79) to maximum Life
            { Suffix Modifier }
            +15(11-15)% to Lightning Resistance
            { Suffix Modifier }
            +16(16-20)% to Cold Resistance
            --------
            Fractured Item
            """;
        var item = PriceItem.Parse(jacket)!;
        PriceFilter Filter(string field) => Assert.Single(item.Filters, filter => filter.Field == field);
        Assert.Equal("Runeforged Scoundrel Jacket", Filter("type").Value);
        Assert.Equal(new PriceRange(102), Filter("ward").Value);
        Assert.Equal(new PriceRange(Max: 41), Filter("dex").Value);
        Assert.Equal(new PriceRange(0), Filter("quality").Value);
        Assert.Equal(new PriceOption("true"), Filter("fractured_item").Value);
        Assert.Equal(new PriceOption("false"), Filter("corrupted").Value);
        Assert.Equal(new PriceRange(31), Filter("pseudo.pseudo_total_elemental_resistance").Value);
        Assert.Equal(new PriceRange(71), Filter("pseudo.pseudo_total_life").Value);
        using var search = JsonDocument.Parse(PriceItem.Query(
            [Filter("type"), Filter("ward") with { Value = new PriceRange(90,110) }, Filter("dex"),
             Filter("pseudo.pseudo_total_elemental_resistance"), Filter("corrupted")],
            new Dictionary<string,TradeStat[]>(), "securable", "divine"));
        var query = search.RootElement.GetProperty("query");
        var groups = query.GetProperty("filters");
        Assert.Equal(90,groups.GetProperty("equipment_filters").GetProperty("filters").GetProperty("ward").GetProperty("min").GetInt32());
        Assert.Equal(110,groups.GetProperty("equipment_filters").GetProperty("filters").GetProperty("ward").GetProperty("max").GetInt32());
        Assert.Equal(41,groups.GetProperty("req_filters").GetProperty("filters").GetProperty("dex").GetProperty("max").GetInt32());
        Assert.Equal("false",groups.GetProperty("misc_filters").GetProperty("filters").GetProperty("corrupted").GetProperty("option").GetString());
        Assert.Equal("divine",groups.GetProperty("trade_filters").GetProperty("filters").GetProperty("price").GetProperty("option").GetString());
        Assert.Equal("securable",query.GetProperty("status").GetProperty("option").GetString());
        Assert.Equal("pseudo.pseudo_total_elemental_resistance",query.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("id").GetString());
    }

    [Fact]
    public void ExactModifiersDistinguishPriceCheckFromAnalysis()
    {
        var shortcuts = new ItemAnalysisHotkey.ShortcutState();
        var actions = new List<OverlayAction>();
        bool Run(OverlayAction action) { actions.Add(action); return true; }
        Assert.False(shortcuts.Handle(0xA2,false,Run));
        Assert.True(shortcuts.Handle('D',false,Run));
        Assert.True(shortcuts.Handle('D',false,Run));
        Assert.True(shortcuts.Handle('D',true,Run));
        Assert.False(shortcuts.Handle(0xA0,false,Run));
        Assert.True(shortcuts.Handle('D',false,Run));
        Assert.True(shortcuts.Handle('D',true,Run));
        Assert.True(shortcuts.Handle('E',false,Run));
        Assert.Equal(new[] { OverlayAction.PriceCheck, OverlayAction.Analyze, OverlayAction.CraftOfExile },actions);
        Assert.False(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>
            { [OverlayAction.PriceCheck] = "Shift+Ctrl+D" },out _,out var error));
        Assert.Contains("Two actions", error);
        Assert.True(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>
            { [OverlayAction.PriceCheck] = "Alt+P" },out var custom,out _));
        shortcuts.Bindings = custom;
        shortcuts.Handle(0xA2,true,Run);
        shortcuts.Handle(0xA0,true,Run);
        shortcuts.Handle(0xA4,false,Run);
        Assert.True(shortcuts.Handle('P',false,Run));
        Assert.Equal(OverlayAction.PriceCheck,actions[^1]);
    }
}
