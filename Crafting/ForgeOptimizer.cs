namespace Poe2BuildSync.Crafting;

internal sealed partial class ForgeRules
{
    // One policy per first purchase. Free bench and reveal decisions do not
    // consume a paid step. Prices are compared to selling the original once.
    internal SaleReport Optimize(SaleScenario sale,CancellationToken cancel=default) =>
        new PolicySearch(this,sale,cancel).Solve();

    internal ForgeTrial RepeatPolicy(SalePlan plan,SaleScenario sale,int count,int seed,CancellationToken cancel)
    {
        var rng=new Random(seed);
        int hit=0,blocked=0;
        for (int i=0;i<count;i++)
        {
            cancel.ThrowIfCancellationRequested();
            ForgeItem? current=sale.Current ?? Initial;
            int paid=0;
            decimal spent=0;
            for (var m=plan.Start;m!=null;m=plan.ContinueWith?.Invoke(current,paid,spent))
            {
                if (m.Process is not (ForgeProcess.Reveal or ForgeProcess.Reforge))
                {
                    spent+=m.Materials.Sum(name=>sale.Costs[name]);
                    if (++paid>sale.Depth || spent>sale.Budget) { current=null; break; }
                }
                current=Apply(current,m,rng);
                if (current==null || current.Corruption!=null) break;
            }
            if (current==null) blocked++;
            else if (sale.Reached(current)) hit++;
        }
        return new(hit,blocked,count);
    }

    private sealed class PolicySearch(ForgeRules rules,SaleScenario sale,CancellationToken cancel)
    {
        private readonly ForgeItem _start=sale.Current ?? rules.Initial;
        private sealed record Transition(ForgeItem Item,double Probability,string Outcome,ForgeProcess? Vaal=null);
        private sealed record Move(CraftMethod Method,decimal Cost,Transition[] Results);
        private readonly record struct End(bool Hit,decimal Price,decimal Cost);
        private sealed record Policy(Move? Move,Dictionary<End,double> Ends)
        {
            internal double Value {get;}=Ends.Sum(x=>x.Value*(double)(x.Key.Price-x.Key.Cost));
            // Stop and every continuation use the same profit threshold.
            // Only a valuable target hit can contribute to the gamble objective.
            internal double Upside(decimal threshold)=>Ends.Sum(x=>x.Key.Hit ?
                x.Value*(double)Math.Max(0,x.Key.Price-x.Key.Cost-threshold) : 0);
            internal double HitValue()=>Ends.Sum(x=>x.Key.Hit ? x.Value*(double)x.Key.Price : 0);
        }
        private readonly record struct State(string Shape,int Depth,decimal Credit);
        private readonly Dictionary<State,Policy> _best=[];
        private readonly Dictionary<string,Move[]> _moves=[];
        private readonly HashSet<string> _missing=[];
        private readonly Dictionary<(string Shape,string? Side,int Floor,string? Grant), (ForgeMod Mod,double P)[]> _rolls=[];
        private readonly Dictionary<(string Shape,WellState Well), (ForgeMod Mod,double P)[]> _offers=[];
        private readonly Dictionary<(string Modifiers,int Draws),Transition[]> _rerolls=[];
        private readonly Dictionary<string,int> _original=rules.Initial.Mods.Select((x,i)=>(x.Id,i)).ToDictionary(x=>x.Id,x=>x.i);
        private readonly Dictionary<string,PricedRoll[]> _quotes=sale.Alternatives
            .Append(new(sale.Target,sale.Minimum,sale.Hit)).GroupBy(q=>q.Family.Id)
            .ToDictionary(g=>g.Key,g=>g.OrderByDescending(q=>q.Price).ToArray());
        private readonly decimal _highest=Math.Max(sale.Hit,sale.Alternatives.Select(q=>q.Price).DefaultIfEmpty().Max());
        private readonly Dictionary<string,bool> _blocks=rules._byId.Values.ToDictionary(x=>x.Id,
            x=>x.Groups.Intersect(sale.Target.Groups).Any() ||
                sale.Alternatives.Any(q=>q.Family.Groups.Intersect(x.Groups).Any()));
        private readonly HashSet<string> _retained=sale.Retained.ToHashSet();
        private int _over;
        private int _horizon;
        private sealed class SearchLimitReached : Exception;
        private readonly Dictionary<State,CraftMethod> _policy=[];

        private decimal Bid(ForgeMod mod)
        {
            if (_quotes.TryGetValue(mod.Id,out var quotes))
                foreach (var q in quotes) if (mod.Value>=q.Minimum) return q.Price;
            return 0;
        }
        private bool Success(ForgeItem item)=>sale.Reached(item);
        private bool Original(ForgeMod m)=>_original.TryGetValue(m.Id,out var i) && (m.LockedOriginal || ReferenceEquals(m,rules.Initial.Mods[i]));
        private decimal Resale(ForgeItem item,ForgeProcess? vaal=null)
        {
            if (vaal is {} kind && sale.Corruption.TryGetValue(kind,out var price)) return price;
            if (!Success(item)) return sale.Salvage;
            if (_retained.Count!=0 && item.Mods.Count(m=>Original(m) && _retained.Contains(m.Id))!=_retained.Count)
                return sale.LostHit ?? sale.Salvage;
            // Each quote is the price of an entire comparable item. Never
            // sum prices for overlapping thresholds or simultaneous hits.
            return sale.Alternatives.Length==0 ? sale.Hit : item.Mods.Max(Bid);
        }

        // Preserve original identities, slot types, target locks and tiers,
        // fractures and mark grades. Collapse unrelated new rolls by side.
        // On small pools, keep each family distinct for exact continuations.
        private string Role(ForgeMod m)
        {
            string f=Original(m) ? "i"+_original[m.Id] :
                _quotes.ContainsKey(m.Id) ? "q"+m.Id+"="+Bid(m) :
                sale.Alternatives.Length>0 && _blocks[m.Id] ? "b"+m.Id :
                rules._byId.Count<=9 ? "f"+m.Id : _blocks[m.Id] ? "block" : "other";
            return (m.Prefix ? "p" : "s")+f+(m.Fractured ? "!" : m.Desecrated ? "~" :
                m.MarkFloor is {} floor ? ":"+floor : "");
        }
        private string Shape(ForgeItem item)
        {
            string key=item.Rarity+string.Join("|",item.Mods.Select(Role).Order(StringComparer.Ordinal));
            // The search models the best offer in the set. All unpriced
            // offers must share the same reroll decision during simulation.
            if (item.Well is {} w)
                key+=$"/{w.Side}/{w.Floor}/{w.Rerolled}/"+Bid(Pick(item.Offers));
            return key;
        }
        private ForgeMod Pick(ForgeMod[] offers)=>offers.OrderByDescending(Bid)
            .ThenBy(x=>_blocks[x.Id]).First();
        private State Key(ForgeItem item,int depth,decimal credit)=>new(Shape(item),depth,
            !sale.Gamble && sale.Budget>=10_000_000_000m ? decimal.MaxValue : credit);
        private static int Steps(CraftMethod m)=>m.Process is ForgeProcess.Reveal or ForgeProcess.Reforge ? 0 : 1;
        private static bool Preview(CraftMethod m)=>m.Process is ForgeProcess.Enchant or ForgeProcess.CorruptOnly
            or ForgeProcess.Reroll or ForgeProcess.Socket;

        private Move[] Moves(ForgeItem item,string key)
        {
            if (_moves.TryGetValue(key,out var found)) return found;
            var moves=new List<Move>();
            foreach (var m in rules.Choices(item))
            {
                cancel.ThrowIfCancellationRequested();
                if (Preview(m)) continue;
                decimal cost=0;
                bool known=true;
                if (Steps(m)>0)
                    foreach (var name in m.Materials)
                        if (sale.Costs.TryGetValue(name,out var price) && price>0) cost+=price;
                        else { _missing.Add(name); known=false; }
                if (!known || cost>sale.Budget)
                {
                    if (known && item==_start) _over++;
                    continue;
                }
                var results=Outcomes(item,m).ToArray();
                if (results.Length==0 || Math.Abs(results.Sum(t=>t.Probability)-1)>1e-7) continue;
                moves.Add(new(m,cost,results));
            }
            return _moves[key]=moves.ToArray();
        }

        private Policy Stop(ForgeItem item,ForgeProcess? vaal=null)=>
            new(null,new(){{new(Success(item),Resale(item,vaal),0),1}});

        private Policy Best(ForgeItem item,int depth,decimal credit)
        {
            cancel.ThrowIfCancellationRequested();
            bool pending=item.Well!=null || item.Mods.Any(x=>x.MarkFloor!=null);
            if (!pending && (depth==0 || credit==0 || Success(item) &&
                (sale.Alternatives.Length==0 || Resale(item)>=_highest) &&
                (sale.Gamble || !sale.Corruption.Values.Any(v=>v>Resale(item)))))
                return Stop(item);
            if (pending && (depth==0 || credit==0))
            {
                // A last-step bone or mark always includes its free result. Avoid
                // generating any paid alternatives at this terminal boundary.
                var pick=item.Well==null ? null : Pick(item.Offers);
                var finish=rules.Choices(item).First(m=>Steps(m)==0 && (pick==null || m.MarkedId==pick.Id));
                return Evaluate(new(finish,0,Outcomes(item,finish).ToArray()),depth,credit,null);
            }
            var key=Key(item,depth,credit);
            if (_best.TryGetValue(key,out var cached)) return cached;
            if (_best.Count>=6000 || _moves.Count>=1800) throw new SearchLimitReached();
            var best=pending ? null : Stop(item);
            foreach (var move in Moves(item,key.Shape))
            {
                if (move.Cost>credit || Steps(move.Method)>depth) continue;
                var plan=Evaluate(move,depth,credit,null);
                if (best==null || Better(plan,best,credit)) best=plan;
            }
            return _best[key]=best ?? Stop(item);
        }

        private bool Better(Policy candidate,Policy current,decimal credit)
        {
            if (sale.Gamble)
            {
                var threshold=sale.Sell+(sale.Budget-credit);
                double extra=candidate.Upside(threshold)-current.Upside(threshold);
                if (Math.Abs(extra)>1e-9) return extra>0;
                // If no path pays for itself, expose the best attainable affix
                // as a deliberate gamble and still report its full losses.
                double hit=candidate.HitValue()-current.HitValue();
                if (Math.Abs(hit)>1e-9) return hit>0;
            }
            return candidate.Value>current.Value+1e-9;
        }

        private Policy Evaluate(Move move,int depth,decimal credit,Dictionary<(string,string),double>? branches)
        {
            var ends=new Dictionary<End,double>();
            foreach (var t in move.Results)
            {
                var policy=t.Vaal!=null ? Stop(t.Item,t.Vaal) :
                    Best(t.Item,depth-Steps(move.Method),credit-move.Cost);
                foreach (var (end,p) in policy.Ends)
                {
                    var terminal=end with {Cost=end.Cost+move.Cost};
                    ends[terminal]=ends.GetValueOrDefault(terminal)+t.Probability*p;
                }
                if (branches!=null)
                {
                    var next=policy.Move?.Method.Label ?? (Success(t.Item) ? "Sell at target" : "Stop");
                    var key=(t.Outcome,next);
                    branches[key]=branches.GetValueOrDefault(key)+t.Probability;
                }
            }
            return new(move,ends);
        }

        // Translate representative roll IDs back to the actual virtual item.
        // This lookup is read-only and can also drive the 1,000-trial control.
        private CraftMethod? Continue(ForgeItem item,int paid,decimal spend)
        {
            if (item.Corruption!=null) return null;
            var state=Key(item,_horizon-paid,sale.Budget-spend);
            var method=_policy.GetValueOrDefault(state);
            if (item.Well!=null && method?.Process!=ForgeProcess.Echoes)
            {
                var pick=Pick(item.Offers);
                return rules.Choices(item).First(x=>x.MarkedId==pick.Id);
            }
            if (method==null) return rules.Choices(item).FirstOrDefault(x=>x.Process==ForgeProcess.Reforge);
            var choices=rules.Choices(item);
            if (method.Process==ForgeProcess.Mark)
            {
                var match=choices.FirstOrDefault(x=>x.Currency==method.Currency && x.MarkedId==method.MarkedId);
                if (match!=null) return match;
                return choices.FirstOrDefault(x=>x.Currency==method.Currency && x.Side==method.Side &&
                    x.MarkedId!=null && !_retained.Contains(x.MarkedId));
            }
            return choices.FirstOrDefault(x=>x==method);
        }

        internal SaleReport Solve()
        {
            if (sale.Depth is <1 or >6 || sale.Budget<0 || sale.Sell<0 || sale.Hit<=0 ||
                sale.Salvage<0 || sale.Salvage>sale.Sell || sale.LostHit<0 || sale.Corruption.Values.Any(x=>x<0))
                throw new ArgumentException("Check step limit, budget and sale prices.");
            // Iterative deepening keeps the comparison fair. If a later
            // layer exceeds the state budget, discard that entire layer.
            SalePlan[] completed=[];
            for (int depth=1;depth<=sale.Depth;depth++)
            {
                try { completed=Compare(depth); }
                catch (SearchLimitReached) when (depth>1) { break; }
                _horizon=depth;
            }
            foreach (var (key,policy) in _best)
                if (policy.Move!=null && key.Depth<=_horizon) _policy[key]=policy.Move.Method;
            _moves.Clear();
            _rolls.Clear();
            _offers.Clear();
            _rerolls.Clear();
            _best.Clear();
            return new(completed,_missing.Order().ToArray(),_over)
                {Limited=_horizon<sale.Depth,Depth=_horizon,Gamble=sale.Gamble,MaxLossRisk=sale.MaxLossRisk};
        }

        private SalePlan[] Compare(int depth)
        {
            var plans=new List<SalePlan>();
            foreach (var move in Moves(_start,Shape(_start)))
            {
                var branches=new Dictionary<(string,string),double>();
                var result=Evaluate(move,depth,sale.Budget,branches);
                double net=result.Value-(double)sale.Sell;
                var outcome=new SaleOutcome(result.Ends.Sum(x=>x.Key.Hit ? x.Value : 0),
                    result.Ends.Sum(x=>x.Value*(double)x.Key.Cost),net,
                    result.Ends.Sum(x=>x.Key.Price-x.Key.Cost<sale.Sell ? x.Value : 0),
                    (double)result.Ends.Keys.Min(x=>x.Price-x.Cost-sale.Sell),sale.Gamble ? result.Upside(sale.Sell) : net)
                {
                    HitValue=sale.Gamble ? result.HitValue() : 0,
                    Win=result.Ends.Sum(x=>x.Key.Hit && x.Key.Price-x.Key.Cost>sale.Sell ? x.Value : 0),
                    BestHitNet=result.Ends.Keys.Where(x=>x.Hit).Select(x=>(double)(x.Price-x.Cost-sale.Sell)).DefaultIfEmpty().Max()
                };
                plans.Add(new(move.Method.Label,move.Cost,outcome,
                    branches.Select(b=>new SaleBranch(b.Key.Item1,b.Key.Item2,b.Value)).OrderByDescending(x=>x.Chance).ToArray())
                    {Start=move.Method,Estimated=true,FollowUp=item=>Continue(item,Steps(move.Method),move.Cost),ContinueWith=Continue});
            }
            return plans.OrderByDescending(p=>p.Outcome.Score).ThenByDescending(p=>p.Outcome.HitValue)
                .ThenByDescending(p=>p.Outcome.Net).ThenBy(p=>p.Outcome.Loss)
                .ThenBy(p=>p.Outcome.Spend).ToArray();
        }

        private bool Target(ForgeMod m)=>Bid(m)>0;

        private IEnumerable<(ForgeMod Mod,double Weight)> Segments(SaleFamily family,SaleTier row)
        {
            var mod=new ForgeMod(family.Id,family.Prefix,family.Text,row.Low,row.Rank);
            if (_quotes.TryGetValue(family.Id,out var quotes) && row.Low is int low && row.High is int high)
            {
                var start=low;
                foreach (int cut in quotes.Select(q=>q.Minimum).Where(v=>v>low && v<=high).Distinct().Order())
                {
                    yield return (mod with {Value=start},row.Weight*(double)(cut-start)/(high-low+1));
                    start=cut;
                }
                yield return (mod with {Value=start},row.Weight*(double)(high-start+1)/(high-low+1));
            }
            else yield return (mod,row.Weight);
        }

        private (ForgeMod Mod,double P)[] Rolls(ForgeItem item,CraftMethod m)
        {
            var key=(string.Join(',',item.Mods.Select(x=>x.Id).Order())+":"+item.Rarity,m.Side,m.Floor,m.Grants);
            if (_rolls.TryGetValue(key,out var rows)) return rows;
            var groups=new Dictionary<string,(ForgeMod Mod,double Weight,double Largest)>();
            double total=0;
            void Add(ForgeMod mod,double weight)
            {
                if (weight<=0) return;
                var role=Role(mod);
                var prev=groups.GetValueOrDefault(role);
                groups[role]=(prev.Largest>=weight ? prev.Mod : mod,prev.Weight+weight,Math.Max(prev.Largest,weight));
                total+=weight;
            }
            foreach (var (family,row) in rules.Pool(item,m))
                foreach (var (mod,weight) in Segments(family,row)) Add(mod,weight);
            return _rolls[key]=groups.Values.Select(x=>(x.Mod,x.Weight/total)).ToArray();
        }

        private IEnumerable<Transition> Draws(ForgeItem item,CraftMethod m,int count, ForgeMod[]? marks=null)
        {
            cancel.ThrowIfCancellationRequested();
            if (marks!=null)
            {
                var mark=marks[^count];
                m=BootActions.Exalt with {Side=mark.Prefix ? "prefix" : "suffix",Floor=mark.MarkFloor!.Value};
            }
            foreach (var (mod,p) in Rolls(item,DrawStep(m,count)))
            {
                var next=item with {Mods=[..item.Mods,marks==null ? mod : mod with {Fractured=true}]};
                if (count==1) yield return new(next,p,Target(mod) ? "Target rolled" :
                    mod.Prefix ? "Other prefix" : "Other suffix");
                else foreach (var t in Draws(next,m,count-1,marks)) yield return t with {Probability=t.Probability*p};
            }
        }

        private IEnumerable<ForgeItem> Remove(ForgeItem item,CraftMethod m,int count)
        {
            if (count==0) { yield return item; yield break; }
            var victims=rules.Victims(item,m);
            for (int mask=1;mask<(1<<victims.Length);mask++)
            {
                if (System.Numerics.BitOperations.PopCount((uint)mask)!=count) continue;
                var lost=victims.Where((_,i)=>(mask & (1<<i))!=0);
                yield return item with {Mods=item.Mods.Except(lost).ToArray()};
            }
        }

        // Probability that no offer qualifies, with family draws without
        // replacement. After the first two draws the last probability is
        // available directly from the remaining qualifying tier weights.
        private static double NoOffer(int[] weights,double[] excluded,int draws)
        {
            if (draws==0) return 1;
            double total=weights.Sum();
            double allowed=total-excluded.Sum();
            if (draws==1) return allowed/total;
            double p=0;
            for (int i=0;i<weights.Length;i++)
            {
                double a=weights[i]-excluded[i],remaining=total-weights[i];
                if (a<=0) continue;
                if (draws==2) p+=a/total*(allowed-a)/remaining;
                else for (int j=0;j<weights.Length;j++)
                {
                    if (i==j) continue;
                    double b=weights[j]-excluded[j];
                    p+=a/total*b/remaining*(allowed-a-b)/(remaining-weights[j]);
                }
            }
            return Math.Clamp(p,0,1);
        }

        // A Well lets the player take one offer. Accumulate the probability of
        // seeing any of the top k results, then difference successive totals
        // so an offer set with several valuable rolls is counted exactly once.
        private (ForgeMod Mod,double P)[] Offers(ForgeItem item,WellState well)
        {
            var key=(Shape(item with {Well=null,Offers=[]}),well);
            if (_offers.TryGetValue(key,out var cached)) return cached;
            var natural=rules.WellFamilies(item,well,false);
            var special=rules.WellFamilies(item,well,true);
            var all=special.Concat(natural).ToArray();
            if (all.Length==0) return [];
            var weights=all.Select(x=>x.Weight).ToArray();
            var excluded=new double[all.Length];
            var rolls=all.SelectMany((g,i)=>g.Rows.SelectMany(row=>Segments(g.Family,row))
                .Select(s=>(Index:i,Mod:s.Mod with {Desecrated=true},s.Weight))).ToArray();
            var offers=new List<(ForgeMod,double)>();
            double left=1;
            foreach (var group in rolls.Where(x=>Target(x.Mod)).GroupBy(x=>(x.Index,Price:Bid(x.Mod)))
                .OrderByDescending(g=>g.Key.Price))
            {
                cancel.ThrowIfCancellationRequested();
                excluded[group.Key.Index]+=group.Sum(x=>x.Weight);
                double miss=0;
                for (int i=0;i<WellMix.Length;i++)
                {
                    int take=Math.Min(special.Length,i+1);
                    int n=Math.Min(natural.Length,3-take);
                    miss+=WellMix[i]*NoOffer(weights[..special.Length],excluded[..special.Length],take)*
                        NoOffer(weights[special.Length..],excluded[special.Length..],n);
                }
                if (left>miss+1e-12) offers.Add((group.First().Mod,left-miss));
                left=miss;
            }
            if (left>1e-12)
            {
                var other=rolls.Where(x=>!Target(x.Mod)).OrderBy(x=>_blocks[x.Mod.Id]).First();
                offers.Add((other.Mod,left));
            }
            return _offers[key]=offers.ToArray();
        }

        private IEnumerable<Transition> Well(ForgeItem item,CraftMethod m)
        {
            var bases=Remove(item,m,m.Removes ? 1 : 0).ToArray();
            foreach (var basis in bases)
            {
                WellState[] wells=item.Well is {} w ? [w with {Rerolled=true}] :
                    new[]{"prefix","suffix"}.Where(s=>(m.Side==null || s==m.Side) &&
                        basis.Count(s=="prefix")<3 && rules.WellPool(basis,s).Any()).Select(s=>new WellState(s,m.Floor)).ToArray();
                foreach (var well in wells)
                    foreach (var (mod,p) in Offers(basis,well))
                        yield return new(basis with {Well=well,Offers=[mod]},p/bases.Length/wells.Length,
                            Target(mod) ? "Target offered" : "Other offers");
            }
        }

        // Different removals, omen choices and draw orders often converge.
        // Keep the remaining families (which block future rolls), their price
        // buckets and original identities. Only the terminal sale matters.
        private Transition[] Reroll(ForgeItem item,CraftMethod m,int draws)
        {
            cancel.ThrowIfCancellationRequested();
            var key=(item.Rarity+":"+string.Join(",",item.Mods.Select(x=>x.Id+"/"+Role(x)).Order()),draws);
            if (_rerolls.TryGetValue(key,out var cached)) return cached;
            const ForgeProcess kind=ForgeProcess.Reroll;
            var results=new Dictionary<(bool,decimal),Transition>();
            void Add(ForgeItem end,double p)
            {
                var price=(Success(end),Resale(end,kind));
                results[price]=new(end,(results.GetValueOrDefault(price)?.Probability ?? 0)+p,"Reroll",kind);
            }
            foreach (var (mod,p) in Rolls(item,m))
            {
                var next=item with {Mods=[..item.Mods,mod]};
                if (draws==1) Add(next,p);
                else foreach (var t in Reroll(next,m,draws-1)) Add(t.Item,t.Probability*p);
            }
            var rows=results.Values.ToArray();
            if (_rerolls.Count<16000) _rerolls[key]=rows;
            return rows;
        }

        private IEnumerable<Transition> Vaal(ForgeItem item,CraftMethod m)
        {
            var table=rules.VaalTable(item,m);
            foreach (var kind in table)
            {
                if (kind!=ForgeProcess.Reroll)
                {
                    yield return new(item,1d/table.Length,kind switch {ForgeProcess.Socket=>"Socket",
                        ForgeProcess.Enchant=>"Enchantment",_=>"No change"},kind);
                    continue;
                }
                // Vaal is terminal, so only target presence and resale matter after the reroll.
                var results=new Dictionary<(bool,decimal),Transition>();
                for (int i=1;i<=3;i++)
                {
                    int n=Math.Min(i,rules.Victims(item,m).Length);
                    var bases=Remove(item,m,n).ToArray();
                    foreach (var basis in bases)
                        foreach (var t in Reroll(basis,m,n))
                        {
                            var key=(Success(t.Item),Resale(t.Item,kind));
                            double p=t.Probability/(3*table.Length*bases.Length);
                            results[key]=new(t.Item,(results.GetValueOrDefault(key)?.Probability ?? 0)+p,"Reroll",kind);
                        }
                }
                foreach (var t in results.Values) yield return t;
            }
        }

        private IEnumerable<Transition> Outcomes(ForgeItem item,CraftMethod m)
        {
            switch (m.Process)
            {
                case ForgeProcess.Fracture:
                    var eligible=item.Mods.Where(x=>!x.Desecrated).ToArray();
                    return eligible.Select(x=>new Transition(rules.Lock(item,x),1d/eligible.Length,"Locked "+x.Text));
                case ForgeProcess.Vaal: return Vaal(item,m);
                case ForgeProcess.Desecrate:
                case ForgeProcess.Echoes: return Well(item,m);
                case ForgeProcess.Reforge:
                    var marks=item.Mods.Where(x=>x.MarkFloor!=null).ToArray();
                    return Draws(item with {Mods=item.Mods.Except(marks).ToArray()},BootActions.Exalt,marks.Length,marks);
                case ForgeProcess.Standard:
                    var next=item with {Rarity=m.To};
                    if (!m.Removes) return Draws(next,m,m.Draws);
                    var bases=Remove(next,m,m.Draws).ToArray();
                    if (!m.Replaces) return bases.Select(b=>new Transition(b,1d/bases.Length,"Modifier removed"));
                    return bases.SelectMany(b=>Draws(b,BootActions.Exalt with {Floor=m.Floor},1)
                        .Select(t=>t with {Probability=t.Probability/bases.Length}));
                default:
                    var after=rules.ApplySpecial(item,m,new Random(0));
                    return after==null ? [] : [new(after,1,m.Process switch
                        {ForgeProcess.Mark=>"Marked",ForgeProcess.Light=>"Desecration removed",_=>"Revealed"})];
            }
        }
    }
}
