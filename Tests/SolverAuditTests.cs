using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class SolverAuditTests
{
    private sealed class Fork : ICraftModel<int,string>
    {
        public bool Goal(int s) => s == 4;
        public IEnumerable<Move<int,string>> Moves(int s) => s switch
        {
            0 => [new("branch",[new(1,.5),new(2,.5)],.1)],
            1 => [new("cheap",[new(3,1)],9.2)],
            2 => [new("dear",[new(3,1)],9.8)],
            3 => [new("finish",[new(4,1)],10.5)],
            _ => []
        };
    }

    [Theory]
    [InlineData(1,true)]
    [InlineData(2,false)]
    public void BudgetCacheNeverSharesAnAffordabilityDecision(int seed,bool highFirst)
    {
        var g = CraftGraph<int,string>.Explore(new Fork(),0);
        var plan = g.Plan((_,e)=>e.Cost,20,20);
        var state = g.States.ToList().IndexOf(3);
        Assert.Equal(highFirst ? 0 : -1,plan.Choose(state,highFirst ? 10.7 : 10.1));
        Assert.Equal(highFirst ? -1 : 0,plan.Choose(state,highFirst ? 10.1 : 10.7));
        Assert.Equal(0,plan.Choose(state,10.5));
        Assert.Equal(-1,plan.Choose(state,0));
        var trials = plan.Trials(1000,seed);
        Assert.InRange(trials.Finished.Length,430,570);
        Assert.All(trials.Finished,t=>Assert.Equal(19.8,t,9));
        Assert.Equal(0,plan.Truncated);
    }

    private sealed class Partial : ICraftModel<int,string>
    {
        public bool Goal(int s) => s == 1;
        public IEnumerable<Move<int,string>> Moves(int s) => s == 0
            ? [new("fork",[new(1),new(2)])] : [new("finish",[new(1)])];
    }

    [Fact]
    public void UnknownBranchCannotProveLoss()
    {
        var partial = CraftGraph<int,string>.Explore(new Partial(),0,1);
        Assert.False(partial.Complete);
        Assert.Equal(Reach.Possible,partial.Reach(0));
        Assert.Equal(MoveSafety.Unknown,partial.Safety(0,0));
        Assert.DoesNotContain("unreachable",CraftAnalysis.Describe(partial.Reach(0),0));
        var full = CraftGraph<int,string>.Explore(new Partial(),0);
        Assert.Equal(Reach.Sure,full.Reach(0));
        Assert.Equal(2,full.SureSteps(0));
    }

    [Fact]
    public void EstimatesNeverRoundAMissAwayOrDropTheOnlyStrategy()
    {
        Assert.DoesNotContain("100%",CraftStrategy.Percent(3990d/4000));
        Assert.DoesNotContain("100%",CraftStrategy.TrialPercent(1));
        Assert.True(CraftStrategy.IncludeBudget(.005,[]));
        Assert.True(CraftStrategy.IncludeBudget(0,[]));
    }

    [Fact]
    public void ForgesRequirePermissionLevelAndNoProtectedRolls()
    {
        var planner = new RoutePlanner(new BootCatalog());
        var details = new CraftDetails();
        Assert.Empty(planner.AllowedForges(details,60));
        details = details with { AllowRemoval = true };
        Assert.Equal(OddsModel.ScarletHide, Assert.Single(planner.AllowedForges(details,60)));
        details = details with { AllowTiered = true };
        Assert.Equal(2,planner.AllowedForges(details,40).Length);
        Assert.Equal(3,planner.AllowedForges(details,60).Length);
        Assert.Equal(new[] { OddsModel.IncurableHide, OddsModel.UndyingHide },planner.AllowedForges(details,65));
        Assert.Empty(planner.AllowedForges(details with { Locks = [new Evidence("Prefix","Keep")] },60));
    }

    private static Affix Mod(string id,string side) => new(id,id,[id],side,1,[],[],id,1);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASealedGroupStaysBlockedAndEchoCostsOnlyOnMiss(bool merge)
    {
        Affix[] pool = [Mod("goal","prefix"),Mod("other","prefix"),Mod("a","suffix"),Mod("b","suffix"),Mod("c","suffix")];
        var model = new OddsModel(pool,pool.ToDictionary(a=>a.Id),["goal"],[],pool.ToDictionary(a=>a.Id,_=>1),
            _=>1,null,merge,new(60,_=>1,[],false,[OddsModel.PreservedRib],false,true));
        var start = model.Encode("Rare",pool.Skip(2),new HashSet<string>());
        var first = Assert.Single(model.Moves(start));
        Assert.Equal(1,first.Cost);
        var miss = first.Branches.Single(b=>!model.Goal(b.State));
        var echo = Assert.Single(model.Moves(miss.State));
        Assert.Equal(OddsModel.Echo,echo.Action);
        Assert.Equal(1,echo.Cost);
        var graph = CraftGraph<ulong,CraftMethod>.Explore(model,start);
        foreach (var (budget,expected) in new[]{(1.5,.875),(2d,.984375)})
        {
            var plan = graph.Plan((_,e)=>e.Cost,budget,60);
            var results = plan.Trials(10000,1);
            Assert.InRange(results.Finished.Length/10000d,expected-.015,expected+.015);
            Assert.All(results.Finished,t=>Assert.True(t<=budget));
        }
        var exaltModel = new OddsModel(pool,pool.ToDictionary(a=>a.Id),["goal"],[BootActions.Exalt],pool.ToDictionary(a=>a.Id,_=>1),
            _=>1,null,merge,new(60,_=>1,[],false,[OddsModel.PreservedRib],false,true));
        var rib = exaltModel.Moves(exaltModel.Encode("Rare",pool.Skip(2),new HashSet<string>())).Single(m=>m.Action.Reveals);
        var failed = rib.Branches.Single(b=>!exaltModel.Goal(b.State));
        var exalt = exaltModel.Moves(failed.State).Single(m=>m.Action==BootActions.Exalt);
        Assert.True(exaltModel.Goal(Assert.Single(exalt.Branches).State));
    }
}
