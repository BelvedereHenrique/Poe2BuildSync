using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Loot;

internal sealed record Correction(string Layout,string Kind,string Input,string Replacement,DateTimeOffset Created,
    bool Enabled=true,int Version=1);
internal sealed record Reading(string Raw,int Y,int Height,byte[]? Crop=null,bool Uncertain=false);
internal sealed record Reward(Reading Source,string Token,string Label,int? Count,string? Name,bool Changed=false)
{
    internal decimal? Total(PriceBook book)=>Count*book.Price(Name);
    internal string? Problem(PriceBook prices)=>Name==null ? "Check item" : Count==null ? "Check quantity" :
        prices.Price(Name)==null ? "No exchange price" : null;
}

internal static partial class Rewards
{
    internal static string Clean(string text)=>Regex.Replace(text.Normalize().Replace('’','\'').Replace('×','x')
        .Trim().ToLowerInvariant(),@"\s+"," ");
    private static readonly Dictionary<string,string[]> Index=LootPack.Data.Market.Values.GroupBy(Clean)
        .ToDictionary(g=>g.Key,g=>g.ToArray());
    internal static string? Known(string input)
    {
        var key=Clean(input);
        if (Index.TryGetValue(key,out var options) && options is [var name]) return name;
        // A level belongs to the item identity. Never strip it to price a family.
        var leveled=Regex.Match(key,@"^(uncut (?:skill|spirit|support) gem|thaumaturgic flux)\s*\(?(?:level|lvl|tier)?\s*(\d{1,2})\)?$");
        if (leveled.Success && Index.TryGetValue($"{leveled.Groups[1].Value} (level {leveled.Groups[2].Value})",out var levels)
            && levels.Length==1) return levels[0];
        if (key.EndsWith(" ore") && Index.TryGetValue(key[..^4],out var ores) && ores.Length==1) return ores[0];
        return null;
    }
    internal static int? Quantity(string token)=>int.TryParse(token,NumberStyles.None,CultureInfo.InvariantCulture,
        out var count) && count is >0 and <=1000000 ? count : null;

    internal static Reward Parse(Reading row,string layout,IEnumerable<Correction> rules)
    {
        var text=Clean(row.Raw);
        var match=Regex.Match(text,@"^([a-z0-9?]{1,7}\s*x)\s*(.+)$");
        string token=match.Success ? match.Groups[1].Value : "";
        string label=match.Success ? match.Groups[2].Value : text;
        string? Replace(string kind,string input)
        {
            if (input.Length==0) return null;
            var replacements=rules.Where(r=>r.Enabled && r.Version==1 && r.Layout==layout && r.Kind==kind &&
                r.Input==input).Select(r=>r.Replacement).Distinct().Take(2).ToArray();
            return replacements.Length==1 ? replacements[0] : null;
        }
        var selected=Replace("item",label);
        var count=Replace("count",token);
        var id=selected==null ? Known(label) : LootPack.Data.Market.GetValueOrDefault(selected);
        // The narrow printed 1 in the leading stack often reads as I. Only on
        // OCR rows, before a known item, and never inside a larger number.
        var n=count!=null ? Quantity(count) : token=="" || row.Uncertain ? null :
            token=="ix" && row.Crop!=null && id!=null ? 1 : Quantity(token[..^1].Trim());
        return new(row,token,label,n,id,count!=null || selected!=null);
    }

    internal static string? ItemId(string name)=>LootPack.Data.Market.FirstOrDefault(k=>k.Value==name).Key;
    internal static string[] Suggestions(string label)
    {
        var words=Clean(label).Split(' ',StringSplitOptions.RemoveEmptyEntries);
        return LootPack.Names.OrderByDescending(n=>words.Count(w=>n.Contains(w,StringComparison.OrdinalIgnoreCase)))
            .ThenBy(n=>Math.Abs(n.Length-label.Length)).Take(5).ToArray();
    }
    internal static decimal? Best(Reward[] rows,PriceBook prices)=>!prices.Fresh ? null : rows.Max(r=>r.Total(prices));
    internal static List<Correction> Replace(List<Correction> rules,string layout,Reward source,Reward corrected)
    {
        var result=rules.ToList();
        void Save(string kind,string input,string? value)
        {
            if (input=="" || value==null) return;
            result.RemoveAll(r=>r.Layout==layout && r.Kind==kind && r.Input==input);
            result.Add(new(layout,kind,input,value,DateTimeOffset.UtcNow));
        }
        if (corrected.Name!=null && corrected.Name!=source.Name) Save("item",source.Label,ItemId(corrected.Name));
        if (corrected.Count!=source.Count) Save("count",source.Token,corrected.Count?.ToString(CultureInfo.InvariantCulture));
        return result;
    }
}
