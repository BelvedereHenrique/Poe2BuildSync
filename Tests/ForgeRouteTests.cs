using System.IO;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ForgeRouteTests
{
    private static SaleFamily Stat(string id,int weight=1)=>new(id,"+# to "+id,true,[id],[new(1,weight,1,1)]);
    private static readonly SaleFamily Life=Stat("Life"),Mana=Stat("Mana",8),Armour=Stat("Armour");
    private static readonly ForgeRules Rules=new(new("Rare",[]),[Life,Mana,Armour],[]);
    private static SaleScenario Sale=>new(Life,1,10,20,0,1,new Dictionary<string,decimal>{{"Exalted Orb",1}}){Depth=1};

    [Fact]
    public void AutomaticAdviceCountsOtherValuableRollsAndNeverStacksPrices()
    {
        var premium=Sale with {Hit=55};
        var cheap=Sale with {Target=Mana,Hit=15};
        var routes=ForgeRoutes.Evaluate(Rules,[cheap,premium],default,combine:true);
        var conservative=routes.Automatic(false)!;
        var plan=conservative.Report.Best!;
        // 10% at 55, 80% at 15, 10% at zero, less 10 as-is and 1 cost.
        Assert.Equal(6.5,plan.Outcome.Net,8);
        Assert.Equal(.9,plan.Outcome.Hit,8);
        Assert.Equal(.1,plan.Outcome.Loss,8);
        Assert.Equal(1,routes.Conservative[0].Outcome!.Net,8);
        Assert.Equal(7.6,routes.Automatic(true)!.Report.Best!.Outcome.Score,8);
        var trial=Rules.RepeatPolicy(plan,conservative.Scenario,5000,876,default);
        Assert.InRange(trial.Hits,4380,4620);
        var overlapping=premium with {Alternatives=[new(Life,1,16),new(Mana,1,15)]};
        Assert.Equal(6.5,Rules.Optimize(overlapping).Best!.Outcome.Net,8);
    }

    [Fact]
    public void ActualBootsCanPriceMultipleRollsAcrossAvailableMechanics()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        var basis=ProfitCatalog.Read(ItemSnapshot.Parse(ProfitTests.PandemoniumSpur)!,File.ReadAllText(path));
        var rules=basis.Sandbox!;
        var targets=basis.Pool!.Targets;
        var life=targets.Single(f=>f.Text=="+# to maximum Life");
        var sale=new SaleScenario(life,140,2,9,0,10_000_000_000,rules.Materials().ToDictionary(x=>x,x=>1m))
        {
            Alternatives=targets.Where(f=>f.Text.Contains("Cold Resistance") || f.Text.Contains("Fire Resistance") ||
                f.Text.Contains("increased Evasion and Energy Shield"))
                .Select(f=>new PricedRoll(f,f.Tiers.Max(t=>t.Low!.Value),50)).ToArray()
        };
        Assert.Equal(3,sale.Alternatives.Length);
        var report=rules.Optimize(sale);
        Assert.Contains(report.Plans,p=>p.Action=="Chaos Orb");
        foreach (var kind in new[]{ForgeProcess.Vaal,ForgeProcess.Desecrate,ForgeProcess.Mark})
            Assert.Contains(report.Plans,p=>p.Start!.Process==kind);
        var best=report.Plans.First();
        var trial=rules.RepeatPolicy(best,sale,3000,71,default);
        Assert.Equal(0,trial.Blocked);
        Assert.InRange(trial.Hits/3000d,best.Outcome.Hit-.05,best.Outcome.Hit+.05);
    }

    [Fact]
    public void MultipleOffersAtTheWellPriceOnlyTheBestAvailableRoll()
    {
        var well=ForgeEquipment.For("1","Amulet",false,81,[],[]);
        var rules=new ForgeRules(new("Rare",[]),[Life,Mana,Armour],[],well);
        var rib=rules.Choices(rules.Initial).First(m=>m.Process==ForgeProcess.Desecrate && m.Omen==null);
        var priced=Sale with {Costs=new Dictionary<string,decimal>{{rib.Currency,1}},Hit=50,Alternatives=[new(Mana,1,40)]};
        var outcome=rules.Optimize(priced).Plans.Single(x=>x.Start==rib).Outcome;
        Assert.Equal(1,outcome.Hit,8);
        Assert.Equal(39,outcome.Net,8);
    }

    [Fact]
    public void ProfitableTailCanBeatSellingOnlyForTheGambler()
    {
        var routes=ForgeRoutes.Evaluate(Rules,[Sale],default);
        Assert.Null(routes.Conservative[0].Report.Best);
        var plan=routes.Gamble[0].Report.Best!;
        Assert.Equal("Exalted Orb",plan.Action);
        Assert.Equal(-9,plan.Outcome.Net,8);
        Assert.Equal(.9,plan.Outcome.Loss,8);
        Assert.Equal(.1,plan.Outcome.Win,8);
        Assert.Equal(9,plan.Outcome.BestHitNet,8);
        Assert.Equal(.9,plan.Outcome.Score,8);
        Assert.Equal(-11,plan.Outcome.Worst,8);
        var noWin=Rules.Optimize(Sale with {Gamble=true,Hit=10});
        Assert.Equal(0,noWin.Best!.Outcome.Win);
        Assert.True(noWin.Best.Outcome.Net<0);
        Assert.Null(Rules.Optimize(Sale with {Budget=0,Gamble=true}).Best);
        Assert.Null(Rules.Optimize(Sale with {Costs=new Dictionary<string,decimal>(),Gamble=true}).Best);
    }

    [Fact]
    public void ObjectivesCanPickDifferentTargetsAndRepriceAfterAnActualRoll()
    {
        var premium=Sale with {Hit=55};
        var cheap=Sale with {Target=Mana,Hit=15};
        var routes=ForgeRoutes.Evaluate(Rules,[cheap,premium],default);
        Assert.Equal(Mana,routes.Conservative[0].Scenario.Target);
        Assert.Equal(Life,routes.Gamble[0].Scenario.Target);
        var tree=new ForgeHistory(Rules);
        tree.Roll(BootActions.Exalt,17,1);
        Assert.Equal("Budget reached",routes.Next(Rules,tree,null,default)().Stop);
        tree.Undo();
        var cap=Sale with {Depth=3,Budget=3};
        var other=ForgeRoutes.Evaluate(Rules,[cap],default);
        for (int seed=0;seed<20;seed++)
        {
            tree.Roll(BootActions.Exalt,seed,1);
            if (!tree.Item.Hits("Life",1)) break;
            tree.Undo();
        }
        var update=other.Next(Rules,tree,null,default)();
        var now=update.Gamble[0];
        Assert.Same(tree.Item,now.Scenario.Current);
        Assert.Equal(2,now.Scenario.Budget);
        Assert.Equal(2,now.Report.Depth);
        Assert.Equal(1,now.Report.Best!.Outcome.Hit,8);
        Assert.Equal(1000,Rules.RepeatPolicy(now.Report.Best,now.Scenario,1000,13,default).Hits);
    }

    [Fact]
    public void RiskLimitIsInclusiveAndOnlyAffectsConservativeRecommendations()
    {
        var rich=Sale with {Hit=500,MaxLossRisk=.5};
        var routes=ForgeRoutes.Evaluate(Rules,[rich],default);
        Assert.True(routes.Conservative[0].Report.OverRisk);
        Assert.Null(routes.Conservative[0].Report.Best);
        Assert.NotNull(routes.Gamble[0].Report.Best);
        Assert.NotNull(Rules.Optimize(rich with {MaxLossRisk=.9}).Best);
        var safer=Sale with {Target=Mana,Hit=16,MaxLossRisk=.5};
        routes=ForgeRoutes.Evaluate(Rules,[rich,safer],default);
        Assert.Equal(Mana,routes.Conservative[0].Scenario.Target);
        Assert.Equal(Life,routes.Gamble[0].Scenario.Target);
    }

    [Fact]
    public void GamblingContinuationCountsEarlierCostsAndCompletesTheWellForFree()
    {
        var well=ForgeEquipment.For("1","Amulet",false,81,[],[]);
        var rules=new ForgeRules(new("Rare",[]),[Life,Mana,Armour],[],well);
        var pending=rules.Initial with {Well=new("prefix",1),Offers=[new("Mana",true,"+1 to Mana",1),new("Life",true,"+1 to Life",1)]};
        var free=rules.Optimize(Sale with {Current=pending,Gamble=true,Budget=0});
        Assert.Equal("Life",free.Best!.Start!.MarkedId);
        Assert.Equal(0,free.Best.Outcome.Spend);
        var capped=Rules.Optimize(Sale with {Gamble=true,Budget=2,Depth=2,Hit=11.5m}).Best!;
        Assert.Equal(.05,capped.Outcome.Score,8);
        Assert.Equal(.1,capped.Outcome.Win,8);
    }
}
