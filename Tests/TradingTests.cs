using System.IO;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Trading;
using Listing=Poe2BuildSync.Trading.Listing;
using Xunit;

namespace Poe2BuildSync.Tests;

public class TradingTests : IDisposable
{
    private readonly string _file=Path.Combine(Path.GetTempPath(),$"waymark-{Guid.NewGuid():N}.db");
    private readonly TradeScope _scope=new(Guid.NewGuid(),"Test");
    private static readonly DateTimeOffset Start=new(2026,1,1,9,0,0,TimeSpan.Zero);
    public void Dispose()=>File.Delete(_file);

    internal static void CheckControls(Grid shell,string folder,Action pump,Action<string> shot)
    {
        var db=new TradeLedger(Path.Combine(folder,"merchant.db"));
        var desk=new TradingView(db){Margin=new Thickness(16)};
        shell.Children.Insert(0,desk);
        void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump(); }
        var id=Guid.NewGuid();
        desk.Open(id,"Monk","Standard");
        desk.LoadItem(InspectDataTests.Quill+"\nNote: ~price 2 divine");
        pump();
        shot("trade-start");
        Assert.Equal("2",desk.InitialAmount.Text);
        Click(desk.StartTracking);
        Assert.Single(desk.Events);
        desk.ManualRate.Text="100";
        pump();
        Assert.Equal("Ex",desk.Alternate.SelectedItem);
        Click((Button)desk.Options.Children[0]);
        Assert.Contains("180 Ex",desk.Preview.Text);
        Assert.Single(desk.Events);
        shot("trade-preview");
        Click(desk.Confirm);
        Assert.Single(desk.Events);
        Assert.Equal("180",desk.Amount.Text);
        desk.Amount.Text="179";
        Click(desk.Record);
        Click(desk.Record);
        Assert.Equal(2,desk.Events.Length);
        Assert.Equal(179m,desk.Events.Last().Price.Amount);
        Click(desk.Track);
        desk.LoadItem(InspectDataTests.Quill+"\nNote: ~price 20 exalted");
        pump();
        Assert.Equal("Track separately",desk.StartTracking.Content);
        Click(desk.StartTracking);
        Assert.Equal(2,desk.ListingList.Children.Count);
        shot("trade-list");
        Click(desk.BalanceTab);
        foreach (var n in new[]{10,-4,2})
        {
            Click(desk.AddMovement);
            desk.Quantity.Text=Math.Abs(n).ToString();
            desk.Direction.SelectedIndex=n<0 ? 1 : 0;
            Click(desk.SaveMovement);
        }
        Assert.Contains("+8 Ex",desk.Net.Text);
        Assert.Equal(3,desk.Entries.Children.Count);
        Assert.Equal(8,desk.Chart.Children.Count);
        shot("trade-balance");
        Click(desk.Earlier);
        Assert.StartsWith("0 Ex",desk.Net.Text);
        Assert.StartsWith("No entries",Assert.Single(desk.Entries.Children.OfType<TextBlock>()).Text);
        Assert.Empty(desk.Entries.Children.OfType<DockPanel>());
        Click(desk.Later);
        Assert.Equal(3,desk.Entries.Children.Count);
        desk.Period.SelectedIndex=1;
        pump();
        Assert.Equal(31,desk.Chart.Children.Count);
        Click(desk.ListingsTab);
        Click(desk.StopTracking);
        Click(desk.Record);
        Assert.True(desk.Relist.IsVisible);
        Click(desk.Relist);
        Click(desk.Record);
        Assert.Equal(3,desk.ListingList.Children.Count);
        desk.Open(id,"Monk","Other");
        Assert.Empty(desk.Events);
        Assert.Empty(desk.Entries.Children);
        desk.Open(id,"Monk","Standard");
        Assert.Equal(8,desk.Events.Length);
        shell.Children.Remove(desk);
    }

    [Fact]
    public void NotesAndWhitespaceNeverIdentifyAnItemByPrice()
    {
        var a=MerchantItem.Parse(InspectDataTests.Quill+"\n--------\nNote: ~price 20/10 exalted")!;
        var b=MerchantItem.Parse(InspectDataTests.Quill.Replace("\n","\r\n")+"\nNote: ~b/o 1.50 divine")!;
        Assert.Equal(a.Fingerprint,b.Fingerprint);
        Assert.NotEqual(a.Fingerprint,MerchantItem.Parse(InspectDataTests.Quill.Replace("75(","76("))!.Fingerprint);
        Assert.Equal(new Ask(20,"Ex",10),a.Price);
        Assert.Equal(new Ask(1.50m,"Div",1,true),b.Price);
        Assert.Equal("1.50",b.Price!.AmountText);
        Assert.Null(MerchantItem.Parse(InspectDataTests.Quill+"\n~price 1 chaos\n~price 2 chaos")!.Price);
        foreach (var s in new[]{"0","-1","1/0","1.5/2","1.2.3"}) Assert.Null(Ask.ParseNote($"~price {s} chaos"));
    }

    [Fact]
    public void WholeUnitsRespectLotFloorTiesAndWarnings()
    {
        var ladder=Suggestion.Ladder(new Ask(20,"Ex",10),10,16).ToArray();
        Assert.Equal(new decimal[]{18,17,16},ladder.Select(p=>p.Price.Amount));
        Assert.All(ladder,p=>Assert.Equal(10,p.Price.Lot));
        var distorted=Assert.Single(Suggestion.Ladder(new Ask(2,"Div"),10,0));
        Assert.True(distorted.Distorted);
        Assert.Equal(50m,distorted.Cut);
        Assert.Empty(Suggestion.Ladder(new Ask(1,"Ex"),10,0));
        Assert.Equal(9m,Suggestion.Ladder(new Ask(10,"Ex"),15,0).First().Price.Amount);
    }

    [Fact]
    public void ConversionUsesOneHourAndOneLeagueAndHonorsBothOrientations()
    {
        var pairs=new List<PairVolume>{new("Exalted Orb","Divine Orb",1200,12),new("Chaos Orb","Exalted Orb",5,60)};
        var book=new ExchangeHour(ExchangeHour.LastHour,new(){{"Test",pairs}});
        RateQuote? Quote(string a,string b)=>RateQuote.For(book,"Test",a,b);
        Assert.Equal(100m,Quote("Div","Ex")!.Rate);
        Assert.Equal(.01m,Quote("Ex","Div")!.Rate);
        Assert.Equal(2,Quote("Div","Chaos")!.Legs);
        Assert.Equal(180m,Suggestion.Ladder(new Ask(2,"Div"),10,0,Quote("Div","Ex")).First().Price.Amount);
        Assert.Equal(3m,Suggestion.Ladder(new Ask(40,"Ex"),10,0,Quote("Ex","Chaos")).First(p=>p.Price.Unit=="Chaos").Price.Amount);
        Assert.Null(RateQuote.For(book,"Other","Div","Ex"));
        Assert.Null(RateQuote.For(book with {Hour=0},"Test","Div","Ex"));
        pairs[0]=new("Divine Orb","Exalted Orb",3,300);
        Assert.Equal(100m,Quote("Div","Ex")!.Rate);
        pairs.Add(new("Divine Orb","Exalted Orb",4,600));
        Assert.Null(Quote("Div","Ex"));
        pairs[1]=new("Chaos Orb","Exalted Orb",1,12);
        Assert.Null(Quote("Ex","Chaos"));
        Assert.DoesNotContain(Suggestion.Ladder(new Ask(10,"Ex"),10,0,new("Ex","Div",.1m,"manual",1,null)),p=>p.Price.Unit=="Div");
    }

    [Fact]
    public void IdenticalListingsNeverMergeAndRelistsHaveIndependentClocks()
    {
        var store=new TradeLedger(_file);
        var original=new TradeEntry(Guid.NewGuid(),1,EntryKind.Start,Start,new(20,"Ex"),"Twin","Emerald","same");
        var twin=original with {Id=Guid.NewGuid()};
        var op=Guid.NewGuid();
        Assert.True(store.Append(_scope,original,op));
        Assert.False(store.Append(_scope,original,op));
        store.Append(_scope,twin,Guid.NewGuid());
        Listing Load()=>new(new TradeLedger(_file).Read(_scope).Where(e=>e.Id==original.Id).ToArray());
        var change=Load().Next(new(18,"Ex"),Start.AddHours(3));
        store.Append(_scope,change,Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(()=>store.Append(_scope,change,Guid.NewGuid()));
        var now=Start.AddHours(4.25);
        store.Append(_scope,Load().Next(change.Price,now),Guid.NewGuid());
        Assert.Equal("4h 15m",Listing.Age(Load().First.At,now));
        Assert.Equal("1h 15m",Listing.Age(Load().Since,now));
        Assert.Equal("Check clock",Listing.Age(now,Start));
        Assert.Empty(store.Read(_scope with {League="Next"}));
        Assert.Empty(store.Read(_scope with {Profile=Guid.NewGuid()}));
        Assert.Equal(20m,store.Read(_scope).Single(e=>e.Id==twin.Id).Price.Amount);
        store.Append(_scope,Load().Next(change.Price,now,true),Guid.NewGuid());
        Assert.False(Load().Active);
        var relist=Load().Relist(change.Price,now);
        store.Append(_scope,relist,Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(()=>store.Append(_scope,Load().Relist(change.Price,now),Guid.NewGuid()));
        Assert.Equal(original.Id,store.Read(_scope).Last().Previous);
        Assert.False(Load().Active);
    }

    [Fact]
    public void ManualFlowsRebuildOfflineAndIgnorePendingAndCorrections()
    {
        var store=new TradeLedger(_file);
        void Write(TradeEntry e)=>store.Append(_scope,e,Guid.NewGuid());
        TradeEntry Move(int signed)=>new(Guid.NewGuid(),1,signed>0 ? EntryKind.Received : EntryKind.Spent,
            Start,new(Math.Abs(signed),"Ex"));
        Write(Move(10)); Write(Move(-4)); Write(Move(2));
        var pending=Move(-12) with {Status=FlowStatus.Pending};
        Write(pending);
        Candle[] Chart()=>Candle.Build(new TradeLedger(_file).Read(_scope),"Ex",TimeZoneInfo.Utc,new(2026,1,1),2,1);
        var bars=Chart();
        Assert.Equal((0m,10m,0m,8m),(bars[0].Open,bars[0].High,bars[0].Low,bars[0].Close));
        Assert.Equal(8m,bars[1].Open);
        Assert.Equal(8m,bars[1].Close);
        Assert.Empty(bars[1].Entries);
        Write(pending with {Revision=2,Status=FlowStatus.Confirmed});
        Assert.Equal(-4m,Chart()[0].Low);
        Write(pending with {Revision=3,Status=FlowStatus.Corrected});
        Assert.Equal(8m,Chart()[1].Close);
    }

    [Fact]
    public void ConfirmingAnOlderPendingMovementPreservesOrderWithinTheMinute()
    {
        var first=new TradeEntry(Guid.NewGuid(),1,EntryKind.Received,Start,new(5,"Ex"),Status:FlowStatus.Pending){Sequence=1};
        var second=new TradeEntry(Guid.NewGuid(),1,EntryKind.Spent,Start,new(3,"Ex")){Sequence=2};
        var confirmed=first with {Revision=2,Status=FlowStatus.Confirmed,Sequence=3};
        var candle=Candle.Build([first,second,confirmed],"Ex",TimeZoneInfo.Utc,new(2026,1,1),1,1).Single();
        Assert.Equal(0m,candle.Low);
        Assert.Equal(5m,candle.High);
        Assert.Equal(2m,candle.Close);
    }

    [Fact]
    public void LocalMidnightAndRepeatedFallBackHourUseAbsoluteOrder()
    {
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        TradeEntry At(int hour,int signed)=>new(Guid.NewGuid(),1,signed>0 ? EntryKind.Received : EntryKind.Spent,
            new DateTimeOffset(2026,11,1,hour,15,0,TimeSpan.Zero),new(Math.Abs(signed),"Ex"));
        TradeEntry[] items=[At(6,-2),At(5,3),At(3,1)];
        var bars=Candle.Build(items,"Ex",zone,new(2026,10,31),2,1);
        Assert.Equal(1m,bars[0].Close);
        Assert.Equal(4m,bars[1].High);
        Assert.Equal(2m,bars[1].Close);
        Assert.Equal(2m,Candle.Build(items,"Ex",zone,new(2026,10,31),1,7)[0].Close);
    }
}
