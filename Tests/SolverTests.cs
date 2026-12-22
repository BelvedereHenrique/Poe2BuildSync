using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class SolverTests
{
    private readonly BootCatalog _catalog = new();
    private const string BaseId = "FourBootsInt6Endgame";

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

    private CraftAnalysis Analyze(CraftProject p) => new RoutePlanner(_catalog).Analyze(p)!;

    // Hand-checked graph: 0 finishes in two sure steps or gambles; 1 can dead-end at 4; 2 retries; 3 is the goal.
    private sealed class Toy : ICraftModel<int, string>
    {
        public bool Goal(int s) => s == 3;
        public IEnumerable<Move<int, string>> Moves(int s)
        {
            Move<int, string> M(string a, double? cost, params (int, double?)[] next) =>
                new(a, next.Select(n => new Branch<int>(n.Item1, n.Item2)).ToArray(), cost);
            switch (s)
            {
                case 0: yield return M("sure", 1, (5, 1.0)); yield return M("gamble", 1, (3, .5), (4, .5)); break;
                case 5: yield return M("finish", 1, (3, 1.0)); break;
                case 1: yield return M("risky", 1, (3, .5), (4, .5)); break;
                case 2: yield return M("retry", 1, (3, .25), (2, .75)); yield return M("stall", 1, (2, 1.0)); break;
            }
        }
    }

    [Fact]
    public void QualitativeVerdictsFollowOutcomeSupportOnly()
    {
        var g = CraftGraph<int, string>.Explore(new Toy(), 0);
        Assert.True(g.Complete);
        Assert.Equal(Reach.Sure, g.Reach(0));
        Assert.Equal(2, g.SureSteps(0));
        Assert.Equal(MoveSafety.Guaranteed, g.Safety(0, 0));
        Assert.Equal(MoveSafety.Risky, g.Safety(0, 1));
        foreach (var (start, reach) in new[] { (1, Reach.Possible), (2, Reach.AlmostSure), (4, Reach.Unreachable) })
            Assert.Equal(reach, CraftGraph<int, string>.Explore(new Toy(), start).Reach(0));
        var retry = CraftGraph<int, string>.Explore(new Toy(), 2);
        Assert.Equal(MoveSafety.Safe, retry.Safety(0, 0));
        Assert.True(retry.Progress(0, 0));
        Assert.Equal(MoveSafety.NoChange, retry.Safety(0, 1));
        Assert.False(retry.Progress(0, 1));
        var unknown = CraftGraph<int, string>.Explore(new Toy(), 0, limit: 1);
        Assert.False(unknown.Complete);
        Assert.Equal(Reach.Possible, unknown.Reach(0));
        Assert.Equal(MoveSafety.Unknown, unknown.Safety(0, 0));
        var stranded = unknown.States.ToList().IndexOf(4);
        Assert.Equal(Reach.Unknown, unknown.Reach(stranded));
    }

    [Fact]
    public void ExpectedCostUsesEveryOutcomeAndOnlyFullySpecifiedMoves()
    {
        var retry = CraftGraph<int, string>.Explore(new Toy(), 2).ExpectedCost();
        Assert.True(retry.Converged);
        Assert.Equal(4, retry.Cost[0]!.Value, 9);
        var g = CraftGraph<int, string>.Explore(new Toy(), 0).ExpectedCost();
        Assert.Equal(2, g.Cost[0]!.Value, 9);
        Assert.Null(CraftGraph<int, string>.Explore(new Toy(), 1).ExpectedCost().Cost[0]);
    }

    // One state. A gamble finishes with the given chance or leaves the item unchanged. A sure move may exist.
    private sealed class Gamble(double cost, double chance, double? sure = null) : ICraftModel<int, string>
    {
        public bool Goal(int s) => s == 1;
        public IEnumerable<Move<int, string>> Moves(int s)
        {
            yield return new("gamble", [new(1, chance), new(0, 1 - chance)], cost);
            if (sure is { } price) yield return new("sure", [new(1, 1.0)], price);
        }
    }

    [Fact]
    public void BudgetPlanMaximizesTheChanceToFinishAndStopsBeforeOverspending()
    {
        var graph = CraftGraph<int, string>.Explore(new Gamble(1, .5, 4), 0);
        var three = graph.Plan((_, e) => e.Cost, 3, levels: 30);
        Assert.Equal(.875, three.Chance(0, 3), 6);
        Assert.Equal("gamble", graph.Moves(0)[three.Choose(0, 3)].Action);
        Assert.Equal(-1, three.Choose(0, .5));
        var (finished, spend, _) = three.Trials(20000, 5);
        Assert.InRange(finished.Length / 20000.0, .865, .885);
        Assert.True(finished[^1] <= 3);
        Assert.InRange(spend, 1.70, 1.80);
        // With four to spend the sure move beats three gambles, although gambling is cheaper on average.
        var four = graph.Plan((_, e) => e.Cost, 4, levels: 40);
        Assert.Equal(1, four.Chance(0, 4), 6);
        Assert.Equal("sure", graph.Moves(0)[four.Choose(0, 4)].Action);
        var (_, choice, _) = graph.Optimize((_, e) => e.Cost);
        Assert.Equal("gamble", graph.Moves(0)[choice[0]].Action);
    }

    [Fact]
    public void BudgetPlanHandlesMovesFarCheaperThanOneBudgetLevel()
    {
        var graph = CraftGraph<int, string>.Explore(new Gamble(.01, .01), 0);
        var plan = graph.Plan((_, e) => e.Cost, 1, levels: 20);
        var truth = 1 - Math.Pow(.99, 100);
        var (finished, _, actions) = plan.Trials(20000, 9);
        Assert.InRange(finished.Length / 20000.0, truth - .02, truth + .02);
        Assert.InRange(plan.Chance(0, 1), .45, truth + .02);
        Assert.True(actions <= 100);
    }

    [Fact]
    public void ExaltWithoutRemovalCanStrandTheItemAndRemovalMakesMissesRecoverable()
    {
        var p = Project("Rare", ["ColdResist8"], "IncreasedLife9");
        var strict = Analyze(p);
        Assert.True(strict.Complete);
        Assert.Equal(Reach.Possible, strict.Current);
        Assert.Equal(MoveSafety.Risky, strict.Moves[BootActions.Exalt]);
        Assert.Equal(MoveSafety.Risky, strict.Moves[BootActions.Prefix]);
        Assert.Null(strict.Next);
        Assert.Contains(strict.Unlocks, u => u.Setting == "Risk losing modifiers" && u.Reach == Reach.AlmostSure);
        var open = Analyze(With(p, d => d with { AllowRemoval = true }));
        Assert.Equal(Reach.AlmostSure, open.Current);
        Assert.Equal(MoveSafety.Safe, open.Moves[BootActions.Exalt]);
        Assert.NotNull(open.Next);
        Assert.Empty(open.Unlocks);
    }

    [Fact]
    public void RareEssenceReplacementIsFoundAsAGuaranteedFinish()
    {
        var a = Analyze(With(Project("Rare", ["ColdResist8"], "MovementVelocity5"), d => d with { AllowRemoval = true }));
        Assert.Equal(Reach.Sure, a.Current);
        Assert.Equal("Essence of Hysteria", a.Next!.Currency);
    }

    [Fact]
    public void FixedEssenceUpgradeIsGuaranteedAndRecommended()
    {
        var a = Analyze(Project("Magic", ["MovementVelocity5"], "IncreasedLife7"));
        Assert.Equal(Reach.Sure, a.Current);
        Assert.Equal(1, a.SureSteps);
        Assert.Equal("Greater Essence of the Body", a.Next!.Currency);
        Assert.Equal(MoveSafety.Guaranteed, a.Moves[a.Next]);
        Assert.Equal(MoveSafety.Risky, a.Moves[BootActions.Regal]);
    }

    [Fact]
    public void FullSideIsProvablyUnreachableWithoutRemovalButSeparateBootsRemainPossible()
    {
        var p = Project("Rare", ["ColdResist8", "LightningResist8", "Intelligence8"], "FireResist8");
        var a = Analyze(p);
        Assert.True(a.Complete);
        Assert.Equal(Reach.Unreachable, a.Current);
        Assert.All(a.Moves.Values, s => Assert.True(s is MoveSafety.DeadEnd or MoveSafety.NoChange));
        Assert.Equal(Reach.Possible, a.Fresh);
        Assert.Contains(a.Unlocks, u => u.Setting == "Risk losing modifiers");
    }

    [Fact]
    public void LocksExcludeAnyRemovalThatCouldTouchTheLockedRoll()
    {
        var p = Project("Rare", ["MovementVelocity4", "ColdResist8"], "MovementVelocity5");
        var locked = With(p, d => d with { AllowRemoval = true, Locks = [d.Current!.Item.Rows[1]] });
        var a = Analyze(locked);
        Assert.False(a.Moves.ContainsKey(BootActions.Annul));
        Assert.DoesNotContain(a.Moves.Keys, m => m.Currency == "Essence of Hysteria" && m.Omen == null);
        var sinistral = a.Moves.Keys.Single(m => m.Currency == "Orb of Annulment" && m.Omen == "Omen of Sinistral Annulment");
        // Speed blocks its own group. Sovereign Alloy can swap that prefix for Runic Ward, which Hysteria then replaces,
        // so the tier is reachable in a fixed number of side-restricted steps that never touch the locked suffix.
        Assert.Equal(MoveSafety.Guaranteed, a.Moves[sinistral]);
        Assert.Equal(Reach.Sure, a.Current);
        Assert.Equal(MoveSafety.Guaranteed, a.Moves[a.Next!]);
        Assert.Equal("prefix", a.Next!.Side);
    }

    [Fact]
    public void LongRecoveryIsRecoverableAndFlagsGoalLoss()
    {
        string[] before = ["MovementVelocity5", "IncreasedLife5", "IncreasedMana5", "ColdResist6", "LightningResist6", "Intelligence6"];
        var p = Project("Rare", before, "MovementVelocity5", "IncreasedLife9", "ColdResist8");
        var a = Analyze(With(p, d => d with { AllowRemoval = true }));
        Assert.Equal(Reach.AlmostSure, a.Current);
        Assert.Contains(BootActions.Annul, a.Losses);
        Assert.Equal(Reach.Unreachable, Analyze(p).Current);
    }

    [Fact]
    public void RevealTargetsAndPausedProjectsAreNotAnalyzed()
    {
        var reveal = _catalog.Rules.Sources.First(a => a.Special == "Desecration").Id;
        Assert.Null(new RoutePlanner(_catalog).Analyze(Project("Rare", ["IncreasedLife5"], reveal)));
        var p = Project("Rare", ["IncreasedLife5"], "MovementVelocity5");
        Assert.Null(new RoutePlanner(_catalog).Analyze(p with { Target = p.Target with { Version = "old" } }));
    }

    // Merged states must be bisimilar: same key implies the same successor keys for every action.
    [Fact]
    public void MergedStatesHaveIdenticalSuccessorsUnderEveryEnabledAction()
    {
        var planner = new RoutePlanner(_catalog);
        var base_ = _catalog.Bases.Single(b => b.Id == BaseId);
        var pool = _catalog.Mods.Values.Where(a => a.Natural && a.Level <= 82 && a.Tags.Contains(base_.Tags[0])).ToArray();
        string[] targets = ["MovementVelocity5", "IncreasedLife9", "ColdResist8"];
        var p = With(Project("Normal", [], targets),
            d => d with { AllowRemoval = true, AllowOmens = true, AllowTiered = true, AllowBatch = true });
        var rng = new Random(7);
        var byKey = new Dictionary<string, List<(string[] Mods, Dictionary<CraftMethod, string[]> Next)>>();
        for (int i = 0; i < 600; i++)
        {
            var rarity = i % 3 == 0 ? "Magic" : "Rare";
            var mods = new List<Affix>();
            foreach (var side in new[] { "prefix", "suffix" })
            {
                int count = rng.Next(0, rarity == "Magic" ? 2 : 4);
                foreach (var a in pool.Where(a => a.Side == side).OrderBy(_ => rng.Next()))
                    if (mods.Count(m => m.Side == side) < count && !mods.Any(m => m.Groups.Intersect(a.Groups).Any()))
                        mods.Add(a);
            }
            if (mods.Count == 0) continue;
            var ids = mods.Select(a => a.Id).ToArray();
            var (key, next) = planner.Probe(p, rarity, ids);
            if (!byKey.TryGetValue(key, out var list)) byKey[key] = list = [];
            list.Add((ids, next));
        }
        var merged = byKey.Values.Where(l => l.Count > 1).ToArray();
        Assert.True(merged.Length >= 10, $"Only {merged.Length} merged keys sampled.");
        foreach (var group in merged)
        foreach (var other in group.Skip(1))
        {
            Assert.True(group[0].Next.Keys.ToHashSet().SetEquals(other.Next.Keys));
            foreach (var (method, next) in group[0].Next)
                Assert.True(next.SequenceEqual(other.Next[method]),
                    $"{method.Label}: [{string.Join(",", group[0].Mods)}] vs [{string.Join(",", other.Mods)}]");
        }
    }
}
