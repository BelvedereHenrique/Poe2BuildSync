using System.IO;
using System.Text.Json;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync.Trading;

internal static class ExchangeItems
{
    internal static readonly Dictionary<string,string> Names=new();
    internal static readonly Dictionary<string,long> Fees=new();

    static ExchangeItems()
    {
        using var stream=typeof(ExchangeItems).Assembly.GetManifestResourceStream("Poe2BuildSync.Trading.ExchangeItems.json")!;
        using var data=JsonDocument.Parse(stream);
        foreach (var row in data.RootElement.EnumerateArray())
        {
            string item=row[1].GetString()!;
            Names.Add(row[0].GetString()!,item);
            Fees[item]=row[2].GetInt64();
        }
    }

    internal static long? Fee(string item) => Fees.TryGetValue(item,out var gold) ? gold : null;
}

internal sealed record NinjaPrice(string Name, string Primary,decimal Value,string? Pair,decimal Units)
{
    internal static NinjaPrice[] Read(byte[] data)
    {
        using var json=JsonDocument.Parse(data);
        var root=json.RootElement;
        var core=root.GetProperty("core");
        var names=new Dictionary<string,string>();
        foreach(var item in root.GetProperty("items").EnumerateArray().Concat(core.GetProperty("items").EnumerateArray()))
            if(item.GetProperty("id").GetString() is string id && item.GetProperty("name").GetString() is string name)
                names[id]=name;
        string primary=names[core.GetProperty("primary").GetString()!];
        List<NinjaPrice> rows=[];
        foreach(var line in root.GetProperty("lines").EnumerateArray())
        {
            if (!names.TryGetValue(line.GetProperty("id").GetString()!,out var name) ||
                !line.TryGetProperty("primaryValue",out var price) || price.ValueKind!=JsonValueKind.Number ||
                !price.TryGetDecimal(out var value) || value is <0.000000000001m or >1000000000000m) continue;
            var pair=line.TryGetProperty("maxVolumeCurrency",out var other) && other.GetString() is string key
                ? names.GetValueOrDefault(key) : null;
            decimal units=line.TryGetProperty("maxVolumeRate",out var rate) && rate.ValueKind==JsonValueKind.Number &&
                rate.TryGetDecimal(out var v) ? v : 0;
            rows.Add(new(name,primary,value,pair,units));
        }
        return [..rows];
    }
}

internal sealed record FlipMarket(long? Hour,PairVolume[] Trades,NinjaPrice[] Prices,DateTimeOffset? ReferenceAt,
    string Notice,PairVolume[]? PriorTrades=null)
{
    internal static readonly FlipMarket Empty=new(null,[],[],null,"");
    internal static readonly FlipRate[] Sample=[
        new("Divine Orb","Exalted Orb",3,1140,FlipSource.Example),
        new("Exalted Orb","Masterwork Rune",1140,6,FlipSource.Example),
        new("Masterwork Rune","Divine Orb",6,4,FlipSource.Example)
    ];

    internal FlipRate[] Quotes(IEnumerable<FlipRate> changes)
    {
        Dictionary<(string,string),FlipRate> map=[];
        var prices=Prices.DistinctBy(p=>p.Name).ToDictionary(p=>p.Name);
        var previous=Directions(PriorTrades??[]);
        foreach (var (pair,current) in Directions(Trades))
        {
            if (!previous.TryGetValue(pair,out var prior))
            {
                map[pair]=current with {Rejection="Only one hour of trades"};
                continue;
            }

            var now=(decimal)current.Get/current.Give;
            var before=(decimal)prior.Get/prior.Give;
            string? reason=current.Rejection ?? prior.Rejection;
            if (Math.Min(Math.Min(prior.Give,prior.Get),Math.Min(current.Give,current.Get))<2)
                reason="Only one unit traded";
            else if (FlipRate.Disagree(now,before)) reason="Unstable across hours";
            else if (Reference(current) is decimal reference &&
                (FlipRate.Disagree(now,reference) || FlipRate.Disagree(before,reference)))
                reason="Far from poe.ninja";

            // Choose the lower output separately in each direction. Simply
            // inverting the more conservative forward rate inflates the reverse.
            var lower=now<=before ? current : prior;
            map[pair]=lower with {
                Volume=Math.Min(current.Give,prior.Give),Rejection=reason,
                Worst=current.Worst is {} a && prior.Worst is {} b ? PairRatio.Lower(a,b) : null
            };
        }
        // A poe.ninja-only price is useful in the editor, but has no hour-by-hour
        // pair volumes to substantiate an automatic recommendation.
        foreach (var p in prices.Values)
        {
            if (p.Pair is not string pair || pair==p.Name || p.Units is <0.000000001m or >1000000000m ||
                map.ContainsKey((p.Name,pair))) continue;
            const long scale=1000000000;
            long units=(long)decimal.Round(scale*p.Units);
            map[(p.Name,pair)]=new(p.Name,pair,units,scale,FlipSource.Ninja);
            map[(pair,p.Name)]=new(pair,p.Name,scale,units,FlipSource.Ninja);
        }
        foreach(var r in changes) map[(r.From,r.To)]=r;
        return map.Values.Select(r=>r with {
            GoldPerUnit=r.GoldPerUnit ?? ExchangeItems.Fee(r.To),
            Reference=Reference(r)
        }).ToArray();

        decimal? Reference(FlipRate r) =>
            prices.TryGetValue(r.From,out var a) && prices.TryGetValue(r.To,out var b) &&
            a.Primary==b.Primary ? a.Value/b.Value : null;
    }

    private static Dictionary<(string,string),FlipRate> Directions(IEnumerable<PairVolume> pairs)
    {
        var rates=new Dictionary<(string,string),FlipRate>();
        foreach (var p in pairs)
        {
            if(p.UnitsA<=0 || p.UnitsB<=0 || p.A==p.B) continue;
            Add(p.A,p.B,p.UnitsA,p.UnitsB,p.Low,p.High);
            Add(p.B,p.A,p.UnitsB,p.UnitsA,p.Low?.Reverse,p.High?.Reverse);
        }
        return rates;

        void Add(string from,string to,long give,long get,PairRatio? low,PairRatio? high)
        {
            var key=(from,to);
            // Endpoints are paired quantities. Compare outputs per input in the
            // requested direction, including the average if it falls outside.
            PairRatio? worst=low is {} x && high is {} y ?
                PairRatio.Lower(new(give,get),PairRatio.Lower(x,y)) : null;
            if (!rates.TryAdd(key,new(from,to,give,get,FlipSource.Ggg,Worst:worst)))
                rates[key]=rates[key] with {Rejection="Ambiguous currency pair"};
        }
    }
}
