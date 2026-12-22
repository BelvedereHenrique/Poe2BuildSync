using Poe2BuildSync.Crafting;
using Xunit;
using System.IO;

namespace Poe2BuildSync.Tests;

public class RouteTests
{
    private readonly BootCatalog _catalog = new();
    private const string BaseId = "FourBootsInt6Endgame";
    private CraftPlan Plan(CraftProject project) => new RoutePlanner(_catalog).Plan(project);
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
            Details = new(new(Guid.NewGuid(), DateTimeOffset.UtcNow, BaseId, item))
        };
    }

    [Fact]
    public void EveryReviewedGrantResolvesAndStaysOutOfRandomPools()
    {
        Assert.Equal(82, _catalog.Rules.Materials.Count(n => n.Contains("Essence of ")));
        Assert.Equal(13, _catalog.Rules.Materials.Count(n => n.EndsWith(" Alloy")));
        Assert.Equal(15, _catalog.Rules.Sources.Count(a => a.Special == "Desecration"));
        Assert.Equal(114, _catalog.Rules.Sockets.Length);
        Assert.Equal(27, BootActions.All.Count(m => m.Grants != null && !m.Removes));
        Assert.Contains("Greater Essence of the Body", _catalog.Mods["IncreasedLife7"].Source);
        Assert.All(BootActions.All.Where(m => m.Grants != null), m =>
        {
            Assert.Contains(m.Currency, _catalog.Rules.Materials);
            Assert.All(m.Grants!.Split('|'), id => Assert.True(_catalog.Mods[id].Supported));
        });
        Assert.All(Plan(Project("Rare", ["ColdResist8"], "IncreasedLife9")).Routes[0].Steps[0].Pool,
            a => Assert.True(a.Natural));
    }

    [Theory]
    [InlineData("IncreasedLife3", "Lesser Essence of the Body")]
    [InlineData("IncreasedLife6", "Essence of the Body")]
    [InlineData("IncreasedLife7", "Greater Essence of the Body")]
    [InlineData("ColdResist6", "Greater Essence of Thawing")]
    [InlineData("ItemFoundRarityIncrease1", "Lesser Essence of Opulence")]
    [InlineData("ChaosResist4", "Greater Essence of Ruin")]
    public void ExactUpgradeIsPreferredAndReplayed(string id, string name)
    {
        var p = Project("Magic", ["MovementVelocity5"], id);
        var step = Assert.Single(Plan(p).Routes[0].Steps);
        Assert.Equal(name, step.Method.Currency);
        Assert.Equal(id, Assert.Single(step.Pool).Id);
        var result = Project("Rare", ["MovementVelocity5", id], id);
        Assert.Contains("Hit", RoutePlanner.Compare(p.Details.Current!.Item, result.Details.Current!.Item,
            step, false, [id]).Outcome);
        Assert.True(Plan(result).Complete);
        Assert.Contains(Plan(Project("Normal", [], id)).Routes,
            r => r.Steps.Length == 2 && r.Steps[1].Method.Currency == name);
    }

    [Fact]
    public void NoEssenceBypassesOccupiedGroupOrWrongTier()
    {
        Assert.DoesNotContain(Plan(Project("Magic", ["IncreasedLife5"], "IncreasedLife7")).Routes,
            r => !r.Fresh && r.Steps.Any(s => s.Method.Grants != null));
        Assert.DoesNotContain(Plan(Project("Magic", ["MovementVelocity5"], "IncreasedLife9")).Routes,
            r => r.Steps.Any(s => s.Method.Grants != null));
        // The Infinite grants an attribute the base can roll. Sekhema Sandals only roll Intelligence, so it is exact.
        var infinite = Assert.Single(Plan(Project("Magic", ["MovementVelocity5"], "Intelligence6")).Routes,
            r => r.Steps[0].Method.Currency == "Greater Essence of the Infinite");
        Assert.Equal("Intelligence6", Assert.Single(infinite.Steps[0].Pool).Id);
        // Enhancement grants the base's own defence roll, here energy shield.
        var enhancement = Assert.Single(Plan(Project("Magic", ["MovementVelocity5"], "LocalIncreasedEnergyShieldPercent5")).Routes,
            r => r.Steps[0].Method.Currency == "Greater Essence of Enhancement");
        Assert.Equal("LocalIncreasedEnergyShieldPercent5", Assert.Single(enhancement.Steps[0].Pool).Id);
        Assert.DoesNotContain(Plan(Project("Magic", ["MovementVelocity5"], "LocalIncreasedEnergyShieldPercent6")).Routes,
            r => r.Steps.Any(s => s.Method.Currency.Contains("Enhancement")));
    }

    [Theory]
    [InlineData("MovementVelocity5", "Essence of Hysteria")]
    [InlineData("AlloySpiritOnBoots1", "Mystic Alloy")]
    [InlineData("EssenceLocalRuneAndSoulCoreEffect1", "Essence of Horror")]
    [InlineData("AlloySkillEffectDuration1", "Cyclonic Alloy")]
    [InlineData("AlloyTemporaryMinionSkillLimit1", "Expansive Alloy")]
    [InlineData("AlloyLocalWardIncreasePercent1", "Sovereign Alloy")]
    public void RareReplacementsRespectLocksSideAndBothDeltas(string id, string currency)
    {
        var p = Project("Rare", ["IncreasedLife7", "ColdResist6"], id);
        Assert.DoesNotContain(Plan(p).Routes, r => r.Steps[0].Method.Removes);
        var options = p.Details with { AllowRemoval = true, AllowOmens = true };
        var routes = Plan(p with { Details = options }).Routes;
        var step = Assert.Single(routes, r => r.Steps[0].Method.Currency == currency &&
            r.Steps[0].Method.Side == "suffix").Steps[0];
        Assert.Equal("ColdResist6", Assert.Single(step.Pool).Id);
        Assert.Equal(id, Assert.Single(step.AfterLoss!["ColdResist6"]).Id);
        var before = p.Details.Current!.Item;
        var result = Project("Rare", ["IncreasedLife7", id], id);
        Assert.True(Plan(result).Complete);
        Assert.Contains("Hit", RoutePlanner.Compare(before, result.Details.Current!.Item, step, false, [id]).Outcome);
        var wrong = Project("Rare", ["ColdResist6", id], id);
        Assert.NotNull(RoutePlanner.Compare(before, wrong.Details.Current!.Item, step, false, [id]).Pause);
        var locked = Plan(p with { Details = options with { Locks = [before.Rows[0]] } });
        Assert.DoesNotContain(locked.Routes, r => r.Steps.Any(s => s.Method.Removes));
    }

    [Fact]
    public void ChaosBranchesRebuildAfterEachLossAndWhittlingUsesLevel()
    {
        var p = Project("Rare", ["MovementVelocity4", "ColdResist8"], "MovementVelocity5");
        var plan = Plan(p with { Details = p.Details with { AllowRemoval = true, AllowOmens = true } });
        var chaos = plan.Routes.Single(r => r.Steps[0].Method.Label == "Chaos Orb").Steps[0];
        Assert.Contains(chaos.AfterLoss!["MovementVelocity4"], a => a.Id == "MovementVelocity5");
        Assert.DoesNotContain(chaos.AfterLoss["ColdResist8"], a => a.Id == "MovementVelocity5");
        var lowest = plan.Routes.Single(r => r.Steps[0].Method.Omen == "Omen of Whittling");
        Assert.Equal("MovementVelocity4", Assert.Single(lowest.Steps[0].Pool).Id);
        Assert.DoesNotContain(plan.Routes, r => r.Steps[0].Method.Currency == "Essence of Hysteria");
    }

    [Fact]
    public void FloorsAndBatchOptionsRespectEligibilityAndRescan()
    {
        var p = Project("Normal", [], "MovementVelocity5", "IncreasedLife9", "ColdResist8", "Intelligence8");
        var plan = Plan(p with { Details = p.Details with { AllowTiered = true, AllowBatch = true } });
        var batch = Assert.Single(plan.Routes.Single(r => r.Steps[0].Method.Draws == 4).Steps);
        var result = Project("Rare", p.Target.Mods, p.Target.Mods);
        Assert.Contains("Hit", RoutePlanner.Compare(p.Details.Current!.Item, result.Details.Current!.Item,
            batch, false, p.Target.Mods).Outcome);
        var high = plan.Routes.Single(r => r.Steps[0].Method.Floor == 70).Steps[0];
        Assert.True(high.Roll.Level >= 70);
        Assert.DoesNotContain(high.Pool, m => m.Id == "ColdResist1");
        Assert.Contains(high.Pool, m => m.Id == "IncreasedLife9"); // maximum level 60, whole-family exception
        var low = Project("Normal", [], "IncreasedLife1");
        Assert.DoesNotContain(Plan(low with { Details = low.Details with { AllowTiered = true } }).Routes,
            r => r.Steps[0].Method.Floor > 0);
    }

    [Fact]
    public void DesecrationChecksItemAndNeverAuthorizesUnknownReveals()
    {
        var id = _catalog.Rules.Sources.First(a => a.Special == "Desecration").Id;
        var p = Project("Rare", ["IncreasedLife5"], id);
        Assert.Contains("Ancient Rib", Plan(p).Status);
        Assert.DoesNotContain("Gnawed Rib", Plan(p).Status);
        Assert.Empty(Plan(p).Routes);
        var full = Project("Rare", ["ColdResist8","LightningResist8","Intelligence8"], id);
        Assert.Contains("No open suffix", Plan(full).Status);
    }

    [Fact]
    public void DoubleAnnulmentNeedsTwoBlockersAndBothRiskOptions()
    {
        var p = Project("Rare", ["MovementVelocity4", "ColdResist6", "IncreasedLife7"], "MovementVelocity5","ColdResist8");
        var risk = p.Details with { AllowRemoval = true, AllowOmens = true };
        Assert.DoesNotContain(Plan(p with { Details = risk }).Routes, r => r.Steps[0].Method.Draws == 2);
        var routes = Plan(p with { Details = risk with { AllowBatch = true } }).Routes;
        var step = Assert.Single(routes, r => r.Steps[0].Method.Omen == "Omen of Greater Annulment").Steps[0];
        var after = Project("Rare", ["IncreasedLife7"], p.Target.Mods);
        Assert.Contains("Hit", RoutePlanner.Compare(p.Details.Current!.Item, after.Details.Current!.Item, step, false, p.Target.Mods).Outcome);
    }

    [Fact]
    public void ForcedSpecialPromotionIsOptInAndAlchemyChecksSide()
    {
        var special = Project("Normal", [], "AlloySpiritOnBoots1");
        Assert.Empty(Plan(special).Routes);
        var path = Assert.Single(Plan(special with { Details = special.Details with { AllowRemoval = true } }).Routes);
        Assert.Equal("Mystic Alloy", path.Steps[^1].Method.Currency);
        var p = Project("Normal", [], "ColdResist8", "LightningResist8", "Intelligence8", "MovementVelocity5");
        var routes = Plan(p with { Details = p.Details with { AllowOmens = true, AllowBatch = true } }).Routes;
        Assert.Contains(routes, r => r.Steps[0].Method.Omen == "Omen of Dextral Alchemy");
        Assert.DoesNotContain(routes, r => r.Steps[0].Method.Omen == "Omen of Sinistral Alchemy");
    }

    [Fact]
    public void BasesThatOnlyExistAsUniquesAreNeverOfferedScannedOrAutoPicked()
    {
        string[] hidden = ["Ancient Leggings", "Featherweight Boots", "Grand Cuisses"];
        Assert.DoesNotContain(_catalog.Bases, b => b.UniqueOnly || hidden.Contains(b.Name));
        Assert.Equal(87, _catalog.Bases.Count(b => !b.Runeforged));
        // The 21 bases of the removed Cruel difficulty are not offered. A scanned copy would still resolve.
        Assert.Equal(66, _catalog.Craftable.Length);
        Assert.DoesNotContain(_catalog.Craftable, b => b.Name is "Plated Greaves" or "Sleek Boots");
        Assert.NotEmpty(InspectionReader.Bases(_catalog, "Plated Greaves"));
        Assert.Empty(InspectionReader.Bases(_catalog, "Grand Cuisses"));
        Assert.NotEmpty(InspectionReader.Bases(_catalog, "Sekhema Sandals"));
        // The triple-defence roll only exists on the base of Ab Aeterno.
        var triple = _catalog.Mods.Values.First(a => a.Natural && a.Tags is ["str_dex_int_armour"]);
        var alone = _catalog.Evaluate(new(_catalog.Version, null, 82, [triple.Id]));
        Assert.Equal(PoolStatus.Conflict, alone.Status);
        Assert.Contains("unique item", alone.Reason);
        Assert.Empty(Plan(new(Guid.NewGuid(), Guid.Empty, "Craft", new(_catalog.Version, null, 82, [triple.Id]))).Routes);
        Assert.DoesNotContain(_catalog.Evaluate(new(_catalog.Version, null, 65, ["MovementVelocity5"])).Bases, b => b.UniqueOnly || b.Legacy);
        var scratch = Plan(new(Guid.NewGuid(), Guid.Empty, "Craft", new(_catalog.Version, null, 65, ["MovementVelocity5"])));
        Assert.NotEmpty(scratch.Routes);
        Assert.DoesNotContain(hidden, name => scratch.Base.StartsWith(name));
    }

    [Fact]
    public void WitnessSearchHandlesWideCyclicGraphsAndMinimizesActionsNotDiscoveryOrder()
    {
        IEnumerable<(int, string)> Edges(int state)
        {
            if (state == 0)
            {
                for (int i = 1; i <= 300; i++) yield return (i, $"visit {i}");
            }
            else if (state <= 300)
            {
                yield return (0, "retry");
                if (state == 1) yield return (301, "detour");
                if (state == 300) yield return (302, "finish");
            }
            else if (state == 301) yield return (302, "finish after detour");
        }
        string[]? Path(int goal) => WitnessSearch.Shortest<int, int, string>(0, n => n, n => n == goal, Edges);
        Assert.Equal(new[] { "visit 300", "finish" }, Path(302));
        Assert.Null(Path(303));
    }

    [Fact]
    public void CanRecoverSixWrongTiersWithoutAssumingFavorableLossesAreCertain()
    {
        string[] before = ["MovementVelocity4","IncreasedLife5","IncreasedMana5","ColdResist6","LightningResist6","Intelligence6"];
        string[] targets = ["MovementVelocity5","IncreasedLife9","IncreasedMana9","ColdResist8","LightningResist8","Intelligence8"];
        var p = Project("Rare", before, targets);
        Assert.DoesNotContain(Plan(p).Routes, r => !r.Fresh);
        var allowed = p with { Details = p.Details with { AllowRemoval = true } };
        var path = Assert.Single(Plan(allowed).Routes, r => !r.Fresh);
        Assert.Equal(12, path.Steps.Length);
        var mods = before.ToHashSet();
        foreach (var step in path.Steps)
        {
            if (step.Method == BootActions.Annul)
            {
                Assert.True(mods.SetEquals(step.Pool.Select(a => a.Id)));
                Assert.True(mods.Remove(step.Roll.Id));
            }
            else
            {
                Assert.Equal(BootActions.Exalt, step.Method);
                Assert.True(mods.Add(step.Roll.Id));
            }
        }
        Assert.True(mods.SetEquals(targets));
        Assert.DoesNotContain(Plan(allowed with { Details = allowed.Details with {
            Locks = [p.Details.Current!.Item.Rows[0]] } }).Routes, r => !r.Fresh);
    }

    [Fact]
    public void NormalOffersCoherentAlternativePathsAndRebuildsPools()
    {
        var p = Project("Normal", [], "MovementVelocity5", "IncreasedLife9", "ColdResist8");
        var routes = Plan(p).Routes;
        Assert.Equal(2, routes.Length);
        Assert.Equal(new[] { BootActions.Transmute, BootActions.Regal, BootActions.Exalt },
            routes[0].Steps.Select(s => s.Method));
        Assert.Equal(new[] { BootActions.Transmute, BootActions.Augment, BootActions.Regal },
            routes[1].Steps.Select(s => s.Method));
        Assert.NotEqual(routes[1].Steps[0].Roll.Side, routes[1].Steps[1].Roll.Side);
        foreach (var route in routes)
        {
            Assert.Equal(3, route.Steps.Length);
            Assert.All(route.Steps, step => Assert.Contains(step.Roll, step.Pool));
            Assert.DoesNotContain(route.Steps[1].Pool, a => a.Groups.Intersect(route.Steps[0].Roll.Groups).Any());
        }
    }

    [Fact]
    public void MagicWithTargetRequiresPromotionAndRareStops()
    {
        var p = Project("Magic", ["MovementVelocity5"], "MovementVelocity5");
        var step = Assert.Single(Plan(p).Routes.First().Steps);
        Assert.Equal(BootActions.Regal, step.Method);
        Assert.True(step.AnyRoll);
        Assert.True(Plan(Project("Rare", ["MovementVelocity5"], "MovementVelocity5")).Complete);
    }

    [Fact]
    public void OmenRestrictsSideAndMissConsumesSlot()
    {
        var p = Project("Rare", ["ColdResist8"], "MovementVelocity5");
        var allowed = p with { Details = p.Details with { AllowOmens = true } };
        var route = Plan(allowed).Routes.Single(r => r.Steps[0].Method == BootActions.Prefix);
        Assert.All(route.Steps[0].Pool, a => Assert.Equal("prefix", a.Side));
        Assert.Contains("1 × Omen of Sinistral Exaltation", route.Materials);
        Assert.Contains("1 × Exalted Orb", route.Materials);
        var miss = Project("Rare", ["ColdResist8","MovementVelocity4"], "MovementVelocity5");
        Assert.All(Plan(miss).Routes, r => Assert.True(r.Fresh));
        var recovery = Plan(miss with { Details = miss.Details with { AllowRemoval = true } });
        var repair = Assert.Single(recovery.Routes, r => r.Steps[0].Method == BootActions.Annul);
        Assert.Equal(BootActions.Annul, repair.Steps[0].Method);
        Assert.Equal(2, repair.Steps[0].Pool.Length);
        Assert.Equal("MovementVelocity4", repair.Steps[0].Roll.Id);
        Assert.Equal(BootActions.Exalt, repair.Steps[1].Method);
    }

    [Fact]
    public void FullSuffixSideDoesNotWasteAnOmenAndDextralOnlyAddsSuffixes()
    {
        var full = Project("Rare", ["ColdResist8","LightningResist8","Intelligence8"], "MovementVelocity5");
        var plan = Plan(full with { Details = full.Details with { AllowOmens = true } });
        Assert.All(plan.Routes, r => Assert.Null(r.Steps[0].Method.Omen));
        Assert.All(plan.Routes[0].Steps[0].Pool, a => Assert.Equal("prefix", a.Side));
        var open = Project("Rare", ["MovementVelocity5"], "ColdResist8");
        var targeted = Plan(open with { Details = open.Details with { AllowOmens = true } });
        var suffix = Assert.Single(targeted.Routes, r => r.Steps[0].Method == BootActions.Suffix);
        Assert.All(suffix.Steps[0].Pool, a => Assert.Equal("suffix", a.Side));
    }

    [Fact]
    public void FullBootsWithLockExcludeAllRemovalOutcomes()
    {
        var p = Project("Rare", ["MovementVelocity4","IncreasedLife9","IncreasedMana9","ColdResist8","LightningResist8","Intelligence8"], "MovementVelocity5");
        var locked = p with { Details = p.Details with { AllowRemoval = true, Locks = [p.Details.Current!.Item.Rows[1]] } };
        var plan = Plan(locked);
        Assert.Contains("locks", plan.Status);
        Assert.True(Assert.Single(plan.Routes).Fresh);
        var unlocked = Plan(p with { Details = p.Details with { AllowRemoval = true } });
        Assert.Contains(unlocked.Routes, r => r.Steps[0].Method == BootActions.Annul);
    }

    [Fact]
    public void ChangedRulesUnresolvedRowsAndFlagsPauseAdvice()
    {
        var p = Project("Rare", ["MovementVelocity4"], "IncreasedLife9");
        Assert.Empty(Plan(p with { Target = p.Target with { Version = "old" } }).Routes);
        var obs = p.Details.Current!;
        foreach (var item in new[] {
            obs.Item with { Flags = ["Corrupted"] },
            obs.Item with { Rows = [new Evidence("Unclassified", "unknown")] },
            obs.Item with { Rows = [new Evidence("Rune", "5% increased Movement Speed")] }
        })
            Assert.Empty(Plan(p with { Details = new(obs with { Item = item }) }).Routes);
    }

    [Fact]
    public void RepeatedCopyUnexpectedChangeAndMissStayDistinct()
    {
        var start = Project("Rare", ["ColdResist8"], "MovementVelocity5");
        var step = Plan(start).Routes[0].Steps[0];
        var before = start.Details.Current!.Item;
        var miss = Project("Rare", ["ColdResist8", "MovementVelocity4"], "MovementVelocity5").Details.Current!.Item;
        Assert.Contains("No change", RoutePlanner.Compare(before, before, step, false, start.Target.Mods).Pause);
        Assert.Contains("Unexpected", RoutePlanner.Compare(miss, before, step, false, start.Target.Mods).Pause);
        Assert.Contains("Miss", RoutePlanner.Compare(before, miss, step, false, start.Target.Mods).Outcome);
        Assert.Empty(Plan(start with { Details = start.Details with { ReviewRequired = "Review" } }).Routes);
    }

    [Fact]
    public void SyntheticBudgetFixtureMatchesExactTreeAndSeededTrials()
    {
        // Independent acceptance fixture only. No live item uses these probabilities.
        static (decimal Win, decimal Loss, decimal Exhaust, decimal Spend) Exact(int budget)
        {
            if (budget == 0) return (0, 0, 1, 0);
            var retry = Exact(budget - 1);
            return (.25m + .5m * retry.Win, .25m + .5m * retry.Loss, .5m * retry.Exhaust, 1 + .5m * retry.Spend);
        }
        var exact = Exact(2);
        Assert.Equal((.375m, .375m, .25m, 1.5m), exact);
        const int trials = 100000;
        var rng = new Random(630);
        int win = 0, loss = 0, spent = 0;
        for (int i = 0; i < trials; i++)
            for (int j = 0; j < 2; j++)
            {
                spent++;
                var draw = rng.Next(4);
                if (draw == 0) { win++; break; }
                if (draw == 3) { loss++; break; }
            }
        Assert.InRange(Math.Abs(win / (decimal)trials - exact.Win), 0, .006m);
        Assert.InRange(Math.Abs(loss / (decimal)trials - exact.Loss), 0, .006m);
        Assert.InRange(Math.Abs((trials-win-loss) / (decimal)trials - exact.Exhaust), 0, .006m);
        Assert.InRange(Math.Abs(spent / (decimal)trials - exact.Spend), 0, .006m);
    }

    [Fact]
    public void IdenticalScansRecoverPendingAfterRestartAndCorrectionsAreIdempotent()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            var store = new ProjectStore(path);
            var project = store.Save(Guid.Empty, Project("Rare", ["MovementVelocity4"], "MovementVelocity5"));
            CraftProject Rescan(CraftProject p) => store.Save(Guid.Empty, p with
            {
                Details = p.Details with { Current = p.Details.Current! with { Id = Guid.NewGuid() } }
            }, BootActions.Prefix);
            var next = Rescan(project);
            var reopened = new ProjectStore(path);
            Attempt[] History() => reopened.History(Guid.Empty, project.Id);
            var pending = Assert.Single(History());
            Assert.Null(pending.Confirmation);
            Assert.Equal(BootActions.Prefix.Label, pending.Proposed);
            var lines = BootActions.Prefix.Materials.Select(m => new SpendLine(m, 1)).ToArray();
            Assert.False(reopened.Record(Guid.NewGuid(), project.Id, pending.Id, null, lines));
            Assert.True(reopened.Record(Guid.Empty, project.Id, pending.Id, null, lines));
            Assert.False(reopened.Record(Guid.Empty, project.Id, pending.Id, null, lines));
            var recorded = Assert.Single(History());
            Assert.Equal(2, recorded.Lines.Length);
            Assert.True(reopened.Record(Guid.Empty, project.Id, pending.Id, recorded.Confirmation, [new("Exalted Orb", 2)]));
            Assert.False(reopened.Record(Guid.Empty, project.Id, pending.Id, recorded.Confirmation, []));
            Assert.Equal(new SpendLine("Exalted Orb", 2), Assert.Single(History().Single().Lines));
            var last = Rescan(next);
            Assert.Equal(2, History().Length);
            store.Delete(Guid.Empty, last);
            Assert.Empty(History());
        }
        finally { File.Delete(path); }
    }
}
