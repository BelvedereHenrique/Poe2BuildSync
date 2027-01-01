namespace Poe2BuildSync.Trading;

internal sealed record ScanTarget(FlipLeg Step,int Routes);

// Session-only, directional observations. Price and stock always come from the same
// frame. A later price-only read must never reuse stock at an old price.
internal sealed class FlipChecks
{
    private readonly Dictionary<(string,string),FlipRate> _rates=[];
    internal IEnumerable<FlipRate> Rates=>_rates.Values.OrderByDescending(r=>r.ScannedAt);
    internal int Minutes {get;set;}=3;
    internal int Count=>_rates.Count;
    internal FlipRate? Find(string from,string to)=>_rates.GetValueOrDefault((from,to));
    internal void Clear()=>_rates.Clear();
    internal void Remove(string from,string to)=>_rates.Remove((from,to));
    internal void Record(ExchangeOffer offer,DateTimeOffset time)
    {
        if (offer.Give<=0 || offer.Get<=0 || offer.From==offer.To || offer.Stock is <=0)
            throw new InvalidOperationException("The exchange quote is incomplete.");
        var key=(offer.From,offer.To);
        _rates[key]=new(offer.From,offer.To,offer.Give,offer.Get,FlipSource.Scan,offer.Gold,
            Stock:offer.Stock,ScannedAt:time);
    }
    internal bool Expire(DateTimeOffset now)
    {
        var old=_rates.Where(p=>now-p.Value.ScannedAt>=TimeSpan.FromMinutes(Minutes) || now<p.Value.ScannedAt)
            .Select(p=>p.Key).ToArray();
        foreach(var key in old) _rates.Remove(key);
        return old.Length!=0;
    }

    // One directed pair can settle many candidate routes. Complete prices before
    // requesting a second scan just for missing depth.
    internal static ScanTarget[] Plan(IEnumerable<FlipRoute> routes) =>
        routes.SelectMany(r=>r.Legs).Where(l=>!l.Rate.CheckedStock)
            .GroupBy(l=>(l.Rate.From,l.Rate.To))
            .OrderBy(g=>g.First().Rate.Source==FlipSource.Scan)
            .ThenByDescending(g=>g.Count())
            .Select(g=>new ScanTarget(g.First(),g.Count())).ToArray();
}
