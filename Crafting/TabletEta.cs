namespace Poe2BuildSync.Crafting;

// One estimator per dashboard card. Never use time spent paused or waiting for a
// market window as a measure of how long each future request will take.
internal sealed class TabletEta
{
    private string? owner;
    private Guid id;
    private int revision=-1,phase,position,done,requests,triples,quads;
    private DateTimeOffset saved,ready,sessionStart;
    private double latency,checkSeconds,batchSeconds,requestsPerSearch;

    internal static DateTimeOffset Deadline(TabletRun run)
    {
        if (run.Phase>=3) return default;
        var retry=run.Next?.Retry??default;
        return run.BlockedUntil is {} until && until>retry ? until : retry;
    }

    private void Observe(TabletRun run)
    {
        if (id!=run.Id || owner!=run.Owner)
        {
            if (id!=run.Id)
            {
                triples=run.Plan.Combinations(3).Count();
                quads=run.Plan.Combinations(4).Count();
            }
            id=run.Id;
            owner=run.Owner;
            sessionStart=run.Saved;
            // Initial guesses until the first checkpoints arrive.
            latency=.5;
            checkSeconds=.01;
            batchSeconds=.1;
            requestsPerSearch=2;
        }
        else if (revision==run.Revision) return;
        else if (phase==run.Phase)
        {
            var seconds=(run.Saved-(ready>saved?ready:saved)).TotalSeconds;
            if (seconds>0 && run.Phase>=3 && run.Position>position)
                batchSeconds=.7*batchSeconds+.3*seconds/Math.Ceiling((run.Position-position)/100d);
            if (seconds>0 && run.Local && run.Done>done)
                checkSeconds=.7*checkSeconds+.3*seconds/(run.Done-done);
            if (run.FullScan && run.Phase<=2)
            {
                if (seconds>0 && run.Requests==requests+1)
                    latency=.8*latency+.2*seconds;
                if (run.Done>done)
                    requestsPerSearch=run.Searches.Values
                        .Where(s=>s.Status==SearchStatus.Done && s.At>sessionStart && s.Attempts>0 &&
                            s.Key.Contains('|')==(run.Phase==2))
                        .OrderByDescending(s=>s.At).Take(20).Select(s=>(double)s.Attempts).DefaultIfEmpty(2).Average();
            }
        }
        else requestsPerSearch=2;
        revision=run.Revision;
        saved=run.Saved;
        ready=Deadline(run);
        phase=run.Phase;
        position=run.Position;
        requests=run.Requests;
        done=run.Done;
    }

    internal DateTimeOffset? Finish(TabletRun run,TabletDelay delay)
    {
        if (run.Status!=TabletStatus.Running || run.Phase>4) return null;
        Observe(run);
        double batches=phase<4 ? Math.Ceiling(Math.Max(0,triples-(phase==3?position:0))/100d) : 0;
        batches+=Math.Ceiling(Math.Max(0,quads-(phase==4?position:0))/100d);
        double seconds=batches*batchSeconds;
        if (phase>=3) return saved.AddSeconds(seconds);

        var pending=run.Searches.Count-done;
        if (run.Local) seconds+=pending*checkSeconds;
        double calls=0;
        if (phase==0)
            calls=run.Market?.Stage.StartsWith("Fetching",StringComparison.Ordinal)==true ? 1 :
                run.Market?.Stage=="Loading trade filters" ? 3 : 2;
        else if (run.FullScan && pending>0)
        {
            var current=run.Next;
            var remaining=current?.Cursor==null ? requestsPerSearch :
                Math.Max(1,requestsPerSearch-current.Attempts);
            calls=(pending-1)*requestsPerSearch+remaining;
        }
        if (calls<=0) return saved.AddSeconds(seconds);
        var gap=Math.Max(run.SpacingSeconds,(delay.Minimum+delay.Maximum)/2);
        return (ready>saved?ready:saved).AddSeconds(seconds+calls*latency+(calls-1)*gap);
    }

    internal static string Duration(TimeSpan time)
    {
        var seconds=Math.Max(1,(long)Math.Ceiling(time.TotalSeconds));
        if (seconds<60) return $"{seconds}s";
        if (seconds<3600) return $"{seconds/60}m {seconds%60:00}s";
        return $"{seconds/3600}h {seconds/60%60:00}m";
    }

    internal string Label(TabletRun run,DateTimeOffset now,bool compact=false)
    {
        if (Finish(run,TradeMarket.Delay) is not {} finish) return "";
        var left=finish-now;
        if (left<=TimeSpan.Zero) return run.Phase>=3 ? "Finalizing…" : "Updating ETA…";
        var label=$"~{Duration(left)} left";
        if (compact) return label;
        var local=finish.ToLocalTime();
        return label+" · Expected finish "+local.ToString(local.Date==now.ToLocalTime().Date?"HH:mm":"ddd HH:mm");
    }
}
