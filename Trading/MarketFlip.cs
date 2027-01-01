using Poe2BuildSync.Crafting;

namespace Poe2BuildSync.Trading;

internal enum FlipSource { Ggg, Ninja, Manual, Example, Scan }

// Give/Get specify the exchange ratio. Volume is in input units and can come
// from a different hour than the more conservative of the two ratios.
internal sealed record FlipRate(string From, string To, long Give, long Get, FlipSource Source,
    long? GoldPerUnit=null, decimal? Reference=null,long? Volume=null,string? Rejection=null,PairRatio? Worst=null,
    long? Stock=null,DateTimeOffset? ScannedAt=null)
{
    internal bool Lot => Source is FlipSource.Manual or FlipSource.Example or FlipSource.Scan;
    internal bool CheckedStock => Source==FlipSource.Scan && Stock>0;
    internal bool Outlier => Reference is >0 && Math.Abs((decimal)Get/Give-Reference.Value)>Reference.Value*0.2m;
    internal long HourlyVolume => Volume??Give;
    internal long Limit(int turnover) => Source==FlipSource.Ggg ? HourlyVolume/Math.Max(2,turnover) :
        Source==FlipSource.Scan && Stock is long units ? units/Get*Give : long.MaxValue;

    // The optional filters can tighten the evidence requirements, never remove them.
    internal string? Excluded => Lot ? null : Source==FlipSource.Ninja ? "No GGG trading history" :
        Rejection ?? (Math.Min(Give,Get)<2 || HourlyVolume<2 ? "Only one unit traded" :
        Reference is >0 && Disagree((decimal)Get/Give,Reference.Value) ? "Far from poe.ninja" : null);

    // Symmetric in both exchange directions (one rate exceeds 1.5 times the other).
    internal static bool Disagree(decimal x,decimal y) => Math.Max(x,y)>1.5m*Math.Min(x,y);

    internal PairRatio Price(bool cautious) => cautious && !Lot && Worst is {} w ? w : new(Give,Get);

    internal long Receive(long available,int turnover,bool cautious=false)
    {
        long input=Math.Min(available,Limit(turnover));
        var (give,get)=Price(cautious);
        Int128 output=Lot ? (Int128)(input/give)*get : (Int128)input*get/give;
        return output>long.MaxValue ? 0 : (long)output;
    }

    internal long Needed(long receive,bool cautious=false)
    {
        var (give,get)=Price(cautious);
        Int128 input=Lot ? (((Int128)receive+get-1)/get)*give : ((Int128)receive*give+get-1)/get;
        return checked((long)input);
    }
}

internal sealed record FlipLeg(FlipRate Rate,long Give,long Get,long Spare)
{
    internal decimal? Gold => (decimal?)Rate.GoldPerUnit*Get;
    internal long Available => Give+Spare;
}

internal sealed record FlipRoute(FlipLeg[] Legs, decimal Score,bool NeedsCheck=false)
{
    internal bool Verified => Legs.All(l=>l.Rate.CheckedStock);
    internal long Cost => Legs[0].Give;
    internal long Return => Legs[^1].Get;
    internal long Profit => Return-Cost;
    internal decimal Roi => (decimal)Profit/Cost;
    internal decimal? Gold => Legs.All(l=>l.Gold.HasValue) ? Legs.Sum(l=>l.Gold) : null;
}

internal sealed record FlipQuery(string Start,long Budget,int Trades=4,string? Via=null,
    int Turnover=1, long? GoldValue=null,bool CrossCheck=false,bool PerGold=false);
internal sealed record FlipResults(FlipRoute[] Routes,int Profitable,int UnknownFees,int Checked,
    FlipRoute[] Watch,int ToCheck,FlipRoute[] Verified,int VerifiedCount)
{
    internal IEnumerable<FlipRoute> Display => Verified.Concat(Routes).Concat(Watch);
}

internal static class MarketFlip
{
    internal const int DisplayLimit=150;

    // Simple cycles only. Use the reverse index for the closing trade instead
    // of expanding a fourth time through every neighbour of a hub.
    internal static FlipResults Search(IEnumerable<FlipRate> rates,FlipQuery query,CancellationToken token=default)
    {
        if (query.Trades is <2 or >4 || query.Budget is <1 or >1000000 ||
            query.Turnover<=0 || query.GoldValue is <=0) throw new ArgumentOutOfRangeException(nameof(query));
        var all=rates.Where(r=>r.From!=r.To && r.Get>0 && r.Give>0 && r.GoldPerUnit is not <0 &&
            r.Excluded==null && r.Limit(query.Turnover)>0 &&
            (!query.CrossCheck || r.Lot || r.Reference!=null && !r.Outlier)).ToArray();
        var next=all.Where(r=>r.To!=query.Start).ToLookup(r=>r.From);
        var closing=all.Where(r=>r.To==query.Start).ToDictionary(r=>r.From);
        var verified=new Ranking();
        var ranked=new Ranking();
        var watch=new Ranking();
        var path=new FlipRate[4];
        int unknown=0,examined=0;
        Walk(query.Start,0,query.Budget,query.Via==null);
        return new(ranked.Sorted(),ranked.Total,unknown,examined,watch.Sorted(),watch.Total,verified.Sorted(),verified.Total);

        void Walk(string unit,int depth,long amount,bool through)
        {
            token.ThrowIfCancellationRequested();
            foreach (var edge in next[unit])
            {
                if (depth>=2 && edge.To==path[0].To) continue;
                long get=edge.Receive(amount,query.Turnover);
                if (get==0) continue;
                path[depth]=edge;
                bool via=through || query.Via==edge.To;
                if (via && closing.TryGetValue(edge.To,out var last) &&
                    (depth!=0 || edge.Lot && last.Lot))
                {
                    path[depth+1]=last;
                    Evaluate(depth+2,last.Receive(get,query.Turnover));
                }
                if (depth+2<query.Trades) Walk(edge.To,depth+1,get,via);
            }
        }

        void Evaluate(int count,long end)
        {
            examined++;
            if (end<=1) return;
            double bound=1;
            for (int i=0;i<count;i++) bound*= (double)path[i].Get/path[i].Give;
            if (bound<1-1e-12) return;
            // Re-optimize the entire cycle at the less favorable endpoints.
            // The winning lot, leftover amounts and gold can all change.
            long stressed=query.Budget;
            double stressedBound=1;
            bool allChecked=true;
            for (int i=0;i<count;i++)
            {
                var rate=path[i];
                allChecked&=rate.CheckedStock;
                if ((query.GoldValue!=null || query.PerGold) && rate.GoldPerUnit==null) { unknown++; return; }
                var (give,get)=rate.Price(true);
                stressedBound*=(double)get/give;
                bool known=rate.Source==FlipSource.Scan ? rate.CheckedStock : rate.Lot || rate.Worst!=null;
                stressed=known ? rate.Receive(stressed,query.Turnover,true) : 0;
            }
            if (allChecked) { Optimize(count,end,true,verified); return; }
            if (stressed>1 && stressedBound>=1-1e-12 && Optimize(count,stressed,true,ranked)) return;
            Optimize(count,end,false,watch);
        }

        // For each attainable return, walk backward to the minimum inputs.
        // An exact proportional fill reaches the continuous upper bound.
        bool Optimize(int count,long end,bool cautious,Ranking top)
        {
            Span<long> inputs=stackalloc long[4],outputs=stackalloc long[4];
            decimal best=0;
            long profit=0;
            FlipRoute? route=null;
            int iterations=0;
            while (end>1)
            {
                if ((iterations++ & 255)==0) token.ThrowIfCancellationRequested();
                long cost=end;
                for(int i=count-1;i>=0;i--) inputs[i]=cost=path[i].Needed(cost,cautious);
                if (cost==0) break;
                long value=cost;
                decimal gold=0;
                bool exact=true;
                for(int i=0;i<count;i++)
                {
                    var r=path[i];
                    var (give,get)=r.Price(cautious);
                    outputs[i]=r.Receive(inputs[i],query.Turnover,cautious);
                    gold+=(decimal)outputs[i]*(r.GoldPerUnit??0);
                    exact &= inputs[i]==value && (Int128)inputs[i]*get==(Int128)outputs[i]*give;
                    value=outputs[i];
                }
                var net=(decimal)end-cost-(query.GoldValue is long unit ? gold/unit : 0);
                decimal score=query.PerGold ? (gold>0 ? net*100000/gold : 0) : net/cost;
                if (net>0 && score>best)
                {
                    best=score;
                    profit=end-cost;
                    route=null;
                    if (top.WouldShow(best,profit,count))
                    {
                        var legs=new FlipLeg[count];
                        for(int i=0;i<count;i++)
                            legs[i]=new(path[i],inputs[i],outputs[i],i==0 ? 0 : outputs[i-1]-inputs[i]);
                        route=new(legs,best,!cautious);
                    }
                }
                if (exact) break;
                // For gross ROI only the largest return per stake can win. Gold
                // makes smaller intermediate orders worthwhile even at the same
                // stake. For fixed earlier receipts, only the largest last fill
                // can win since the last fee is proportional to the payout.
                int pivot=query.GoldValue==null && !query.PerGold ? 0 : count-2;
                end=inputs[pivot]-1;
                for(int i=pivot;i<count;i++) end=path[i].Receive(end,query.Turnover,cautious);
            }
            if (best<=0) return false;
            top.Add(route);
            return true;
        }
    }

    private sealed class Ranking
    {
        private readonly PriorityQueue<FlipRoute,(decimal Score,long Profit,int Shorter,int Order)> _top=new();
        internal int Total { get; private set; }

        internal bool WouldShow(decimal score,long profit,int length)
        {
            if (_top.Count<DisplayLimit) return true;
            _top.TryPeek(out _,out var p);
            return (score,profit,-length).CompareTo((p.Score,p.Profit,p.Shorter))>0;
        }

        internal void Add(FlipRoute? route)
        {
            Total++;
            if (route==null) return;
            _top.Enqueue(route,(route.Score,route.Profit,-route.Legs.Length,-Total));
            if (_top.Count>DisplayLimit) _top.Dequeue();
        }

        internal FlipRoute[] Sorted()
        {
            var sorted=new FlipRoute[_top.Count];
            for (int i=sorted.Length-1;i>=0;i--) sorted[i]=_top.Dequeue();
            return sorted;
        }
    }
}
