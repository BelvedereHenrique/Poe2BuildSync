using System.IO;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ForgeTests
{
    [Theory]
    [InlineData("1","Ring","Auric Gold","Collarbone",false)]
    [InlineData("1","Belt","Incurable Hide","Collarbone",false)]
    [InlineData("4","Helmet (INT)","Incurable Hide","Rib",true)]
    [InlineData("8","Quiver","Sanguine Iron","Jawbone",false)]
    [InlineData("8","Shield (STR)","Incurable Hide","Rib",true)]
    [InlineData("7","Bow","Sanguine Iron","Jawbone",true)]
    public void EquipmentUsesOwnMaterialsAndGradeLimits(string group,string type,string mark,string bone,bool socket)
    {
        var eq=ForgeEquipment.For(group,type,true,81,[],[])!;
        Assert.Equal(socket,eq.Socket);
        Assert.Equal(mark,eq.Grades(true).First().Name);
        Assert.Equal(new[]{"Preserved "+bone,"Ancient "+bone},eq.Grades(false).Select(g=>g.Name));
        Assert.Equal(new[]{35,50},eq.Grades(true).Select(g=>g.Floor));
        Assert.Equal(3,(eq with {Level=64}).Grades(true).Count());
        Assert.Equal(new[]{0},(eq with {Level=20}).Grades(true).Select(g=>g.Floor));
        Assert.Equal(2,(eq with {Level=39}).Grades(false).Count());
    }

    [Fact]
    public void ScannedFracturesAndRevealedDesecrationsKeepTheirRestrictions()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        var data=File.ReadAllText(path);
        var raw=ItemSnapshotTests.Amulet.Replace("{ Prefix Modifier \"Gentian","{ Fractured Prefix Modifier \"Gentian")
            +"\n{ Desecrated Prefix Modifier (Tier: 1) }\n40(35-50)% increased Armour from Equipped Body Armour";
        var sale=ProfitCatalog.Read(ItemSnapshot.Parse(raw)!,data);
        Assert.True(sale.Sandbox!=null,sale.Note);
        Assert.Null(sale.Pool);
        var rules=sale.Sandbox!;
        var initial=rules.Initial;
        var locked=Assert.Single(initial.Mods,x=>x.Fractured);
        var mods=rules.Choices(initial).ToArray();
        Assert.DoesNotContain(mods,x=>x.Process is ForgeProcess.Mark or ForgeProcess.Desecrate);
        var after=rules.Apply(initial,mods.Single(x=>x.Process==ForgeProcess.Light),new(1))!;
        Assert.Contains(locked,after.Mods);
        Assert.DoesNotContain(after.Mods,x=>x.Desecrated);
        Assert.Contains(rules.Choices(after),x=>x.Currency=="Preserved Collarbone");
        Assert.Null(ProfitCatalog.Read(ItemSnapshot.Parse(raw+"\n--------\nCorrupted")!,data).Sandbox);
    }

    [Fact]
    public void EquipmentExchangeRecognizesAllSandboxSpecials()
    {
        var names=new BootCatalog().Rules.MarketIds.Values;
        Assert.Equal(names.Count,names.Distinct().Count());
        foreach (var (group,type) in new[]{("1","Ring"),("4","Helmet"),("7","Bow")})
        {
            var eq=ForgeEquipment.For(group,type,true,60,[],[]);
            var rules=new ForgeRules(Rules().Initial,Enumerable.Range(0,6).Select(Family).ToArray(),[],eq);
            foreach (var material in rules.Materials().Except(Rules().Materials()))
                Assert.Contains(material,names);
        }
    }

    [Fact]
    public void IdenticalPrefixAndSuffixRollsRestoreTheMarkedSide()
    {
        var eq=ForgeEquipment.For("1","Ring",false,80,[],[]);
        var item=new ForgeItem("Rare",[new("f0",true,"10% rarity",10),new("f3",false,"10% rarity",10)]);
        var rules=new ForgeRules(item,Enumerable.Range(0,6).Select(Family).ToArray(),[],eq);
        var tree=new ForgeHistory(rules);
        tree.Roll(rules.Choices(item).First(m=>m.MarkedId=="f3"),42,2);
        var restored=ForgeHistory.Restore(rules,new(Guid.NewGuid(),"",tree.Steps.ToArray(),0,null,null,""));
        Assert.Equal("suffix",Assert.Single(restored.Sequence()).Side);
        Assert.False(Assert.Single(restored.Item.Mods,m=>m.MarkFloor!=null).Prefix);
    }

    [Fact]
    public void MarkingLocksOnlyAfterReforgeAndProtectsAgainstEveryRemoval()
    {
        var eq=ForgeEquipment.For("1","Amulet",false,81,[],[]);
        var rules=new ForgeRules(Rules().Initial,Enumerable.Range(0,6).Select(Family).ToArray(),[],eq);
        var tree=new ForgeHistory(rules);
        CraftMethod Choose(ForgeProcess kind,string? id=null)=>rules.Choices(tree.Item).First(m=>m.Process==kind && m.MarkedId==id);
        tree.Roll(Choose(ForgeProcess.Mark,"f0"),5,2);
        Assert.Null(rules.Apply(tree.Item,BootActions.Annul,new(6)));
        Assert.DoesNotContain(rules.Choices(tree.Item),m=>m.MarkedId=="f0");
        tree.Roll(Choose(ForgeProcess.Mark,"f5"),6,2);
        tree.Roll(Choose(ForgeProcess.Reforge),7,0);
        Assert.Equal(4m,tree.Spend);
        var locked=tree.Item.Mods.Where(x=>x.Fractured).ToArray();
        Assert.Equal(2,locked.Length);
        Assert.Single(locked,x=>x.Prefix);
        Assert.DoesNotContain(rules.Choices(tree.Item),m=>m.Process==ForgeProcess.Mark);
        foreach (var m in rules.Choices(tree.Item).Where(m=>m.Removes))
        {
            var changed=rules.Apply(tree.Item,m,new(11))!;
            Assert.All(locked,x=>Assert.Contains(x,changed.Mods));
        }
        var bone=rules.Choices(tree.Item).First(m=>m.Process==ForgeProcess.Desecrate && m.Side=="suffix");
        tree.Roll(bone,5,3);
        Assert.Equal(5,tree.Item.Mods.Length);
        Assert.Equal("suffix",tree.Item.Well?.Side);
        Assert.All(tree.Item.Offers,m=>Assert.False(m.Prefix));
        var take=rules.Choices(tree.Item).First(m=>m.Process==ForgeProcess.Reveal);
        tree.Roll(take,14,0);
        Assert.Equal(6,tree.Item.Mods.Length);
        Assert.Single(tree.Item.Mods,x=>x.Desecrated);
        Assert.Null(rules.Apply(tree.Item,bone,new(5)));
        tree.Roll(Choose(ForgeProcess.Light),14,6);
        Assert.DoesNotContain(tree.Item.Mods,x=>x.Desecrated);
        Assert.All(locked,x=>Assert.Contains(x,tree.Item.Mods));
        Assert.Empty(tree.Item.Offers);
    }

    [Fact]
    public void ActualGeminiBowCanUpgradeExploreTheWellAndReopenCorruptionBranches()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        const string raw="""
            Item Class: Bows
            Rarity: Magic
            Emperor's Gemini Bow of the Phantom
            --------
            Item Level: 81
            --------
            { Implicit Modifier }
            Bow Attacks have +50% Surpassing chance to fire an additional Projectile
            --------
            { Prefix Modifier "Emperor's" (Tier: 2) }
            71% increased Physical Damage
            +165 to Accuracy Rating
            { Suffix Modifier "of the Phantom" (Tier: 1) }
            +31 to Dexterity
            """;
        var basis=ProfitCatalog.Read(ItemSnapshot.Parse(raw)!,File.ReadAllText(path));
        Assert.True(basis.Sandbox!=null,basis.Note);
        var rules=basis.Sandbox!;
        var tree=new ForgeHistory(rules);
        CraftMethod[] All()=>rules.Choices(tree.Item).ToArray();
        Assert.DoesNotContain(All(),m=>m.Process is ForgeProcess.Mark or ForgeProcess.Desecrate);
        tree.Roll(BootActions.Regal,9,1);
        Assert.Contains(All(),m=>m.Currency=="Sovereign Iron");
        Assert.DoesNotContain(All(),m=>m.Currency=="Crimson Iron");
        tree.Roll(All().First(m=>m.Currency=="Ancient Jawbone" && m.Side=="prefix"),22,4);
        Assert.Equal(3,tree.Item.Offers.Length);
        Assert.All(tree.Item.Offers,m=>Assert.True(m.Prefix && m.Desecrated && m.Tier>0));
        Assert.All(All(),m=>Assert.True(m.Process is ForgeProcess.Reveal or ForgeProcess.Echoes));
        tree.Roll(All().Single(m=>m.Process==ForgeProcess.Echoes),73,5);
        Assert.DoesNotContain(All(),m=>m.Process==ForgeProcess.Echoes);
        var choice=tree.Item.Offers.Last();
        tree.Roll(All().Single(m=>m.MarkedId==choice.Id),13,0);
        Assert.Contains(choice,tree.Item.Mods);
        Assert.DoesNotContain(All(),m=>m.Process==ForgeProcess.Mark && m.MarkedId==choice.Id);
        var scenarios=All().Where(m=>m.Currency=="Vaal Orb").ToArray();
        Assert.Equal(4,scenarios.Count(m=>m.Omen==null));
        Assert.Equal(3,scenarios.Count(m=>m.Omen=="Omen of Corruption"));
        Assert.DoesNotContain(scenarios,m=>m.Process==ForgeProcess.CorruptOnly && m.Omen!=null);
        foreach (var m in scenarios)
        {
            tree.Roll(m,37,2);
            Assert.False(string.IsNullOrWhiteSpace(tree.Item.Corruption));
            Assert.Empty(All());
            Assert.Null(rules.Apply(tree.Item,BootActions.Annul,new(4)));
            tree.Undo();
        }
        tree.Go(tree.Count-1);
        var draft=new ForgeDraft(Guid.NewGuid(),raw,tree.Steps.ToArray(),tree.Cursor,null,null,"");
        var json=System.Text.Json.JsonSerializer.Serialize(draft);
        var saved=ForgeHistory.Restore(rules,System.Text.Json.JsonSerializer.Deserialize<ForgeDraft>(json)!);
        Assert.Equal(12m,saved.Spend);
        Assert.Equal(tree.Item.Mods,saved.Item.Mods);
        Assert.Equal(tree.Item.Corruption,saved.Item.Corruption);
        saved.Go(1);
        Assert.Equal(tree.Steps[1].Item.Offers,saved.Item.Offers);
    }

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
