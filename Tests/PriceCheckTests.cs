using System.Text.Json;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public class PriceCheckTests
{
    private const string ScopeStats = """
        {"result":[{"id":"explicit","entries":[
          {"id":"explicit.stat_210067635","text":"#% increased Attack Speed (Local)"},
          {"id":"explicit.stat_681332047","text":"#% increased Attack Speed"},
          {"id":"explicit.stat_691932474","text":"# to Accuracy Rating (Local)"},
          {"id":"explicit.stat_803737631","text":"# to Accuracy Rating"},
          {"id":"explicit.local_es","text":"# to maximum Energy Shield (Local)"},
          {"id":"explicit.global_es","text":"# to maximum Energy Shield"}
        ]}]}
        """;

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
