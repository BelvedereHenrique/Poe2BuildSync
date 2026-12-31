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
