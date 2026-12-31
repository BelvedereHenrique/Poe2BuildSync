using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public class ProfitTests
{
    internal static void CheckControls(CraftingView craft,ProjectStore store,Action pump,Action<string> shot)
    {
        var old=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try { CheckPage(craft,store,pump,shot); }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }

    private static void CheckPage(CraftingView craft,ProjectStore store,Action pump,Action<string> shot)
    {
        void Complete(Task task)
        {
            var start=DateTime.UtcNow;
            while (!task.IsCompleted && DateTime.UtcNow-start<TimeSpan.FromSeconds(10)) { pump(); Thread.Sleep(2); }
            Assert.True(task.IsCompleted);
            task.GetAwaiter().GetResult();
            pump();
        }
        var session=craft.Session;
        var view=craft.Profit;
        pump();
        Assert.False(craft.Session.Tablets);
        Assert.True(view.IsVisible);
        Assert.Contains(ToolGuides.Crafting(craft),tip=>tip.Find()==view.Example);
        shot("profit-intro");
        static IEnumerable<string> CardText(DependencyObject parent,string name="MaterialEffect")
        {
            if (parent is TextBlock text && text.Name==name && text.IsVisible) yield return text.Text;
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach (var line in CardText(VisualTreeHelper.GetChild(parent,i),name)) yield return line;
        }
        string[] Tiers()=>view.AffixList.Children.OfType<System.Windows.Controls.DockPanel>()
            .Select(panel=>((System.Windows.Controls.TextBlock)panel.Children[0]).Text).ToArray();
        Complete(view.ExampleCraft(true));
        void Choose(int index=0)
        {
            Assert.Null(view.Method.SelectedValue);
            Assert.False(view.TryRoll.IsEnabled);
            view.Method.SelectedIndex=index;
            pump();
            Assert.True(view.TryRoll.IsEnabled);
        }
        void ClearSelection()
        {
            var card=(ListBoxItem)view.Method.ItemContainerGenerator.ContainerFromIndex(view.Method.SelectedIndex);
            card.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
                System.Windows.Input.MouseButton.Left){RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent});
            pump();
            Assert.Null(view.Method.SelectedValue);
            Assert.False(view.TryRoll.IsEnabled);
            Assert.False(view.Figures.IsVisible);
        }
        var pinned=view.AdviceTitle.Text;
        Assert.Null(view.Method.SelectedItem);
        Assert.True(view.UseAdvice.IsVisible,view.Status.Text);
        Click(view.UseAdvice);
        Assert.Equal(pinned,((CraftMethod)view.Method.SelectedValue).Label);
        var suggested=(ListBoxItem)view.Method.ItemContainerGenerator.ContainerFromIndex(view.Method.SelectedIndex);
        Assert.True(((FrameworkElement)suggested.Template.FindName("SuggestedStar",suggested)).IsVisible);
        ClearSelection();
        view.Essences.IsChecked=true;
        Choose(4);
        Assert.True(view.Essences.IsChecked);
        Assert.Equal(6,view.Method.Items.Count);
        var effects=CardText(view.Method).ToArray();
        Assert.Equal(6,effects.Length);
        Assert.Contains("+100–119 to maximum Life",effects);
        Assert.Contains("+25–34 to maximum Mana",effects);
        Assert.All(effects,text=>Assert.Contains("to maximum",text));
        Assert.Contains("Greater Essence of the Body",view.ActionEffect.Text);
        Assert.Equal(new[]{"T2"},Tiers());
        shot("sandbox-magic");
        view.Method.SelectedIndex=1;
        Assert.Contains("Lesser Essence of the Mind",view.ActionEffect.Text);
        view.Omens.IsChecked=true;
        pump();
        Assert.Contains("Adds a prefix · Magic → Rare",CardText(view.Method));
        Assert.Contains("Adds a suffix · Magic → Rare",CardText(view.Method));
        Assert.Equal(pinned,view.AdviceTitle.Text);
        Choose();
        shot("sandbox-coronation");
        ClearSelection();
        void CheckSelection()
        {
            pump();
            for (int i=0;i<view.Method.Items.Count;i++)
            {
                var card=(ListBoxItem)view.Method.ItemContainerGenerator.ContainerFromIndex(i);
                var tick=(FrameworkElement)card.Template.FindName("SelectedTick",card);
                Assert.Equal(i==view.Method.SelectedIndex,tick.IsVisible);
            }
        }
        CheckSelection();
        view.Method.SelectedIndex=1;
        CheckSelection();
        Assert.Contains("Coronation",view.ActionEffect.Text);
        Click(view.RemoveOmen);
        Assert.True(view.Orbs.IsChecked);
        Assert.False(view.RemoveOmen.IsVisible);
        Assert.Equal(BootActions.Regal,view.Method.SelectedValue);
        Assert.False(view.Forgemark.IsEnabled);
        Assert.True(view.Method.SelectedValue is CraftMethod {Omen:null,Grants:null});
        view.Essences.IsChecked=true;
        Choose(4);
        Assert.Equal("Greater Essence of the Body",((CraftMethod)view.Method.SelectedValue).Currency);
        Click(view.TryRoll);
        Assert.Equal("Target reached",view.Suggestion.Text);
        Assert.Contains("Rare",view.ForgeBase.Text);
        Assert.Equal(new[]{"T3","T2"},Tiers());
        Assert.False(view.Essences.IsEnabled);
        shot("sandbox-essence-hit");
        Click(view.Before);
        Assert.Equal(new[]{"T2"},Tiers());
        Click(view.Before);
        Assert.False(view.TryRoll.IsEnabled);
        Assert.Null(view.Method.SelectedItem);
        Complete(view.ExampleCraft());
        view.Corrupt.IsChecked=true;
        Choose();
        var vaalRisk=view.Risk.Text;
        var vaalProfit=view.AvgGain.Text;
        Assert.True(view.Figures.IsVisible);
        view.Method.SelectedIndex=3;
        pump();
        Assert.Equal(vaalRisk,view.Risk.Text);
        Assert.Equal(vaalProfit,view.AvgGain.Text);
        Assert.Contains("every outcome",view.Reason.Text);
        ClearSelection();
        view.Forgemark.IsChecked=true;
        CheckSelection();
        Choose();
        Assert.True(view.Repeat.IsVisible);
        Assert.True(view.Figures.IsVisible,view.Status.Text);
        ClearSelection();
        Choose();
        shot("sandbox-forgemark");
        Click(view.TryRoll);
        Choose();
        Assert.Equal(ForgeProcess.Reforge,((CraftMethod)view.Method.SelectedValue).Process);
        shot("sandbox-marked");
        Click(view.TryRoll);
        Assert.False(view.Forgemark.IsEnabled);
        shot("sandbox-fractured");
        Click(view.UndoRoll);
        Click(view.UndoRoll);
        view.Desecrate.IsChecked=true;
        CheckSelection();
        view.Method.SelectedIndex=1;
        CheckSelection();
        shot("sandbox-bones");
        Click(view.RemoveOmen);
        Assert.Equal("Preserved Collarbone",((CraftMethod)view.Method.SelectedValue).Label);
        view.Method.SelectedIndex=1;
        Click(view.TryRoll);
        Choose();
        Assert.Equal(ForgeProcess.Reveal,((CraftMethod)view.Method.SelectedValue).Process);
        Assert.Contains("Well of Souls",view.Suggestion.Text);
        Assert.InRange(view.Method.Items.Count,2,4);
        shot("sandbox-well");
        Click(view.TryRoll);
        Assert.True(view.Desecrate.IsEnabled);
        view.Desecrate.IsChecked=true;
        Choose();
        Assert.Equal(ForgeProcess.Light,((CraftMethod)view.Method.SelectedValue).Process);
        Click(view.RemoveOmen);
        Assert.Equal(BootActions.Annul,view.Method.SelectedValue);
        view.Corrupt.IsChecked=true;
        Choose(3);
        CheckSelection();
        Assert.Equal(ForgeProcess.Enchant,((CraftMethod)view.Method.SelectedValue).Process);
        view.Method.SelectedIndex=5;
        Assert.Contains("Omen of Corruption",view.ActionEffect.Text);
        Click(view.RemoveOmen);
        Assert.Equal(3,view.Method.SelectedIndex);
        shot("sandbox-vaal");
        Click(view.TryRoll);
        Assert.Contains("Dexterity",view.Suggestion.Text);
        Assert.False(view.TryRoll.IsVisible);
        Assert.False(view.Categories.IsVisible);
        shot("sandbox-corrupted");
        Click(view.UndoRoll);
        Assert.True(view.Categories.IsVisible);
        Assert.True(view.Corrupt.IsChecked);
        Assert.Equal(3,view.Method.SelectedIndex);
        Complete(view.ExampleCraft());
        Assert.False(view.Check.IsVisible);
        Assert.NotEmpty(view.Decision.Children);
        Assert.True(view.Bench.IsVisible);
        Choose(1);
        Assert.NotEmpty(view.Risk.Text);
        Assert.Contains("2 Ex  ·  Prefers mod level 35+",CardText(view.Method,"MaterialDetail"));
        Assert.Contains("4 Ex  ·  Prefers mod level 50+",CardText(view.Method,"MaterialDetail"));
        Assert.Equal("",view.Budget.Text);
        shot("sandbox");
        view.Width=700;
        view.Height=490;
        pump();
        shot("sandbox-compact");
        Assert.True(view.BenchScroll.ScrollableHeight>0);
        Assert.True(view.TryRoll.TranslatePoint(new(0,0),view).Y+view.TryRoll.ActualHeight<=view.ActualHeight);
        Assert.True(view.Method.ActualWidth<=view.BenchScroll.ViewportWidth+5);
        Assert.True(((ListBoxItem)view.Method.ItemContainerGenerator.ContainerFromIndex(0)).ActualWidth>view.Method.ActualWidth*.9);
        view.BenchScroll.ScrollToVerticalOffset(view.Categories.TranslatePoint(new(0,0),view.BenchScroll).Y);
        pump();
        shot("sandbox-compact-cards");
        view.BenchScroll.ScrollToTop();
        view.Width=view.Height=double.NaN;
        pump();
        void Click(System.Windows.Controls.Button b)
        {
            Assert.True(b.IsVisible && b.IsEnabled,b.Name);
            b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            pump();
        }
        Complete(view.RepeatPath(default));
        Assert.NotEmpty(view.Trials.Children);
        shot("trials");
        view.Omens.IsChecked=true;
        pump();
        Choose();
        Assert.True(view.Method.SelectedValue is CraftMethod {Omen:not null});
        var omens=CardText(view.Method).ToArray();
        Assert.Equal(view.Method.Items.Count,omens.Length);
        Assert.Contains("Adds a prefix",omens);
        Assert.Contains("Adds a suffix",omens);
        Assert.Contains("Adds 2 modifiers",omens);
        Assert.Contains("Removes 2 random modifiers",omens);
        Assert.Contains("Removes a random prefix, then rolls a new modifier",omens);
        Assert.Contains("Removes a random suffix",omens);
        shot("sandbox-omens");
        view.Orbs.IsChecked=true;
        pump();
        var rareAdvice=view.AdviceTitle.Text;
        view.Method.SelectedValue=BootActions.All.Single(m=>m.Currency=="Chaos Orb" && m.Omen==null);
        pump();
        Assert.Contains("Chaos Orb",view.Suggestion.Text);
        Assert.True(view.Figures.IsVisible);
        Assert.Equal(rareAdvice,view.AdviceTitle.Text);
        Click(view.TryRoll);
        Assert.Contains("Chaos Orb",view.PreviewName.Text);
        Assert.Equal(4,Tiers().Length);
        Assert.DoesNotContain("—",Tiers());
        shot("replacement");
        Click(view.Before);
        Assert.Contains("Before",view.PreviewName.Text);
        Click(view.UndoRoll);
        Assert.Equal(new[]{"T3","T2","T2"},Tiers());
        Assert.False(view.UndoRoll.IsEnabled);
        Click(view.TryRoll);
        Assert.Equal(3,view.Timeline.Children.Count);
        Click(view.SwitchMode);
        Assert.True(view.Workspace.IsVisible);
        shot("profit-example");
        view.Rolls.IsExpanded=true;
        view.Grade.SelectedIndex=2;
        pump();
        Assert.Equal(3,view.PoolRows.Children.Count);
        view.Rolls.IsExpanded=false;
        view.Hit.Text="20";
        Assert.Empty(view.Decision.Children);
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is {} path)
        {
            view.Download=_=>Task.FromResult(File.ReadAllText(path));
            store.Cache(new ExchangeHour(ExchangeHour.LastHour,new(){{"Standard",[new("Exalted Orb","Chaos Orb",50,2)]}}));
            int calls=0;
            view.Search=(league,filters,_,_)=>
            {
                calls++;
                var listings=Enumerable.Range(1,5).Select(i=>new MarketListing(calls==1?10:1000,"exalted",default,
                    "Test","Azure Amulet",81){Seller="seller"+i,FrameType=2}).ToArray();
                return Task.FromResult(new MarketCheck(league,"","",5,listings,DateTimeOffset.UtcNow));
            };
            Complete(view.Import(ItemSnapshotTests.Amulet));
            Assert.Equal(2,calls);
            Assert.True(view.Bench.IsVisible);
            Assert.Equal(new[]{"T6","T3","T4","T2","T2"},Tiers());
            shot("sandbox-amulet");
            Complete(view.Import(ItemSnapshotTests.Amulet));
            Assert.Equal(2,calls);
            Choose();
            Click(view.TryRoll);
            Click(view.NewItem);
            Assert.True(view.Resume.IsVisible);
            Assert.Equal(2,view.DraftPicker.Items.Count);
            var entry=(ForgeEntry)view.DraftPicker.SelectedItem;
            var draft=store.LoadDraft(session.Profile,"Standard",entry.Id)!;
            Assert.Single(draft.Steps);
            calls=0;
            Complete(view.Import(draft.Raw,draft));
            Assert.True(view.UndoRoll.IsEnabled);
            Click(view.UndoRoll);
            Click(view.SwitchMode);
            Assert.True(view.TargetGroup.IsVisible,view.Notice.Text);
            Assert.True(view.Check.IsVisible);
            view.Rolls.IsExpanded=true;
            pump();
            shot("profit-rolls");
            view.Rolls.IsExpanded=false;
            Assert.Equal(2,calls);
            Assert.Equal("10",view.Sell.Text);
            Assert.Equal("1000",view.Hit.Text);
            Assert.True(view.Decision.Children.Count>0,view.Status.Text);
            shot("profit-amulet");
            view.MinLevel.Text="75";
            Assert.Empty(view.Evidence.Children);
            Assert.Empty(view.Hit.Text);
            Assert.Empty(view.Decision.Children);
            var pending=new TaskCompletionSource<MarketCheck>();
            view.Search=(_,_,_,_)=>pending.Task;
            var check=view.CheckMarket();
            view.Cancel.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            pending.SetResult(new("Standard","","",0,[],DateTimeOffset.UtcNow));
            Complete(check);
            Assert.Empty(view.Evidence.Children);
            Assert.Empty(view.Decision.Children);
        }
        Click(view.NewItem);
        Assert.Equal(session,craft.Session);
        Assert.True(view.Intro.IsVisible);
        Assert.False(view.SwitchMode.IsVisible);
        Assert.False(view.Workspace.IsVisible);
        Assert.False(view.Bench.IsVisible);
    }

    private static readonly SaleFamily Life=new("life","+# to maximum Life",true,["life"],
        [new(1,2,10,19),new(60,1,140,159)]);
    private static readonly SaleFamily Mana=new("mana","+# to maximum Mana",true,["mana"],[new(1,1,10,19)]);
    private static readonly SaleFamily Cold=new("cold","+#% to Cold Resistance",false,["cold"],[new(1,2,10,19)]);
    private static SalePool Rare => new("Azure Amulet","Rare",2,3,3,[Life,Mana,Cold],[]);
    private static SaleScenario Sale => new(Life,140,10,70,2,5,new Dictionary<string,decimal>{{"Exalted Orb",1}});

    [Fact]
    public void OneOpenPrefixCostsItsFullOpportunityValueAndMissesAreNotFree()
    {
        var report=new ProfitPlanner(Rare,Sale).Solve();
        var plan=Assert.Single(report.Plans);
        Assert.Equal("Exalted Orb",plan.Action);
        Assert.Equal(.25,plan.Outcome.Hit,9);
        Assert.Equal(8,plan.Outcome.Net,9);
        Assert.Equal(-9,plan.Outcome.Worst,9);
        Assert.Equal(.75,plan.Outcome.Loss,9);
        Assert.Contains("Perfect Exalted Orb",report.Missing);
        Assert.Null(new ProfitPlanner(Rare,Sale with {Hit=30}).Solve().Best);
        Assert.NotNull(new ProfitPlanner(Rare,Sale with {Hit=50}).Solve().Best);
        Assert.Null(new ProfitPlanner(Rare,Sale with {Hit=50,Cautious=true}).Solve().Best);
        Assert.Equal(1,ProfitPlanner.Rolls(Rare,0).Sum(r=>r.Probability),9);
        Assert.Equal(.5,ProfitPlanner.Rolls(Rare,50).Single(r=>r.Family==Life).Probability,9);
        Assert.Empty(new ProfitPlanner(Rare,Sale with {Budget=0}).Solve().Plans);
    }

    [Fact]
    public void BellmanStopsOnBadTierAndHitButContinuesAfterUnrelatedRoll()
    {
        var pool=Rare with {Prefixes=1};
        var a=new ProfitPlanner(pool,Sale).Solve().Best!;
        Assert.Equal(.25+.25/3,a.Outcome.Hit,9);
        Assert.Equal(1.25,a.Outcome.Spend,9);
        Assert.Equal(1,a.Branches.Sum(b=>b.Chance),9);
        Assert.Contains(a.Branches,b=>b.Next=="Exalted Orb" && b.Chance==.25);
        Assert.Contains(a.Branches,b=>b.Next=="Stop" && b.Chance==.5);
        var capped=new ProfitPlanner(pool,Sale with {Budget=1}).Solve().Best!;
        Assert.Equal(.25,capped.Outcome.Hit,9);
        Assert.Equal(1,capped.Outcome.Spend,9);
        var overlap=Mana with {Groups=["mana","life"]};
        Assert.Equal(.25,new ProfitPlanner(pool with {Families=[Life,overlap]},Sale).Solve().Best!.Outcome.Hit,9);
    }

    [Fact]
    public void TierFloorsOmensAndAtomicMultiRollsHaveDistinctCosts()
    {
        var prices=new Dictionary<string,decimal>{{"Exalted Orb",1},{"Perfect Exalted Orb",3},
            {"Omen of Greater Exaltation",2},{"Omen of Sinistral Exaltation",1}};
        var report=new ProfitPlanner(Rare with {Suffixes=2},Sale with {Costs=prices}).Solve();
        var perfect=report.Plans.Single(p=>p.Action=="Perfect Exalted Orb");
        Assert.Equal(.25+.5*.25,perfect.Outcome.Hit,9);
        var side=report.Plans.Single(p=>p.Action.Contains("Sinistral"));
        Assert.Equal(2,side.FirstCost);
        Assert.Equal(.25,side.Outcome.Hit,9);
        var both=report.Plans.Single(p=>p.Action.Contains("Greater Exaltation"));
        Assert.Equal(3,both.Outcome.Spend,9);
        Assert.Equal(1d/6+2d/6*.25,both.Outcome.Hit,9);
    }

    [Fact]
    public void NormalMustReachRareAndCostsAllMaterialsIncludingEssence()
    {
        var pool=new SalePool("Base","Normal",0,0,3,[Life,Mana,Cold,Cold with { Id="fire",Groups=["fire"] }],
            [new("Greater Essence of the Body","life",60)]);
        var costs=new Dictionary<string,decimal>{{"Orb of Transmutation",1},{"Greater Essence of the Body",2},
            {"Orb of Alchemy",4},{"Regal Orb",1}};
        var plans=new ProfitPlanner(pool,Sale with {Costs=costs}).Solve().Plans;
        var alchemy=plans.Single(p=>p.Action=="Orb of Alchemy");
        Assert.Equal(1d/3,alchemy.Outcome.Hit,9);
        Assert.Equal(4,alchemy.Outcome.Spend,9);
        var trans=plans.Single(p=>p.Action=="Orb of Transmutation");
        Assert.Equal(.75,trans.Outcome.Hit,9);
        Assert.Equal(1+5d/8*2+1d/8,trans.Outcome.Spend,9);
        Assert.Empty(new ProfitPlanner(pool,Sale with {Costs=costs,Budget=1}).Solve().Plans);
    }

    [Fact]
    public void ScopedQueriesAndSamplesExcludeRepeatedSellersWrongBaseAndUnconvertibleOffers()
    {
        var item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
        var scope=new ProfitMarket(item,"Azure Amulet",75,85,[],Life,140);
        var query=PriceItem.Query(scope.Filters(true),new Dictionary<string,TradeStat[]>
            {["explicit:# to maximum life"]=[new("explicit.1","+# to maximum Life")]});
        using var doc=JsonDocument.Parse(query);
        var q=doc.RootElement.GetProperty("query");
        Assert.Equal("Azure Amulet",q.GetProperty("type").GetString());
        Assert.Equal(140,q.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
        Assert.DoesNotContain(scope.Filters(false),f=>f.Group=="stat:explicit");
        MarketListing Offer(int price,string name) => new(price,"exalted",default,"","Azure Amulet",81)
            { Seller=name,FrameType=2 };
        MarketCheck market=new("Test","","",100,[Offer(1,"a"),Offer(3,"A"),Offer(10,"b"),Offer(11,"c"),
            Offer(2,"d") with {Currency="divine"},Offer(3,"e") with {Base="Other"},Offer(1,"f") with {Level=66}],DateTimeOffset.UtcNow);
        var sample=scope.Summarize(market,true,null,5);
        Assert.Equal(10,sample.Estimate);
        Assert.Equal(3,sample.Prices.Length);
        Assert.Null(scope.Summarize(market with {Listings=market.Listings[..3]},true,null,5).Estimate);
    }

    [Fact]
    public void LocalCommunityDataSmoke()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_PROFIT_CATALOG") is not {} path) return;
        var json=File.ReadAllText(path);
        var item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
        var info=ProfitCatalog.Read(item,json);
        Assert.True(info.Pool!=null,info.Note);
        var pool=info.Pool;
        Assert.Equal(2,pool.Prefixes);
        Assert.Equal(3,pool.Suffixes);
        Assert.True(pool.Targets[0].Prefix);
        Assert.Contains(pool.Targets,t=>!t.Prefix);
        Assert.DoesNotContain(pool.Targets,t=>t.Text==Mana.Text);
        var life=pool.Targets.First(t=>t.Text==Life.Text);
        Assert.NotEmpty(new ProfitPlanner(pool,Sale with {Target=life}).Solve().Plans);
        var locked=ItemSnapshot.Parse(ItemSnapshotTests.Amulet+"\n--------\nCorrupted")!;
        Assert.Null(ProfitCatalog.Read(locked,json).Pool);
        var magic=ItemSnapshot.Parse("Item Class: Amulets\nRarity: Magic\nGentian Azure Amulet\n--------\nItem Level: 80\n--------\n{ Prefix Modifier \"Gentian\" (Tier: 6) }\n+97(90-104) to maximum Mana")!;
        var magicInfo=ProfitCatalog.Read(magic,json);
        Assert.Equal("Azure Amulet",magicInfo.Name);
        Assert.True(magicInfo.Pool!=null,magicInfo.Note);
        Assert.Contains(magicInfo.Pool.Grants,g=>g.Currency=="Greater Essence of the Body");
        Assert.DoesNotContain(magicInfo.Pool.Grants,g=>g.Currency=="Greater Essence of the Mind");
        foreach (var (group,name) in new[]{("Amulets","Azure Amulet"),("Helmets","Warmonger Greathelm"),
            ("Daggers","Ornate Knife"),("Two Hand Maces","Giant Maul"),("Rings","Sapphire Ring")})
        {
            var raw=$"Item Class: {group}\nRarity: Normal\n{name}\n--------\nItem Level: 80";
            var normal=ProfitCatalog.Read(ItemSnapshot.Parse(raw)!,json);
            Assert.True(normal.Pool!=null,name+" "+normal.Note);
            Assert.NotEmpty(normal.Pool.Targets);
            Assert.DoesNotContain(normal.Pool.Grants,g=>g.Currency=="Essence of Hysteria");
            var target=normal.Pool.Targets[0];
            var scenario=Sale with {Target=target,Minimum=target.Tiers.Last().Low!.Value,
                Costs=ProfitPlanner.Materials(normal.Pool).ToDictionary(k=>k,_=>1m)};
            Assert.Contains(new ProfitPlanner(normal.Pool,scenario).Solve().Plans,p=>p.Action=="Orb of Alchemy");
        }
    }
}
