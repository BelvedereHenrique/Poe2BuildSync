using System.IO;
using System.Text.Json;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class OddsTests
{
    private readonly BootCatalog _catalog = new();
    private const string BaseId = "FourBootsInt6Endgame";
    private Affix[] Pool => _catalog.Mods.Values.Where(a => a.Natural && a.Level <= 82 && a.Tags.Contains("int_armour")).ToArray();

    // Synthetic file in the published layout. Every tier weighs 1000 except chaos resistance at 250.
    private string Fixture()
    {
        var mods = new List<object>();
        var tiers = new Dictionary<string, object>();
        int id = 1;
        foreach (var family in _catalog.Mods.Values.Where(a => a.Natural && a.Tags.Contains("int_armour")).GroupBy(a => a.Family))
        {
            var key = (id++).ToString();
            mods.Add(new { id_modifier = key, modgroups = JsonSerializer.Serialize(family.First().Groups), affix = family.First().Side,
                id_mgroup = "1", name_modifier = family.First().Text.Replace(" · ", ", ") });
            tiers[key] = new Dictionary<string, object> { ["41"] = family.Select(a => new
                { ilvl = a.Level.ToString(), weighting = family.Key == "ChaosResistance" ? "250" : "1000" }).ToArray() };
        }
        return "poecd=" + JsonSerializer.Serialize(new
        {
            bases = new { seq = new[] { new { id_base = "41", name_base = "Boots (INT)" } } },
            modifiers = new { seq = mods }, tiers
        });
    }

    private RollWeights Weights() => RollWeights.Parse(Fixture(), _catalog, DateTimeOffset.UnixEpoch);

    private CraftProject Project(string rarity, string[] mods, params string[] targets)
    {
        var rows = mods.Select(id =>
        {
            var mod = _catalog.Mods[id];
            var source = mod.Side == "prefix" ? "Prefix" : "Suffix";
            return new Evidence(source, mod.Text, $"{{ {source} Modifier (Tier: {mod.Tier}) }}", id);
        }).ToArray();
        var item = new Inspection("synthetic", rarity, "Sekhema Sandals", 82, [], [], [], rows);
        return new(Guid.NewGuid(), Guid.Empty, "Craft", new(_catalog.Version, BaseId, 82, targets))
        {
            Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, BaseId, item)) { AllowOmens = true }
        };
    }

    private static CraftProject With(CraftProject p, Func<CraftDetails, CraftDetails> change) =>
        p with { Details = change(p.Details) };

    private OddsModel Model(string[] targets, CraftMethod[] methods, bool merge = true, double? restart = null) =>
        new(Pool, _catalog.Mods, targets, methods, Weights().ByTag["int_armour"], _ => 1, restart, merge);

    private ulong State(OddsModel model, string rarity, params string[] mods) =>
        model.Encode(rarity, mods.Select(id => _catalog.Mods[id.TrimEnd('!')] with { Fractured = id.EndsWith('!') }), new HashSet<string>());

    [Fact]
    public void WeightsMatchEveryNaturalTierAndSeparateFamiliesThatShareAGroup()
    {
        var weights = Weights().ByTag["int_armour"];
        Assert.Equal(_catalog.Mods.Values.Count(a => a.Natural && a.Tags.Contains("int_armour")), weights.Count);
        Assert.Equal(250, weights["ChaosResist4"]);
        Assert.Equal(1000, weights["ReducedChillDuration1"]);
        Assert.Throws<InvalidDataException>(() => RollWeights.Parse("poecd={\"bases\":{\"seq\":[]},\"modifiers\":{\"seq\":[]},\"tiers\":{}}",
            _catalog, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void ImportedWeightsRequireWordingAndFreshCatalogIdentity()
    {
        var now = DateTimeOffset.UtcNow;
        var source = Fixture();
        var parsed = RollWeights.Parse(source, _catalog, now);
        Assert.True(parsed.Usable(_catalog));
        Assert.False((parsed with { CatalogKey = "other" }).Usable(_catalog));
        Assert.False((parsed with { SourceHash = null }).Usable(_catalog));
        Assert.False((parsed with { Fetched = now.AddDays(-8) }).Usable(_catalog));
        var wrong = source.Replace("increased Movement Speed","maximum Life");
        Assert.NotEqual(source, wrong);
        Assert.DoesNotContain("MovementVelocity5", RollWeights.Parse(wrong,_catalog,now).ByTag["int_armour"].Keys);
    }

    [Fact]
    public void MissingOrStalePricesCannotTurnBudgetIntoUnlimitedAdvice()
    {
        var p = With(Project("Magic",["MovementVelocity5"],"IncreasedLife7"), d =>
            d with { Lab = new("League",1,"Exalted Orb","Exalted Orb") });
        var planner = new RoutePlanner(_catalog);
        foreach (var price in new ExchangeHour?[]{null,new(ExchangeHour.LastHour-3600,new())})
        {
            var report = planner.Odds(p,Weights(),price,1)!;
            Assert.Empty(report.Strategies);
            Assert.Equal(1,report.Budget);
            Assert.Contains(report.Notes,n=>n.Contains("paused"));
        }
    }

    [Fact]
    public void SingleDrawChanceIsTheTargetShareOfTheLegalPool()
    {
        var model = Model(["IncreasedLife9"], [BootActions.Exalt, BootActions.Prefix]);
        var start = State(model, "Rare", "ColdResist8");
        var moves = model.Moves(start).ToDictionary(m => m.Action);
        double Hit(CraftMethod m) => moves[m].Branches.Where(b => model.Targets(b.State) == 1).Sum(b => b.Chance!.Value);
        var prefixes = Pool.Count(a => a.Side == "prefix");
        var suffixes = Pool.Where(a => a.Side == "suffix" && !a.Groups.Contains("ColdResistance"))
            .Sum(a => a.Family == "ChaosResistance" ? 250 : 1000);
        Assert.Equal(1.0 / prefixes, Hit(BootActions.Prefix), 12);
        Assert.Equal(1000.0 / (prefixes * 1000 + suffixes), Hit(BootActions.Exalt), 12);
        Assert.All(moves.Values, m => Assert.Equal(1, m.Branches.Sum(b => b.Chance!.Value), 12));
    }

    // Two fractured prefixes leave one open slot. A miss fills it and the only removable prefix is that miss,
    // so each failed Exalt costs one Annul. With hit chance p the expected spend is 2/p − 1.
    [Fact]
    public void RetryLoopMatchesItsClosedFormAndSeededTrials()
    {
        var sinistral = BootActions.All.Single(m => m.Currency == "Orb of Annulment" && m.Omen == "Omen of Sinistral Annulment");
        var model = Model(["IncreasedLife9"], [BootActions.Prefix, sinistral]);
        var start = State(model, "Rare", "IncreasedMana9!", "LocalIncreasedEnergyShield7!", "ColdResist8", "FireResist8", "LightningResist8");
        var open = Pool.Count(a => a.Side == "prefix" && a.Family is not ("IncreasedMana" or "LocalEnergyShield"));
        var graph = CraftGraph<ulong, CraftMethod>.Explore(model, start);
        var (value, choice, converged) = graph.Optimize((_, e) => e.Cost);
        Assert.True(converged);
        Assert.Equal(2.0 * open - 1, value[0]!.Value, 6);
        Assert.Equal(value[0]!.Value, graph.Evaluate(choice, (_, e) => e.Cost!.Value)!.Value, 6);
        var (totals, unfinished) = graph.Simulate(choice, (_, _) => 1, 20000, 3);
        Assert.Equal(0, unfinished);
        Assert.InRange(totals.Average(), value[0]!.Value * .97, value[0]!.Value * 1.03);
    }

    [Fact]
    public void MergingSymmetricGroupsLeavesTheOptimumUnchanged()
    {
        var methods = new[] { BootActions.Transmute, BootActions.Augment, BootActions.Regal, BootActions.Exalt, BootActions.Annul };
        string[] targets = ["IncreasedLife9", "ColdResist8"];
        double Solve(bool merge, out int states)
        {
            var model = Model(targets, methods, merge);
            var graph = CraftGraph<ulong, CraftMethod>.Explore(model, State(model, "Rare", "MovementVelocity4", "FireResist8"));
            states = graph.Count;
            var (value, _, converged) = graph.Optimize((_, e) => e.Cost);
            Assert.True(converged);
            return value[0]!.Value;
        }
        var merged = Solve(true, out var few);
        var exact = Solve(false, out var many);
        Assert.True(few < many / 2, $"{few} merged states against {many}");
        Assert.Equal(exact, merged, 4);
    }

    [Fact]
    public void LegalOutcomesAgreeWithThePlannerOnRandomItems()
    {
        var planner = new RoutePlanner(_catalog);
        string[] targets = ["MovementVelocity5", "IncreasedLife9", "ColdResist8"];
        var p = With(Project("Normal", [], targets), d => d with { AllowRemoval = true, AllowTiered = true, AllowBatch = true });
        var rng = new Random(11);
        int compared = 0;
        for (int i = 0; i < 300; i++)
        {
            var rarity = i % 4 == 0 ? "Magic" : "Rare";
            var mods = new List<Affix>();
            foreach (var side in new[] { "prefix", "suffix" })
            {
                int count = rng.Next(0, rarity == "Magic" ? 2 : 4);
                foreach (var a in Pool.Where(a => a.Side == side).OrderBy(_ => rng.Next()))
                    if (mods.Count(m => m.Side == side) < count && !mods.Any(m => m.Groups.Intersect(a.Groups).Any()))
                        mods.Add(a);
            }
            if (mods.Count == 0) continue;
            foreach (var (label, (expected, actual)) in planner.OddsProbe(p, rarity, mods.Select(a => a.Id).ToArray()))
            {
                Assert.True(expected == null ? actual == null : actual != null && expected.SequenceEqual(actual),
                    $"{label} on {rarity} [{string.Join(",", mods.Select(a => a.Id))}]");
                if (expected != null) compared++;
            }
        }
        Assert.True(compared > 2000, $"Only {compared} comparisons.");
    }

    [Fact]
    public void StrategiesAdaptToLocksPricesAndGuaranteedUpgrades()
    {
        var planner = new RoutePlanner(_catalog);
        Assert.Null(planner.Odds(Project("Magic", ["MovementVelocity5"], "IncreasedLife7"), null, null, null));
        var sure = planner.Odds(Project("Magic", ["MovementVelocity5"], "IncreasedLife7"), Weights(), null, null)!;
        var only = Assert.Single(sure.Strategies);
        Assert.Equal("Greater Essence of the Body", only.Next.Currency);
        Assert.Equal(1, only.Actions, 9);
        Assert.Equal(1, only.Hit, 9);
        Assert.False(sure.Priced);
        // Enhancement grants this base's energy shield roll and nothing else, so it is certain too.
        var shield = planner.Odds(Project("Magic", ["MovementVelocity5"], "LocalIncreasedEnergyShieldPercent5"), Weights(), null, null)!;
        Assert.Equal("Greater Essence of Enhancement", Assert.Single(shield.Strategies).Next.Currency);
        Assert.Equal(1, shield.Strategies[0].Hit, 9);

        var p = With(Project("Rare", ["ColdResist8", "MovementVelocity4"], "ColdResist8", "IncreasedLife9"),
            d => d with { AllowRemoval = true });
        var open = planner.Odds(p, Weights(), null, null)!;
        var safest = open.Strategies.Single(s => s.Name.Contains("Safest"));
        var fastest = open.Strategies.Single(s => s.Name.Contains("Fastest"));
        Assert.Equal(0, safest.Loss);
        Assert.Equal("prefix", safest.Next.Side);
        Assert.True(safest.Actions >= fastest.Actions - 1e-6);
        Assert.False(safest.Restarts);
        Assert.Contains(open.Notes, n => n.Contains("base price"));

        // Without removal two misses fill the prefixes for good, so no strategy is certain to finish.
        var stuck = planner.Odds(With(p, d => d with { AllowRemoval = false }), Weights(), null, null)!;
        Assert.Empty(stuck.Strategies);
        Assert.Contains(stuck.Notes, n => n.Contains("no strategy finishes"));
        var restart = planner.Odds(With(p, d => d with { AllowRemoval = false, Lab = d.Lab with { BaseCost = 1 } }), Weights(), null, null)!;
        Assert.Contains(restart.Strategies, s => s.Restarts);
        Assert.DoesNotContain(restart.Strategies, s => s.Name.Contains("Safest"));
    }

    [Fact]
    public void CheapestStrategyFollowsPricesAndSkipsUnpricedOrOverBudgetMethods()
    {
        var planner = new RoutePlanner(_catalog);
        ExchangeHour Prices(long omen) => new(ExchangeHour.LastHour, new()
        {
            ["League"] = [new("Omen of Sinistral Exaltation", "Exalted Orb", 10, 10 * omen), new("Orb of Annulment", "Exalted Orb", 10, 30),
                new("Omen of Sinistral Annulment", "Exalted Orb", 10, 20)]
        });
        var p = With(Project("Rare", ["ColdResist8"], "IncreasedLife9"), d => d with
            { AllowRemoval = true, Lab = new("League", null, "Exalted Orb", "Exalted Orb") });
        var cheapOmen = planner.Odds(p, Weights(), Prices(1), null)!;
        Assert.True(cheapOmen.Priced);
        var cheapest = cheapOmen.Strategies.Single(s => s.Name.Contains("Cheapest"));
        Assert.Equal(BootActions.Prefix, cheapest.Next);
        Assert.Contains(cheapOmen.Notes, n => n.StartsWith("No current price") && n.Contains("Chaos Orb"));
        var dearOmen = planner.Odds(p, Weights(), Prices(500), null)!;
        Assert.Equal(BootActions.Exalt, dearOmen.Strategies.Single(s => s.Name.Contains("Cheapest")).Next);
        Assert.True(dearOmen.Strategies.Single(s => s.Name.Contains("Cheapest")).Cost < 500);
        var capped = planner.Odds(p, Weights(), Prices(500), 100)!;
        Assert.Contains(capped.Notes, n => n.StartsWith("Costs more than your budget") && n.Contains("Sinistral Exaltation"));
        Assert.NotNull(capped.Strategies.Single(s => s.Name.Contains("Cheapest")).WithinBudget);
    }

    [Fact]
    public void BudgetLeadsWithTheBestChanceToFinishAndDropsWhatItCannotAfford()
    {
        var planner = new RoutePlanner(_catalog);
        var prices = new ExchangeHour(ExchangeHour.LastHour, new()
        {
            ["League"] = [new("Omen of Sinistral Exaltation", "Exalted Orb", 10, 40), new("Orb of Annulment", "Exalted Orb", 10, 30),
                new("Omen of Sinistral Annulment", "Exalted Orb", 10, 20)]
        });
        var p = With(Project("Rare", ["ColdResist8", "MovementVelocity4"], "ColdResist8", "IncreasedLife9"), d => d with
            { AllowRemoval = true, Lab = new("League", null, "Exalted Orb", "Exalted Orb") });
        // Each forecast can take long enough to cross the real exchange hour boundary.
        // This fixture represents fresh prices for every call.
        OddsReport Report(decimal? budget) => planner.Odds(p, Weights(), prices with { Hour = ExchangeHour.LastHour }, budget)!;
        var open = Report(null);
        Assert.Null(open.Budget);
        Assert.Contains(open.Strategies, s => s.Name.Contains("Fastest"));
        Assert.True(open.Even > 0 && open.Likely >= open.Even);

        var report = Report(40);
        Assert.Equal(40, report.Budget);
        Assert.DoesNotContain(report.Strategies, s => s.Name.Contains("Fastest"));
        Assert.All(report.Strategies, s => Assert.InRange(s.WithinBudget!.Value, 0, 1));
        var lead = report.Strategies[0];
        Assert.True(lead.WithinBudget > 0);
        Assert.All(report.Strategies, s => Assert.True(lead.WithinBudget >= s.WithinBudget || lead.Budgeted));
        // A richer budget can only help.
        var rich = Report(400);
        Assert.True(rich.Strategies[0].WithinBudget >= lead.WithinBudget - .02);

        var broke = Report(0.5m);
        Assert.Empty(broke.Strategies);
        Assert.Contains(broke.Notes, n => n.StartsWith("Nothing affordable"));
    }

    [Fact]
    public void ScarletHideReplacesAChosenModifierOnTheSameSideAndFracturesTheResult()
    {
        var pool = _catalog.Mods.Values.Where(a => a.Natural && a.Level <= 60 && a.Tags.Contains("int_armour")).ToArray();
        var weights = pool.ToDictionary(a => a.Id, _ => 1000);
        var model = new OddsModel(pool, _catalog.Mods, ["MovementVelocity4"], [], weights, _ => 1, null,
            extras: new(60, _ => 1, [OddsModel.ScarletHide], false, [], false, false));
        var moves = model.Moves(State(model, "Rare", "IncreasedLife5", "ColdResist6")).ToArray();
        // Mark the prefix, the suffix, or both before one reforge.
        Assert.Equal(3, moves.Length);
        Assert.All(moves, m => Assert.Equal("Scarlet Hide", m.Action.Currency));
        Assert.Contains(" and ", moves.Single(m => m.Action.Side == null).Action.Mark);
        Assert.Equal(2, moves.Single(m => m.Action.Side == null).Cost);
        var prefix = moves.Single(m => m.Action.Side == "prefix");
        Assert.Contains("Life", prefix.Action.Mark);
        Assert.Equal(1.0 / pool.Count(a => a.Side == "prefix"), prefix.Branches.Where(b => model.Targets(b.State) == 1).Sum(b => b.Chance!.Value), 12);
        Assert.Equal(1, prefix.Branches.Sum(b => b.Chance!.Value), 12);
        Assert.All(moves.Single(m => m.Action.Side == "suffix").Branches, b => Assert.Equal(0, model.Targets(b.State)));
        // The result is fractured, so the item cannot be marked again.
        Assert.All(moves.SelectMany(m => m.Branches), b => Assert.Empty(model.Moves(b.State)));
        // A target is never offered as the modifier to mark.
        Assert.Single(model.Moves(State(model, "Rare", "MovementVelocity4", "IncreasedLife5")));

        var planner = new RoutePlanner(_catalog);
        Assert.Contains(planner.Odds(Project("Rare", ["ColdResist8"], "IncreasedLife9"), Weights(), null, null)!.Notes,
            n => n.Contains("Bloodvials") && n.Contains("item level 64 or lower only"));
        var low = _catalog.Bases.Where(b => b.Tags[0] == "int_armour" && b.Drop <= 60).OrderByDescending(b => b.Drop).First();
        var rows = new[] { "IncreasedLife5", "ColdResist6" }.Select(id =>
        {
            var mod = _catalog.Mods[id];
            var source = mod.Side == "prefix" ? "Prefix" : "Suffix";
            return new Evidence(source, mod.Text, $"{{ {source} Modifier (Tier: {mod.Tier}) }}", id);
        }).ToArray();
        var item = new Inspection("synthetic", "Rare", low.Name, 60, [], [], [], rows);
        var young = new CraftProject(Guid.NewGuid(), Guid.Empty, "Craft", new(_catalog.Version, low.Id, 60, ["MovementVelocity4"]))
            { Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, low.Id, item)) };
        var forged = planner.Odds(young, Weights(), null, null)!;
        Assert.Contains(forged.Notes, n => n.StartsWith("Forgemark, fracturing and desecration follow community guides"));
        Assert.DoesNotContain(forged.Notes, n => n.Contains("item level 64 or lower only"));
    }
    private OddsModel Extra(string[] targets, CraftMethod[] methods, OddsExtras extras, int level = 82, bool merge = true)
    {
        var pool = _catalog.Mods.Values.Where(a => a.Natural && a.Level <= level && a.Tags.Contains("int_armour")).ToArray();
        return new(pool, _catalog.Mods, targets, methods, pool.ToDictionary(a => a.Id, _ => 1000), _ => 1, null, merge, extras);
    }

    [Fact]
    public void FracturingOrbLocksOneOfFourRandomModifiersAndGreaterForgemarksObeyTheirFloor()
    {
        var model = Extra(["IncreasedLife9"], [BootActions.Annul],
            new(82, _ => 1, [], true, [], false, false));
        Assert.DoesNotContain(model.Moves(State(model, "Rare", "IncreasedLife9", "ColdResist8", "FireResist8")),
            m => m.Action == OddsModel.FracturingOrb);
        var orb = model.Moves(State(model, "Rare", "IncreasedLife9", "IncreasedMana9", "ColdResist8", "FireResist8"))
            .Single(m => m.Action == OddsModel.FracturingOrb);
        Assert.Equal(4, orb.Branches.Length);
        Assert.All(orb.Branches, b => Assert.Equal(.25, b.Chance!.Value, 12));
        // Once something is fractured there is no second fracture, and an Annulment can only hit the other three.
        foreach (var branch in orb.Branches)
        {
            var after = model.Moves(branch.State).ToArray();
            Assert.DoesNotContain(after, m => m.Action == OddsModel.FracturingOrb);
            Assert.Equal(3, after.Single(m => m.Action == BootActions.Annul).Branches.Length);
        }
        // Greater Forgemark: families with a tier at level 35 or higher only roll those tiers.
        var forge = Extra(["MovementVelocity4"], [], new(60, _ => 1, [OddsModel.ScarletHide, OddsModel.IncurableHide], false, [], false, false), 60);
        var start = State(forge, "Rare", "IncreasedLife5", "ColdResist6");
        double Hit(CraftMethod hide) => forge.Moves(start).Single(m => m.Action.Currency == hide.Currency && m.Action.Side == "prefix")
            .Branches.Where(b => forge.Targets(b.State) == 1).Sum(b => b.Chance!.Value);
        var prefixes = _catalog.Mods.Values.Where(a => a.Natural && a.Level <= 60 && a.Tags.Contains("int_armour") && a.Side == "prefix").ToArray();
        Assert.Equal(1.0 / prefixes.Length, Hit(OddsModel.ScarletHide), 12);
        var floored = prefixes.Count(a => a.Level >= 35 || prefixes.Where(o => o.Family == a.Family).All(o => o.Level < 35));
        Assert.Equal(1.0 / floored, Hit(OddsModel.IncurableHide), 12);
        Assert.True(floored < prefixes.Length);
    }

    [Fact]
    public void DesecrationOffersThreeLooksAtTheSidePoolAndStaysOutWhereExclusiveModifiersAppear()
    {
        var bones = new[] { OddsModel.PreservedRib, OddsModel.AncientRib };
        var model = Extra(["IncreasedLife9"], [BootActions.All.Single(m => m.Omen == "Omen of Light")],
            new(82, _ => 1, [], false, bones, true, true));
        // Suffixes are full, so the bone must land on a prefix and needs no omen.
        var full = State(model, "Rare", "ColdResist8", "FireResist8", "LightningResist8");
        var moves = model.Moves(full).ToArray();
        Assert.All(moves, m => Assert.Equal("prefix", m.Action.Side));
        Assert.All(moves, m => Assert.Null(m.Action.Omen));
        var prefixes = Pool.Count(a => a.Side == "prefix");
        double Hit(Move<ulong, CraftMethod> m) => m.Branches.Where(b => model.Targets(b.State) == 1).Sum(b => b.Chance!.Value);
        var plain = moves.Single(m => m.Action.Currency == "Preserved Rib" && !m.Action.Hint!.Contains("reroll"));
        Assert.Equal(1 - Math.Pow(1 - 1.0 / prefixes, 3), Hit(plain), 12);
        Assert.Equal(1, plain.Branches.Sum(b => b.Chance!.Value), 12);
        Assert.Equal(1, plain.Cost);
        double combined = Hit(plain);
        foreach (var b in plain.Branches)
        {
            var echo = model.Moves(b.State).SingleOrDefault(m => m.Action == OddsModel.Echo);
            if (model.Targets(b.State) == 1) { Assert.Null(echo); continue; }
            Assert.NotNull(echo);
            Assert.Equal(1, echo.Cost);
            combined += b.Chance!.Value * Hit(echo);
            foreach (var second in echo.Branches)
                Assert.DoesNotContain(model.Moves(second.State), m => m.Action == OddsModel.Echo);
        }
        Assert.Equal(1 - Math.Pow(1 - 1.0 / prefixes, 6), combined, 12);
        // The Ancient Rib only offers modifiers of level 40 or higher, which helps a top tier.
        Assert.True(Hit(moves.Single(m => m.Action.Currency == "Ancient Rib" && !m.Action.Hint!.Contains("reroll"))) > Hit(plain));
        // One desecrated modifier per item. Omen of Light removes exactly that one.
        foreach (var branch in plain.Branches)
        {
            var after = model.Moves(branch.State).ToArray();
            Assert.DoesNotContain(after, m => m.Action.Reveals);
            Assert.Equal(full, Assert.Single(Assert.Single(after, m => m.Action.Omen == "Omen of Light").Branches).State);
        }
        // With both sides open the side needs a Necromancy omen. At item level 82 suffix reveals are left out.
        var open = model.Moves(State(model, "Rare", "ColdResist8")).Where(m => m.Action.Reveals).ToArray();
        Assert.All(open, m => Assert.Equal(("prefix", "Omen of Sinistral Necromancy"), (m.Action.Side, m.Action.Omen)));
        var bare = Extra(["IncreasedLife9"], [], new(82, _ => 1, [], false, bones, false, false));
        Assert.Empty(bare.Moves(State(bare, "Rare", "ColdResist8")));
        var young = Extra(["ColdResist6"], [], new(60, _ => 1, [], false, [OddsModel.GnawedRib], true, false), 60);
        Assert.Contains(young.Moves(State(young, "Rare", "IncreasedLife5")), m => m.Action.Side == "suffix");
        // A desecrated modifier cannot be fractured.
        var locked = Extra(["IncreasedLife9"], [], new(82, _ => 1, [], true, [], false, false));
        var item = locked.Encode("Rare", new[] { "IncreasedLife9", "IncreasedMana9", "ColdResist8", "FireResist8" }
            .Select((id, i) => _catalog.Mods[id] with { Desecrated = i == 3 }), new HashSet<string>());
        Assert.Empty(locked.Moves(item));
    }

    [Fact]
    public void HomogenisingOmenNarrowsThePoolToTypesAlreadyOnTheItem()
    {
        // Resistances share a type. Everything else gets a type of its own family.
        var families = Pool.Select(a => a.Family).Distinct().Order().ToList();
        var types = Pool.ToDictionary(a => a.Id, a => a.Family.EndsWith("Resistance") ? new[] { 1 } : new[] { 2 + families.IndexOf(a.Family) });
        var model = Extra(["FireResist8"], [BootActions.Exalt, OddsModel.HomogenisingExalt],
            new(82, _ => 1, [], false, [], false, false, types));
        var start = State(model, "Rare", "ColdResist8");
        double Hit(CraftMethod method) => model.Moves(start).Single(m => m.Action == method).Branches
            .Where(b => model.Targets(b.State) == 1).Sum(b => b.Chance!.Value);
        var resistances = Pool.Count(a => a.Family.EndsWith("Resistance") && a.Family != "ColdResistance");
        Assert.Equal(1.0 / resistances, Hit(OddsModel.HomogenisingExalt), 12);
        Assert.True(Hit(OddsModel.HomogenisingExalt) > 3 * Hit(BootActions.Exalt));
        // Nothing on the item shares a type with life, so the omen cannot add it.
        var life = Extra(["IncreasedLife9"], [OddsModel.HomogenisingExalt], new(82, _ => 1, [], false, [], false, false, types));
        Assert.All(life.Moves(State(life, "Rare", "ColdResist8")).SelectMany(m => m.Branches), b => Assert.Equal(0, life.Targets(b.State)));
        // Without type data the omen is not offered at all.
        var blind = Extra(["FireResist8"], [OddsModel.HomogenisingExalt], new(82, _ => 1, [], false, [], false, false));
        Assert.Empty(blind.Moves(State(blind, "Rare", "ColdResist8")));
    }

    [Fact]
    public void WhittlingRemovesTheLowestLevelModifierOfTheScannedItemOnly()
    {
        var whittle = BootActions.All.Single(m => m.Omen == "Omen of Whittling");
        var model = Extra(["MovementVelocity5"], [whittle], new(82, _ => 1, [], false, [], false, false));
        var mods = new[] { "MovementVelocity1", "ColdResist8", "FireResist8" }.Select(id => _catalog.Mods[id]).ToArray();
        var root = model.Encode("Rare", mods, new HashSet<string>(), root: true);
        var move = Assert.Single(model.Moves(root));
        // The level 1 speed roll always goes, which frees its group. The target is then one draw from the legal pool.
        var legal = Pool.Count(a => a.Side == "prefix" || a.Family is not ("ColdResistance" or "FireResistance"));
        Assert.Equal(1.0 / legal, move.Branches.Where(b => model.Targets(b.State) == 1).Sum(b => b.Chance!.Value), 12);
        Assert.Equal(1, move.Branches.Sum(b => b.Chance!.Value), 12);
        // Later states have lost their modifier levels, so the omen is only offered on the scan.
        Assert.All(move.Branches, b => Assert.Empty(model.Moves(b.State)));
        var locked = Extra(["MovementVelocity5"], [whittle], new(82, _ => 1, [], false, [], false, false));
        Assert.Empty(locked.Moves(locked.Encode("Rare", mods, new HashSet<string> { "MovementVelocity1" }, root: true)));
    }

    [Fact]
    public void StrategiesUseDesecrationWhenItIsEnabledAndSayWhatIsLeftOut()
    {
        var planner = new RoutePlanner(_catalog);
        var p = With(Project("Rare", ["ColdResist8", "FireResist8", "LightningResist8"], "IncreasedLife9"),
            d => d with { AllowRemoval = true });
        var off = planner.Odds(p, Weights(), null, null)!;
        Assert.Contains(off.Notes, n => n.StartsWith("Turn on desecration"));
        Assert.Contains(off.Notes, n => n.StartsWith("Not evaluated") && n.Contains("Vaal Orb") && n.Contains("item level 65"));
        var on = planner.Odds(With(p, d => d with { AllowReveals = true }), Weights(), null, null)!;
        Assert.DoesNotContain(on.Notes, n => n.StartsWith("Turn on desecration"));
        // Three looks at the prefix pool beat one Exalted Orb, so the fastest plan gets shorter.
        var fast = on.Strategies.Single(s => s.Name.Contains("Fastest"));
        Assert.True(fast.Actions < off.Strategies.Single(s => s.Name.Contains("Fastest")).Actions);
    }
}
