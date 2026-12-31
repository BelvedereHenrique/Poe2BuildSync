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

    // Only the baseline query has no target bias. An item in a Life search
    // can suggest another filter, but can't supply its independent asking price.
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
        return found.OrderByDescending(x=>x.Sample.Forecast).ThenByDescending(x=>x.Sample.Prices.Length).ToArray();
    }

    internal IEnumerable<(SaleFamily Family,SaleTier Tier)> FollowUps(SalePool pool,SaleSample? primary,
        IReadOnlyList<TargetAsk> priced)
    {
        if (Target==null) yield break;
        // A sparse search may widen one tier without silently dropping any
        // existing filters. Other goals always get their own targeted query.
        if (primary is {Forecast:null} && Target.Tiers.Where(t=>t.Low<Minimum).MaxBy(t=>t.Low) is {} lower &&
            !priced.Any(x=>x.Matches(Target,lower.Low))) yield return (Target,lower);
        var mods=primary?.Check.Listings.SelectMany(l=>l.Details.Modifiers).ToArray() ?? [];
        var other=pool.Targets.Where(f=>f.Id!=Target.Id && !priced.Any(q=>q.Family.Id==f.Id) &&
            !Retained.Any(r=>r.Field==TradeMarket.Normalize(f.Text)))
            .Select(f=>(Family:f,Seen:mods.Count(m=>Roll(m,f)!=null)))
            .OrderByDescending(x=>x.Seen);
        foreach (var (family,_) in other)
            yield return (family,family.Tiers.MaxBy(t=>t.Low)!);
    }
}
