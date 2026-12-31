namespace Poe2BuildSync.Crafting;

internal sealed record PricedRoll(SaleFamily Family,int Minimum,decimal Price);

internal sealed record SaleScenario(SaleFamily Target, int Minimum, decimal Sell, decimal Hit,
    decimal Salvage, decimal Budget, IReadOnlyDictionary<string,decimal> Costs,bool Cautious=false)
{
    internal int Depth {get;init;}=3;
    internal bool Gamble {get;init;}
    internal double MaxLossRisk {get;init;}=1;
    internal ForgeItem? Current {get;init;}
    internal string[] Retained {get;init;}=[];
    internal decimal? LostHit {get;init;}
    internal PricedRoll[] Alternatives {get;init;}=[];
    internal bool Reached(ForgeItem item)=>item.Rarity=="Rare" && (item.Hits(Target.Id,Minimum) ||
        Alternatives.Any(q=>item.Hits(q.Family.Id,q.Minimum)));
    internal IReadOnlyDictionary<ForgeProcess,decimal> Corruption {get;init;}=new Dictionary<ForgeProcess,decimal>();
}
internal sealed record SaleOutcome(double Hit, double Spend, double Net, double Loss, double Worst, double Score)
{
    internal double HitValue {get;init;}
    internal double Win {get;init;}
    internal double BestHitNet {get;init;}
}
internal sealed record SaleBranch(string Roll, string Next, double Chance);
internal sealed record SalePlan(string Action, decimal FirstCost, SaleOutcome Outcome, SaleBranch[] Branches)
{
    internal required Func<ForgeItem,CraftMethod?> FollowUp { get; init; }
    internal CraftMethod? Start {get;init;}
    internal bool Estimated {get;init;}
    internal Func<ForgeItem,int,decimal,CraftMethod?>? ContinueWith {get;init;}
    internal bool Matches(CraftMethod m)=>Start==m || Start==null && Action==m.Label ||
        m.Currency=="Vaal Orb" && Start?.Currency==m.Currency && Start.Omen==m.Omen;
}
internal sealed record SaleReport(SalePlan[] Plans, string[] Missing, int OverBudget)
{
    internal bool Gamble {get;init;}
    internal double MaxLossRisk {get;init;}=1;
    internal SalePlan? Best => Gamble ? Plans.FirstOrDefault(p=>p.Outcome.Hit>0) :
        Plans.FirstOrDefault(p=>p.Outcome.Score>1e-8 && p.Outcome.Loss<=MaxLossRisk+1e-9);
    internal bool OverRisk=>!Gamble && Best==null && Plans.Any(p=>p.Outcome.Score>1e-8);
    internal bool Limited {get;init;}
    internal int Depth {get;init;}
}

// Finite-horizon stochastic control. Each first action competes with selling now.
// After observing each roll we can stop, or choose another affordable action.
// The value of the best continuation is inside the expectation over rolls.
// Quantities are per owned item. No independent retries or free replacement bases.
internal sealed class ProfitPlanner
{
    private readonly record struct State(ulong Blocked,int Prefixes,int Suffixes,bool Hit);
    private sealed record Choice(CraftMethod Method,decimal Cost,Draw[] Pool)
    {
        internal string Name => Method.Omen==null ? Method.Currency : $"{Method.Currency} + {Method.Omen}";
    }
    private readonly record struct Draw(int Index,ulong Mask,bool Prefix,bool Hit,double Weight);
    private readonly SalePool _pool;
    private readonly SaleScenario _sale;
    private readonly CancellationToken _token;
    private readonly Dictionary<string,List<Choice>> _actions=new();
    private readonly HashSet<string> _missing=[];
    private readonly Dictionary<(State,string,decimal),(string Action,SaleOutcome Value)> _memo=[];
    private readonly ulong _target;
    private readonly Dictionary<string,ulong> _blocked;
    private int _overBudget;

    internal static IEnumerable<CraftMethod> Methods(SalePool pool)
    {
        foreach (var m in BootActions.All)
        {
            if (m.Removes || m.Reveals || m.Grants!=null || m.Draws==4 && m.Side!=null) continue;
            if (m.From=="Normal" && pool.Rarity!="Normal" || m.From=="Magic" && pool.Rarity=="Rare") continue;
            if (pool.Rarity=="Normal" && m.From=="Rare") continue;
            yield return m;
        }
        foreach (var grant in pool.Grants)
            yield return BootActions.Regal with { Currency=grant.Currency,Grants=grant.Family,Floor=grant.Level };
    }

    internal static string[] Materials(SalePool pool) => Methods(pool)
        .SelectMany(m=>m.Omen==null ? new[]{m.Currency} : new[]{m.Currency,m.Omen}).Distinct().ToArray();

    internal static IEnumerable<SaleTier> Tiers(SaleFamily family,int floor) =>
        family.Tiers.Any(t=>t.Level>=floor) ? family.Tiers.Where(t=>t.Level>=floor) : family.Tiers;

    // Enumerate the first natural draw for the in-app calculator, including
    // non-targetable hybrids. No price or market call is required.
    internal static IEnumerable<(SaleFamily Family,SaleTier Row,double Probability)> Rolls(SalePool pool,int floor)
    {
        int cap=pool.Rarity=="Normal" ? 1 : pool.Limit;
        var rolls=pool.Families.Where(f=>(f.Prefix ? pool.Prefixes : pool.Suffixes)<cap)
            .SelectMany(f=>Tiers(f,floor).Select(t=>(Family:f,Row:t))).ToArray();
        double total=rolls.Sum(x=>(double)x.Row.Weight);
        foreach (var (family,row) in rolls) yield return (family,row,row.Weight/total);
    }

    internal ProfitPlanner(SalePool pool, SaleScenario sale, CancellationToken token=default)
    {
        _pool=pool;
        _sale=sale;
        _token=token;
        var index=Array.IndexOf(pool.Families,sale.Target);
        if (pool.Families.Length>64 || index<0 || !sale.Target.Tiers.Any(t=>t.Low==sale.Minimum) ||
            sale.Sell<0 || sale.Salvage<0 || sale.Salvage>sale.Sell || sale.Hit<=0 || sale.Budget<0)
            throw new ArgumentException("Check the target tier, budget and sale values.");
        _target=1UL<<index;
        var masks=pool.Families.Select(f=>pool.Families.Select((g,i)=>
            f.Groups.Intersect(g.Groups).Any() ? 1UL<<i : 0UL).Aggregate((x,y)=>x|y)).ToArray();
        _blocked=pool.Families.Select((f,i)=>(f.Id,Mask:masks[i])).ToDictionary(x=>x.Id,x=>x.Mask);
        foreach (var method in Methods(pool))
        {
            if (method.From==pool.Rarity && (method.Side=="prefix" && pool.Prefixes>=pool.Limit ||
                method.Side=="suffix" && pool.Suffixes>=pool.Limit ||
                method.Draws>pool.Limit*2-pool.Prefixes-pool.Suffixes ||
                method.Currency.EndsWith("Orb of Augmentation") && pool.Prefixes+pool.Suffixes>=2)) continue;
            decimal Price(string key)
            {
                if (sale.Costs.TryGetValue(key,out var price) && price>0) return price;
                _missing.Add(key);
                return -1;
            }
            var cost=Price(method.Currency);
            var omen=method.Omen==null ? 0 : Price(method.Omen);
            if (cost<0 || omen<0) continue;
            if (cost+omen>sale.Budget) { _overBudget++; continue; }
            var draws=new List<Draw>();
            for (int i=0;i<pool.Families.Length;i++)
            {
                var f=pool.Families[i];
                if (method.Side!=null && (method.Side=="prefix")!=f.Prefix ||
                    method.Grants!=null && method.Grants!=f.Id) continue;
                // The top tier of a family can be below the floor. Match the
                // armour solver's fallback in that case, keeping all its tiers.
                var eligible=method.Grants!=null ? f.Tiers.Where(t=>t.Level==method.Floor) :
                    Tiers(f,method.Floor);
                foreach (var group in eligible.GroupBy(t=>i==index && t.Low>=sale.Minimum))
                    draws.Add(new(i,masks[i],f.Prefix,group.Key,group.Sum(t=>(double)t.Weight)));
            }
            if (!_actions.TryGetValue(method.From,out var list)) _actions.Add(method.From,list=[]);
            list.Add(new(method,cost+omen,draws.ToArray()));
        }
    }

    internal SaleReport Solve()
    {
        var initial=new State(0,_pool.Prefixes,_pool.Suffixes,false);
        var plans=new List<SalePlan>();
        foreach (var action in _actions.GetValueOrDefault(_pool.Rarity) ?? [])
        {
            var branches=new Dictionary<(string Roll,string Next),double>();
            if (Evaluate(initial,action,_sale.Budget,true,branches) is not {} result || result.Hit==0) continue;
            plans.Add(new(action.Name,action.Cost,result,branches
                .Select(b=>new SaleBranch(b.Key.Roll,b.Key.Next,b.Value)).OrderByDescending(b=>b.Chance).ToArray())
                {FollowUp=item=>Follow(action,item)});
        }
        return new(plans.OrderByDescending(p=>p.Outcome.Score).ThenBy(p=>p.Outcome.Loss)
            .ThenBy(p=>p.Outcome.Spend).ToArray(),_missing.Order().ToArray(),_overBudget);
    }

    // Reuse the exact decision made after observing the first roll, including
    // all blocked groups. The displayed branch names alone can be ambiguous.
    private CraftMethod? Follow(Choice first,ForgeItem item)
    {
        if (first.Method.Draws>=4 || first.Method.To!=item.Rarity) return null;
        ulong blocked=0;
        foreach (var mod in item.Mods) blocked|=_blocked.GetValueOrDefault(mod.Id);
        var state=new State(blocked,item.Count(true),item.Count(false),item.Hits(_sale.Target.Id,_sale.Minimum));
        if (!_memo.TryGetValue((state,item.Rarity,_sale.Budget-first.Cost),out var decision)) return null;
        return _actions.GetValueOrDefault(item.Rarity)?.FirstOrDefault(a=>a.Name==decision.Item1)?.Method;
    }

    private SaleOutcome Stop(bool hit,decimal left)
    {
        double spend=(double)(_sale.Budget-left);
        double net=(double)((hit ? _sale.Hit : _sale.Salvage)-_sale.Sell)-spend;
        // Optional piecewise-linear utility. Apply it to each final outcome,
        // never to an average that would hide the chance of losing money.
        return new(hit ? 1 : 0,spend,net,net<0 ? 1 : 0,net,_sale.Cautious && net<0 ? 2*net : net);
    }

    private (string Action,SaleOutcome Value) Continue(State state,string rarity,decimal left)
    {
        var key=(state,rarity,left);
        if (_memo.TryGetValue(key,out var cached)) return cached;
        bool success=state.Hit && rarity=="Rare";
        var best=(Action:success ? "Sell at target" : "Stop", Value:Stop(success,left));
        if (!success && (state.Hit || (state.Blocked&_target)==0))
            foreach (var action in _actions.GetValueOrDefault(rarity) ?? [])
            {
                if (action.Method.To!="Rare" || action.Cost>left) continue;
                if (Evaluate(state,action,left,false,null) is {} outcome && outcome.Score>best.Value.Score+1e-8)
                    best=(action.Name,outcome);
            }
        return _memo[key]=best;
    }

    private SaleOutcome? Evaluate(State start,Choice action,decimal remaining,bool first,
        Dictionary<(string Roll,string Next),double>? branches)
    {
        _token.ThrowIfCancellationRequested();
        decimal left=remaining-action.Cost;
        int cap=action.Method.To=="Magic" ? 1 : _pool.Limit;
        int draws=action.Method.Draws;
        if (start.Prefixes+start.Suffixes+draws>2*cap) return null;
        // An orb is atomic. Never let the policy decide between draws of the same orb.
        // Merge equivalent states after each draw, summing probabilities over all orders.
        var states=new Dictionary<State,double>{{start,1}};
        for (int step=0;step<draws;step++)
        {
            var next=new Dictionary<State,double>();
            foreach (var (state,p) in states)
            {
                _token.ThrowIfCancellationRequested();
                bool Legal(Draw d) => (state.Blocked&(1UL<<d.Index))==0 &&
                    (d.Prefix ? state.Prefixes : state.Suffixes)<cap;
                double total=0;
                foreach (var d in action.Pool) if (Legal(d)) total+=d.Weight;
                if (total<=0) return null;
                foreach (var d in action.Pool)
                {
                    if (!Legal(d)) continue;
                    var rolled=new State(state.Blocked|d.Mask,state.Prefixes+(d.Prefix?1:0),
                        state.Suffixes+(d.Prefix?0:1),state.Hit||d.Hit);
                    next[rolled]=next.GetValueOrDefault(rolled)+p*d.Weight/total;
                }
            }
            states=next;
        }
        double hit=0,spend=0,net=0,loss=0,score=0,worst=double.PositiveInfinity;
        foreach (var (state,p) in states)
        {
            var (next,value)=first && draws<4 ? Continue(state,action.Method.To,left) :
                (state.Hit ? "Sell at target" : "Stop", Stop(state.Hit,left));
            hit+=value.Hit*p;
            spend+=value.Spend*p;
            net+=value.Net*p;
            score+=value.Score*p;
            loss+=value.Loss*p;
            worst=Math.Min(worst,value.Worst);
            if (branches==null) continue;
            var roll=state.Hit ? "Target rolled" : (state.Blocked&_target)!=0 ? "Target blocked" :
                draws==1 ? (state.Prefixes>start.Prefixes ? "Other prefix" : "Other suffix") : "Other rolls";
            branches[(roll,next)]=branches.GetValueOrDefault((roll,next))+p;
        }
        return new(hit,spend,net,loss,worst,score);
    }
}
