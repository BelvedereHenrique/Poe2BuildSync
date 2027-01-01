using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record TargetAsk(SaleFamily Family,SaleTier Tier,SaleSample Sample,string Source)
{
    internal string Label=>Family.Text.Replace("#",Tier.Low!.Value.ToString(CultureInfo.InvariantCulture));
    internal bool Matches(SaleFamily? family,int? minimum)=>Family.Id==family?.Id && Tier.Low==minimum;
}

internal sealed partial record ProfitMarket
{
    // A count group of seven upgrades plus two retained rolls can exceed
    // Trade's complexity budget. Equivalent stat IDs can expand a group further.
    internal const int MaxUpgradesPerSearch=4;

    // A trade stat can represent several roll lines or both affix sides.
    // Only use a single positive integer that fits the base's roll pool.
    private static int? Number(string? line)
    {
        if (line==null) return null;
        var numbers=Regex.Matches(line,@"[+-]?\d+(?:\.\d+)?");
        return numbers.Count==1 && int.TryParse(numbers[0].Value,NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,out int n) && n>0 ? n : null;
    }

    private static int? Roll(TradeModifier mod,SaleFamily goal)
    {
        if (mod.Source!="Explicit" || mod.Side.Length!=0 && mod.Side!=goal.Side ||
            mod.Tier.Contains('+') || TradeMarket.Normalize(mod.Text)!=TradeMarket.Normalize(goal.Text)) return null;
        return Number(mod.Text);
    }

    private static int? VerifiedRoll(TradeModifier[] mods,SaleFamily goal,bool requireSide=false)
    {
        var rolls=mods.Where(m=>!requireSide || m.Side.Length!=0).Select(m=>Roll(m,goal)).OfType<int>().ToArray();
        return rolls is [var value] && goal.Tiers.Any(t=>value>=t.Low && value<=t.High) ? value : null;
    }

    private bool StrongerItem(TradeModifier[] mods,SaleFamily goal)
    {
        var owned=Item.Item.Filters.Where(f=>f.Group.StartsWith("stat:") && f.RolledText!=null).ToArray();
        foreach (var m in mods)
        {
            if (m.Source is not ("Explicit" or "Fractured" or "Desecrated" or "Crafted") || Roll(m,goal)!=null) continue;
            var matching=owned.Where(f=>f.Field==TradeMarket.Normalize(m.Text)).ToArray();
            if (matching.Length==0 && m.Tier is "T1" or "P1" or "S1") return true;
            if (matching is [var prior] && Number(prior.RolledText) is int before &&
                Number(m.Text) is int after && after>=1.5m*before) return true;
        }
        return false;
    }

    // Only the baseline query has no target bias. A targeted listing cannot
    // supply an independent price for an unrelated modifier on the same item.
    internal TargetAsk[] Discover(SalePool pool,MarketCheck baseline,ExchangeHour? rates,int count)
    {
        if (Item.Rarity!="Rare") return [];
        var listings=Offers(baseline,true,rates).Select(x=>x.Listing).ToArray();
        var found=new List<TargetAsk>();
        foreach (var group in pool.Targets.GroupBy(f=>TradeMarket.Normalize(f.Text)))
        foreach (var family in group)
        {
            if (Retained.Any(f=>f.Field==group.Key)) continue;
            var candidates=listings.Select(l=>(Listing:l,Value:VerifiedRoll(l.Details.Modifiers,family,group.Count()>1)))
                .Where(x=>x.Value!=null).ToArray();
            if (candidates.Length<3) continue;
            foreach (var tier in family.Tiers.OrderByDescending(t=>t.Low))
            {
                if (family.Id==Target?.Id && tier.Low==Minimum) continue;
                // High-tier asks alone cannot price a cheaper, easier roll.
                var matches=candidates.Where(x=>x.Value>=tier.Low && x.Value<=tier.High).Select(x=>x.Listing).ToArray();
                if (matches.Length<3) continue;
                var scoped=this with {Target=family,Minimum=tier.Low!.Value};
                var sample=scoped.Summarize(baseline with {Listings=matches},true,rates,count);
                if (sample.Forecast==null) continue;
                found.Add(new(family,tier,sample,"Same-base listings"));
                break;
            }
        }
        return found.ToArray();
    }

    // Divide the eligible pool across paced searches. Each batch asks for ANY
    // of its upgrades, keeping every player-selected roll mandatory. Avoid one
    // very common roll filling every page of the ten cheapest listings.
    internal ProfitMarket[][] Batches(SalePool pool,SaleSample baseline,ExchangeHour? rates,
        IReadOnlyList<TargetAsk> priced)
    {
        var offers=Offers(baseline.Check,false,rates).ToArray();
        var targets=pool.Targets;
        var duplicate=targets.GroupBy(f=>TradeMarket.Normalize(f.Text)).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        var candidates=targets.Where(f=>!Retained.Any(r=>r.Field==TradeMarket.Normalize(f.Text)))
            .Select(f=>
            {
                var top=f.Tiers.MaxBy(t=>t.Low)!;
                var scope=this with {Target=f,Minimum=top.Low!.Value,RequireSide=duplicate.Contains(TradeMarket.Normalize(f.Text))};
                var premium=offers.Where(o=>VerifiedRoll(o.Listing.Details.Modifiers,f)!=null)
                    .Select(o=>o.Price).Order().ToArray();
                // This is a scheduling hint only. The solver receives prices
                // from independently verified sellers, never this proxy.
                decimal lift=premium.Length==0 ? 0 : Math.Max(0,premium[(premium.Length-1)/2]-(baseline.Estimate ?? 0));
                return (Scope:scope,Open:(f.Prefix ? pool.Prefixes : pool.Suffixes)<pool.Limit,
                    Signal:lift*top.Weight,Seen:premium.Length,top.Weight);
            })
            .Where(x=>!priced.Any(a=>a.Matches(x.Scope.Target,x.Scope.Minimum)))
            .OrderByDescending(x=>x.Open).ThenByDescending(x=>x.Signal).ThenByDescending(x=>x.Seen)
            .ThenByDescending(x=>x.Weight).ThenBy(x=>x.Scope.Target!.Id,StringComparer.Ordinal)
            .Select(x=>x.Scope).ToArray();
        int batches=Math.Max(Math.Min(3,candidates.Length),
            (candidates.Length+MaxUpgradesPerSearch-1)/MaxUpgradesPerSearch);
        return Enumerable.Range(0,batches).Select(i=>candidates.Where((_,n)=>n%batches==i).ToArray()).ToArray();
    }

    internal static PriceFilter[] BatchFilters(IReadOnlyList<ProfitMarket> batch)
    {
        var first=batch[0].Filters(true);
        return [..first[..^1],..batch.Select(s=>s.Filters(true)[^1] with {AnyUpgrade=true})];
    }

    internal static IEnumerable<ProfitMarket[]> Widen(IEnumerable<ProfitMarket[]> batches,IReadOnlyList<TargetAsk> priced)
    {
        var pending=batches.SelectMany(b=>b).Where(s=>!priced.Any(a=>a.Family.Id==s.Target!.Id))
            .Select(s=>s.Target!.Tiers.Where(t=>t.Low<s.Minimum).MaxBy(t=>t.Low) is {} lower ?
                s with {Minimum=lower.Low!.Value} : s).ToArray();
        if (pending.Length>0) return pending.Chunk(Math.Min(MaxUpgradesPerSearch,(pending.Length+1)/2)).Take(2);
        return [];
    }
}
