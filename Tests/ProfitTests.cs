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
    internal const string PandemoniumSpur="""
        Item Class: Boots
        Rarity: Rare
        Pandemonium Spur
        Quickslip Shoes
        --------
        Evasion Rating: 134
        Energy Shield: 41
        --------
        Requires: Level 75, 56 Dex, 56 Int
        --------
        Sockets: S
        --------
        Item Level: 80
        --------
        { Prefix Modifier "Cheetah's" (Tier: 2) — Speed }
        30% increased Movement Speed
        { Crafted Prefix Modifier "Opalescent" (Tier: 3) — Mana }
        +86(80-89) to maximum Mana
        { Suffix Modifier "of the Lightning" (Tier: 2) — Elemental, Lightning, Resistance }
        +39(36-40)% to Lightning Resistance
        """;

    // Keep the copied-item regression runnable without a network or local catalog.
    private const string ShoeCatalog="""
        {
          "bitems":{"seq":[{"id_base":"44","name_bitem":"Quickslip Shoes","is_legacy":"0","drop_level":"75"}]},
          "bases":{"seq":[{"id_base":"44","name_base":"Boots (DEX/INT)","id_bgroup":"4"}]},
          "bgroups":{"seq":[{"id_bgroup":"4","is_rare":"1","is_craftable":"1","max_affix":"6"}]},
          "modifiers":{"seq":[
            {"id_modifier":"speed","id_mgroup":"1","name_modifier":"#% increased Movement Speed","affix":"prefix","modgroups":"[\"speed\"]"},
            {"id_modifier":"mana","id_mgroup":"1","name_modifier":"+# to maximum Mana","affix":"prefix","modgroups":"[\"mana\"]"},
            {"id_modifier":"res","id_mgroup":"1","name_modifier":"+#% to Lightning Resistance","affix":"suffix","modgroups":"[\"res\"]"},
            {"id_modifier":"life","id_mgroup":"1","name_modifier":"+# to maximum Life","affix":"prefix","modgroups":"[\"life\"]"}
          ]},
          "tiers":{
            "speed":{"44":[{"ilvl":"65","weighting":"1","nvalues":"[30]"}]},
            "mana":{"44":[{"ilvl":"46","weighting":"1","nvalues":"[[80,89]]"}]},
            "res":{"44":[{"ilvl":"71","weighting":"1","nvalues":"[[36,40]]"}]},
            "life":{"44":[{"ilvl":"1","weighting":"1","nvalues":"[[10,19]]"}]}
          }
        }
        """;

    [Fact]
    public void CraftedBootsOpenTheSandboxAndBlockTheOccupiedManaGroup()
    {
        var item=ItemSnapshot.Parse(PandemoniumSpur)!;
        var sale=ProfitCatalog.Read(item,ShoeCatalog);
        Assert.True(sale.Sandbox!=null,sale.Note);
        Assert.Equal(2,sale.Pool!.Prefixes);
        Assert.Equal(1,sale.Pool.Suffixes);
        Assert.Equal("life",Assert.Single(sale.Pool.Targets).Id);
        var rules=sale.Sandbox;
        var mana=Assert.Single(rules.Initial.Mods,x=>x.Id=="mana");
        Assert.Equal(3,mana.Tier);
        Assert.True(mana.Crafted);
        Assert.False(mana.Fractured);
        Assert.Contains(BootActions.Exalt,rules.Choices(rules.Initial));
        var result=rules.Apply(rules.Initial,BootActions.Exalt,new(1))!;
        Assert.Contains(mana,result.Mods);
        Assert.Single(result.Mods,m=>m.Id=="mana");
    }

    [Theory]
    [InlineData("Crafted",false)]
    [InlineData("Fractured Crafted",true)]
    [InlineData("Crafted Fractured",true)]
    public void CraftedSuffixKeepsOnlyActualLocks(string header,bool locked)
    {
        var copy=PandemoniumSpur.Replace("Crafted Prefix","Prefix").Replace("Suffix Modifier",header+" Suffix Modifier");
        var sale=ProfitCatalog.Read(ItemSnapshot.Parse(copy)!,ShoeCatalog);
        Assert.True(sale.Sandbox!=null,sale.Note);
        var rules=sale.Sandbox;
        var res=Assert.Single(rules.Initial.Mods,m=>m.Crafted);
        Assert.False(res.Prefix);
        Assert.Equal(locked,res.Fractured);
        Assert.Equal(!locked,rules.Choices(rules.Initial).Any(c=>c.Process==ForgeProcess.Mark && c.MarkedId==res.Id));
    }

    [Fact]
    public void UnmatchedCraftedStatsExplainTheBlockWithoutRequestingAnotherAdvancedCopy()
    {
        var invalid=PandemoniumSpur.Replace("maximum Mana","maximum Spirit");
        var sale=ProfitCatalog.Read(ItemSnapshot.Parse(invalid)!,ShoeCatalog);
        Assert.Null(sale.Sandbox);
        Assert.Contains("crafted prefix",sale.Note);
        Assert.Contains("+86 to maximum Spirit",sale.Note);
        Assert.DoesNotContain("Ctrl+Alt+C",sale.Note);
        var basic=PandemoniumSpur.Replace("Crafted Prefix Modifier","Crafted Modifier");
        var incomplete=ProfitCatalog.Read(ItemSnapshot.Parse(basic)!,ShoeCatalog);
        Assert.Null(incomplete.Sandbox);
        Assert.Contains("Ctrl+Alt+C",incomplete.Note);
        Assert.Contains("+86 to maximum Mana",incomplete.Note);
        Assert.Null(ProfitCatalog.Read(ItemSnapshot.Parse(PandemoniumSpur.Replace("Suffix Modifier","Crafted Suffix Modifier"))!,ShoeCatalog).Sandbox);
    }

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
        void ChangeRoute(bool gamble)
        {
            var tab=gamble ? view.GambleRoute : view.ConservativeRoute;
            Assert.True(tab.IsVisible && tab.IsEnabled);
            tab.IsChecked=true;
            tab.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            pump();
        }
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
        Assert.True(view.CompareTargets.IsVisible,view.Status.Text);
        Click(view.CompareTargets);
        Assert.True(view.Comparison.IsVisible);
        var comparisons=view.Comparison.Children.OfType<System.Windows.Controls.Button>().ToArray();
        Assert.Equal(3,comparisons.Length);
        Assert.All(comparisons,b=>Assert.True(b.ActualHeight>60,"Target details must be visible."));
        shot("compare-targets");
        var manual=comparisons.First(b=>System.Windows.Automation.AutomationProperties.GetName(b).Contains("maximum Mana"));
        Click(manual);
        Assert.True(view.Bench.IsVisible);
        Assert.False(view.AutoPick.IsChecked);
        Assert.Contains("maximum Mana",view.Aim.Text);
        Assert.Equal("14",view.Hit.Text);
        Assert.Null(view.Method.SelectedValue);
        ChangeRoute(true);
        Assert.Contains("maximum Mana",view.Aim.Text);
        Assert.Null(view.Method.SelectedValue);
        Assert.True(view.AdviceOdds.IsVisible);
        ChangeRoute(false);
        Click(view.CompareTargets);
        view.AutoPick.IsChecked=true;
        view.AutoPick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.CheckBox.ClickEvent));
        Click(view.SwitchMode);
        Assert.Contains("maximum Life",view.Aim.Text);
        var pinned=view.AdviceTitle.Text;
        Assert.Null(view.Method.SelectedItem);
        Assert.True(view.UseAdvice.IsVisible,view.Status.Text);
        Click(view.UseAdvice);
        Assert.Equal(pinned,Assert.IsType<CraftMethod>(view.Method.SelectedValue).Label);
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
        Complete(view.BranchReady);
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
        Complete(view.BranchReady);
        Assert.True(view.UseAdvice.IsVisible,view.AdviceTitle.Text);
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
            static TradeItemDetails Matching(PriceFilter[] filters) =>
                new([],[],[],[new("Explicit",filters[^1].RolledText!,filters[^1].AffixSide ?? "")]);
            view.Search=(league,filters,_,_)=>
            {
                calls++;
                var listings=Enumerable.Range(1,5).Select(i=>new MarketListing(calls==1?10:1000,"exalted",default,
                    "Test","Azure Amulet",81){Seller="seller"+i,FrameType=2,
                        Details=calls==1 ? TradeItemDetails.Empty : Matching(filters)}).ToArray();
                return Task.FromResult(new MarketCheck(league,"","",5,listings,DateTimeOffset.UtcNow));
            };
            Complete(view.Import(ItemSnapshotTests.Amulet));
            int batchCalls=calls;
            Assert.True(batchCalls>=4,view.Status.Text);
            Assert.True(view.Bench.IsVisible);
            Assert.Equal(new[]{"T6","T3","T4","T2","T2"},Tiers());
            shot("sandbox-amulet");
            Complete(view.Import(ItemSnapshotTests.Amulet));
            Assert.Equal(batchCalls,calls);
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
            Assert.Equal(batchCalls,calls);
            Assert.Equal("10",view.Sell.Text);
            Assert.Equal("1000",view.Hit.Text);
            Assert.True(view.Decision.Children.Count>0,view.Status.Text);
            shot("profit-amulet");
            view.AutoPick.IsChecked=true;
            view.MinLevel.Text="75";
            Assert.True(view.AutoPick.IsChecked);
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
            Assert.False(view.CompareTargets.IsVisible);
            var alternate=view.Target.Items.OfType<SaleFamily>().First(f=>f.Prefix && f.Text=="+# to maximum Energy Shield");
            var rolled=alternate.Text.Replace("#",alternate.Tiers.Last().Low!.Value.ToString());
            var made=0;
            var previewBefore=view.Method.SelectedValue;
            view.AutoPick.IsChecked=true;
            view.Search=(league,filters,_,_)=>
            {
                made++;
                var offers=Enumerable.Range(1,8).Select(i=>new MarketListing(made==1 && i>5 ? 50000 : 10,
                    "exalted",default,"Test","Azure Amulet",81)
                {
                    Seller="merchant"+i,FrameType=2,
                    Details=made>1 ? Matching(filters) : i>5 ? new([],[],[],[new("Explicit",rolled,"Prefix")]) : TradeItemDetails.Empty
                }).ToArray();
                return Task.FromResult(new MarketCheck(league,"","",offers.Length,offers,DateTimeOffset.UtcNow));
            };
            Complete(view.CheckMarket());
            int autoCalls=made;
            Assert.True(made>=4,view.Status.Text);
            Assert.Equal(alternate,view.Target.SelectedItem);
            Assert.Equal("50000",view.Hit.Text);
            Assert.True(view.Comparison.Children.OfType<System.Windows.Controls.Button>().Count()>=2);
            Assert.Equal(previewBefore,view.Method.SelectedValue);
            shot("observed-targets");
            view.MoreResearch.IsChecked=true;
            made=0;
            Complete(view.CheckMarket());
            Assert.InRange(made,autoCalls+1,autoCalls+2);
            Assert.True(view.Comparison.Children.OfType<System.Windows.Controls.Button>().Count()>=3,view.Status.Text);
            view.MoreResearch.IsChecked=false;
            view.Target.SelectedItem=view.Target.Items.OfType<SaleFamily>().First(f=>f.Text==Life.Text);
            view.AutoPick.IsChecked=true;
            var fallback=view.Search;
            made=0;
            view.Search=(league,filters,token,wait)=>made>0 ? throw new NotSupportedException("No trade stat") :
                fallback(league,filters,token,wait);
            Complete(view.CheckMarket());
            Assert.Equal(alternate,view.Target.SelectedItem);
            Assert.Equal("50000",view.Hit.Text);
            Assert.Single(view.Comparison.Children.OfType<System.Windows.Controls.Button>());
            Assert.Contains(view.Evidence.Children.OfType<TextBlock>(),x=>x.Text.Contains("No trade stat"));
            view.Target.SelectedItem=view.Target.Items.OfType<SaleFamily>().First(f=>f.Text==Life.Text);
            Assert.False(view.AutoPick.IsChecked);
            made=0;
            Complete(view.CheckMarket());
            Assert.Equal(Life.Text,((SaleFamily)view.Target.SelectedItem).Text);
            Assert.Empty(view.Hit.Text);
            Assert.Empty(view.Decision.Children);
            Assert.Equal("Target filter unavailable",view.AdviceTitle.Text);
            Click(view.SwitchMode);
            ChangeRoute(true);
            view.Budget.Text="5";
            var upgraded=ItemSnapshotTests.Amulet.Replace("+97(90-104)","+98(90-104)");
            var previous=view.CurrentDraft;
            made=0;
            view.Search=fallback;
            Complete(view.Import(upgraded,expectUpgrade:true));
            Assert.True(view.Review.IsVisible);
            Assert.Equal(0,made);
            Assert.Equal(previous,view.CurrentDraft);
            Assert.Contains("98",view.Changes.Text);
            view.RealCost.Text="2";
            Complete(view.AcceptUpgrade(true));
            Assert.False(view.Review.IsVisible);
            Assert.Equal("3",view.Budget.Text);
            Assert.True(view.GambleRoute.IsChecked);
            Assert.NotEqual(previous,view.CurrentDraft);
            Assert.Contains("Spent in game 2 Ex",view.VirtualCost.Text);
            Assert.Equal(2,made);
            // Same advanced copy passed from F8 → Profit. Use actual catalog
            // weights with offline trade responses to exercise both layouts.
            var requests=new List<PriceFilter[]>();
            view.Search=(league,filters,_,_)=>
            {
                requests.Add(filters);
                var hits=filters.Where(f=>f.AnyUpgrade && (f.Field.Contains("maximum life") ||
                    f.Field.Contains("cold resistance"))).ToArray();
                MarketListing Offer(int i,decimal price,TradeItemDetails details)=>new(price,"exalted",default,
                    "Test","Quickslip Shoes",80){Seller="seller"+i,FrameType=2,Details=details};
                var listings=filters.Any(f=>f.AnyUpgrade)
                    ? hits.SelectMany(h=>Enumerable.Range(1,5).Select(i=>Offer(i,h.Field.Contains("life")?9:5000,Matching([h])))).ToArray()
                    : Enumerable.Range(1,5).Select(i=>Offer(i,filters[^1].Group=="stat:explicit" &&
                        filters[^1].Field.Contains("cold resistance")?5000:2,Matching(filters))).ToArray();
                return Task.FromResult(new MarketCheck(league,"","",listings.Length,listings,DateTimeOffset.UtcNow));
            };
            Complete(view.Import(PandemoniumSpur));
            Assert.True(view.Bench.IsVisible,view.Notice.Text);
            Assert.True(view.Routes.IsVisible,view.Status.Text);
            Assert.True(view.Orbs.IsEnabled);
            Assert.False(view.RollPreview.IsVisible);
            Assert.Contains("2 of 3",view.MatchHint.Text);
            Assert.True(requests.Count>=4);
            Assert.All(requests.Skip(1),q=>Assert.InRange(q.Count(f=>f.AnyUpgrade),1,4));
            Assert.All(requests,q=>{
                Assert.Contains(q,f=>!f.AnyUpgrade && f.RolledText=="30% increased Movement Speed");
                Assert.Contains(q,f=>!f.AnyUpgrade && f.RolledText=="+39% to Lightning Resistance");
            });
            Assert.Contains(requests.SelectMany(q=>q),f=>f.AnyUpgrade && f.Field.Contains("increased evasion and energy shield"));
            Assert.Contains("modifiers priced",view.Status.Text);
            Assert.Contains("maximum Life",view.Aim.Text);
            Assert.Contains("Cold Resistance",view.Aim.Text);
            var successful=view.Search;
            var expected=requests.SelectMany(q=>q).Where(f=>f.AnyUpgrade).Select(f=>f.Label).Order().ToArray();
            requests.Clear();
            int failures=0;
            view.Search=(league,filters,token,wait)=>
            {
                if (filters.Count(f=>f.AnyUpgrade)>1)
                {
                    failures++;
                    throw new TradeQueryRejected("""{"error":{"code":2,"message":"Query is too complex."}}""");
                }
                return successful(league,filters,token,wait);
            };
            Complete(view.CheckMarket());
            Assert.InRange(failures,1,2);
            Assert.Equal(expected,requests.SelectMany(q=>q).Where(f=>f.AnyUpgrade).Select(f=>f.Label).Order());
            Assert.All(requests,q=>{
                Assert.Contains(q,f=>!f.AnyUpgrade && f.RolledText=="30% increased Movement Speed");
                Assert.Contains(q,f=>!f.AnyUpgrade && f.RolledText=="+39% to Lightning Resistance");
            });
            Assert.Contains("modifiers priced",view.Status.Text);
            Assert.DoesNotContain("Partial results",view.Status.Text);
            view.Search=successful;
            ChangeRoute(true);
            Assert.Contains("Cold Resistance",view.Aim.Text);
            Assert.Equal("5000",view.Hit.Text);
            Assert.Contains("2 upgrades",view.CompareTargets.Content.ToString());
            ChangeRoute(false);
            shot("boots-guide");
            Click(view.SwitchMode);
            Assert.False(view.Values.IsExpanded);
            Assert.False(view.Comparisons.IsExpanded);
            Assert.False(view.Listings.IsExpanded);
            Assert.False(view.ManualGoal.IsVisible);
            Assert.True(view.PickHint.IsVisible);
            shot("boots-advanced");
            view.AutoPick.IsChecked=false;
            view.AutoPick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.CheckBox.ClickEvent));
            pump();
            Assert.True(view.ManualGoal.IsVisible);
            Click(view.SwitchMode);
            Assert.DoesNotContain("maximum Life",view.Aim.Text);
            var matches=view.AffixList.Children.OfType<DockPanel>().SelectMany(row=>row.Children.OfType<CheckBox>()).ToArray();
            Assert.Equal(3,matches.Length);
            requests.Clear();
            matches[2].IsChecked=false;
            pump();
            Assert.Contains("1 of 3",view.MatchHint.Text);
            Assert.False(view.ValueChange.IsVisible);
            Assert.False(view.UseAdvice.IsVisible);
            Assert.Empty(requests);
            Complete(view.CheckMarket());
            Assert.Equal(2,requests.Count);
            Assert.All(requests,q=>Assert.Contains(q,f=>f.RolledText=="30% increased Movement Speed"));
            Assert.DoesNotContain(requests.SelectMany(q=>q),f=>f.AnyUpgrade);
            Assert.True(view.ValueChange.IsVisible,view.Status.Text);
            ChangeRoute(true);
            Assert.True(view.UseAdvice.IsVisible,view.AdviceTitle.Text);
            view.Method.SelectedValue=BootActions.Exalt;
            pump();
            Assert.True(view.TryRoll.IsEnabled);
            Assert.Equal(new[]{"T2","T3","T2"},Tiers());
            Assert.False(view.Recovery.IsVisible);
            var boots=view.CurrentDraft;
            shot("crafted-boots");
            Click(view.NewItem);
            Complete(view.Import(PandemoniumSpur.Replace("maximum Mana","maximum Spirit")));
            Assert.True(view.Recovery.IsVisible);
            Assert.Contains("+86 to maximum Spirit",view.Notice.Text);
            Assert.Equal("Resume Pandemonium Spur",view.ResumeLatest.Content);
            shot("craft-recovery");
            Click(view.ResumeLatest);
            for (int i=0;i<1000 && !view.Routes.IsEnabled;i++) {pump();Thread.Sleep(3);}
            Assert.Equal(boots,view.CurrentDraft);
            Assert.True(view.Bench.IsVisible,view.Status.Text);
            Assert.False(view.Recovery.IsVisible);
            int rejected=0;
            view.Search=(_,_,_,_)=>{
                rejected++;
                throw new TradeQueryRejected("""{"error":{"code":2,"message":"Invalid input"}}""");
            };
            Complete(view.CheckMarket());
            Assert.Equal(1,rejected);
            Assert.Contains("item search",view.AdviceTitle.Text);
            Assert.Contains("HTTP 400",view.Status.Text);
            view.Search=successful;
        }
        Complete(view.ExampleCraft());
        Click(view.SwitchMode);
        view.Sell.Text="100";
        view.Hit.Text="101";
        view.Depth.SelectedItem=1;
        Click(view.Solve);
        for (int i=0;i<1000 && !view.Routes.IsEnabled;i++) {pump();Thread.Sleep(3);}
        Click(view.SwitchMode);
        Assert.Equal("Sell now",view.AdviceTitle.Text);
        ChangeRoute(true);
        Assert.True(view.UseAdvice.IsVisible,view.AdviceTitle.Text);
        Assert.Contains("No profitable hit",view.AdviceOdds.Text);
        Click(view.UseAdvice);
        Assert.True(view.Figures.IsVisible);
        Assert.StartsWith("-",view.AvgGain.Text);
        shot("gamble-negative");
        Click(view.TryRoll);
        Complete(view.BranchReady);
        if (view.UseAdvice.IsVisible)
        {
            Click(view.UseAdvice);
            Assert.True(view.Method.SelectedValue is CraftMethod { Process:ForgeProcess.Reveal or ForgeProcess.Reforge });
            Click(view.TryRoll);
            Complete(view.BranchReady);
        }
        Assert.False(view.UseAdvice.IsVisible);
        Click(view.UndoRoll);
        Complete(view.BranchReady);
        Assert.True(view.GambleRoute.IsChecked);
        Assert.True(view.UseAdvice.IsVisible);
        Complete(view.ExampleCraft(risky:true));
        Assert.Equal("Sell now",view.AdviceTitle.Text);
        Assert.False(view.UseAdvice.IsVisible);
        shot("compare-risk");
        ChangeRoute(true);
        Assert.True(view.UseAdvice.IsVisible);
        Assert.Contains("profitable hit",view.AdviceOdds.Text);
        Assert.Contains("Avg. profit -29.85 Ex",view.AdviceLabel.Text);
        shot("gamble-positive-hit");
        Click(view.UseAdvice);
        Click(view.TryRoll);
        Complete(view.BranchReady);
        shot("gamble-followup");
        Click(view.UndoRoll);
        Assert.True(view.UseAdvice.IsVisible);
        ChangeRoute(false);
        Assert.Equal("Sell now",view.AdviceTitle.Text);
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
            { Seller=name,FrameType=2,Details=new([],[],[],[new("Explicit","+145 to maximum Life","Prefix")]) };
        MarketCheck market=new("Test","","",100,[Offer(1,"a"),Offer(3,"A"),Offer(10,"b"),Offer(11,"c"),
            Offer(2,"d") with {Currency="divine"},Offer(3,"e") with {Base="Other"},Offer(1,"f") with {Level=66}],DateTimeOffset.UtcNow);
        var sample=scope.Summarize(market,true,null,5);
        Assert.Equal(10,sample.Estimate);
        Assert.Equal(3,sample.Prices.Length);
        Assert.Null(scope.Summarize(market with {Listings=market.Listings[..3]},true,null,5).Estimate);
    }

    [Fact]
    public void LargeUpgradePoolsStaySmallWithoutDroppingAnyTopTier()
    {
        var item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
        var market=new ProfitMarket(item,"Azure Amulet",72,100,[],null,0);
        var pool=Rare with {Families=Enumerable.Range(1,19)
            .Select(i=>Life with { Id=$"roll{i}", Text=$"+# to stat {(char)('A'+i)}" }).ToArray()};
        var sample=new SaleSample(new("Test","","",0,[],DateTimeOffset.UtcNow),[]);
        var batches=market.Batches(pool,sample,null,[]);
        Assert.Equal(5,batches.Length);
        Assert.All(batches,b=>Assert.InRange(b.Length,1,4));
        Assert.Equal(pool.Targets.Select(f=>f.Id).Order(),batches.SelectMany(b=>b).Select(m=>m.Target!.Id).Order());
        var wider=ProfitMarket.Widen(batches,[]).ToArray();
        Assert.Equal(2,wider.Length);
        Assert.All(wider,b=>Assert.InRange(b.Length,1,4));
    }

    [Fact]
    public void GroupedUpgradesRequireAnyNewRollAndAllOfThePlayersFilters()
    {
        var item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
        var anchor=new PriceFilter("Strength","stat:explicit","# to strength",new PriceRange(29)){RolledText="+29 to Strength"};
        var market=new ProfitMarket(item,"Azure Amulet",75,85,[anchor],Life,140);
        var query=ProfitMarket.BatchFilters([market,market with {Target=Cold,Minimum=10}]);
        var stats=new Dictionary<string,TradeStat[]>
        {
            ["explicit:# to strength"]=[new("explicit.1","+# to Strength")],
            ["explicit:# to maximum life"]=[new("explicit.2","+# to maximum Life")],
            ["explicit:#% to cold resistance"]=[new("explicit.3","+#% to Cold Resistance")]
        };
        using var doc=JsonDocument.Parse(PriceItem.Query(query,stats));
        var groups=doc.RootElement.GetProperty("query").GetProperty("stats");
        Assert.Equal(2,groups.GetArrayLength());
        Assert.Equal("and",groups[0].GetProperty("type").GetString());
        Assert.Equal("explicit.1",Assert.Single(groups[0].GetProperty("filters").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal("count",groups[1].GetProperty("type").GetString());
        Assert.Equal(1,groups[1].GetProperty("value").GetProperty("min").GetInt32());
        Assert.Equal(new[]{140,10},groups[1].GetProperty("filters").EnumerateArray().Select(f=>f.GetProperty("value").GetProperty("min").GetInt32()));
        using var single=JsonDocument.Parse(PriceItem.Query(ProfitMarket.BatchFilters([market]),stats));
        var required=Assert.Single(single.RootElement.GetProperty("query").GetProperty("stats").EnumerateArray());
        Assert.Equal("and",required.GetProperty("type").GetString());
        Assert.Equal(new[]{"explicit.1","explicit.2"},required.GetProperty("filters").EnumerateArray()
            .Select(f=>f.GetProperty("id").GetString()));
        stats.Remove("explicit:# to strength");
        var failure=Assert.Throws<NotSupportedException>(()=>PriceItem.Query(query,stats));
        Assert.Same(anchor,failure.Data[nameof(PriceFilter)]);
    }

    [Fact]
    public void DiscoverUsesOnlyDistinctComparableSellersAndKeepsTheFilterSet()
    {
        var item=ItemSnapshot.Parse(ItemSnapshotTests.Amulet)!;
        var scope=new ProfitMarket(item,"Azure Amulet",75,85,[],Life,140);
        var clock=DateTimeOffset.UtcNow;
        MarketListing Offer(int price,string name,params TradeModifier[] mods) =>
            new(price,"exalted",clock.AddHours(-2),"","Azure Amulet",81)
            { Seller=name,FrameType=2,Details=new([],[],[],mods) };
        TradeModifier cold=new("Explicit","+18% to Cold Resistance","Suffix");
        MarketCheck market=new("Test","","",100,[
            Offer(19,"a",cold),Offer(18,"A",cold),Offer(20,"b",cold),Offer(22,"c",cold),Offer(30,"d",cold),
            Offer(2,"e",new TradeModifier("Rune",cold.Text)),Offer(3,"f",cold with {Side="Prefix"}),
            Offer(6,"g",cold,new("Explicit","+428 to Accuracy Rating","Prefix","P1")),
            Offer(500,"h",cold,new("Explicit","+80 to maximum Energy Shield","Prefix","P1")),
            Offer(1,"i",cold) with {Level=66}],clock);
        var ask=Assert.Single(scope.Discover(Rare,market,null,5));
        Assert.Equal(Cold,ask.Family);
        Assert.Equal(new decimal[]{18,20,22,30},ask.Sample.Prices);
        Assert.Equal(2,ask.Sample.MedianAgeHours);
        Assert.Equal(2,ask.Sample.Stronger);
        Assert.Equal(20,ask.Sample.Forecast);
        Assert.Equal(21,ask.Sample.Estimate);
        Assert.Equal(18,ask.Sample.Quick);
        Assert.Equal(30,ask.Sample.Optimistic);
        Assert.Empty(scope.Discover(Rare,market with {Listings=market.Listings[..3]},null,5));
        var empty=new SaleSample(market,[]);
        var batches=scope.Batches(Rare,empty,null,[ask]);
        var wider=ProfitMarket.Widen(batches,[ask]).SelectMany(x=>x).ToArray();
        Assert.Contains(wider,x=>x.Target==Life && x.Minimum==Life.Tiers[0].Low);
        Assert.DoesNotContain(wider,x=>x.Target==Cold);
        var retained=scope with {Retained=[new("Cold","stat:explicit","#% to cold resistance",new PriceRange(10))]};
        Assert.Empty(retained.Discover(Rare,market,null,5));
        TradeModifier high=new("Explicit","+149 to maximum Life","Prefix");
        var premium=market with {Listings=[Offer(50,"a",high),Offer(60,"b",high),Offer(60,"c",high)]};
        Assert.Empty(scope.Discover(Rare,premium,null,5));
        var lesser=high with {Text="+17 to maximum Life"};
        var mixed=market with {Listings=[Offer(50,"a",high),Offer(60,"b",high),Offer(10,"c",lesser)]};
        Assert.Empty(scope.Discover(Rare,mixed,null,5));
        var unsupported=market with {Listings=[Offer(10,"a"),Offer(10,"b",high,high),
            Offer(10,"c",high with {Text="+180 to maximum Life"}),Offer(10,"d",high with {Tier="P1 + P3"})]};
        Assert.Equal(4,scope.Summarize(unsupported,true,null,5).Unverified);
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
