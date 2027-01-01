using System.Drawing;
using System.Text.RegularExpressions;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;

namespace Poe2BuildSync.Loot;

// Keep the original layout keys for saved alignments. Several layouts are
// pages of one stash tab, and Gems has no fixed item positions.
internal static class StashTabs
{
    internal static readonly string[] Names = ["Currency","Fragments","Gems","Essence","Delirium",
        "Augments","Ritual","Expedition","Breach","Abyss"];
    internal static readonly string[] Augments = ["Runes I","Runes II","Soul Cores","Idols"];
    internal static string Name(string key) => Augments.Contains(key) ? "Augments" : key=="Essences" ? "Essence" : key;
    internal static string Key(string tab,string page) => tab switch
    {
        "Augments" => Augments.Contains(page) ? page : Augments[0],
        "Essence" => "Essences",
        _ => tab
    };
}

internal sealed record StashGem(string Type,string Basis,string? ExchangeName,PriceFilter[] Filters)
{
    private static readonly Regex Uncut = new(@"^Uncut (Skill|Spirit|Support) Gem(?: \(Level (\d{1,2})\))?$");
    private static readonly HashSet<string> Known=new(LootPack.Names);
    internal static string? GemName(string family,int level)
    {
        var name=$"Uncut {family} Gem (Level {level})";
        return Known.Contains(name)?name:null;
    }

    internal static StashGem? Parse(string? raw)
    {
        if (raw is not {Length: > 0 and <= 32768} ||
            ItemAnalysis.ParseItem(raw) is not {BaseType: {Length: > 0 and <= 180} type} item ||
            item.Name!=type || type.StartsWith("--")) return null;

        int? Number(string label)
        {
            var line=item.Lines.FirstOrDefault(l=>l.StartsWith(label+":",StringComparison.Ordinal));
            return line!=null && int.TryParse(Regex.Match(line,@"\d+").Value,out int n) ? n : null;
        }
        var level=Number("Level") ?? Number("Gem Level");
        var uncut=Uncut.Match(type);
        if(uncut.Success)
        {
            if(uncut.Groups[2].Success)
            {
                int inName=int.Parse(uncut.Groups[2].Value);
                if(level!=null && level!=inName) return null;
                level=inName;
            }
            if(level is null || GemName(uncut.Groups[1].Value,level.Value) is not {} name) return null;
            return new(name,"",name,[]);
        }

        if(type.StartsWith("Uncut ") ||
           !(item.Class.EndsWith(" Gems",StringComparison.Ordinal) || item.Class is "Gems" or "Gem" ||
             item.Class.EndsWith(" Gem",StringComparison.Ordinal))) return null;
        bool support=item.Class.Contains("Support",StringComparison.Ordinal);
        // Never silently search a levelled skill across every level.
        if(level is <=0 || level==null && !support) return null;
        List<string> basis=[];
        List<PriceFilter> filters=[new(type,"identity","type",type)];
        if(level!=null)
        {
            filters.Add(PriceItem.Numeric("Level","misc_filters","gem_level",new(level,level)));
            basis.Add($"Level {level}");
        }
        if(Number("Quality") is int quality && quality>0)
        {
            filters.Add(PriceItem.Numeric("Quality","type_filters","quality",new(quality)));
            basis.Add($"{quality}%+ quality");
        }
        if((Number("Support Gem Sockets") ?? Number("Gem Sockets")) is int sockets && sockets>0)
        {
            filters.Add(PriceItem.Numeric("Sockets","misc_filters","gem_sockets",new(sockets,sockets)));
            basis.Add($"{sockets} sockets");
        }
        bool corrupted=item.Lines.Contains("Corrupted") || item.Lines.Contains("Twice Corrupted");
        filters.Add(new("Corrupted","misc_filters","corrupted",new PriceOption(corrupted?"true":"false")));
        if(corrupted) basis.Add("corrupted");
        string? exchange=support && basis.Count==0 && Known.Contains(type) ? type : null;
        return new(type,string.Join(" · ",basis),exchange,filters.ToArray());
    }
}

// One point per user-initiated check. Gem positions only apply to the current
// view, so checks are discarded on tab changes and on closing the overlay.
internal sealed record StashQuote(StashGem Gem,Point? Anchor,MarketCheck? Trade)
{
    internal (decimal? Price,string Detail) Value(PriceBook book)
    {
        if(Trade==null) return (book.Price(Gem.ExchangeName),"Exchange");
        if(Trade.League!=book.League) return (null,"League changed");
        var amounts=Trade.Listings.Where(l=>l.Quantity==1 && l.Amount>0 && (l.BaseType==Gem.Type || l.Base==Gem.Type))
            .Select(l=>l.Amount*Quote.Rate(book.Fresh?book.Snapshot:null,book.League,l.CurrencyName,book.Unit))
            .Where(a=>a>0).ToArray();
        if(amounts.Length==0)
            return (null,Trade.Total==0?"No matches":"No comparable single-gem price");
        return (amounts.Min(),$"Lowest of {amounts.Length} · {Trade.Checked.ToLocalTime():HH:mm}");
    }

    internal static bool InStash(Point p,int height) => p.X>=0 && p.X<height*0.616 && p.Y>=height*.10 && p.Y<height*.80;
    internal static bool SameSpot(Point p,Point q,int height) =>
        Math.Abs(p.X-q.X)<height*.025 && Math.Abs(p.Y-q.Y)<height*.025;
}
