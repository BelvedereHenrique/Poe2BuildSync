namespace Poe2BuildSync.Crafting;

internal sealed record SaleForecast(SaleScenario Scenario,SaleReport Report)
{
    internal SaleOutcome? Outcome=>(Report.Best ?? Report.Plans.FirstOrDefault())?.Outcome;
    internal bool Matches(SaleFamily? goal,int? minimum)=>Scenario.Target.Id==goal?.Id && Scenario.Minimum==minimum;
}

internal sealed record ForgeRoutes(SaleForecast[] Conservative,SaleForecast[] Gamble,string? Stop=null)
{
    internal SaleForecast[] For(bool gamble)=>gamble ? Gamble : Conservative;
    private SaleForecast? JointConservative {get;init;}
    private SaleForecast? JointGamble {get;init;}
    internal SaleForecast? Automatic(bool gamble)=>(gamble ? JointGamble : JointConservative) ?? For(gamble).FirstOrDefault();

    // Compare the same set of targets under each objective. A search limit
    // shortens all candidates for that objective to the same completed depth.
    internal static ForgeRoutes Evaluate(ForgeRules rules,SaleScenario[] prices,CancellationToken cancel,bool combine=false)
    {
        SaleForecast[] Rank(bool gamble)
        {
            var results=new Dictionary<SaleScenario,SaleForecast>();
            int depth=prices[0].Depth;
            do
            {
                foreach (var price in prices)
                {
                    if (results.TryGetValue(price,out var old) && old.Report.Depth==depth) continue;
                    cancel.ThrowIfCancellationRequested();
                    var input=price with {Gamble=gamble};
                    var report=rules.Optimize(input with {Depth=depth},cancel);
                    depth=report.Depth;
                    results[price]=new(input,report with {Limited=depth<price.Depth});
                }
            } while (results.Values.Any(r=>r.Report.Depth!=depth));
            return results.Values.OrderByDescending(r=>r.Report.Best!=null)
                .ThenByDescending(r=>r.Outcome?.Score).ThenByDescending(r=>r.Outcome?.HitValue)
                .ThenByDescending(r=>r.Outcome?.Net).ThenBy(r=>r.Outcome?.Loss).ThenBy(r=>r.Outcome?.Spend).ToArray();
        }
        // The individual comparisons remain available when the player pins a
        // target. Automatic advice optimizes a single policy over all quotes.
        SaleForecast? Joint(SaleForecast[] ranked)
        {
            if (!combine || ranked.Length<2) return null;
            var scenario=ranked[0].Scenario with
            {
                Alternatives=ranked.Skip(1).Select(r=>new PricedRoll(r.Scenario.Target,
                    r.Scenario.Minimum,r.Scenario.Hit)).ToArray()
            };
            return new(scenario,rules.Optimize(scenario,cancel));
        }
        var conservative=Rank(false);
        var gamble=Rank(true);
        return new(conservative,gamble){JointConservative=Joint(conservative),JointGamble=Joint(gamble)};
    }

    // Snapshot the branch on the UI thread. The solver never reads mutable
    // history and never substitutes an original-item policy for a new roll.
    internal Func<ForgeRoutes> Next(ForgeRules rules,ForgeHistory tree,SaleScenario? manual,CancellationToken cancel)
    {
        var item=tree.Item;
        var spend=tree.Spend;
        var paid=tree.Path().Count(i=>tree.Steps[i].Cost!=0);
        SaleScenario[] prices=manual!=null ? [manual] : Conservative.Select(c=>c.Scenario).ToArray();
        return () =>
        {
            static ForgeRoutes End(string reason) => new([],[],reason);
            if (item.Corruption!=null) return End("Corrupted   ·   End of path");
            var price=prices[0];
            bool pending=item.Well!=null || item.Mods.Any(x=>x.MarkFloor!=null);
            bool capped=price.Budget<10_000_000_000m;
            if (capped && spend==null && !pending) return End("Missing spend   ·   Check budget");
            decimal credit=capped ? Math.Max(0,price.Budget-(spend ?? price.Budget)) : price.Budget;
            int depth=price.Depth-paid;
            // Keep a reached target unless another priced, higher-value
            // destination is available. Quotes for separate affixes never add.
            var hits=prices.Where(p=>item.Rarity=="Rare" && item.Hits(p.Target.Id,p.Minimum)).ToArray();
            if (!pending && hits.Length!=0)
            {
                var highest=hits.Max(p=>p.Hit);
                prices=prices.Where(p=>p.Hit>highest).ToArray();
                if (prices.Length==0) return End("Target reached   ·   Keep this roll");
            }
            if (!pending && credit==0) return End("Budget reached");
            if (!pending && depth<=0) return End("Step limit reached");
            // Spending already incurred reduces the cap, not the value of
            // the next action. Reuse an observed hit or the miss assumption.
            bool kept=price.Retained.All(id=>item.Mods.Any(m=>m.Id==id &&
                (m.LockedOriginal || rules.Initial.Mods.Any(x=>ReferenceEquals(x,m)))));
            decimal exit=hits.Length==0 ? price.Salvage : kept ? hits.Max(x=>x.Hit) : price.LostHit ?? price.Salvage;
            return Evaluate(rules,prices.Select(p=>p with
            {
                Current=item,Budget=depth<=0 ? 0 : credit,Depth=Math.Max(1,depth),
                Sell=exit,Salvage=Math.Min(exit,p.Salvage)
            }).ToArray(),cancel,manual==null && JointConservative!=null);
        };
    }
}
