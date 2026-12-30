using System.IO;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ForgeTests
{
    private static SaleFamily Family(int i)=>new($"f{i}","+# to stat "+i,i<3,[$"g{i}"],[new(1,1,1,20)]);
    private static ForgeRules Rules(int n=6)=>new(new("Rare",Enumerable.Range(0,n).Select(i=>
        new ForgeMod($"f{i}",i<3,"Original "+i,null)).ToArray()),Enumerable.Range(0,6).Select(Family).ToArray(),[]);

    [Fact]
    public void FullItemsCanReplaceAndRecoverWithoutBreakingGroups()
    {
        var rules=Rules();
        Assert.True(rules.Blocked(rules.Initial,Family(1)));
        Assert.True(rules.Blocked(new("Rare",[rules.Initial.Mods[1]]),Family(1)));
        Assert.False(rules.Blocked(new("Rare",[rules.Initial.Mods[2]]),Family(1)));
        var choices=rules.Choices(rules.Initial).ToArray();
        Assert.DoesNotContain(BootActions.Exalt,choices);
        var chaos=choices.Single(m=>m.Omen=="Omen of Sinistral Erasure");
        var replaced=rules.Apply(rules.Initial,chaos,new(7))!;
        Assert.Equal(6,replaced.Mods.Select(x=>x.Id).Distinct().Count());
        Assert.All(replaced.Mods.Where(x=>!x.Prefix),m=>Assert.Null(m.Value));
        Assert.Single(replaced.Mods,x=>x.Value!=null);
        var empty=rules.Apply(rules.Initial,choices.Single(m=>m.Omen=="Omen of Greater Annulment"),new(1))!;
        Assert.Equal(4,empty.Mods.Length);
        var restored=rules.Apply(empty,rules.Choices(empty).Single(m=>m.Omen=="Omen of Greater Exaltation"),new(5))!;
        Assert.Equal(6,restored.Mods.Select(x=>x.Id).Distinct().Count());
        Assert.Equal(3,restored.Count(true));
    }

    [Fact]
    public void SavedForksRestoreCostsRollsAndCursorWithinProfileAndLeague()
    {
        var rules=Rules();
        var tree=new ForgeHistory(rules);
        tree.Roll(BootActions.Annul,78,2);
        tree.Roll(BootActions.Exalt,32,1);
        Assert.Equal(3,tree.Spend);
        tree.Undo();
        tree.Roll(BootActions.Annul,87,null);
        Assert.Null(tree.Spend);
        tree.Go(1);
        var profile=Guid.NewGuid();
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ProjectStore(Path.Combine(dir.FullName,"drafts.db"));
            var draft=new ForgeDraft(Guid.NewGuid(),"item",tree.Steps.ToArray(),tree.Cursor,"f1",7,"");
            store.SaveDraft(profile,"League","Item",draft);
            Assert.Empty(store.Drafts(profile,"Other"));
            Assert.Null(store.LoadDraft(Guid.NewGuid(),"League",draft.Id));
            var id=Assert.Single(store.Drafts(profile,"League")).Id;
            var saved=store.LoadDraft(profile,"League",id)!;
            var copy=ForgeHistory.Restore(rules,saved);
            Assert.Equal(3,copy.Count);
            Assert.Equal(3,copy.Spend);
            Assert.Equal(tree.Item.Mods,copy.Item.Mods);
            Assert.Equal(new[]{BootActions.Annul,BootActions.Exalt},copy.Sequence());
            copy.Go(2);
            Assert.Equal(4,copy.Item.Mods.Length);
            Assert.Throws<InvalidDataException>(()=>ForgeHistory.Restore(Rules(5),saved));
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void BatchTrialsCountBlockedPathsAndUseTheSameRollRules()
    {
        var rules=Rules();
        var trial=rules.Repeat([BootActions.Annul,BootActions.Suffix],"f5",1,3000,70,default);
        Assert.InRange(trial.Blocked,1350,1650);
        Assert.InRange(trial.Hits,430,570);
        Assert.Equal(trial,rules.Repeat([BootActions.Annul,BootActions.Suffix],"f5",1,3000,70,default));
        Assert.Throws<OperationCanceledException>(()=>rules.Repeat([BootActions.Annul],"f1",1,5,0,new(true)));
    }

    [Fact]
    public void FollowingTheExactPolicyReproducesItsHitProbability()
    {
        var life=new SaleFamily("life","+# to maximum Life",true,["life"],[new(1,1,100,120)]);
        var other=new SaleFamily("mana","+# to maximum Mana",true,["mana"],[new(1,3,10,20)]);
        var last=new SaleFamily("es","+# to maximum Energy Shield",true,["es"],[new(1,2,10,20)]);
        var pool=new SalePool("Amulet","Rare",1,3,3,[life,other,last],[]);
        var scenario=new SaleScenario(life,100,10,70,2,5,new Dictionary<string,decimal>{{"Exalted Orb",1}});
        var best=new ProfitPlanner(pool,scenario).Solve().Best!;
        var rules=new ForgeRules(new("Rare",[new("f0",true,"A",null),new("f3",false,"B",null),
            new("f4",false,"C",null),new("f5",false,"D",null)]),
            [..pool.Families,Family(0),Family(3),Family(4),Family(5)],[]);
        var one=rules.Repeat([BootActions.Exalt],"life",100,5000,44,default);
        var plan=rules.Repeat([BootActions.Exalt],"life",100,5000,44,default,best.FollowUp);
        Assert.True(plan.Hits>one.Hits);
        Assert.InRange(Math.Abs(plan.Hits/5000d-best.Outcome.Hit),0,.025);
        Assert.Equal(0,plan.Blocked);
    }

    [Fact]
    public void RealAmuletCanFillRemoveAndReplaceAcrossBranches()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        var data=File.ReadAllText(path);
        var raw=ItemSnapshotTests.Amulet;
        var rules=ProfitCatalog.Read(ItemSnapshot.Parse(raw)!,data).Sandbox!;
        Assert.Equal(new int?[]{6,3,4,2,2},rules.Initial.Mods.Select(m=>m.Tier));
        var tree=new ForgeHistory(rules);
        tree.Roll(BootActions.Exalt,41,1);
        Assert.Equal(6,tree.Item.Mods.Length);
        Assert.True(tree.Item.Mods.Last().Prefix);
        Assert.True(tree.Item.Mods.Last().Tier>0);
        var old=tree.Steps[0] with {Item=tree.Item with {Mods=tree.Item.Mods.Select(m=>m with {Tier=null}).ToArray()}};
        var restored=ForgeHistory.Restore(rules,new(Guid.NewGuid(),raw,[old],0,null,null,""));
        Assert.Equal(tree.Item.Mods,restored.Item.Mods);
        tree.Roll(rules.Choices(tree.Item).First(m=>m.Currency=="Chaos Orb"),77,2);
        Assert.Equal(6,tree.Item.Mods.Length);
        var full=ProfitCatalog.Read(ItemSnapshot.Parse(raw+"\n{ Prefix Modifier \"Healthy\" (Tier: 1) }\n+150 to maximum Life")!,data);
        Assert.NotNull(full.Sandbox);
        Assert.Null(full.Pool);
        Assert.Contains(BootActions.Annul,full.Sandbox.Choices(full.Sandbox.Initial));
        Assert.Null(ProfitCatalog.Read(ItemSnapshot.Parse(raw+"\n--------\nCorrupted")!,data).Sandbox);
    }

    [Fact]
    public void RanksDoNotShiftWhenHighTiersAreUnavailableOrAnEssenceForcesARoll()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        var data=File.ReadAllText(path);
        const string raw="Item Class: Amulets\nRarity: Normal\nAzure Amulet\n--------\nItem Level: 81";
        var basis=ProfitCatalog.Read(ItemSnapshot.Parse(raw)!,data);
        var mana=basis.Pool!.Families.Single(f=>f.Text=="+# to maximum Mana");
        Assert.Equal(2,mana.Tiers.Last().Rank);
        Assert.Equal(6,mana.Tiers.Single(t=>t.Low==90).Rank);
        var magic=ItemSnapshot.Parse("Item Class: Amulets\nRarity: Magic\nGentian Azure Amulet\n--------\nItem Level: 80\n--------\n{ Prefix Modifier \"Gentian\" (Tier: 6) }\n+97(90-104) to maximum Mana")!;
        var rules=ProfitCatalog.Read(magic,data).Sandbox!;
        var essence=rules.Choices(rules.Initial).Single(x=>x.Currency=="Greater Essence of the Body");
        Assert.Null(rules.PreviewGrant(BootActions.Regal));
        Assert.Equal("+100–119 to maximum Life",rules.PreviewGrant(essence)?.Text);
        var upgraded=rules.Apply(rules.Initial,essence,new(7))!;
        Assert.Equal(new int?[]{6,3},upgraded.Mods.Select(m=>m.Tier));
    }
}
