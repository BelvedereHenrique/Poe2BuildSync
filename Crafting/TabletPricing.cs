using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Poe2BuildSync.Crafting;

internal sealed record TabletRates(string League, DateTimeOffset At, string Source, Dictionary<string, decimal> Values)
{
    internal static TabletRates Freeze(string league, ExchangeHour? snapshot, DateTimeOffset now)
    {
        var rates = new Dictionary<string, decimal> { ["Exalted Orb"] = 1 };
        if (snapshot == null || !snapshot.Markets.TryGetValue(league, out var pairs))
            return new(league, now, "Ex only", rates);
        foreach (var currency in pairs.SelectMany(p => new[] { p.A, p.B }).Distinct())
            if (snapshot.Rate(league, currency, "Exalted Orb", out _) is decimal price && price > 0)
                rates[currency] = price;
        return new(league, DateTimeOffset.FromUnixTimeSeconds(snapshot.Hour), "Currency Exchange", rates);
    }
}

internal sealed record TabletOffer(string Id, string? Seller, string Base, int Uses, string[] Lines,
    string[] Perfect, decimal Amount, string Currency, int? Quantity, DateTimeOffset Collected)
{
    public decimal? Ex { get; init; }

    internal TabletOffer Normalize(TabletRates rates)
    {
        decimal? price = null;
        if (Amount > 0 && Quantity is > 0 && rates.Values.TryGetValue(Currency, out var rate) && rate > 0)
        {
            try { price = Amount / Quantity.Value * rate; }
            catch (OverflowException) { price = null; }
        }
        return this with { Ex = price > 0 ? price : null };
    }

    internal static string? Alias(Guid scope,string? seller) => string.IsNullOrWhiteSpace(seller) ? null :
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{scope:N}|{seller}")));

    internal TabletOffer ForRun(Guid run, TabletRates rates) => Normalize(rates) with
    {
        Seller = Alias(run,Seller)
    };
}

internal enum TabletQuality { Low, Medium, High }
internal sealed record TabletResult(string Key, decimal? Price, TabletQuality Quality, string Reason,
    DateTimeOffset At, string[] Sample, int Raw = 0, int Eligible = 0, int Sellers = 0,
    bool Truncated = false, bool Dispersed = false, decimal? Factor = null,
    int ObservedPairs = 0, string[]? Imputed = null, string[]? Missing = null,
    string? BestPair = null, int Incidental = 0)
{
    public decimal? ListingMedian { get; init; }
    internal bool IsEstimate => Size>2 && (ListingMedian==null || ListingMedian!=Price);
    internal int Size => Key.Count(c => c == '|') + 1;
}

internal sealed record TabletRank(TabletResult Result, int? Rank, decimal? Score);
internal sealed record TabletValidation(int Groups, decimal? MedianAbsoluteError, decimal? Agreement);

internal static class TabletPricing
{
    internal const int Version = 2;

    private static decimal Median(decimal[] sorted)
    {
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] :
            sorted[middle - 1] + (sorted[middle] - sorted[middle - 1]) / 2;
    }

    internal static TabletResult Observe(string key, IEnumerable<TabletOffer> offers, int limit,
        bool truncated, DateTimeOffset at, IReadOnlyDictionary<string, TabletResult> observed, bool requireSeller=false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var all = offers.DistinctBy(o => o.Id).ToArray();
        var priced = all.Where(o => o.Ex > 0).OrderBy(o => o.Ex).ThenBy(o => o.Id, StringComparer.Ordinal).ToArray();
        var distinct = priced.Where(o=>!requireSeller || !string.IsNullOrWhiteSpace(o.Seller))
            .DistinctBy(o => (o.Seller != null, o.Seller ?? o.Id)).ToArray();
        var sample = distinct.Take(limit).ToArray();
        if (sample.Length == 0)
        {
            string reason = all.Length == 0 ? "Empty" : priced.Length>0 ? "Missing seller" :
                all.Any(o => o.Amount > 0 && o.Quantity > 0) ? "Missing exchange rate" : "Invalid price or ambiguous bundle";
            return new(key, null, TabletQuality.Low, reason, at, [], all.Length, Truncated: truncated);
        }
        var prices = sample.Select(o => o.Ex!.Value).ToArray();
        decimal price = Median(prices);
        bool dispersed = prices[^1] / 3m > prices[0];
        var quality = sample.Length < 5 || truncated || dispersed ? TabletQuality.Low :
            sample.All(o => o.Seller != null) ? TabletQuality.High : TabletQuality.Medium;
        decimal? factor = null;
        if (key.Split('|') is [var a, var b] &&
            observed.GetValueOrDefault(a)?.Price is decimal first &&
            observed.GetValueOrDefault(b)?.Price is decimal second)
            factor = price / Math.Max(first, second);
        return new(key, price, quality, sample.Length < 5 ? "Small sample" : "Observed asking prices",
            at, sample.Select(o => o.Id).ToArray(), all.Length, priced.Length, distinct.Length, truncated, dispersed, factor);
    }

    internal static IEnumerable<string> Pairs(string[] ids)
    {
        for (int i = 0; i < ids.Length; i++)
        for (int j = i + 1; j < ids.Length; j++)
            yield return $"{ids[i]}|{ids[j]}";
    }

    // Each listing contributes to every legal subset of its perfect rolls, just as a pair search
    // can return an item with extra modifiers. Never count the same listing twice in one sample.
    internal static ILookup<string,TabletOffer> Matches(TabletPlan plan,IEnumerable<TabletOffer> offers,int size) =>
        offers.Where(o=>o.Base==plan.Base && o.Uses==plan.Uses && o.Perfect.Length>=size)
            .SelectMany(o=>(plan with { Affixes=plan.Affixes.Where(a=>o.Perfect.Contains(a.Id)).ToArray() })
                .Combinations(size).Select(key=>(key,offer:o)))
            .ToLookup(x=>x.key,x=>x.offer);

    internal static TabletResult Infer(string key, IReadOnlyDictionary<string, TabletResult> observed,
        DateTimeOffset at, int incidental = 0, TabletResult? listings = null)
    {
        var ids = key.Split('|');
        var values = new List<decimal>();
        var covered = new HashSet<string>();
        var missing = new List<string>();
        var imputed = new List<string>();
        var quality = TabletQuality.Medium;
        TabletResult? best = null;
        int count = 0;
        foreach (var pair in Pairs(ids))
        {
            var parts = pair.Split('|');
            if (observed.TryGetValue(pair, out var row) && row.Price is decimal price)
            {
                count++;
                covered.UnionWith(parts);
                values.Add(price);
                if (best == null || price > best.Price) best = row;
                if (row.Quality == TabletQuality.Low) quality = TabletQuality.Low;
            }
            else if (observed.GetValueOrDefault(parts[0])?.Price is decimal a &&
                     observed.GetValueOrDefault(parts[1])?.Price is decimal b)
            {
                imputed.Add(pair);
                values.Add(Math.Max(a, b));
            }
            else missing.Add(pair);
        }
        decimal? reference = null;
        if (count * 2 >= values.Count + missing.Count && covered.Count == ids.Length)
            reference = values.All(v => v == values[0]) ? values[0] :
                (decimal)Math.Exp(values.Average(v => Math.Log((double)v)));
        if (listings?.Price is decimal median)
        {
            var price=Math.Max(median,best?.Price??0);
            return listings with
            {
                Price=price,ListingMedian=median,Incidental=incidental,ObservedPairs=count,
                Imputed=imputed.ToArray(),Missing=missing.ToArray(),BestPair=best?.Key,
                Reason=price>median ? "Estimate raised to highest pair price" : "Median of matching listings",
                Quality=price>median ? TabletQuality.Low : listings.Quality
            };
        }
        if (reference is decimal estimate && best?.Price is decimal floor) reference=Math.Max(estimate,floor);
        if (reference == null || missing.Count + imputed.Count > 0) quality = TabletQuality.Low;
        return new(key, reference, quality, reference == null ? "Insufficient data" : "Pair-based estimate",
            at, [], ObservedPairs: count, Imputed: imputed.ToArray(), Missing: missing.ToArray(),
            BestPair: best?.Key, Incidental: incidental);
    }

    internal static TabletRank[] Rank(IEnumerable<TabletResult> group)
    {
        var sorted = group.OrderByDescending(r => r.Price).ThenByDescending(r => r.Quality)
            .ThenBy(r => r.Key, StringComparer.Ordinal).ToArray();
        var maximum = sorted.FirstOrDefault()?.Price;
        return sorted.Select((row, index) => new TabletRank(row, row.Price == null ? null : index + 1,
            maximum > 0 ? row.Price / maximum * 100 : null)).ToArray();
    }

    // A stable ID partition keeps an incidental listing out of every training search.
    internal static TabletValidation Validate(TabletRun run)
    {
        var heldOut = run.Offers.Values.Where(o => o.Perfect.Length >= 3 && o.Ex > 0 &&
            SHA256.HashData(Encoding.UTF8.GetBytes(o.Id))[0] < 64).ToDictionary(o => o.Id);
        var training = new Dictionary<string, TabletResult>();
        foreach (var s in run.Searches.Values.Where(s => s.Status == SearchStatus.Done).OrderBy(s => s.Key.Contains('|')))
            training[s.Key] = Observe(s.Key, s.Ids.Where(id => !heldOut.ContainsKey(id)).Select(id => run.Offers[id]),
                run.SampleSize, s.Truncated, run.Saved, training,requireSeller:run.FullScan);
        var remaining=run.Offers.Values.Where(o=>!heldOut.ContainsKey(o.Id));
        var trainingOffers=new[]{3,4}.ToDictionary(n=>n,n=>Matches(run.Plan,remaining,n));
        var predictions = new List<(decimal Prediction, decimal Actual, int Size)>();
        foreach (var group in heldOut.Values.GroupBy(o => string.Join('|', o.Perfect)))
        {
            if (group.First().Perfect.Length > 4 || !run.Results.ContainsKey(group.Key)) continue;
            var actual = Observe(group.Key, group, run.SampleSize, false, run.Saved, training,requireSeller:run.FullScan);
            var available=Observe(group.Key,trainingOffers[group.First().Perfect.Length][group.Key],
                run.SampleSize,true,run.Saved,training,requireSeller:true);
            if (actual.Price is decimal price && Infer(group.Key, training, run.Saved,listings:available).Price is decimal estimate)
                predictions.Add((estimate, price, group.First().Perfect.Length));
        }
        if (predictions.Count < 2) return new(predictions.Count, null, null);
        int comparable = 0, concordant = 0;
        for (int i = 0; i < predictions.Count; i++)
        for (int j = 0; j < i; j++)
        {
            var a = predictions[i];
            var b = predictions[j];
            if (a.Size != b.Size || a.Actual == b.Actual) continue;
            comparable++;
            if (a.Prediction.CompareTo(b.Prediction) == a.Actual.CompareTo(b.Actual)) concordant++;
        }
        return new(predictions.Count, Median(predictions.Select(p => Math.Abs(p.Prediction - p.Actual)).Order().ToArray()),
            comparable == 0 ? null : (decimal)concordant / comparable);
    }
}
