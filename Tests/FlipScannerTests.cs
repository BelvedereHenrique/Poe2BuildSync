using System.Drawing;
using System.IO;
using Poe2BuildSync.Trading;
using Xunit;

namespace Poe2BuildSync.Tests;

public sealed class FlipScannerTests
{
    private static readonly DateTimeOffset Stamp=DateTimeOffset.UnixEpoch;
    private static readonly FlipQuery Query=new("Divine Orb",3,Turnover:5,CrossCheck:true);
    private static FlipResults Search(FlipChecks book)=>MarketFlip.Search(FlipMarket.Empty.Quotes(book.Rates),Query);
    private static FlipChecks Example()
    {
        var book=new FlipChecks();
        foreach(var rate in FlipMarket.Sample)
            book.Record(new(rate.From,rate.To,rate.Give,rate.Get,rate.Get,null),Stamp);
        return book;
    }

    [Fact]
    public void ScansOnlyVerifyIfAllLotsFitTheVisibleBestStock()
    {
        var book=Example();
        var result=Search(book);
        var flip=Assert.Single(result.Verified);
        Assert.True(flip.Verified);
        Assert.Equal(4,flip.Return);
        Assert.Equal(116960m,flip.Gold);
        Assert.Empty(result.Routes);
        Assert.Empty(result.Watch);
        Assert.Empty(FlipChecks.Plan(result.Display));
        book.Record(new("Chaos Orb","Divine Orb",9,1,3,750),Stamp);
        Assert.Empty(Search(book).Display);
        book.Record(new("Chaos Orb","Divine Orb",9,1,null,750),Stamp);
        var partial=Search(book);
        Assert.Empty(partial.Verified);
        Assert.Equal(116760m,Assert.Single(partial.Watch).Gold);
        Assert.Equal("Chaos Orb",Assert.Single(FlipChecks.Plan(partial.Display)).Step.Rate.From);
        book.Record(new("Chaos Orb","Divine Orb",9,1,4,750),Stamp);
        Assert.Equal(116760m,Assert.Single(Search(book).Verified).Gold);
    }

    [Fact]
    public void BestOfferStockLimitsFillsUntilTheNextScan()
    {
        var book=new FlipChecks();
        book.Record(new("Regal Orb","Divine Orb",24,1,3,null),Stamp);
        var rate=Assert.Single(book.Rates);
        Assert.Equal(3,rate.Receive(130,5));
        Assert.Equal(1,rate.Receive(47,5));
        Assert.Equal(0,rate.Receive(23,5));
        var order=new ExchangeOffer("Regal Orb","Divine Orb",25,1,null,800,130,5);
        Assert.True(order.DifferentOrder);
        Assert.False((order with {OrderGive=125}).DifferentOrder);
        book.Record(order,Stamp.AddMinutes(1));
        Assert.Null(Assert.Single(book.Rates).Stock);
        Assert.Equal(5,Assert.Single(book.Rates).Receive(130,5));
        Assert.False(book.Expire(Stamp.AddMinutes(3)));
        Assert.True(book.Expire(Stamp.AddMinutes(4)));
        Assert.Empty(book.Rates);
    }

    [Fact]
    public void SharedPairsAreCheckedFirstAndOtherDirectionsAreIndependent()
    {
        var ab=new FlipRate("A","B",200,300,FlipSource.Ggg);
        var r1=new FlipRoute([new(new("X","A",10,10,FlipSource.Ggg),2,2,0),new(ab,2,3,0)],1);
        var r2=new FlipRoute([new(ab,2,3,0),new(new("B","X",10,10,FlipSource.Ggg),3,3,0)],1);
        var targets=FlipChecks.Plan([r1,r2]);
        Assert.Equal(2,targets[0].Routes);
        Assert.Equal(ab,targets[0].Step.Rate);
        var book=new FlipChecks {Minutes=1};
        book.Record(new("A","B",2,3,12,null),Stamp);
        book.Record(new("B","A",4,1,10,null),Stamp.AddSeconds(5));
        Assert.True(book.Expire(Stamp.AddSeconds(60)));
        Assert.Equal("B",Assert.Single(book.Rates).From);
    }

    [Fact]
    public void LiveBuyOverridesAverageAndExpiresBackToManualPrice()
    {
        const string ex="Exalted Orb",annul="Orb of Annulment";
        var market=MarketFlipTests.VariableMarket();
        FlipRate[] manual=[new("Divine Orb",ex,3,925,FlipSource.Manual),new(ex,annul,10,1,FlipSource.Manual)];
        var book=new FlipChecks();
        FlipResults Current()=>MarketFlip.Search(market.Quotes(manual.Concat(book.Rates)),Query);
        Assert.NotEmpty(Current().Display);
        book.Record(new(ex,annul,16,1,null,1000,1152,72),Stamp);
        Assert.Empty(Current().Display);
        book.Expire(Stamp.AddMinutes(3));
        Assert.NotEmpty(Current().Display);
    }

    [Fact]
    public void ScannedWholeLotsMatchExhaustiveTradesWithLimitedStockAndGold()
    {
        var rng=new Random(6403);
        for(int i=0;i<500;i++)
        {
            string[] nodes=["A","B","C","D","A"];
            int depth=2+i%3;
            nodes[depth]="A";
            var rates=Enumerable.Range(0,depth).Select(j=>new FlipRate(nodes[j],nodes[j+1],
                rng.Next(1,9),rng.Next(1,10),FlipSource.Scan,rng.Next(1,10),
                Stock:rng.Next(1,30),ScannedAt:Stamp)).ToArray();
            var query=new FlipQuery("A",rng.Next(1,30),depth,GoldValue:i%5==1?100:null,PerGold:i%5==2);
            decimal expected=0;
            void Walk(int index,long budget,long cost,long fees)
            {
                if (index==depth)
                {
                    decimal score=query.PerGold ? (budget-cost)*100000m/fees :
                        (budget-cost-(query.GoldValue==null?0:fees/100m))/cost;
                    expected=Math.Max(expected,score);
                    return;
                }
                var rate=rates[index];
                for(int lots=1;lots*rate.Give<=budget && lots*rate.Get<=rate.Stock;lots++)
                {
                    long received=lots*rate.Get;
                    Walk(index+1,received,index==0 ? lots*rate.Give : cost,fees+received*rate.GoldPerUnit!.Value);
                }
            }
            Walk(0,query.Budget,0,0);
            var result=MarketFlip.Search(rates,query);
            Assert.Empty(result.Routes);
            Assert.Empty(result.Watch);
            Assert.Equal(expected,result.Verified.SingleOrDefault()?.Score??0);
        }
    }

    [Fact]
    public void RatiosConvertToWholeLotsWithoutInventingFractionalCurrency()
    {
        Assert.Equal((49L,4L),ExchangeReader.Ratio("1 : 12.25"));
        Assert.Equal((4L,49L),ExchangeReader.Ratio("12.25 : 1"));
        foreach(var s in new[]{"","0:1","1:0","1:2:3","1:?","12.25","5:130","1:1,5"})
            Assert.Null(ExchangeReader.Ratio(s));
        using var blank=new Bitmap(1280,720);
        Assert.Null(ExchangeReader.Locate(blank,default));
        Assert.Throws<InvalidOperationException>(()=>ExchangeReader.Read(blank,[],default));
    }

    [Fact]
    public void ReadLocalCurrencyExchangeScreens()
    {
        if(Environment.GetEnvironmentVariable("WAYMARK_EXCHANGE_FIXTURES") is not {} dir) return;
        var cases=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,ExchangeOffer>>(
            File.ReadAllText(Path.Combine(dir,"exchange.expected.json")))!;
        Assert.NotEmpty(cases);
        foreach(var (file,expected) in cases)
        {
            using var frame=new Bitmap(Path.Combine(dir,file));
            Assert.Equal(expected,ExchangeReader.Read(frame,ExchangeItems.Fees.Keys.ToArray(),default));
        }
    }
}
