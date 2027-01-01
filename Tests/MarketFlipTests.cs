using System.IO;
using System.Text;
using System.Text.Json;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Trading;
using Xunit;

namespace Poe2BuildSync.Tests;

public sealed class MarketFlipTests
{
    private static FlipRate Lot(string a,string b,long give,long get,long? gold=null) =>
        new(a,b,give,get,FlipSource.Manual,gold);

    [Fact]
    public void DivineMasterworkLoopUsesWholeLotsAndFeesOnReceipts()
    {
        var rates=FlipMarket.Empty.Quotes(FlipMarket.Sample);
        Assert.Empty(MarketFlip.Search(rates,new("Divine Orb",2)).Routes);
        Assert.Empty(MarketFlip.Search(rates,new("Divine Orb",3,2)).Routes);
        var route=Assert.Single(MarketFlip.Search(rates,new("Divine Orb",5)).Routes);
        Assert.Equal(3,route.Cost);
        Assert.Equal(4,route.Return);
        Assert.Equal(1,route.Profit);
        Assert.Equal(1m/3,route.Score);
        Assert.Equal(149000m,route.Gold);
        Assert.Equal(new long[]{1140,6,4},route.Legs.Select(l=>l.Get));
        Assert.Empty(MarketFlip.Search(rates,new("Divine Orb",3,GoldValue:100000)).Routes);
    }

    [Fact]
    public void NoFractionalPayoffsOrRepeatedIntermediateTrips()
    {
        FlipRate[] graph=[new("A","B",100,91,FlipSource.Ggg),Lot("B","A",1,2),Lot("B","C",1,2),Lot("C","B",1,3)];
        Assert.Empty(MarketFlip.Search(graph,new("A",1)).Routes);
        Assert.Empty(MarketFlip.Search(graph,new("A",2)).Routes);
        Assert.Empty(MarketFlip.Search([Lot("A","B",1,1),..graph[1..]],new("A",1,Via:"C")).Routes);
    }

    [Fact]
    public void FourTradeWinnerOptionalGoldAndMissingFees()
    {
        FlipRate[] graph=[Lot("A","B",2,3,200),Lot("B","C",2,1,1),Lot("C","D",1,1,1),Lot("D","A",1,5,1),
            Lot("A","Z",2,1,1),Lot("Z","A",1,3,1),Lot("A","X",2,1),Lot("X","A",1,4,0)];
        var q=new FlipQuery("A",2);
        var all=MarketFlip.Search(graph,q);
        Assert.Equal(new long[]{3,2,1},all.Routes.Select(r=>r.Profit));
        Assert.Equal(1,all.Routes[0].Legs[1].Spare);
        Assert.Null(all.Routes[1].Gold);
        Assert.Equal(2,MarketFlip.Search(graph,q with {Trades=3}).Profitable);
        Assert.Single(MarketFlip.Search(graph,q with {Via="B"}).Routes);
        var net=MarketFlip.Search(graph,q with {GoldValue=250});
        Assert.Equal(1,net.UnknownFees);
        Assert.Equal("Z",net.Routes.First().Legs[0].Rate.To);
        Assert.Equal(.492m,net.Routes.First().Score);
        var efficient=MarketFlip.Search(graph,q with {PerGold=true});
        Assert.Equal("Z",efficient.Routes[0].Legs[0].Rate.To);
        Assert.Equal(25000m,efficient.Routes[0].Score);
    }

    [Fact]
    public void SameStakeCanEarnMorePerGoldByKeepingIntermediateUnits()
    {
        FlipRate[] graph=[new("A","B",5,15,FlipSource.Ggg,2,Worst:new(5,15)),Lot("B","C",1,13,3),
            Lot("C","D",5,10,6),new("D","A",24,20,FlipSource.Ggg,9,Worst:new(24,20))];
        var q=new FlipQuery("A",1);
        Assert.Equal(10,MarketFlip.Search(graph,q).Routes.Single().Return);
        foreach (var adjusted in new[]{q with {PerGold=true},q with {GoldValue=26}})
        {
            var winner=Assert.Single(MarketFlip.Search(graph,adjusted).Routes);
            Assert.Equal(8,winner.Return);
            Assert.Equal(177m,winner.Gold);
            Assert.Equal(8,winner.Legs[2].Spare);
        }
    }

    [Fact]
    public void VolumeLimitShrinksTheLotAndPriceCheckRejectsOutliers()
    {
        FlipRate[] rates=[new("A","X",9,18,FlipSource.Ggg,Reference:2,Worst:new(1,2)),
            new("X","Y",500,1000,FlipSource.Ggg,Reference:2,Worst:new(1,2)),
            new("Y","A",1000,500,FlipSource.Ggg,Reference:0.5m,Worst:new(2,1))];
        var q=new FlipQuery("A",15,Turnover:5,CrossCheck:true);
        Assert.Equal(1,Assert.Single(MarketFlip.Search(rates,q).Routes).Cost);
        Assert.Equal(4,Assert.Single(MarketFlip.Search(rates,q with {Turnover=1}).Routes).Cost);
        rates[0]=rates[0] with {Reference=1.5m};
        Assert.Empty(MarketFlip.Search(rates,q).Routes);
        rates[0]=Lot("A","X",1,2);
        Assert.Single(MarketFlip.Search(rates,q).Routes);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>MarketFlip.Search(rates,q,cts.Token));
    }

    [Fact]
    public void CompareWithExhaustiveIntegerSearch()
    {
        var rand=new Random(710);
        for (int i=0;i<800;i++)
        {
            string[] nodes=["A","B","C","D","A"];
            var graph=Enumerable.Range(0,4).Select(k=>new FlipRate(nodes[k],nodes[k+1],rand.Next(1,15),
                rand.Next(1,21),rand.Next(2)==0?FlipSource.Ggg:FlipSource.Manual,rand.Next(10)))
                .Select(r=>r.Lot ? r : r with {Give=r.Give*2,Get=r.Get*2,Worst=new(r.Give,r.Get)}).ToArray();
            var q=new FlipQuery("A",35,GoldValue: i%3==0?100:null,PerGold:i%3==1);
            var expected=0m;
            bool checkRange=false;
            // Enumerate all choices of how much to keep before each exchange.
            void Walk(int index,long budget,long cost,long fees)
            {
                if (index==graph.Length)
                {
                    var score=q.PerGold ? (fees>0 ? (budget-cost)*100000m/fees : 0) :
                        ((decimal)budget-cost-(q.GoldValue==null?0:fees/100m))/cost;
                    expected=Math.Max(expected,score);
                    return;
                }
                var e=graph[index];
                long amount=e.Source==FlipSource.Ggg ? Math.Min(budget,e.Give/2) : budget;
                for(long pay=1;pay<=amount;pay++)
                {
                    if (e.Lot && pay%e.Give!=0) continue;
                    var (give,get)=checkRange && e.Worst is {} worst ? worst : new PairRatio(e.Give,e.Get);
                    long receipt=pay*get/give;
                    if(receipt!=0) Walk(index+1,receipt,index==0 ? pay:cost,fees+receipt*e.GoldPerUnit!.Value);
                }
            }
            Walk(0,35,0,0);
            Assert.Equal(expected,MarketFlip.Search(graph,q).Routes.SingleOrDefault()?.Score??0);
            if (expected==0) continue;
            decimal average=expected;
            foreach(int k in Enumerable.Range(0,graph.Length))
                if (!graph[k].Lot) graph[k]=graph[k] with {Worst=new(graph[k].Give+1,graph[k].Get)};
            checkRange=true;
            expected=0;
            Walk(0,35,0,0);
            var result=MarketFlip.Search(graph,q);
            Assert.Equal(expected,result.Routes.SingleOrDefault()?.Score??0);
            Assert.Equal(expected==0 ? average : 0,result.Watch.SingleOrDefault()?.Score??0);
        }
    }

    [Fact]
    public void WholeLotsAreOptimizedAgainAtAdverseRatesAndMissingRangesOnlyAppearOnWatch()
    {
        var q=new FlipQuery("A",3);
        var first=new FlipRate("A","B",100,500,FlipSource.Ggg,1,Worst:new(2,7));
        FlipRate[] rates=[first,Lot("B","C",7,1,1),Lot("C","A",1,3,1)];
        var ranked=MarketFlip.Search(rates,q);
        var route=Assert.Single(ranked.Routes);
        Assert.False(route.NeedsCheck);
        Assert.Equal(2,route.Cost);
        Assert.Equal(3,route.Return);
        Assert.Equal(11m,route.Gold);
        Assert.Empty(ranked.Watch);
        rates[0]=first with {Worst=null};
        var unknown=MarketFlip.Search(rates,q);
        Assert.Empty(unknown.Routes);
        Assert.Equal(6,Assert.Single(unknown.Watch).Return);
        Assert.Contains("Incomplete",MarketFlipView.CheckPrice(unknown.Watch[0].Legs[0],5));
        rates[0]=first;
        var fees=MarketFlip.Search(rates,q with {GoldValue=10});
        Assert.Empty(fees.Routes);
        Assert.True(Assert.Single(fees.Watch).NeedsCheck);
    }

    internal static FlipMarket AbyssMarket()
    {
        const string div="Divine Orb",ex="Exalted Orb",ess="Essence of the Abyss";
        long hour=ExchangeHour.LastHour;
        PairVolume[] Parse(long time,string rows)
        {
            string json=$$"""
                {"next_change_id":{{time+3600}},"markets":[{{rows}}]}
                """;
            return [..ExchangeHour.Parse(Encoding.UTF8.GetBytes(json),time,
                new(){{"e",ess},{"x",ex},{"d",div}},true).Markets["Test"]];
        }
        var now=Parse(hour,"""
            {"league":"Test","market_id":"e|x","market_pair":["e","x"],"volume_traded":{"x":10176,"e":1008},"lowest_ratio":{"e":1,"x":13},"highest_ratio":{"x":9,"e":1}},
            {"league":"Test","market_id":"e|d","market_pair":["e","d"],"volume_traded":{"e":1213,"d":54},"lowest_ratio":{"e":22,"d":1},"highest_ratio":{"d":1,"e":25}}
            """);
        var before=Parse(hour-3600,"""
            {"league":"Test","market_id":"x|e","market_pair":["x","e"],"volume_traded":{"e":1065,"x":11122},"lowest_ratio":{"x":10,"e":1},"highest_ratio":{"e":1,"x":15}},
            {"league":"Test","market_id":"e|d","market_pair":["e","d"],"volume_traded":{"d":58,"e":1315},"lowest_ratio":{"e":22,"d":1},"highest_ratio":{"e":24,"d":1}}
            """);
        return new(hour,now,[new(div,div,1,null,0),new(ex,div,.003008m,null,0),
            new(ess,div,.03715m,null,0)],DateTimeOffset.UtcNow,"",before);
    }

    [Fact]
    public void AbyssEssenceProfitDependsOnUnconfirmedOffers()
    {
        const string div="Divine Orb",ex="Exalted Orb",ess="Essence of the Abyss";
        var market=AbyssMarket();
        var sale=Lot(div,ex,3,972);
        var rates=market.Quotes([sale]);
        var q=new FlipQuery(div,3,Turnover:5,CrossCheck:true);
        Assert.Equal(new PairRatio(1,9),rates.Single(r=>r.From==ess && r.To==ex).Worst);
        foreach (var mode in new[]{q,q with {PerGold=true},q with {GoldValue=300000},q with {CrossCheck=false,Turnover=2}})
        {
            var result=MarketFlip.Search(rates,mode);
            Assert.Empty(result.Routes);
            Assert.Equal(0,result.Profitable);
            var idea=Assert.Single(result.Watch);
            Assert.True(idea.NeedsCheck);
            var buy=idea.Legs[1];
            Assert.Equal(951,buy.Give);
            Assert.Equal(972,buy.Available);
            Assert.Equal(91,buy.Get);
            Assert.Equal(91000m,buy.Gold);
            Assert.Equal(1365,buy.Rate.Needed(91,true));
            Assert.Equal(64,buy.Rate.Receive(972,5,true));
            Assert.Equal(100,idea.Legs[2].Rate.Needed(4,true));
            var entered=MarketFlip.Search(market.Quotes([sale,Lot(ex,ess,15,1)]),mode);
            Assert.Empty(entered.Routes);
            Assert.Empty(entered.Watch);
        }
    }

    [Fact]
    public void MissingMalformedOrZeroLimitsNeverBecomeAConfirmedQuote()
    {
        long hour=ExchangeHour.LastHour;
        foreach (string high in new[]{"",""" , "highest_ratio":null""",""" , "highest_ratio":{"a":1,"b":0} """,
            """ , "highest_ratio":{"a":"1","b":1} """,""" , "highest_ratio":{"b":1} """})
        {
            string json=$$"""
                {"next_change_id":{{hour+3600}},"markets":[{"league":"Test","market_id":"a|b","market_pair":["a","b"],
                "volume_traded":{"b":200,"a":100},"lowest_ratio":{"a":1,"b":2} {{high}} }]}
                """;
            var rows=ExchangeHour.Parse(Encoding.UTF8.GetBytes(json),hour,new(),true).Markets["Test"].ToArray();
            var market=new FlipMarket(hour,rows,[],null,"",rows);
            Assert.All(market.Quotes([]),r=>Assert.Null(r.Worst));
        }
    }

    [Fact]
    public void GreaterJewellerVerisiumSpikeNeverRanksWithFiltersOff()
    {
        const string div="Divine Orb",orb="Greater Jeweller's Orb",liquid="Liquid Verisium";
        var current=new PairVolume[]{new(orb,div,821,20),new(orb,liquid,1,930),new(liquid,div,23957,1420)};
        var prior=new PairVolume[]{new(orb,div,1615,28),new(liquid,div,26441,1434)};
        var prices=new NinjaPrice[]{new(div,div,1,null,0),new(orb,div,.004512m,null,0),new(liquid,div,.0535m,null,0)};
        var snapshot=new FlipMarket(1798765200,current,prices,null,"",prior);
        var q=new FlipQuery(div,3,Via:orb,Turnover:1,CrossCheck:false);
        foreach (var market in new[]{snapshot,snapshot with {Prices=[]},snapshot with {PriorTrades=current,Prices=[]}})
        {
            var quotes=market.Quotes([]);
            Assert.NotNull(quotes.Single(x=>x.From==orb && x.To==liquid).Excluded);
            foreach(var mode in new[]{q,q with {GoldValue=100000},q with {PerGold=true}})
                Assert.Empty(MarketFlip.Search(quotes,mode).Routes);
        }
        // Even a repeated high-volume extreme is unusable, in either direction.
        current[1]=new(orb,liquid,100,93000);
        var repeated=(snapshot with {PriorTrades=current}).Quotes([]);
        Assert.All(repeated.Where(r=>r.From!=div && r.To!=div),r=>Assert.Equal("Far from poe.ninja",r.Excluded));
        Assert.Empty(MarketFlip.Search(repeated,q).Routes);
    }

    [Fact]
    public void RatesAndCapacityAreConservativeIndependentlyInBothDirections()
    {
        var market=new FlipMarket(7200,[new("A","B",200,400)],[],null,"",[new("B","A",250,100)]);
        var rates=market.Quotes([]);
        var ab=rates.Single(r=>r.From=="A");
        var ba=rates.Single(r=>r.From=="B");
        Assert.Equal(100,ab.HourlyVolume);
        Assert.Equal(250,ba.HourlyVolume);
        Assert.Equal(40,ab.Receive(100,5));
        Assert.Equal(20,ba.Receive(100,5));
        Assert.Null(ab.Excluded);
        Assert.Null(ba.Excluded);
        var volatilePair=market with {PriorTrades=[new("A","B",200,900)]};
        Assert.All(volatilePair.Quotes([]),r=>Assert.NotNull(r.Excluded));
        Assert.All((market with {PriorTrades=null}).Quotes([]),r=>Assert.NotNull(r.Excluded));
        var manual=volatilePair.Quotes([Lot("A","B",1,3)]);
        Assert.Null(manual.Single(r=>r.From=="A").Excluded);
        Assert.NotNull(manual.Single(r=>r.From=="B").Excluded);
    }

    [Fact]
    public void NonCorePairsSurviveAndManualRatesOnlyReplaceOneDirection()
    {
        var hour=ExchangeHour.LastHour;
        var raw=JsonSerializer.SerializeToUtf8Bytes(new{next_change_id=hour+3600,markets=new[]{
            new {league="Test",market_id="a|b",market_pair=new[]{"a","b"},volume_traded=new{a=31,b=72}},
            new {league="Else",market_id="a|b",market_pair=new[]{"a","b"},volume_traded=new{a=1,b=1}}}});
        var data=ExchangeHour.Parse(raw,hour,new(){{"a","Rune"}},true);
        var market=new FlipMarket(hour,[..data.Markets["Test"]],[],null,"");
        var quotes=market.Quotes([Lot("Rune","b",1,5)]);
        Assert.Equal(5,quotes.Single(x=>x.From=="Rune").Get);
        Assert.Equal(31,quotes.Single(x=>x.To=="Rune").Get);
        Assert.Throws<InvalidDataException>(()=>ExchangeHour.Parse(raw,hour-3600,new(),true));
    }

    [Fact]
    public void NinjaOnlyPricesAreReferenceOnlyAndGGGWins()
    {
        var prices=NinjaPrice.Read(Encoding.UTF8.GetBytes("""
            {"core":{"items":[{"id":"d","name":"Divine Orb"}],"primary":"d"},
             "items":[{"id":"r","name":"Rune"},{"id":"x","name":"Other"}],
             "lines":[{"id":"d","primaryValue":1},{"id":"r","primaryValue":0.2,"maxVolumeCurrency":"d","maxVolumeRate":5},
                      {"id":"x","primaryValue":3}]}
            """));
        var market=FlipMarket.Empty with {Prices=prices};
        var pair=market.Quotes([]);
        Assert.Equal(2,pair.Length);
        Assert.All(pair,r=>Assert.NotNull(r.Excluded));
        Assert.Equal(10,pair.Single(r=>r.From=="Divine Orb").Receive(2,1));
        var actual=(market with {Trades=[new("Divine Orb","Rune",2,16)]}).Quotes([]);
        Assert.All(actual,r=>{Assert.Equal(FlipSource.Ggg,r.Source);Assert.True(r.Outlier);});
        Assert.Empty(MarketFlip.Search(actual,new("Divine Orb",4)).Routes);
    }

    internal static FlipMarket? Recorded(string? folder)
    {
        if (folder==null || !File.Exists(Path.Combine(folder,"ggg-1.json"))) return null;
        var data=File.ReadAllBytes(Path.Combine(folder!,"ggg.json"));
        using var root=JsonDocument.Parse(data);
        var hour=root.RootElement.GetProperty("next_change_id").GetInt64()-3600;
        var history=ExchangeHour.Parse(data,hour,ExchangeItems.Names,true);
        var league=history.Markets.MaxBy(p=>p.Value.Count).Key;
        var previous=ExchangeHour.Parse(File.ReadAllBytes(Path.Combine(folder,"ggg-1.json")),hour-3600,ExchangeItems.Names,true);
        var ninja=Directory.GetFiles(folder!,"poe-*.json").Append(Path.Combine(folder!,"ninja.json"))
            .SelectMany(file=>NinjaPrice.Read(File.ReadAllBytes(file))).ToArray();
        return new(hour,[..history.Markets[league]],ninja,DateTimeOffset.UtcNow,"",[..previous.Markets[league]]);
    }

    [Fact]
    public void OptionalRecordedExchangeSample()
    {
        var folder=Environment.GetEnvironmentVariable("WAYMARK_GUIDE_RENDER");
        if (Recorded(folder) is not {} market) return;
        var quotes=market.Quotes([]);
        var report=new List<string>{$"{market.Trades.Length} pairs, {market.Prices.Length} reference prices, {quotes.Count(r=>r.GoldPerUnit==null)} missing fees"};
        foreach(var q in new FlipQuery[]{new("Divine Orb",3),new("Divine Orb",3,Turnover:5,CrossCheck:true),
            new("Divine Orb",3,GoldValue:100000),new("Divine Orb",3,PerGold:true),
            new("Divine Orb",3,Turnover:5,CrossCheck:true,PerGold:true),new("Exalted Orb",2000)})
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var result=MarketFlip.Search(quotes,q);
            report.Add($"{q} {clock.ElapsedMilliseconds}ms · {result.Checked} cycles · {result.Profitable} ranked · {result.ToCheck} to check");
            var both=result.Routes.Concat(result.Watch);
            report.AddRange(both.Take(3).Select(r=>string.Join(" ",r.Legs.Select(l=>$"{l.Give} {l.Rate.From}"))+" → "+r.Return));
            Assert.True(result.Checked>0);
            Assert.All(result.Routes,r=>Assert.All(r.Legs,l=>Assert.True(l.Rate.Worst!=null && l.Rate.Receive(l.Give,q.Turnover,true)>=l.Get)));
            Assert.All(both,r=>Assert.True(r.Legs.All(l=>l.Give>0 && l.Get>0 && l.Rate.Excluded==null &&
                l.Rate.HourlyVolume>=2*l.Give && l.Rate.Source==FlipSource.Ggg)));
        }
        File.WriteAllLines(Path.Combine(folder!,"report.txt"),report);
    }
}
