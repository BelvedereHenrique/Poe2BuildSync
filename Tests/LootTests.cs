using System.Drawing;
using System.IO;
using Poe2BuildSync.Loot;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using System.Windows;
using System.Windows.Controls;
using Size=System.Drawing.Size;
using Button=System.Windows.Controls.Button;
using Xunit;

namespace Poe2BuildSync.Tests;

public class LootTests
{
    internal static void CheckControls(Grid shell,Action pump,Action<string> shot)
    {
        var view=new LootView(new()){ Margin=new Thickness(16) };
        var tour=new Spotlight();
        shell.Children.Insert(0,view);
        shell.Children.Add(tour);
        void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump(); }
        try
        {
            view.Open("Example","F4","F5",offline:Demo());
            pump();
            Assert.Equal(33,view.Map.Children.Count);
            view.Filter.Text="Chaos Orb";
            Assert.Equal(3,view.Rows.Children.Count);
            view.Filter.Clear();
            view.StartTour(tour,true);
            pump();
            Assert.Equal("Check a stash tab",tour.Title.Text);
            GuidanceTests.FinishTour(tour,pump,4);
            if(Environment.GetEnvironmentVariable("WAYMARK_STASH_FILE") is {} path)
            {
                view.Accept(new Bitmap(path));
                pump();
                Assert.True(view.Confirmed);
                shot("stash-desktop");
                var layer=new Canvas{Width=2560,Height=1440};
                Badges.Draw(layer,view);
                Assert.Equal(33,layer.Children.Count);
                Assert.Equal(49d,Canvas.GetLeft(layer.Children[0]));
                view.Layouts.SelectedItem="Delirium";
                Assert.False(view.Confirmed);
                Badges.Draw(layer,view);
                Assert.All(layer.Children.OfType<Border>(),c=>Assert.Null(c.Child));
            }
            view.Layouts.SelectedItem="Augments";
            pump();
            Assert.True(view.AugmentTools.IsVisible);
            foreach(var page in StashTabs.Augments)
            {
                view.AugmentPage.SelectedItem=page;
                Assert.Equal(page,view.GridLayout.Tab);
                Assert.NotEmpty(view.GridLayout.Slots);
            }
            view.Layouts.SelectedItem="Essence";
            Assert.Equal("Essences",view.GridLayout.Tab);
            view.Layouts.SelectedItem="Gems";
            pump();
            Assert.True(view.IsGems);
            Assert.False(view.Confirm.IsVisible);
            Assert.True(view.PasteStash.IsVisible);
            view.StartTour(tour,true);
            pump();
            Assert.Equal("Compare gem levels",tour.Title.Text);
            GuidanceTests.FinishTour(tour,pump,5);
            view.CheckStashItem(Cut,null,(l,f,t)=>Task.FromResult(Trade())).GetAwaiter().GetResult();
            Assert.Equal(6m,Assert.Single(view.Checks).Value(view.Book).Price);
            pump();
            shot("gems-desktop");
            view.Width=412;
            view.Open("Example","F4","F5",true,false,Demo(),"Shift+D");
            view.Accept(new Bitmap(2560,1440));
            Assert.True(view.IsGems);
            Assert.Contains("Shift+D",view.ShortcutHint.Text);
            var canvas=new Canvas{Width=2560,Height=1440};
            Badges.Draw(canvas,view);
            Assert.Empty(canvas.Children);
            view.CheckStashItem(Uncut,new(120,375)).GetAwaiter().GetResult();
            Assert.Equal(5m,Assert.Single(view.Checks).Value(view.Book).Price);
            view.CheckStashItem(Uncut,new(128,380)).GetAwaiter().GetResult();
            Assert.Single(view.Checks);
            view.CheckStashItem(Uncut,new(197,380)).GetAwaiter().GetResult();
            Badges.Draw(canvas,view);
            Assert.Equal(2,canvas.Children.Count);
            pump();
            shot("gems-compact");
            Click(view.ClearStash);
            Assert.Empty(view.Checks);
            var completion=new TaskCompletionSource<MarketCheck>();
            var pending=view.CheckStashItem(Cut,null,(_,_,_)=>completion.Task);
            Assert.True(view.LookingUp);
            view.Layouts.SelectedItem="Currency";
            completion.SetResult(Trade());
            pump();
            Assert.True(pending.IsCompletedSuccessfully);
            Assert.Empty(view.Checks);
            Assert.False(view.LookingUp);
            if(Environment.GetEnvironmentVariable("WAYMARK_TAB_FIXTURES") is {} captures)
            {
                const string skillName="Uncut Skill Gem (Level 19)",spiritName="Uncut Spirit Gem (Level 19)";
                var cases=StashDetectionTests.GemCases(captures);
                var (file,counts)=cases.First(c=>c.Value.ContainsKey(skillName) && c.Value.ContainsKey(spiritName));
                int total=counts.Values.Sum();
                int priced=counts[skillName]+counts[spiritName];
                view.Accept(StashDetectionTests.LocalFrame(captures,file));
                pump();
                Assert.True(view.IsGems);
                Assert.False(view.Confirmed);
                Assert.Equal("Gems",view.Layouts.SelectedItem);
                Assert.Equal(total,view.VisibleGems.Length);
                Assert.Contains($"{priced} of {total}",view.ShortcutHint.Text);
                Assert.Empty(view.Checks);
                Badges.Draw(canvas,view);
                Assert.Equal(total,canvas.Children.Count);
                string LabelAt(GemHit gem)
                {
                    var badge=Assert.Single(canvas.Children.OfType<Border>(),b=>
                        Math.Abs(Canvas.GetLeft(b)+32-gem.Center.X)<4 && Math.Abs(Canvas.GetTop(b)+32-gem.Center.Y)<4);
                    var label=Assert.IsType<Border>(badge.Child);
                    Assert.Equal(VerticalAlignment.Top,label.VerticalAlignment);
                    return Assert.IsType<TextBlock>(Assert.IsType<Viewbox>(label.Child).Child).Text;
                }
                var skill=view.VisibleGems.First(g=>g.Name==skillName);
                Assert.Equal("5",LabelAt(skill));
                Assert.Equal("9",LabelAt(view.VisibleGems.First(g=>g.Name==spiritName)));
                view.CheckStashItem(Uncut,skill.Center).GetAwaiter().GetResult();
                Badges.Draw(canvas,view);
                Assert.Equal(total,canvas.Children.Count);
                Assert.Single(view.Checks);
                Click(view.ClearStash);
                Badges.Draw(canvas,view);
                Assert.Empty(canvas.Children);
                var support=cases.First(c=>c.Value.Keys.Any(n=>n.StartsWith("Uncut Support Gem")));
                view.Accept(StashDetectionTests.LocalFrame(captures,support.Key));
                pump();
                Assert.Equal(support.Value.Values.Sum(),view.VisibleGems.Length);
                shot("gems-auto");
                view.Layouts.SelectedItem="Augments";
                Assert.Empty(view.VisibleGems);
            }
            view.Width=double.NaN;
            view.Open("Example","F4","F5",offline:Demo());
            Click(view.RewardTab);
            Click(view.TypeRows);
            view.Lines.Text="4x Orb of Annulment\n1x Chaos Orb\n5x Orb of Chance";
            Click(view.Calculate);
            Assert.Contains("28 Ex",view.Summary.Text);
            view.StartTour(tour,true);
            pump();
            for(int i=0;i<4;i++){ tour.Advance();pump(); }
            Assert.True(view.Correction.IsVisible);
            shot("rewards-guide");
            tour.Stop();
            view.Count.Text="1";
            Click(view.SaveRow);
            Assert.Contains("20 Ex",view.Summary.Text);
            view.StartTour(tour,true);
            pump();
            GuidanceTests.FinishTour(tour,pump,8);
            Assert.False(view.Correction.IsVisible);
            Assert.Contains("20 Ex",view.Summary.Text);
            Click(view.Rows.Children.OfType<Button>().Last());
            Assert.Contains("28 Ex",view.Summary.Text);
            view.Units.SelectedItem="Chaos";
            pump();
            Assert.Contains("1.4 Chaos",view.Summary.Text);
            Click(view.Rules);
            Assert.True(view.RuleList.IsVisible);
            Click(view.Back);
            if(Environment.GetEnvironmentVariable("WAYMARK_REWARD_FILE") is {} reward)
            {
                view.Width=412;
                view.Open("Example","F4","F5",true,true,Demo());
                view.Accept(new Bitmap(reward));
                for(int i=0;view.Stacks.Length==0 && i<300;i++) {Thread.Sleep(30);pump();}
                Assert.Equal(RewardCases(reward).Length,view.Stacks.Length);
                var layer=new Canvas{Width=2560,Height=1440};
                Badges.Draw(layer,view);
                Assert.Equal(view.Stacks.Length,layer.Children.Count);
                Assert.Equal((double)view.Stacks[0].Source.Y,Canvas.GetTop(layer.Children[0]));
                shot("rewards-compact");
            }
        }
        finally {tour.Stop();view.End();shell.Children.Remove(view);shell.Children.Remove(tour);}
    }

    [Fact]
    public void HotkeysSuppressRepeatsAndCanBeRebound()
    {
        var state=new ItemAnalysisHotkey.ShortcutState();
        var actions=new List<OverlayAction>();
        bool Run(OverlayAction a) {actions.Add(a);return true;}
        Assert.True(state.Handle(0x73,false,Run));
        Assert.True(state.Handle(0x73,false,Run));
        Assert.True(state.Handle(0x73,true,Run));
        Assert.True(state.Handle(0x74,false,Run));
        Assert.True(state.Handle(0x74,true,Run));
        Assert.Equal(new[]{OverlayAction.Stash,OverlayAction.Rewards},actions);
        Assert.False(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>{{OverlayAction.Stash,"F6"}},out _,out _));
        Assert.True(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>{{OverlayAction.Rewards,"F12"}},out var keys,out _));
        state.Bindings=keys;
        Assert.False(state.Handle(0x74,false,Run));
        Assert.True(state.Handle(0x7B,false,Run));
    }

    [Fact]
    public void UndoRestoresOtherOccurrencesOfCorrectedToken()
    {
        var preferences=new LootPreferences();
        var review=new RewardReview(preferences);
        review.Read([new("l0x Orb of Chance",10,8),new("l0x Orb of Annulment",20,8)]);
        review.Edit(0,review.Rows[0] with {Count=10},true);
        Assert.Equal(70m,Rewards.Best(review.Rows,Demo()));
        Assert.True(review.Undo());
        Assert.Empty(preferences.Rules);
        Assert.Null(Rewards.Best(review.Rows,Demo()));
        review.Edit(0,review.Rows[0] with {Count=2},false);
        Assert.Equal(2m,Rewards.Best(review.Rows,Demo()));
        Assert.Null(review.Rows[1].Count);
    }

    private const string Uncut="Item Class: Uncut Skill Gems\nRarity: Currency\nUncut Skill Gem (Level 19)\n--------\nStack Size: 3/20";
    private const string Cut="Item Class: Skill Gems\nRarity: Gem\nSpark\n--------\nLevel: 19\nQuality: +20%\nSupport Gem Sockets: 4";
    private static MarketCheck Trade()=>new("Example","", "",3,[
        new(1,"exalted",default,"","Spark",0){Quantity=null},
        new(2,"exalted",default,"","Unrelated",0),
        new(6,"exalted",default,"","Spark",0)],DateTimeOffset.UtcNow);

    [Fact]
    public void GemPricesMatchTheFamilyAndLevel()
    {
        var book=Demo();
        var names=new[]{"Skill","Spirit","Support"}.SelectMany(f=>Enumerable.Range(1,20)
            .Select(i=>StashGem.GemName(f,i))).OfType<string>().ToArray();
        Assert.Equal(42,names.Distinct().Count());
        foreach(var name in names)
            Assert.Equal(name,StashGem.Parse($"Item Class: Stackable Currency\nRarity: Currency\n{name}")!.ExchangeName);
        Assert.Null(StashGem.GemName("Support",6));
        Assert.Null(StashGem.GemName("Spirit",3));
        Assert.Equal(5m,book.Price(StashGem.Parse(Uncut)!.ExchangeName));
        Assert.Equal(9m,book.Price(StashGem.Parse(Uncut.Replace("Skill","Spirit"))!.ExchangeName));
        Assert.Null(StashGem.Parse(Uncut.Replace("19","30")));
        Assert.Null(StashGem.Parse(Uncut+"\nLevel: 18"));
        Assert.Null(StashGem.Parse("Item Class: Skill Gems\nRarity: Gem\nSpark\nRequires: Level 78"));
        Assert.Null(StashGem.Parse("Item Class: Rings\nRarity: Rare\nDragon Claw\nGold Ring"));
        Assert.Equal("Uncut Support Gem (Level 4)",StashGem.Parse(
            "Item Class: Uncut Support Gems\nRarity: Currency\nUncut Support Gem\nLevel: 4")!.ExchangeName);
        var gem=StashGem.Parse(Cut)!;
        var filters=gem.Filters.ToDictionary(f=>f.Field,f=>f.Value);
        Assert.Equal("Spark",filters["type"]);
        Assert.Equal(new PriceRange(19,19),filters["gem_level"]);
        Assert.Equal(new PriceRange(4,4),filters["gem_sockets"]);
        Assert.Equal(new PriceRange(20),filters["quality"]);
        var q=new StashQuote(gem,null,Trade());
        Assert.Equal(6m,q.Value(book).Price);
        Assert.Equal(.3m,q.Value(book with {Unit="Chaos Orb"}).Price);
        Assert.Null(q.Value(book with {League="Different"}).Price);
        Assert.True(StashQuote.InStash(new(370,352),1440));
        Assert.False(StashQuote.InStash(new(2010,352),1440));
    }

    internal static PriceBook Demo()=>new(new ExchangeHour(ExchangeHour.LastHour,new()
    {
        ["Example"]=[new("Uncut Skill Gem (Level 19)","Exalted Orb",10,50),
            new("Uncut Spirit Gem (Level 19)","Exalted Orb",10,90),
            new("Orb of Annulment","Exalted Orb",20,140),
            new("Perfect Orb of Augmentation","Exalted Orb",4,12),
            new("Chaos Orb","Exalted Orb",4,80),new("Orb of Chance","Exalted Orb",8,8)]
    }),"Example","Exalted Orb");

    [Fact]
    public void CorrectExactFieldsAndKeepLevelAndOrder()
    {
        Reading raw=new("l0x Thaumaturgic Flux (Level 20)",12,12);
        var row=Rewards.Parse(raw,"mouse",[]);
        Assert.Null(row.Count);
        Assert.Equal("Thaumaturgic Flux (Level 20)",row.Name);
        var rules=Rewards.Replace([],"mouse",row,row with {Count=10});
        Assert.Equal(10,Rewards.Parse(raw,"mouse",rules).Count);
        Assert.Null(Rewards.Parse(raw,"controller",rules).Count);
        Assert.Null(Rewards.Parse(raw,"mouse",[rules[0] with {Enabled=false}]).Count);
        Assert.Null(Rewards.Parse(raw,"mouse",[rules[0],rules[0] with {Replacement="2"}]).Count);
        Assert.Null(Rewards.Parse(raw,"mouse",rules).Total(Demo()));
        Assert.Null(Rewards.Known("Thaumaturgic Flux (Level 98)"));
        Assert.Equal("Verisium",Rewards.Known("Verisium Ore"));
        var typo=Rewards.Parse(new("3× orb of annulrnent",15,10),"mouse",rules);
        var corrected=Rewards.Replace(rules,"mouse",typo,typo with {Name="Orb of Annulment"});
        Assert.Equal(21m,Rewards.Parse(typo.Source,"mouse",corrected).Total(Demo()));
        Assert.Null(Rewards.Parse(typo.Source,"mouse",[corrected.Last() with {Replacement="removed"}]).Name);
        var fixedRow=Rewards.Parse(new("2x Orb of annulrnent",20,10),"mouse",corrected);
        var other=Rewards.Parse(new("14x Orb of Chance",25,10),"mouse",corrected);
        Reward[] choices=[typo,fixedRow,other];
        Assert.Equal(14m,Rewards.Best(choices,Demo()));
        Assert.Equal(2,choices.Count(r=>r.Total(Demo())==Rewards.Best(choices,Demo())));
        Assert.Null(Rewards.Best(choices,Demo() with {Snapshot=Demo().Snapshot! with {Hour=0}}));
        Assert.Null(Rewards.Best([],Demo()));
        Assert.Null(Rewards.Parse(new("0x Orb of Chance",1,2),"mouse",[]).Count);
        Assert.Null(Rewards.Parse(new("9x Orb of Chance",1,2,null,true),"mouse",[]).Count);
    }

    [Fact]
    public void TemplatesAreBoundedAndOnlyUniqueAlignmentsAreUsed()
    {
        Assert.Equal(12,LootPack.Data.Tabs.Count);
        foreach (var (key,slots) in LootPack.Data.Tabs)
        {
            var grid=new Placement(key);
            foreach(var size in new[]{new Size(1920,1080),new Size(3440,1440),new Size(3840,2160)})
            {
                Assert.True(grid.Fits(size));
                var cells=slots.Select(s=>grid.Cell(s,size.Height)).ToArray();
                Assert.Equal(slots.Length,cells.Distinct().Count());
                Assert.All(cells,c=>Assert.Single(cells,r=>r.Contains(c.X+c.Width/2,c.Y+c.Height/2)));
            }
        }
        using var frame=new Bitmap(1600,900);
        Assert.Null(Alignment.Learn(frame,new()));
        using(var g=Graphics.FromImage(frame))
            for(int y=0;y<900;y+=20) g.FillRectangle(Brushes.Goldenrod,0,y,1600,9);
        var a=Alignment.Learn(frame,new("Delirium"))!;
        var b=Alignment.Learn(frame,new("Currency"))!;
        Assert.Equal(a.Grid,Alignment.Detect(frame,[a]));
        Assert.Null(Alignment.Detect(frame,[a,b]));
        Assert.Null(Alignment.Detect(frame,[a with {Revision=0}]));
    }

    [Theory]
    [InlineData("HC ")]
    [InlineData("Hardcore ")]
    public void AutomaticStashPricesIgnorePermanentAndPrivateLeaguePairs(string prefix)
    {
        var hour=new ExchangeHour(ExchangeHour.LastHour,new()
        {
            ["Early Access"]=[new("Divine Orb","Exalted Orb",4,400)],
            [prefix+"Early Access"]=[new("Divine Orb","Exalted Orb",4,200)],
            ["Standard"]=[], [prefix+"Standard"]=[],
            ["Club (PL12345)"]=[], [prefix+"Club (PL12345)"]=[],
            [prefix+"Spring"]=[new("Divine Orb","Exalted Orb",4,500)],
            ["Spring"]=[new("Divine Orb","Exalted Orb",4,800)]
        });
        var book=new PriceBook(hour,LootMarket.Resolve(hour,""),"Divine Orb");
        Assert.Equal("Spring",book.League);
        Assert.True(book.Fresh);
        Assert.Equal(.005m,book.Price("Exalted Orb"));
        Assert.Equal("Early Access",LootMarket.Resolve(hour,"Early Access"));
        Assert.Equal(prefix+"Spring",LootMarket.Resolve(hour,prefix+"Spring"));
        Assert.Equal("Club (PL12345)",LootMarket.Resolve(hour,"Club (PL12345)"));
        Assert.Equal("Missing",LootMarket.Resolve(hour,"Missing"));
    }

    [Fact]
    public void AutomaticStashPricesRequireOneIdentifiableSeason()
    {
        var hour=new ExchangeHour(ExchangeHour.LastHour,new()
        {
            ["Standard"]=[], ["Hardcore"]=[], ["Early Access"]=[], ["HC Early Access"]=[],
            ["Club (PL12345)"]=[]
        });
        Assert.Empty(LootMarket.Resolve(hour,""));
        hour.Markets["Spring"]=[];
        Assert.Equal("Spring",LootMarket.Resolve(hour,""));
        hour.Markets["Event"]=[];
        Assert.Empty(LootMarket.Resolve(hour,""));
        hour.Markets["HC Spring"]=[];
        Assert.Equal("Spring",LootMarket.Resolve(hour,""));
        hour.Markets["Hardcore Event"]=[];
        Assert.Empty(LootMarket.Resolve(hour,""));
    }

    [Fact]
    public void LocalExchange()
    {
        if(Environment.GetEnvironmentVariable("WAYMARK_LOOT_REVIEW") is not {} folder) return;
        var file=Path.Combine(folder,"exchange.json");
        if (!File.Exists(file)) return;
        var bytes=File.ReadAllBytes(file);
        using var root=System.Text.Json.JsonDocument.Parse(bytes);
        var data=ExchangeHour.Parse(bytes,root.RootElement.GetProperty("next_change_id").GetInt64()-3600,LootPack.Data.Market);
        var book=new PriceBook(data,LootMarket.Resolve(data,""),"Exalted Orb");
        File.WriteAllLines(Path.Combine(folder,"prices.txt"),LootPack.Data.Tabs.Select(t=>
            $"{t.Key} {t.Value.Count(s=>book.Price(s.Name)!=null)}/{t.Value.Length}").Concat(new[]{
            "Regal Orb","Chaos Orb","Orb of Chance","Orb of Annulment"
        }.Concat(LootPack.Names.Where(n=>n.StartsWith("Uncut "))).Select(n=>$"{n}: {book.Price(n)}")));
        Assert.True(book.Price("Orb of Annulment")>0);
        Assert.True(book.Price("Simulacrum Splinter")>0);
    }

    private sealed record RewardCase(string Name,int Count);

    private static RewardCase[] RewardCases(string path)
    {
        var cases=System.Text.Json.JsonSerializer.Deserialize<RewardCase[]>(
            File.ReadAllText(Path.ChangeExtension(path,"expected.json")))!;
        Assert.NotEmpty(cases);
        return cases;
    }

    [Fact]
    public void LocalCurrencyTab()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_STASH_FILE") is not {Length:>0} path) return;
        using var frame=new Bitmap(path);
        Assert.Equal(new Placement(),Alignment.Detect(frame,[]));
        Assert.Equal(new Placement(),new StashPanel(frame).MatchSlots());
        using var scaled=new Bitmap(frame,1920,1080);
        Assert.Equal(new Placement(),Alignment.Detect(scaled,[]));
        using var wide=new Bitmap(3440,1440);
        using(var g=Graphics.FromImage(wide)) g.DrawImageUnscaled(frame,0,0);
        Assert.Equal(new Placement(),Alignment.Detect(wide,[]));
        var saved=Alignment.Learn(frame,new())!;
        Assert.True(saved.Matches(frame));
        Assert.False(saved.Matches(scaled));
        Assert.Empty(RewardReader.Lines(frame,false));
    }

    [Fact]
    public void LocalRewardPanel()
    {
        if (Environment.GetEnvironmentVariable("WAYMARK_REWARD_FILE") is not {Length:>0} path) return;
        using var frame=new Bitmap(path);
        var lines=RewardReader.Lines(frame,false);
        var rows=new RewardReader().Read(frame,false,default);
        var rewards=rows.Select(r=>Rewards.Parse(r,"",[])).ToArray();
        if (Environment.GetEnvironmentVariable("WAYMARK_LOOT_REVIEW") is { } dir)
            File.WriteAllLines(Path.Combine(dir,"ocr.txt"),lines.Select(l=>l.ToString()).Concat(rewards.Select(r=>$"{r.Source.Y} {r.Source.Raw} -> {r.Count} {r.Name}")));
        var expected=RewardCases(path);
        Assert.Equal(expected.Select(r=>r.Name),rewards.Select(r=>r.Name));
        Assert.Equal(expected.Select(r=>(int?)r.Count),rewards.Select(r=>r.Count));
        Assert.Null(Alignment.Detect(frame,[]));
        using var scaled=new Bitmap(frame,1920,1080);
        var smaller=new RewardReader().Read(scaled,false,default).Select(r=>Rewards.Parse(r,"",[])).ToArray();
        if(Environment.GetEnvironmentVariable("WAYMARK_LOOT_REVIEW") is { } output)
            File.WriteAllLines(Path.Combine(output,"scaled.txt"),smaller.Select(r=>$"{r.Source.Y} {r.Source.Raw} -> {r.Count} {r.Name}"));
        Assert.Equal(rewards.Select(r=>r.Count),smaller.Select(r=>r.Count));
        Assert.Equal(rewards.Select(r=>r.Name),smaller.Select(r=>r.Name));
    }
}
