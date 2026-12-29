using System.IO;
using System.Net;
using System.Net.Http;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

public sealed class TabletTests : IDisposable
{
    private readonly string directory=Directory.CreateTempSubdirectory().FullName;
    private ProjectStore Store=>new(Path.Combine(directory,"test.db"));
    public void Dispose()=>Directory.Delete(directory,true);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value=DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow()=>Value;
    }
    private static TabletPlan Plan(int count=6)=>new("fixture","Test Tablet","Standard","PC",10,100,
        Enumerable.Range(0,count).Select(i=>new TabletAffix(((char)('A'+i)).ToString(),i<count/2,i.ToString(),
            "default",1,[$"Effect {(char)('A'+i)} 10"],"",false,[])).ToArray());
    private static TabletOffer Offer(string id,decimal amount,string currency="Exalted Orb",params string[] perfect)=>
        new(id,"account"+id,"Test Tablet",10,[],perfect,amount,currency,1,DateTimeOffset.UnixEpoch);
    private static TabletRates Rates=>new("Standard",default,"test",new(){["Exalted Orb"]=1,["Divine Orb"]=100});
    private static TabletResult Row(string key,decimal? price)=>new(key,price,TabletQuality.High,"",default,[]);

    [Fact]
    public void LegalSetsAndPerfectRolls()
    {
        var p=Plan();
        Assert.Equal(new[]{6,15,18,9},Enumerable.Range(1,4).Select(n=>p.Combinations(n).Count()));
        var all=Plan(33);
        Assert.Equal(561,all.Combinations(1).Count()+all.Combinations(2).Count());
        p.Affixes[1]=p.Affixes[1] with { Group=p.Affixes[0].Group, Lines=["10% less cost","Gain 2"], Range="(5-10)% less cost, Gain (1-2)" };
        Assert.DoesNotContain("A|B",p.Combinations(2));
        Assert.Equal(["B"],p.Perfect(p.Match(["10% less cost","Gain 2"]).Rolls));
        Assert.Empty(p.Perfect(p.Match(["10% less cost","Gain 1"]).Rolls));
        var catalog=TabletCatalog.Current;
        Assert.Equal(8,catalog.Bases.Length);
        var ritual=catalog.Plan(catalog.Bases.Single(b=>b.Name=="Ritual Tablet"),"Standard");
        var inverse=ritual.Affixes.First(a=>a.LowerIsBetter);
        Assert.Contains("30% reduced",inverse.Target);
        Assert.Contains(inverse.Id,ritual.Perfect(ritual.Match(inverse.Lines).Rolls));
        var overseer=catalog.Plan(catalog.Bases.Single(b=>b.Name=="Overseer Tablet"),"Standard");
        Assert.Empty(overseer.Perfect(overseer.Match(["Map contains an additional Strongbox"]).Rolls));
        Assert.Single(overseer.Perfect(overseer.Match(["Map contains 2 additional Strongboxes"]).Rolls));
    }

    [Fact]
    public void PositiveFractionsMediansAndScores()
    {
        TabletResult Observe(params TabletOffer[] offers)=>TabletPricing.Observe("A",offers.Select(o=>o.Normalize(Rates)),5,false,default,new Dictionary<string,TabletResult>());
        Assert.Equal(25,Observe(Offer("1",.2m,"Divine Orb"),Offer("2",30)).Price);
        var offers=new[]{1,10,11,12,13,100}.Select(i=>Offer(i.ToString(),i)).ToArray();
        var result=Observe([..offers,offers[0],offers[0] with { Id="more",Amount=2 }]);
        Assert.Equal(11,result.Price);
        Assert.True(result.Dispersed);
        Assert.Equal(6,result.Sellers);
        Assert.Equal("Missing exchange rate",Observe(Offer("1",1,"unknown")).Reason);
        Assert.Null(Observe().Price);
        Assert.Equal(new decimal?[]{100,50,1.25m,null},TabletPricing.Rank([Row("A",80),Row("B",40),Row("C",1),Row("D",null)]).Select(r=>r.Score));
    }

    [Fact]
    public void PairEstimatorRequiresCoverage()
    {
        var rows=new Dictionary<string,TabletResult>{{"A|B",Row("A|B",10)}};
        Assert.Null(TabletPricing.Infer("A|B|C",rows,default).Price);
        rows["A|C"]=Row("A|C",20);
        rows["B|C"]=Row("B|C",40);
        Assert.Equal(40m,TabletPricing.Infer("A|B|C",rows,default).Price!.Value,8);
        var six=TabletPricing.Pairs(["A","B","C","D"]).ToDictionary(k=>k,k=>Row(k,25));
        Assert.Equal(25,TabletPricing.Infer("A|B|C|D",six,default).Price);
    }

    [Fact]
    public void AllTabletBasesRespectPrefixSuffixAndGroupLimits()
    {
        var catalog=TabletCatalog.Current;
        foreach (var item in catalog.Bases)
        {
            var plan=catalog.Plan(item,"Standard");
            var mods=plan.Affixes.ToDictionary(a=>a.Id);
            foreach (int size in new[]{3,4})
            {
                var legal=plan.Combinations(size).ToArray();
                Assert.NotEmpty(legal);
                foreach(var key in legal)
                {
                    var set=key.Split('|').Select(id=>mods[id]).ToArray();
                    Assert.InRange(set.Count(a=>a.Prefix),size-2,2);
                    Assert.Equal(size,set.Select(a=>a.Group).Distinct().Count());
                }
            }
        }
    }

    [Fact]
    public async Task MatchingListingsPriceLegalTriplesAndQuadsAndRetainThePairFloor()
    {
        var clock=new Clock();
        var plan=Plan(4);
        int calls=0;
        var worker=new TabletAnalysis(Store,(_,search,_)=>
        {
            calls++;
            TabletOffer[] offers=search.Key switch
            {
                "A"=>[Offer("quad",25,"Exalted Orb","A","B","C","D"),
                    Offer("quad2",35,"Exalted Orb","A","B","C","D"),
                    Offer("duplicate",27,"Exalted Orb","A","B","C","D") with {Seller="accountquad"},
                    Offer("unidentified",1,"Exalted Orb","A","B","C","D") with {Seller=null},
                    Offer("triple",0.6m,"Divine Orb","A","B","C")],
                "A|D"=>[Offer("pair",45,"Exalted Orb","A","D")],
                _=>[]
            };
            return Task.FromResult(new TabletPage(offers));
        },clock);
        worker.Changed+=run=>{ if (run.BlockedUntil is {} until) clock.Value=until; };
        await worker.Execute(plan,TabletAction.Analyze,rates:Rates,fullScan:true);
        var report=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(10,calls);
        var triple=report.Results["A|B|C"];
        Assert.Equal(35m,triple.Price);
        Assert.False(triple.IsEstimate);
        Assert.Equal(3,triple.Sample.Length);
        var quad=report.Results["A|B|C|D"];
        Assert.Equal(30m,quad.ListingMedian);
        Assert.Equal(45m,quad.Price);
        Assert.True(quad.IsEstimate);
        Assert.Equal(2,quad.Sample.Length);
        Assert.Equal("A|D",quad.BestPair);
        await worker.Execute(plan,TabletAction.Recalculate,rates:Rates);
        Assert.Equal(45m,Store.ReadTablet(plan.Context,true)!.Results[quad.Key].Price);
        Assert.Equal(10,calls);
    }

    private static Task<TabletPage> Fetch(TabletPlan plan,TabletSearch search,CancellationToken token)
    {
        var ids=search.Key.Split('|');
        Assert.InRange(ids.Length,1,2);
        return Task.FromResult(new TabletPage([Offer(search.Key,search.Key=="A|B"?99:1,"Exalted Orb",ids)]));
    }

    [Fact]
    public async Task PagePauseRestartReplayCancelAndRefresh()
    {
        var p=Plan();
        var clock=new Clock();
        var waiting=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new TabletAnalysis(Store,async (plan,s,t)=>
        {
            if(s.Cursor!=null) { waiting.SetResult(); await Task.Delay(-1,t); }
            return (await Fetch(plan,s,t)) with { Cursor="page2" };
        },clock);
        var work=worker.Execute(p,TabletAction.Analyze);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.Execute(p,TabletAction.Analyze);
        var checkpoint=Store.ReadTablet(p.Context)!;
        Assert.Equal("page2",checkpoint.Searches["A"].Cursor);
        Assert.Equal(1,checkpoint.Results["A"].Price);
        await worker.Execute(p,TabletAction.Pause);
        await work;
        Assert.Equal(TabletStatus.Paused,Store.ReadTablet(p.Context)!.Status);
        worker=new(Store,Fetch,clock);
        await worker.Execute(p,TabletAction.Resume);
        var complete=Store.ReadTablet(p.Context,true)!;
        Assert.Equal(checkpoint.Id,complete.Id);
        Assert.Single(complete.Results["A"].Sample);
        Assert.Equal(48,complete.Results.Count);
        Assert.Equal(99,complete.Results["A|B"].Factor);
        Assert.Null(Store.ReadTablet((p with {League="Other"}).Context));
        worker=new(Store,(_,_,_)=>throw new HttpRequestException("access",null,HttpStatusCode.Forbidden),clock);
        await worker.Execute(p,TabletAction.Analyze);
        Assert.Equal(complete.Id,Store.ReadTablet(p.Context,true)!.Id);
        await worker.Execute(p,TabletAction.Cancel);
        var canceled=Store.ReadTablet(p.Context)!;
        Assert.Equal(TabletStatus.Canceled,canceled.Status);
        await new TabletAnalysis(Store,Fetch,clock).Execute(p,TabletAction.Analyze);
        Assert.NotEqual(canceled.Id,Store.ReadTablet(p.Context,true)!.Id);
    }

    [Fact]
    public async Task DurableFailureAndInterruptedBatch()
    {
        var p=Plan(12);
        var worker=new TabletAnalysis(Store,Fetch,new Clock());
        string? failure=null;
        worker.Fault+=(_,message)=>failure=message;
        worker.BeforeCommit=r=> { if (r.Phase==3 && r.Position>100) throw new IOException("disk full"); };
        await worker.Execute(p,TabletAction.Analyze);
        Assert.Contains("Could not save progress",failure);
        var restart=new TabletAnalysis(Store,(_,_,_)=>throw new Exception("Repeated search"),new Clock());
        restart.Recover();
        var partial=Store.ReadTablet(p.Context)!;
        Assert.Equal(100,partial.Position);
        Assert.Equal(TabletStatus.Interrupted,partial.Status);
        await restart.Execute(p,TabletAction.Resume);
        Assert.Equal(Enumerable.Range(1,4).Sum(n=>p.Combinations(n).Count()),Store.ReadTablet(p.Context,true)!.Results.Count);
    }

    [Fact]
    public async Task TransientFailuresAreBoundedAndOnlyFailuresAreRetried()
    {
        var clock=new Clock();
        var p=Plan();
        var worker=new TabletAnalysis(Store,(plan,s,t)=>s.Key=="A"?throw new IOException("timeout"):Fetch(plan,s,t),clock);
        worker.Changed+=run=>
        {
            if ((run.Next?.Retry ?? run.BlockedUntil) is {} deadline)
            {
                Assert.True(deadline>clock.Value);
                clock.Value=deadline;
            }
        };
        await worker.Execute(p,TabletAction.Analyze);
        var failed=Store.ReadTablet(p.Context)!;
        Assert.Equal(TabletStatus.Errors,failed.Status);
        Assert.Equal(4,failed.Searches["A"].Attempts);
        int calls=0;
        await new TabletAnalysis(Store,(plan,s,t)=>{ calls++; return Fetch(plan,s,t); },clock).Execute(p,TabletAction.Retry);
        Assert.Equal(1,calls);
        Assert.Equal(99,Store.ReadTablet(p.Context,true)!.Results["A|B"].Factor);
    }

    [Fact]
    public async Task FinishEarlyCancelsInFlightFetchAndUsesPartialListingsForEstimates()
    {
        var plan=Plan(4);
        var clock=new Clock();
        int calls=0;
        var fetching=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new TabletAnalysis(Store,async (_,search,token)=>
        {
            calls++;
            if (calls==1) return new TabletPage([Offer("partial",12,"Exalted Orb","A","B","C","D")],"next");
            fetching.SetResult();
            await Task.Delay(Timeout.Infinite,token);
            throw new Exception("Unexpected continuation");
        },clock);
        worker.Changed+=r=>{ if (r.BlockedUntil is {} until) clock.Value=until; };
        var task=worker.Execute(plan,TabletAction.Analyze,fullScan:true);
        await fetching.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.Execute(plan,TabletAction.FinishEarly);
        await task.WaitAsync(TimeSpan.FromSeconds(10));
        var run=Store.ReadTablet(plan.Context,true)!;
        Assert.True(run.FinishedEarly);
        Assert.Equal(2,calls);
        Assert.Equal(0,run.Done);
        Assert.Null(run.Next);
        Assert.Null(run.BlockedUntil);
        Assert.Equal(12,run.Results["A|B|C"].Price);
        Assert.Equal(12,run.Results["A|B|C|D"].Price);
        Assert.True(run.Results["A"].Truncated);
        await worker.Execute(plan,TabletAction.Recalculate);
        Assert.True(Store.ReadTablet(plan.Context,true)!.FinishedEarly);
        Assert.Equal(2,calls);
    }

    [Fact]
    public async Task PausedScanCanFinishAndShareOffline()
    {
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases[0],"Standard");
        int calls=0;
        var worker=new TabletAnalysis(Store,(p,s,t)=>
        {
            calls++;
            var ids=p.Combinations(4).First(k=>k.Split('|').Contains(s.Key)).Split('|');
            return Task.FromResult(new TabletPage([Offer("early",7,"Exalted Orb",ids) with { Base=p.Base }]));
        });
        worker.Changed+=r=>{ if (r.Done==1 && r.Phase==1 && r.Status==TabletStatus.Running) _=worker.Execute(plan,TabletAction.Pause); };
        await worker.Execute(plan,TabletAction.Analyze,fullScan:true);
        Assert.Equal(TabletStatus.Paused,Store.ReadTablet(plan.Context)!.Status);
        await worker.Execute(plan,TabletAction.FinishEarly);
        var run=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(1,calls);
        var imported=TabletSharing.Decode(TabletSharing.Encode(run));
        Assert.True(imported.FinishedEarly);
        Assert.Equal(1,imported.Done);
        Assert.Equal(7,imported.Maxima[4]);
        var summary=Store.ReadTablet(plan.Context,summary:true)!;
        Assert.Equal(4,summary.Results.Count);
        Assert.Contains(summary.Results.Values,r=>r.Size>1);
    }

    [Fact]
    public void RequestTimingSupportsFixedAndRandomIntervals()
    {
        var random=new Random(124);
        Assert.False(new TabletDelay(2,5).Valid);
        Assert.False(new TabletDelay(7,5).Valid);
        Assert.False(new TabletDelay(3,double.NaN).Valid);
        Assert.Equal(TimeSpan.FromSeconds(8),new TabletDelay(8,8).Draw(random));
        var delays=Enumerable.Range(0,100).Select(_=>new TabletDelay(4,9).Draw(random)).ToArray();
        Assert.All(delays,d=>Assert.InRange(d.TotalSeconds,4,9));
        Assert.True(delays.Distinct().Count()>1);
    }

    [Fact]
    public async Task FullOverseerScanResumesAfterRepeatedPenaltiesAtTheSamePage()
    {
        var clock=new Clock();
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases.Single(b=>b.Name=="Overseer Tablet"),"Standard");
        var order=plan.Combinations(1).Concat(plan.Combinations(2)).ToArray();
        Assert.Equal(523,order.Length);
        var calls=new List<string>();
        var penalties=0;
        var earliest=clock.Value;
        var worker=new TabletAnalysis(Store,(p,s,t)=>
        {
            Assert.True(clock.Value>=earliest);
            if (s.Cursor==null) calls.Add(s.Key);
            if (s.Key==order[0])
            {
                if (s.Cursor==null) return Task.FromResult(new TabletPage([], "page1", Total:1));
                Assert.Equal("page1",s.Cursor);
                if (penalties++<5)
                {
                    earliest=clock.Value.AddMinutes(3);
                    throw new MarketDelay(earliest);
                }
                var offer=Offer("live",.01m,"Exalted Orb",s.Key) with { Base=p.Base };
                return Task.FromResult(new TabletPage([offer]));
            }
            return Task.FromResult(new TabletPage([]));
        },clock);
        var peak=0d;
        worker.Changed+=run=>
        {
            peak=Math.Max(peak,run.SpacingSeconds);
            if (run.BlockedUntil is {} until && until>clock.Value) clock.Value=until;
        };
        await worker.Execute(plan,TabletAction.Analyze,fullScan:true);
        var result=Store.ReadTablet(plan.Context,true)!;
        Assert.True(result.FullScan);
        Assert.Equal(order.Order(),calls.Order());
        Assert.All(calls.Take(plan.Affixes.Length),k=>Assert.DoesNotContain('|',k));
        Assert.Equal(523,result.Done);
        Assert.Equal(5,result.RateLimits);
        Assert.Equal(529,result.Requests);
        Assert.Equal(.01m,result.Results[order[0]].Price);
        Assert.Equal(0,result.Failed);
        Assert.True(peak>result.SpacingSeconds);
    }

    [Fact]
    public async Task RestartDuringRateLimitPreservesDeadline()
    {
        var p=Plan(2);
        var clock=new Clock();
        var deadline=clock.Value.AddMinutes(2);
        var worker=new TabletAnalysis(Store,(_,_,_)=>throw new MarketDelay(deadline),clock);
        worker.Changed+=run=> { if (run.RateLimits==1) throw new IOException("interrupted"); };
        await worker.Execute(p,TabletAction.Analyze,fullScan:true);
        Assert.Equal(deadline,Store.ReadTablet(p.Context)!.BlockedUntil);
        var restart=new TabletAnalysis(Store,(plan,s,t)=>
        {
            Assert.True(clock.Value>=deadline);
            return Fetch(plan,s,t);
        },clock);
        restart.Recover();
        restart.Changed+=run=>
        {
            if (run.BlockedUntil is {} until) clock.Value=until;
        };
        await restart.Execute(p,TabletAction.Resume);
        Assert.Equal(3,Store.ReadTablet(p.Context,true)!.Done);
    }

    [Fact]
    public void TabletRequestsDrawFreshDelaysAndRespectLongerWaits()
    {
        var random=new Random(42);
        var now=DateTimeOffset.UnixEpoch;
        var waits=Enumerable.Range(0,100).Select(_=>TradeMarket.TabletDeadline(now,now,random,new())-now).ToArray();
        Assert.All(waits,wait=>Assert.InRange(wait.TotalSeconds,3,6));
        Assert.True(waits.Distinct().Count()>1);
        Assert.Equal(now.AddMinutes(2),TradeMarket.TabletDeadline(now,now.AddMinutes(2),random,new(4,4)));
    }

    [Fact]
    public void TimeLeftCountsOnlyRemainingRequestsAndCurrentCooldown()
    {
        var now=DateTimeOffset.UnixEpoch.AddDays(2);
        var eta=new TabletEta();
        var run=new TabletRun(Guid.NewGuid(),Plan(2),Rates,now.AddDays(-1),5)
        {
            Saved=now,FullScan=true,BlockedUntil=now.AddHours(1),Owner="resumed"
        };
        run=run with { Searches=run.Searches.Add("A",new("A",SearchStatus.Done))
            .Add("B",new("B",Cursor:"next",Attempts:1,Retry:now.AddMinutes(1)))
            .Add("A|B",new("A|B")) };
        var delay=new TabletDelay(4,6);
        // One remaining page and one search plus fetch. Only two gaps after the cooldown.
        Assert.Equal(now.AddHours(1).AddSeconds(11.5),eta.Finish(run,delay));
        Assert.Equal(now.AddHours(1).AddSeconds(21.5),eta.Finish(run,new(10,10)));
        Assert.Contains("Expected finish",eta.Label(run,now));
        Assert.Equal("1h 00m",TabletEta.Duration(TimeSpan.FromHours(1)));
        Assert.Equal("2m 05s",TabletEta.Duration(TimeSpan.FromSeconds(125)));
        Assert.Null(eta.Finish(run with { Status=TabletStatus.Paused },delay));
        Assert.Null(eta.Finish(run with { Status=TabletStatus.Completed },delay));
        var resumed=run with { Owner="again",Saved=now.AddDays(1),Revision=2 };
        Assert.Equal(resumed.Saved.AddSeconds(11.5),eta.Finish(resumed,delay));
    }

    [Fact]
    public void TimeLeftTracksLocalCombinationBatchesAndIgnoresOldMarketWaits()
    {
        var now=DateTimeOffset.UnixEpoch;
        var eta=new TabletEta();
        var run=new TabletRun(Guid.NewGuid(),Plan(12),Rates,now,5)
        {
            Saved=now,FullScan=true,BlockedUntil=now.AddHours(6),Phase=3
        };
        var initial=eta.Finish(run,new());
        Assert.InRange(initial!.Value,now,now.AddSeconds(5));
        var slow=run with { Position=100,Revision=1,Saved=now.AddSeconds(2) };
        Assert.True(eta.Finish(slow,new())-slow.Saved>initial-now);
        Assert.Equal("Finalizing…",eta.Label(slow with { Phase=4,Position=225,Revision=2 },slow.Saved));
    }

    [Fact]
    public void HistoryAndPolicyDeadlinesSurviveRestart()
    {
        var path=Path.Combine(directory,"market-windows.json");
        var windows=TradeMarket.RateWindows.Load(path);
        var now=DateTimeOffset.UtcNow;
        DateTimeOffset Reply(string endpoint,string policy,int hits,int seconds)=>windows.Observe(k=>k switch
        {
            "X-Rate-Limit-Policy"=>policy,
            "X-Rate-Limit-Rules"=>"Ip",
            "X-Rate-Limit-Ip"=>"2:21600:60",
            "X-Rate-Limit-Ip-State"=>$"{hits}:21600:0",
            _=>null
        },now.AddSeconds(seconds),endpoint);
        Reply("search","queries",1,0);
        Reply("fetch","listings",1,10);
        Assert.True(windows.Save());
        windows=TradeMarket.RateWindows.Load(path);
        var until=now.AddSeconds(21610);
        Assert.Equal(until,Reply("fetch","listings",2,3600));
        Assert.True(windows.Save());
        windows=TradeMarket.RateWindows.Load(path);
        Assert.Equal(until,windows.Ready("fetch"));
        Assert.True(windows.Ready("search")<=now);
        Assert.Equal(until,windows.Ready("unknown"));
        Assert.Equal(now.AddSeconds(21600),Reply("search","queries",2,3610));
    }

    [Fact]
    public void SharedPolicyAndUnclassifiedLimitsProtectOtherOperations()
    {
        var windows=new TradeMarket.RateWindows();
        var now=DateTimeOffset.UtcNow;
        string? Shared(string name)=>name=="X-Rate-Limit-Policy"?"trade":null;
        windows.Observe(Shared,now,"search");
        windows.Observe(Shared,now,"fetch",false,now.AddMinutes(2));
        Assert.Equal(now.AddMinutes(2),windows.Ready("search"));
        windows.Observe(_=>null,now,"unknown",false,now.AddMinutes(3));
        Assert.Equal(now.AddMinutes(3),windows.Ready("fetch"));
        Assert.Equal(now.AddMinutes(3),windows.Ready("search"));
    }

    [Fact]
    public async Task RateWaitReleasesRequestGate()
    {
        using var gate=new SemaphoreSlim(1);
        using var stop=new CancellationTokenSource();
        var now=DateTimeOffset.UtcNow;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>TradeMarket.SendWhenAllowed<string>(
            ()=>throw new MarketDelay(now.AddHours(1)),()=>now,TimeProvider.System,stop.Token,
            _=>{ Assert.Equal(1,gate.CurrentCount); stop.Cancel(); },gate));
    }

    [Fact]
    public void DiagnosticsKeepRateHeadersOnly()
    {
        using var response=new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip-State","5:60:0,10:300:30");
        response.Headers.TryAddWithoutValidation("Retry-After","30");
        response.Headers.TryAddWithoutValidation("Set-Cookie","private");
        var headers=TradeMarket.RateHeaders(response);
        Assert.Equal(2,headers.Count);
        Assert.Equal("30",headers["Retry-After"]);
        Assert.Equal("5:60:0,10:300:30",headers["X-Rate-Limit-Ip-State"]);
    }

    [Fact]
    public void AvailableBudgetKeepsRandomDelayAndFullWindowWaitsForOldestHit()
    {
        var windows=new TradeMarket.RateWindows();
        var start=DateTimeOffset.UnixEpoch;
        DateTimeOffset Next(int seconds,int hits) => windows.Observe(k=>k switch {
            "X-Rate-Limit-Rules"=>"Ip",
            "X-Rate-Limit-Ip"=>"10:10:30,20:60:120",
            "X-Rate-Limit-Ip-State"=>$"3:10:0,{hits}:60:0",_=>null },start.AddSeconds(seconds));
        for(int i=0;i<19;i++)
        {
            var now=start.AddSeconds(i*3);
            var deadline=TradeMarket.TabletDeadline(now,Next(i*3,i+1),Random.Shared,new());
            Assert.InRange((deadline-now).TotalSeconds,3,6);
        }
        Assert.Equal(start.AddSeconds(60),Next(57,20));
        Assert.Equal(start.AddSeconds(63),Next(60,20));
        Assert.Equal(start.AddSeconds(70),Next(70,1));
        Assert.Equal(start.AddSeconds(130),Next(74,20));
    }

    [Fact]
    public void PoliciesHaveIndependentWindowsAndUnknownHitsDoNotInventEarlierExpiries()
    {
        var windows=new TradeMarket.RateWindows();
        var start=DateTimeOffset.UnixEpoch;
        DateTimeOffset Next(int seconds,string policy,string state) => windows.Observe(k=>k switch {
            "X-Rate-Limit-Policy"=>policy,
            "X-Rate-Limit-Rules"=>"Ip",
            "X-Rate-Limit-Ip"=>"2:10:30,5:60:120",
            "X-Rate-Limit-Ip-State"=>state,_=>null },start.AddSeconds(seconds));
        Assert.Equal(start,Next(0,"search","1:10:0,4:60:0"));
        Assert.Equal(start.AddSeconds(63),Next(3,"fetch","1:10:0,5:60:0"));
        Assert.Equal(start.AddSeconds(60),Next(6,"search","2:10:0,5:60:0"));
        Assert.Equal(start.AddSeconds(190),Next(70,"search","1:10:0,5:60:120"));
    }

    [Fact]
    public async Task ResumeUsesSavedSellersBeforeWaitingAndKeepsTheNextRequestDeadline()
    {
        var clock=new Clock();
        var plan=Plan(2);
        var deadline=clock.Value.AddHours(4);
        var saved=new TabletRun(Guid.NewGuid(),plan,Rates,clock.Value,5)
        {
            Algorithm=1,Revision=1,Status=TabletStatus.Paused,FullScan=true,BlockedUntil=deadline,Requests=2
        };
        var offers=Enumerable.Range(1,5).Select(i=>Offer(i.ToString(),i,"Exalted Orb","A").ForRun(saved.Id,Rates));
        saved=saved with { Offers=saved.Offers.AddRange(offers.Select(o=>KeyValuePair.Create(o.Id,o))) };
        saved=saved with { Searches=saved.Searches
            .Add("A",new TabletSearch("A",Cursor:"more",Attempts:2){ Ids=[..saved.Offers.Keys] })
            .Add("B",new TabletSearch("B")).Add("A|B",new TabletSearch("A|B")) };
        Store.CommitTablet(null,saved,[],false);
        var worker=new TabletAnalysis(Store,(_,search,_)=>
        {
            Assert.NotEqual("A",search.Key);
            Assert.True(clock.Value>=deadline);
            return Task.FromResult(new TabletPage([]));
        },clock);
        bool advanced=false;
        worker.Changed+=run=>
        {
            if (run.Done==1 && !advanced)
            {
                Assert.Equal(deadline,run.BlockedUntil);
                Assert.Equal(2,run.Requests);
                advanced=true;
            }
            if (advanced && run.BlockedUntil is {} until) clock.Value=until;
        };
        await worker.Execute(plan,TabletAction.Resume).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(advanced);
        Assert.Equal(3m,Store.ReadTablet(plan.Context,true)!.Results["A"].Price);
    }

    [Theory]
    [InlineData(5,2)]
    [InlineData(2,1)]
    public async Task FullScanStopsAfterThePageWithEnoughDistinctSellers(int limit,int expectedPages)
    {
        var clock=new Clock();
        var plan=Plan(1);
        int calls=0;
        Task<TabletPage> Fetch(TabletPlan p,TabletSearch search,CancellationToken token)
        {
            calls++;
            TabletOffer Listing(string id,decimal price)=>Offer(id,price,"Exalted Orb","A");
            return Task.FromResult(search.Cursor switch
            {
                null=>new TabletPage([Listing("a",8),Listing("b",2),Listing("c",3),Listing("d",4),
                    Listing("dup",1) with { Seller="accounta" },Listing("unknown",0.1m) with { Seller=null },
                    Listing("bad",0),Listing("wrong",1) with { Uses=9 },Listing("rate",1) with { Currency="?" },
                    Listing("roll",1) with { Perfect=[] }],"second"),
                "second"=>new TabletPage([Listing("e",9),Listing("f",5)],"unneeded"),
                _=>throw new InvalidOperationException("Fetched past sample")
            });
        }
        var worker=new TabletAnalysis(Store,Fetch,clock);
        worker.Changed+=run=>{ if (run.BlockedUntil is {} until) clock.Value=until; };
        await worker.Execute(plan,TabletAction.Analyze,limit,Rates,fullScan:true);
        var report=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(expectedPages,calls);
        Assert.Equal(expectedPages,report.Requests);
        Assert.Null(report.Searches["A"].Cursor);
        Assert.False(report.FinishedEarly);
        Assert.Equal(new[]{"dup","b","c","d","f"}.Take(limit),report.Results["A"].Sample);
        Assert.True(report.Results["A"].Truncated);
    }

    [Fact]
    public async Task TradePagesRetryTheSameFetchWithoutRepeatingTheSearch()
    {
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases[0],"Standard");
        plan=plan with { Affixes=[plan.Affixes.Single(a=>a.Target=="7% increased Pack Size in Map")] };
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[{"id":"explicit.pack","text":"#% increased Pack Size in Map"}]}]}
            """);
        var clock=new Clock();
        var paths=new List<string>();
        Task<string> Reply(HttpMethod method,string path,string? body)
        {
            paths.Add(path);
            if (method==HttpMethod.Post)
            {
                Assert.Contains("\"min\":7,\"max\":7",body);
                return Task.FromResult("""{"id":"q","total":11,"result":["1","2","3","4","5","6","7","8","9","10","11"]}""");
            }
            if (paths.Count==3) throw new MarketDelay(clock.Value.AddSeconds(35));
            var ids=path.Split('?')[0].Split('/').Last().Split(',');
            return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { result=ids.Select(id=>new
            {
                id,listing=new {account=new {name="same seller"},price=new {amount=1,currency="exalted"}},
                item=new {baseType=plan.Base,frameType=2,implicitMods=new[]{"10 uses remaining"},
                    explicitMods=new[]{id=="11"?"6% increased Pack Size in Map":"7% increased Pack Size in Map"}}
            })}));
        }
        var worker=new TabletAnalysis(Store,(p,s,_)=>TradeMarket.ReadTabletPage(p,s,stats,Reply),clock);
        bool partial=false;
        worker.Changed+=run=>
        {
            if (run.BlockedUntil is {} until) clock.Value=until;
            if (run.Next?.Cursor!=null && run.Offers.Count==10 && run.Results.Values.Single().Price==1) partial=true;
        };
        await worker.Execute(plan,TabletAction.Analyze,fullScan:true);
        Assert.True(partial);
        Assert.Equal(4,paths.Count);
        Assert.Equal(paths[2],paths[3]);
        var report=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(10,report.Offers.Count);
        Assert.Equal(4,report.Requests);
        Assert.Equal(1,report.RateLimits);
    }

    [Fact]
    public void QuickSearchBoundsExpandedFiltersAcrossEveryTablet()
    {
        var catalog=TabletCatalog.Current;
        var stats=catalog.Affixes.SelectMany(a=>a.Lines)
            .SelectMany((line,i)=>new[]{new TradeStat($"explicit.a{i}",line),new TradeStat($"explicit.b{i}",line)})
            .ToArray();
        foreach (var item in catalog.Bases)
        {
            var plan=catalog.Plan(item,"Standard");
            var body=TabletMarket.Query(plan,"",new() { ["explicit:test"]=stats });
            var groups=System.Text.Json.Nodes.JsonNode.Parse(body)!["query"]!["stats"]!.AsArray();
            var filters=groups.Single(g=>g!["type"]!.ToString()=="count")!["filters"]!.AsArray();
            Assert.Equal(18,filters.Count);
            Assert.Equal(filters.Count,filters.Select(f=>f!["id"]!.ToString()).Distinct().Count());
            if (item.Name=="Abyss Tablet")
                Assert.Contains(filters,f=>stats.Single(s=>s.Id==f!["id"]!.ToString()).Template=="Map contains an additional Abyss");
        }
    }

    [Fact]
    public void TradeComplexityErrorIsRecognizedWithoutLoggingRawResponses()
    {
        var error=new TradeQueryRejected("""{"error":{"code":2,"message":"Query is too complex. Please reduce the amount of filters used."}}""");
        Assert.Equal(2,error.TradeCode);
        Assert.True(error.TooComplex);
        Assert.False(new TradeQueryRejected("<html>error</html>").TooComplex);
    }

    [Fact]
    public async Task AdditionalAbyssSearchKeepsMapAliasesAndVerifiesMagicListings()
    {
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases.Single(b=>b.Name=="Abyss Tablet"),"Standard");
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_1070816711","text":"Area contains an additional Abyss"},
                {"id":"explicit.stat_1070816711","text":"Map contains an additional Abyss"},
                {"id":"explicit.stat_3490187949","text":"Map contains # additional Abysses"},
                {"id":"explicit.stat_57434274","text":"#% increased Experience gain"},
                {"id":"explicit.stat_57434274","text":"#% increased Experience gain in Map"}
            ]}]}
            """);
        const string key="TowerAbyssAdditionalChance";
        var pair=TabletMarket.Query(plan,key+"|TowerExperienceGainIncrease1",stats);
        Assert.Contains("explicit.stat_57434274",pair);
        Assert.Contains("explicit.stat_1070816711",pair);
        Assert.Contains("explicit.stat_3490187949",pair);
        var groups=System.Text.Json.Nodes.JsonNode.Parse(pair)!["query"]!["stats"]!.AsArray();
        Assert.Equal(2,groups.Single(g=>g!["type"]!.ToString()=="count")!["filters"]!.AsArray().Count);
        var search=new TabletSearch(key);
        var page=await TradeMarket.ReadTabletPage(plan,search,stats,(_,_,body)=>
        {
            Assert.Contains("explicit.stat_1070816711",body);
            return Task.FromResult("""{"id":"example","total":277,"result":["one"]}""");
        });
        var fetched=await TradeMarket.ReadTabletPage(plan,search with { Cursor=page.Cursor },stats,(_,_,_)=>Task.FromResult("""
            {"result":[{"id":"one","listing":{"price":{"amount":8,"currency":"chaos"}},
                "item":{"baseType":"Abyss Tablet","frameType":1,"implicitMods":["Adds Abysses to a Map\n10 uses remaining"],
                "explicitMods":["Map has 32% increased number of Rare Monsters","Map contains an additional Abyss"]}}]}
            """));
        var offer=Assert.Single(fetched.Offers);
        Assert.Equal(key,Assert.Single(offer.Perfect));
        Assert.Equal(8,offer.Amount);
        Assert.Equal("Chaos Orb",offer.Currency);
    }

    [Fact]
    public async Task TabletLogsExplainMissingFiltersWithoutRecordingListingData()
    {
        var plan=Plan(2);
        var worker=new TabletAnalysis(Store,(p,s,t)=>
        {
            if (s.Key=="A") throw new TabletFilterException(new("A","Test roll",[]));
            return Task.FromResult(new TabletPage([Offer("private-listing",3,"Exalted Orb",s.Key.Split('|'))],Sent:false));
        });
        await worker.Execute(plan,TabletAction.Analyze,fullScan:true);
        var log=File.ReadAllText(Path.Combine(directory,"Logs","tablet-analysis.jsonl"));
        Assert.Contains("Test roll",log);
        Assert.Contains("search-error",log);
        Assert.Contains("\"Failed\":1",log);
        Assert.DoesNotContain("private-listing",log);
    }

    [Fact]
    public async Task ManualTradeStartsWithoutSamplesAndPublishesVerifiedPrices()
    {
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases[0],"Standard");
        var stats=TradeMarket.ParsePriceStats("""
            {"result":[{"id":"explicit","entries":[
                {"id":"explicit.stat_1","text":"Map has #% increased number of Rare Monsters"},
                {"id":"explicit.stat_2","text":"#% increased Quantity of Waystones found in Map"}
            ]}]}
            """);
        var ids=plan.Affixes.Where(a=>a.Target.Contains("number of Rare Monsters") ||
            a.Target.Contains("Quantity of Waystones found")).Select(a=>a.Id).ToArray();
        Assert.Equal(2,ids.Length);
        var pair=string.Join('|',ids);
        var query=System.Text.Json.Nodes.JsonNode.Parse(TabletMarket.Query(plan,pair,stats))!["query"]!;
        Assert.Equal("and",query["stats"]![1]!["type"]!.ToString());
        Assert.Equal(2,query["stats"]![1]!["filters"]!.AsArray().Count);
        Assert.Contains("\"type\":\"count\"",TabletMarket.Query(plan,"",stats));
        Assert.Throws<NotSupportedException>(()=>TabletMarket.Query(plan,plan.Combinations(3).First(),stats));
        var calls=new List<string>();
        var worker=new TabletAnalysis(Store,lookup:(p,key,progress,token)=>
        {
            calls.Add(key);
            progress(new("Searching trade",Sent:true));
            progress(new("Fetching listings",Sent:true,Total:30));
            return Task.FromResult(new MarketCheck(p.League,key,"",30,Listings(),DateTimeOffset.UtcNow));
        });
        Assert.Empty(Store.Samples(plan));
        await worker.Execute(plan,TabletAction.Analyze);
        var first=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(2,first.Requests);
        Assert.Equal(1,first.Market!.Matched);
        Assert.Equal(.5m,first.Results[pair].Price);
        await worker.Execute(plan,TabletAction.Analyze,target:pair);
        var second=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(new[]{"",pair},calls);
        Assert.Single(second.Offers);
        Assert.Equal(pair,second.Market!.Key);
    }

    internal static TabletPlan Seed(ProjectStore store)
    {
        var catalog=TabletCatalog.Current;
        var plan=catalog.Plan(catalog.Bases[0],"Standard");
        var listing=Listings();
        Assert.Equal(1,store.CaptureTablets(new("Standard","","",1,listing,DateTimeOffset.UtcNow)));
        return plan;
    }

    private static MarketListing[] Listings()=>TradeMarket.ParseListings("""
            {"result":[{"id":"sample","listing":{"account":{"name":"private"},"price":{"amount":0.5,"currency":"exalted"}},
             "item":{"baseType":"Breach Tablet","frameType":2,"implicitMods":["Adds an Otherworldly Breach to a Map\n10 uses remaining"],
             "explicitMods":["Map has 35% increased number of Rare Monsters","40% increased Quantity of Waystones found in Map","7% increased Pack Size in Map"]}}]}
            """);

    [Fact]
    public void NotificationRequiresAFinishedRunLongerThanOneMinute()
    {
        var start=DateTimeOffset.UnixEpoch;
        var run=new TabletRun(Guid.NewGuid(),Plan(),Rates,start,5)
        {
            Status=TabletStatus.Completed,Ended=start.AddMinutes(1)
        };
        Assert.Null(run.CompletionNotice());
        run=run with { Ended=start.AddMinutes(1).AddTicks(1) };
        Assert.Contains("Test Tablet",run.CompletionNotice());
        Assert.Contains("failed",(run with { Status=TabletStatus.Errors }).CompletionNotice());
        foreach (var status in new[]{TabletStatus.Paused,TabletStatus.Interrupted,TabletStatus.Canceled,TabletStatus.Running})
            Assert.Null((run with { Status=status }).CompletionNotice());
    }

    [Fact]
    public async Task SharedReportsRoundTripWithoutIdentitiesOrReplacingLocalRuns()
    {
        var plan=Seed(Store);
        await new TabletAnalysis(Store).Execute(plan,TabletAction.Analyze);
        var original=Store.ReadTablet(plan.Context,true)!;
        // Include a combination sample that was not selected for any single or pair.
        var key=plan.Combinations(4).First();
        var extra=original.Offers.Values.Single() with { Id="extra-private-id",Amount=12,Ex=12,Perfect=key.Split('|') };
        var listing=TabletPricing.Observe(key,[extra],5,true,original.Saved,original.Results,requireSeller:true);
        original=original with { Offers=original.Offers.Add(extra.Id,extra),
            Results=original.Results.SetItem(key,TabletPricing.Infer(key,original.Results,original.Saved,1,listing)) };
        var file=Path.Combine(directory,"price.tablet.json");
        TabletSharing.Export(original,file);
        var json=File.ReadAllText(file);
        Assert.DoesNotContain("private",json);
        Assert.DoesNotContain(original.Offers.Values.First().Seller!,json);
        Assert.DoesNotContain("\"sample\"",json);
        Assert.DoesNotContain("Cursor",json);
        var imported=Store.ImportReport(file);
        Assert.Equal(original.Plan.Context,imported.Plan.Context);
        Assert.Equal(original.Ended,imported.Ended);
        Assert.NotEqual(original.Id,imported.Id);
        Assert.Equal(original.Id,Store.ReadTablet(plan.Context,true)!.Id);
        Store.ImportReport(file);
        var index=Assert.Single(Store.SharedReports());
        var reopened=Store.OpenSharedReport(index.Digest);
        Assert.Equal(12m,reopened.Results[key].ListingMedian);
        Assert.Equal(original.Results.Count,reopened.Results.Count);
        Assert.All(reopened.Offers.Values,o=>Assert.Null(o.Seller));
        foreach (int size in Enumerable.Range(1,4))
        {
            var before=TabletPricing.Rank(original.Results.Values.Where(r=>r.Size==size));
            var after=TabletPricing.Rank(reopened.Results.Values.Where(r=>r.Size==size));
            Assert.Equal(before.Select(r=>(r.Result.Key,r.Result.Price,r.Score,r.Result.Quality)),
                after.Select(r=>(r.Result.Key,r.Result.Price,r.Score,r.Result.Quality)));
        }
        File.WriteAllText(file,json.Replace("\"Format\":1","\"Format\":2"));
        Assert.Throws<InvalidDataException>(()=>Store.ImportReport(file));
        File.WriteAllText(file,"{");
        Assert.Throws<InvalidDataException>(()=>Store.ImportReport(file));
        Assert.Single(Store.SharedReports());
        Assert.Throws<InvalidOperationException>(()=>TabletSharing.Encode(original with { Status=TabletStatus.Running }));
    }

    [Fact]
    public async Task LocalEndToEndAndClipboard()
    {
        var plan=Seed(Store);
        await new TabletAnalysis(Store).Execute(plan,TabletAction.Analyze);
        var run=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(0,run.Requests);
        Assert.Equal(3,run.Results.Values.Count(r=>r.Size==1 && r.Price!=null));
        Assert.Equal(1,run.Results.Values.Count(r=>r.Size==3 && r.Price!=null));
        Assert.DoesNotContain("private",System.Text.Json.JsonSerializer.Serialize(run));
        var comparison=TabletAnalysisView.Evaluate("""
            Item Class: Tablets
            Rarity: Magic
            Brimming Breach Tablet
            --------
            Item Level: 73
            --------
            Map has 26% increased number of Rare Monsters
            ""","Standard",Store);
        Assert.Contains("Perfect-roll reference",comparison);
        Assert.Contains("Different",comparison);
        Assert.Contains("0.5 Ex",comparison);
    }

    [Fact]
    public async Task RecalculationDoesNotFetchOrReplaceOriginalDuringPublication()
    {
        var plan=Plan(4);
        var clock=new Clock();
        int calls=0;
        var worker=new TabletAnalysis(Store,(p,s,t)=>
        {
            calls++;
            return Task.FromResult(new TabletPage([Offer(s.Key,0.2m,"Divine Orb",s.Key.Split('|'))]));
        },clock);
        await worker.Execute(plan,TabletAction.Analyze);
        var old=Store.ReadTablet(plan.Context,true)!;
        Assert.Empty(old.Maxima);
        Assert.Equal("Analyzed · No prices",old.State);
        await worker.Execute(plan,TabletAction.Recalculate,3,Rates);
        var updated=Store.ReadTablet(plan.Context,true)!;
        Assert.Equal(10,calls);
        Assert.Equal(20,updated.Maxima[1]);
        Assert.NotEqual(old.Id,updated.Id);
        Assert.Equal(3,updated.SampleSize);
        Assert.NotEqual(old.Offers["A"].Seller,updated.Offers["A"].Seller);
    }

    [Fact]
    public async Task EmptyCheckpointSurvivesLostNotification()
    {
        var p=Plan(4);
        var worker=new TabletAnalysis(Store,(_,_,_)=>Task.FromResult(new TabletPage([])),new Clock());
        worker.Changed+=run=> { if (run.Done==1) throw new IOException("lost notification"); };
        await worker.Execute(p,TabletAction.Analyze);
        var saved=Store.ReadTablet(p.Context)!;
        Assert.Equal(1,saved.Empty);
        var restart=new TabletAnalysis(Store,Fetch,new Clock());
        restart.Recover();
        await restart.Execute(p,TabletAction.Resume);
        var result=Store.ReadTablet(p.Context,true)!;
        Assert.Equal(1,result.Empty);
        Assert.Null(result.Results["A"].Price);
        Assert.Equal(10,result.Requests);
    }
}
