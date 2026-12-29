using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;

namespace Poe2BuildSync.Crafting;

internal enum TabletStatus { Running, Paused, Interrupted, Canceled, Errors, Completed }
internal enum SearchStatus { Pending, Done, Failed }
internal enum TabletAction { Analyze, Resume, Retry, Recalculate, Pause, Cancel, FinishEarly }
internal record TabletSearch(string Key, SearchStatus Status = SearchStatus.Pending, string? Cursor = null,
    int Attempts = 0, bool Truncated = false, string? Error = null, DateTimeOffset? At = null,
    DateTimeOffset? Retry = null, int Failures = 0)
{
    public ImmutableHashSet<string> Ids { get; init; } = [];
    public int? Total { get; init; }
    public bool Skipped { get; init; }
}

internal record TabletRun(Guid Id, TabletPlan Plan, TabletRates Rates, DateTimeOffset Started, int SampleSize)
{
    public int Algorithm { get; init; } = TabletPricing.Version;
    public TabletStatus Status { get; init; }
    public string Owner { get; init; } = "";
    public string? Error { get; init; }
    public int Revision { get; init; }
    public DateTimeOffset Saved { get; init; }
    public DateTimeOffset? Ended { get; init; }
    public DateTimeOffset? BlockedUntil { get; init; }
    public int Phase { get; init; } = 1;
    public int Position { get; init; }
    public int Requests { get; init; }
    public bool Local { get; init; }
    public bool FullScan { get; init; }
    public bool FinishedEarly { get; init; }
    public int RateLimits { get; init; }
    public double SpacingSeconds { get; init; } = TradeMarket.SearchCooldown.TotalSeconds;
    public TabletLookupState? Market { get; init; }
    public ImmutableDictionary<string,TabletOffer> Offers { get; init; } = ImmutableDictionary<string,TabletOffer>.Empty;
    public ImmutableDictionary<string,TabletSearch> Searches { get; init; } = ImmutableDictionary<string,TabletSearch>.Empty;
    public ImmutableDictionary<int,decimal> Maxima { get; init; } = ImmutableDictionary<int,decimal>.Empty;
    public TabletValidation? Validation { get; init; }
    [JsonIgnore] public ImmutableDictionary<string,TabletResult> Results { get; init; } = ImmutableDictionary<string,TabletResult>.Empty;
    internal bool Active => Status is TabletStatus.Running or TabletStatus.Paused or TabletStatus.Interrupted;
    internal int Done => Searches.Values.Count(s=>s.Status != SearchStatus.Pending && !s.Skipped);
    internal int Failed => Searches.Values.Count(s=>s.Status == SearchStatus.Failed);
    internal int Empty => Searches.Values.Count(s=>s.Status == SearchStatus.Done && !s.Skipped && s.Ids.Count==0 &&
        Results.GetValueOrDefault(s.Key)?.Raw is null or 0);
    internal string? CompletionNotice()
    {
        if (Status is not (TabletStatus.Completed or TabletStatus.Errors) ||
            Ended is not {} finished || finished-Started<=TimeSpan.FromMinutes(1)) return null;
        var outcome=FinishedEarly ? "finished early" : Status==TabletStatus.Errors ? $"finished with {Failed} failed searches" :
            Maxima.Count==0 ? "finished with no eligible prices" : "is complete";
        return $"{Plan.Base} analysis {outcome}. {Plan.League} · {Plan.Platform} · {Done} checks.";
    }
    internal TabletSearch? Next => Searches.Values.Where(s=>s.Status == SearchStatus.Pending)
        .OrderBy(s=>s.Key.Contains('|')).ThenBy(s=>s.Key,StringComparer.Ordinal).FirstOrDefault();
    internal string State => Status switch
    {
        TabletStatus.Completed => Maxima.Count == 0 ? "Analyzed · No prices" : "Analyzed",
        TabletStatus.Errors => "Completed with errors",
        TabletStatus.Running => "Analyzing",
        _ => Status.ToString()
    };
    internal string Stage => Phase switch { 0=>Market?.Stage??"Trade", 1=>"Singles", 2=>"Pairs", 3=>"Triples", 4=>"Quadruples", _=>"Publication" };
}

internal record TabletPage(TabletOffer[] Offers, string? Cursor = null, bool Truncated = false,
    DateTimeOffset? Ready=null, bool Prepared=false, bool Sent=true, int? Total=null,
    TabletFilterIssue[]? Alternatives=null);
internal delegate Task<TabletPage> TabletFetch(TabletPlan plan, TabletSearch search, CancellationToken token);

internal sealed class TabletAnalysis(ProjectStore store, TabletFetch? fetch = null, TimeProvider? clock = null,
    TabletLookup? lookup = null)
{
    internal static readonly TabletAnalysis Shared = new(ProjectStore.Tablets,lookup:TradeMarket.CheckTablet);
    internal bool UsesMarket => lookup!=null;
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    internal event Action<TabletRun>? Changed;
    internal event Action<string,string>? Fault;
    private sealed class Job
    {
        internal readonly CancellationTokenSource Stop = new();
        internal readonly CancellationTokenSource Finish = new();
        internal volatile TabletStatus End = TabletStatus.Paused;
    }
    private readonly ConcurrentDictionary<string,Job> jobs = new();
    internal Action<TabletRun>? BeforeCommit;
    private DateTimeOffset Now => time.GetUtcNow();

    internal void Recover()
    {
        foreach (var context in store.RunningContexts())
        {
            IDisposable claim;
            try { claim = store.Claim(context); }
            catch (IOException) { continue; } // Another process is still working.
            using (claim)
            {
                var old = store.ReadTablet(context);
                if (old?.Status == TabletStatus.Running)
                    Save(old, old with { Status = TabletStatus.Interrupted, Owner = "" });
            }
        }
    }

    private TabletRun Save(TabletRun? old, TabletRun next, TabletResult[]? changes = null, bool reset = false)
    {
        var results = reset ? ImmutableDictionary<string,TabletResult>.Empty : next.Results;
        var maxima = reset ? ImmutableDictionary<int,decimal>.Empty : next.Maxima;
        foreach (var row in changes ?? [])
        {
            var previous = results.GetValueOrDefault(row.Key)?.Price;
            results = results.SetItem(row.Key,row);
            if (previous != null && previous == maxima.GetValueOrDefault(row.Size) && (row.Price ?? 0)<previous)
                maxima = maxima.Remove(row.Size).SetItem(row.Size, results.Values.Where(r=>r.Size==row.Size).Max(r=>r.Price) ?? 0);
            if (row.Price > maxima.GetValueOrDefault(row.Size)) maxima = maxima.SetItem(row.Size,row.Price.Value);
            if (maxima.GetValueOrDefault(row.Size)==0) maxima = maxima.Remove(row.Size);
        }
        next = next with { Revision=(old?.Revision ?? 0)+1, Saved=Now, Results=results, Maxima=maxima };
        BeforeCommit?.Invoke(next);
        store.CommitTablet(old,next,changes ?? [],reset);
        store.LogTabletState(old,next);
        Changed?.Invoke(next);
        return next;
    }

    internal Task Execute(TabletPlan plan, TabletAction action, int sampleSize = 5, TabletRates? rates = null,
        Guid? expected = null,string target = "",bool fullScan = false)
    {
        var context = plan.Context;
        if (action==TabletAction.FinishEarly && jobs.TryGetValue(context,out var running))
        {
            running.Finish.Cancel();
            return Task.CompletedTask;
        }
        if (action is TabletAction.Pause or TabletAction.Cancel && jobs.TryGetValue(context,out var current))
        {
            current.End = action == TabletAction.Cancel ? TabletStatus.Canceled : TabletStatus.Paused;
            current.Stop.Cancel();
            return Task.CompletedTask;
        }
        var job = new Job();
        if (!jobs.TryAdd(context,job)) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            try
            {
                using var claim = store.Claim(context);
                var old = store.ReadTablet(context);
                if (expected != null && expected != old?.Id) throw new InvalidOperationException("Reopen the latest report.");
                if (string.IsNullOrWhiteSpace(plan.League) || sampleSize<1 || rates != null && rates.League!=plan.League)
                    throw new InvalidOperationException("Select the same league for prices and exchange rates.");
                var owner = Guid.NewGuid().ToString();
                TabletRun run;
                if (action == TabletAction.Cancel && old?.Active == true)
                {
                    Save(old,old with { Status=TabletStatus.Canceled, Owner="", Ended=Now });
                    return;
                }
                if (action == TabletAction.Analyze && old?.Active != true)
                {
                    var id = Guid.NewGuid();
                    rates ??= TabletRates.Freeze(plan.League,store.Latest(),Now);
                    if (target.Length>0 && !plan.Combinations(1).Concat(plan.Combinations(2)).Contains(target))
                        throw new InvalidOperationException("Choose a single affix or a legal pair.");
                    if (fullScan && target.Length!=0) throw new InvalidOperationException("Choose a full scan or one target.");
                    var samples = !fullScan && fetch == null && lookup==null ? store.Samples(plan) : [];
                    run = Save(null,new(id,plan,rates,Now,sampleSize)
                    {
                        Owner=owner, Local=!fullScan && fetch==null, FullScan=fullScan,
                        Market=lookup==null || fullScan?null:new TabletLookupState(target), Phase=lookup==null || fullScan?1:0,
                        Offers=samples.ToImmutableDictionary(o=>o.Id,o=>o.ForRun(id,rates)),
                        Searches=plan.Combinations(1).Concat(plan.Combinations(2))
                            .ToImmutableDictionary(k=>k,k=>new TabletSearch(k))
                    });
                }
                else if (old != null && action == TabletAction.Recalculate && old.Status == TabletStatus.Completed)
                {
                    rates ??= TabletRates.Freeze(plan.League,store.Latest(),Now);
                    var id = Guid.NewGuid();
                    var copy = new TabletRun(id,plan,rates,Now,sampleSize) { Owner=owner, Local=old.Local,
                        Offers=old.Offers.ToImmutableDictionary(p=>p.Key,p=>p.Value.ForRun(id,rates)),
                        Searches=old.Searches, Phase=3, Market=old.Market,FullScan=old.FullScan,FinishedEarly=old.FinishedEarly };
                    run = Save(null,copy,Rebuild(copy));
                }
                else if (old != null && (action == TabletAction.Resume && old.Active ||
                         action == TabletAction.FinishEarly && old.Active && old.FullScan && old.Phase<=2 ||
                         action == TabletAction.Retry && old.Status==TabletStatus.Errors))
                {
                    if ((!old.FullScan && old.Local != (fetch==null)) || old.Algorithm is <1 or >TabletPricing.Version ||
                        !old.Searches.Keys.ToHashSet().SetEquals(plan.Combinations(1).Concat(plan.Combinations(2))))
                        throw new InvalidOperationException("Plan changed. Cancel and analyze again.");
                    var next = old with { Algorithm=TabletPricing.Version, Owner=owner, Status=TabletStatus.Running, Ended=null, Error=null };
                    if (action==TabletAction.Retry)
                    {
                        next = next with { Searches=old.Searches.ToImmutableDictionary(p=>p.Key,p=>
                            p.Value.Status==SearchStatus.Failed ? new TabletSearch(p.Key,Attempts:p.Value.Attempts) : p.Value),
                            Phase=1, Position=0, Validation=null };
                        run = Save(old,next,Rebuild(next),true);
                    }
                    else if (action==TabletAction.FinishEarly) run = FinishOffline(old,next);
                    else if (old.Algorithm!=TabletPricing.Version && old.Phase>=3)
                        run = Save(old,next with { Phase=3,Position=0,Validation=null },Rebuild(next),true);
                    else run = Save(old,next);
                }
                else
                {
                    if (old!=null) Changed?.Invoke(old);
                    return;
                }
                await Work(run,job);
            }
            catch (Exception ex)
            {
                store.LogTablet(expected,plan.Base,"worker-error",new { operation=action.ToString(),error=ex.GetType().Name });
                Fault?.Invoke(context,(ex is InvalidOperationException ? "" : "Could not save progress. ") +
                    ex.Message + " Reopen Tablet Analysis and retry.");
            }
            finally { jobs.TryRemove(context,out _); }
        });
    }

    private static TabletResult[] Rebuild(TabletRun run)
    {
        var rows = new Dictionary<string,TabletResult>();
        foreach (var s in run.Searches.Values.Where(s=>s.Status==SearchStatus.Done).OrderBy(s=>s.Key.Contains('|')))
            rows[s.Key] = s.Skipped && s.Ids.Count==0
                ? new TabletResult(s.Key,null,TabletQuality.Low,"Not searched",run.Saved,[],Truncated:true)
                : TabletPricing.Observe(s.Key,s.Ids.Select(id=>run.Offers[id]),run.SampleSize,
                s.Truncated,s.At ?? run.Saved,rows,requireSeller:run.FullScan);
        foreach (var s in run.Searches.Values.Where(s=>s.Status==SearchStatus.Failed))
            rows[s.Key]=new TabletResult(s.Key,null,TabletQuality.Low,s.Error??"Search failed",s.At??run.Saved,[]);
        return rows.Values.ToArray();
    }

    private TabletRun FinishOffline(TabletRun old,TabletRun run)
    {
        // Check the remaining combinations against verified listings, including partial pages.
        var searches=run.Searches.ToBuilder();
        foreach (var s in run.Searches.Values.Where(s=>s.Status==SearchStatus.Pending))
        {
            var ids=s.Key.Split('|');
            var matches=run.Offers.Values.Where(o=>ids.All(o.Perfect.Contains)).Select(o=>o.Id);
            searches[s.Key]=s with { Status=SearchStatus.Done, Skipped=true, Truncated=true,
                Cursor=null, Retry=null, Error=null, Ids=s.Ids.Union(matches), At=Now };
        }
        var next=run with { FinishedEarly=true, Searches=searches.ToImmutable(), Phase=3, Position=0,
            BlockedUntil=null, Error=null };
        return Save(old,next,Rebuild(next),true);
    }

    private TabletRun SaveSample(TabletRun run,TabletRun next,TabletSearch search)
    {
        var links=search.Ids;
        var offers=next.Offers;
        var result=search.Cursor!=null && links.Count==0
            ? new TabletResult(search.Key,null,TabletQuality.Low,"Fetching listings",Now,[])
            : TabletPricing.Observe(search.Key,links.Select(id=>offers[id]),run.SampleSize,
                search.Truncated || search.Cursor!=null,Now,run.Results,requireSeller:run.FullScan);
        bool stoppedAtSample=run.FullScan && search.Cursor!=null && result.Sample.Length>=run.SampleSize;
        if (stoppedAtSample)
            search=search with { Status=SearchStatus.Done,Cursor=null,Truncated=true,Retry=null,Error=null };
        var changes=new List<TabletResult>{result};
        if (run.FullScan && search.Cursor==null)
            store.LogTablet(run.Id,run.Plan.Base,"search-result",new
            {
                search.Key, search.Total, search.Truncated, stoppedAtSample, result.Raw, result.Eligible,
                result.Sellers, result.Reason, priced=result.Price!=null
            });
        if (next.Phase==1 && run.Results.Count>0 && run.Searches.Values.Any(s=>s.Status==SearchStatus.Done && s.Key.Contains('|')))
            changes.AddRange(Rebuild(next with { Searches=run.Searches.SetItem(search.Key,search) })
                .Where(r=>r.Size==2 && r.Key.Split('|').Contains(search.Key)));
        return Save(run,next with { Searches=run.Searches.SetItem(search.Key,search) },changes.ToArray());
    }

    private async Task Work(TabletRun run, Job job)
    {
        using var network=CancellationTokenSource.CreateLinkedTokenSource(job.Stop.Token,job.Finish.Token);
        var token = run.FullScan && run.Phase<=2 ? network.Token : job.Stop.Token;
        try
        {
            if (run.Phase==0 && run.Market is {} market)
            {
                if (lookup==null) throw new InvalidOperationException("Trade lookup is unavailable. Reopen Tablet Analysis.");
                var now=Now;
                if (run.BlockedUntil is {} until && until>now) await Task.Delay(until-now,time,token);
                MarketCheck check;
                void Progress(TabletTraffic update)
                {
                    token.ThrowIfCancellationRequested();
                    if (update.FilterIssue is {} issue)
                    {
                        store.LogTablet(run.Id,run.Plan.Base,issue.CandidateIds.Length==0?"skipped-filter":"alternative-filters",issue);
                        return;
                    }
                    store.LogTablet(run.Id,run.Plan.Base,"trade",new { market.Key,update.Stage,update.Sent,update.Total,update.Until });
                    market=market with { Stage=update.Stage,Total=update.Total??market.Total };
                    run=Save(run,run with { Market=market,Requests=run.Requests+(update.Sent?1:0),BlockedUntil=update.Until });
                }
                try
                {
                    check=await lookup(run.Plan,market.Key,Progress,token);
                    token.ThrowIfCancellationRequested();
                    if (check.League!=run.Plan.League) throw new NotSupportedException("Trade returned a different league.");
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or MarketDelay
                    or TimeoutException or OperationCanceledException or NotSupportedException or System.Text.Json.JsonException
                    or KeyNotFoundException or InvalidDataException)
                {
                    var message=ex switch
                    {
                        MarketDelay or NotSupportedException=>ex.Message,
                        TradeQueryRejected rejected=>rejected.Explanation,
                        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized }
                            =>"Trade denied access. Check permissions before resuming.",
                        HttpRequestException { StatusCode: {} code }=>$"Trade returned HTTP {(int)code}. Check the league or cancel and try a different search.",
                        _=>"Trade could not return listings. Check your connection and resume."
                    };
                    store.LogTabletError(run,market.Key,ex,"paused",(ex as MarketDelay)?.Retry);
                    Save(run,run with { Status=TabletStatus.Paused,Owner="",Error=message,
                        BlockedUntil=(ex as MarketDelay)?.Retry,Market=market with { Stage="Trade paused" } });
                    return;
                }
                var wanted=market.Key.Split('|',StringSplitOptions.RemoveEmptyEntries);
                var listingIds=store.CaptureForPlan(check,run.Plan);
                var saved=store.Samples(run.Plan);
                var live=saved.Where(o=>listingIds.Contains(o.Id) && o.Perfect.Length>0 && wanted.All(o.Perfect.Contains)).ToArray();
                // A new broad search starts fresh. A targeted search supplements the
                // published sample without silently importing unrelated Price Checks.
                var previous=wanted.Length>0 ? store.ReadTablet(run.Plan.Context,true,true) : null;
                var offers=live.Concat(saved.Where(o=>previous?.Offers.ContainsKey(o.Id)==true &&
                        !listingIds.Contains(o.Id) && !wanted.All(o.Perfect.Contains)))
                    .ToImmutableDictionary(o=>o.Id,o=>o.ForRun(run.Id,run.Rates));
                store.LogTablet(run.Id,run.Plan.Base,"sample",new
                {
                    market.Key,check.Total,returned=check.Listings.Length,validBaseAndUses=listingIds.Count,
                    verified=live.Length,retained=offers.Count-live.Length,
                    missingRates=offers.Values.Where(o=>!run.Rates.Values.ContainsKey(o.Currency))
                        .Select(o=>o.Currency).Distinct().ToArray()
                });
                market=market with { Stage="Trade complete",Total=check.Total,Returned=check.Listings.Length,
                    Matched=live.Length,Checked=check.Checked };
                run=Save(run,run with { Market=market,BlockedUntil=null,Phase=1,Offers=offers });
            }
            while (run.Next is { } search)
            {
                token.ThrowIfCancellationRequested();
                int phase = search.Key.Contains('|') ? 2 : 1;
                if (run.Phase!=phase) run=Save(run,run with { Phase=phase });
                // A checkpoint from an older build may already have enough sellers.
                // Keep its cooldown for the next actual request.
                if (run.FullScan && search.Cursor!=null && search.Ids.Count>=run.SampleSize &&
                    search.Ids.Select(id=>run.Offers[id]).Where(o=>o.Ex>0 && !string.IsNullOrWhiteSpace(o.Seller))
                        .Select(o=>o.Seller).Distinct().Take(run.SampleSize).Count()==run.SampleSize)
                {
                    run=SaveSample(run,run,search);
                    continue;
                }
                var now=Now;
                var deadline=search.Retry>run.BlockedUntil || run.BlockedUntil==null ? search.Retry : run.BlockedUntil;
                if (deadline is {} allowed && allowed>now) await Task.Delay(allowed-now,time,token);
                var ids = search.Key.Split('|');
                if (ids.Length>2) throw new InvalidOperationException("Invalid search size.");
                search=search with { Attempts=search.Attempts+1, At=Now, Retry=null, Error=null };
                var next=run with { Requests=run.Requests+(run.Local ? 0 : 1), BlockedUntil=null };
                TabletPage page;
                try
                {
                    var provider=fetch ?? (run.FullScan ? (TabletFetch)TradeMarket.FetchTabletPage : null);
                    page = provider == null ? new([],Truncated:true) : await provider(run.Plan,search,token);
                    token.ThrowIfCancellationRequested();
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or HttpRequestException or TimeoutException
                    or OperationCanceledException or NotSupportedException or System.Text.Json.JsonException or KeyNotFoundException or InvalidDataException)
                {
                    var code=(ex as HttpRequestException)?.StatusCode;
                    if (ex is MarketDelay || code==HttpStatusCode.TooManyRequests)
                    {
                        // A server wait consumes no failure budget. Keep the exact search
                        // and page until it succeeds, even after repeated penalties.
                        var spacing=Math.Min(120,run.SpacingSeconds*2);
                        var retry=(ex as MarketDelay)?.Retry ?? Now.AddSeconds(60);
                        if (retry<Now.AddSeconds(spacing)) retry=Now.AddSeconds(spacing);
                        search=search with { Retry=retry, Error="Rate limited" };
                        store.LogTabletError(run,search.Key,ex,"rate-limited",retry);
                        run=Save(run,next with { Searches=run.Searches.SetItem(search.Key,search),
                            BlockedUntil=retry,RateLimits=run.RateLimits+1,SpacingSeconds=spacing });
                        continue;
                    }
                    var auth=code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
                    var expired=code is HttpStatusCode.Gone or HttpStatusCode.NotFound && search.Cursor!=null;
                    var invalid=ex is NotSupportedException;
                    var pause=auth || !expired && (code is HttpStatusCode.BadRequest or HttpStatusCode.NotFound ||
                        ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidDataException);
                    var failures=search.Failures+1;
                    var failed=!pause && (invalid || failures>=4);
                    var reason=ex is TradeQueryRejected rejected ? rejected.Explanation :
                        auth ? "Permission denied. Check access before resuming." :
                        expired ? "Cursor expired" : invalid ? ex.Message : pause ? $"Trade query or response rejected ({code}). Check trade filters and league." : $"Search failed {code}";
                    search=search with { Error=reason, Failures=failures, Status=failed?SearchStatus.Failed:SearchStatus.Pending,
                        Retry=pause || failed ? null : Now.AddSeconds(1<<failures),
                        Cursor=expired?null:search.Cursor, Ids=expired?[]:search.Ids };
                    var row=new TabletResult(search.Key,null,TabletQuality.Low,reason,Now,[]);
                    store.LogTabletError(run,search.Key,ex,pause?"paused":failed?"failed":"retry",search.Retry);
                    run=Save(run,next with { Searches=run.Searches.SetItem(search.Key,search), Requests=invalid?run.Requests:next.Requests,
                        Status=pause?TabletStatus.Paused:TabletStatus.Running, Owner=pause?"":run.Owner,
                        Error=pause?reason:null },failed || expired ? [row] : []);
                    if (pause) return;
                    continue;
                }
                if (run.FullScan)
                {
                    if (page.Sent)
                        store.LogTablet(run.Id,run.Plan.Base,"trade",new
                        {
                            search.Key, search.Attempts, page.Total, page.Ready, page.Truncated,
                            operation=page.Prepared?"filters":search.Cursor==null?"search":"fetch",
                            eligible=page.Offers.Length, more=page.Cursor!=null, page.Alternatives
                        });
                    var spacing=page.Sent ? Math.Max(TradeMarket.SearchCooldown.TotalSeconds,run.SpacingSeconds*.95) : run.SpacingSeconds;
                    var ready=page.Ready;
                    if (page.Sent && (ready==null || ready<Now.AddSeconds(spacing))) ready=Now.AddSeconds(spacing);
                    next=next with { BlockedUntil=ready,SpacingSeconds=spacing,Requests=page.Sent?next.Requests:run.Requests };
                    if (page.Prepared)
                    {
                        run=Save(run,next);
                        continue;
                    }
                }
                var offers=run.Offers;
                var links=search.Ids;
                foreach (var offer in run.Local ? run.Offers.Values : (IEnumerable<TabletOffer>)page.Offers)
                {
                    if (offer.Base!=run.Plan.Base || offer.Uses!=run.Plan.Uses || !ids.All(offer.Perfect.Contains)) continue;
                    if (!offers.ContainsKey(offer.Id)) offers=offers.Add(offer.Id,offer.ForRun(run.Id,run.Rates));
                    if (ids.All(offers[offer.Id].Perfect.Contains)) links=links.Add(offer.Id);
                }
                search=search with { Cursor=page.Cursor, Ids=links, Total=page.Total??search.Total, Truncated=search.Truncated || page.Truncated,
                    Status=page.Cursor==null?SearchStatus.Done:SearchStatus.Pending, At=Now, Failures=0 };
                run=SaveSample(run,next with { Offers=offers },search);
            }
            token=job.Stop.Token;
            for (var size=Math.Max(3,run.Phase); size<=4; size++)
            {
                token.ThrowIfCancellationRequested();
                if (run.Phase!=size) run=Save(run,run with { Phase=size, Position=0, BlockedUntil=null });
                var matches=TabletPricing.Matches(run.Plan,run.Offers.Values,size);
                foreach (var keys in run.Plan.Combinations(size).Skip(run.Position).Chunk(100))
                {
                    token.ThrowIfCancellationRequested();
                    var rows=keys.Select(k=>
                    {
                        var offers=matches[k];
                        var listings=matches.Contains(k)
                            ? TabletPricing.Observe(k,offers,run.SampleSize,true,Now,run.Results,requireSeller:true)
                            : null;
                        return TabletPricing.Infer(k,run.Results,Now,offers.Count(),listings);
                    }).ToArray();
                    run=Save(run,run with { Position=run.Position+rows.Length },rows);
                }
            }
            token.ThrowIfCancellationRequested();
            var validation=TabletPricing.Validate(run);
            token.ThrowIfCancellationRequested();
            Save(run,run with { Status=run.Failed>0 && !run.FinishedEarly?TabletStatus.Errors:TabletStatus.Completed, Owner="",
                Validation=validation, Phase=5, Ended=Now });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (job.Finish.IsCancellationRequested && !job.Stop.IsCancellationRequested && run.FullScan && run.Phase<=2)
            {
                await Work(FinishOffline(run,run),job);
                return;
            }
            Save(run,run with { Status=job.End, Owner="", Ended=job.End==TabletStatus.Canceled ? Now : null });
        }
    }
}
