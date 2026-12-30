using Poe2BuildSync.Crafting;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Trading;

internal sealed record Ask(decimal Amount,string Unit,int Lot=1,bool Negotiable=false)
{
    internal static readonly Dictionary<string,string> Units=new()
    {
        ["Ex"]="Exalted Orb",["Div"]="Divine Orb",["Chaos"]="Chaos Orb",["Regal"]="Regal Orb",
        ["Vaal"]="Vaal Orb",["Alch"]="Orb of Alchemy",["Annul"]="Orb of Annulment"
    };
    internal static bool Number(string s,out decimal value) =>
        decimal.TryParse(s.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) &&
        value is >0 and <=1000000000 && decimal.Round(value,6)==value;
    internal bool Valid => Units.ContainsKey(Unit) && Lot is >0 and <=1000000 && Amount is >0 and <=1000000000 &&
        decimal.Round(Amount,6)==Amount && (Lot==1 || decimal.Truncate(Amount)==Amount);
    internal string AmountText => Amount.ToString(CultureInfo.InvariantCulture);
    internal string Label => $"{AmountText} {Unit}"+(Lot==1 ? "" : $" / {Lot}")+(Negotiable ? "  ·  negotiable" : "");

    internal static Ask? ParseNote(string line)
    {
        var m=Regex.Match(line,@"^(?:Note:\s*)?~(price|b/o)\s+(\d{1,10}(?:\.\d{1,6})?)(?:/(\d{1,7}))?\s+([a-z]+)$",RegexOptions.IgnoreCase);
        if (!m.Success || !Number(m.Groups[2].Value,out var price)) return null;
        var unit=m.Groups[4].Value.ToLowerInvariant() switch
        {
            "exalted" or "ex"=>"Ex","divine" or "div"=>"Div","chaos"=>"Chaos","vaal"=>"Vaal",
            "regal"=>"Regal","alch" or "alchemy"=>"Alch","annul"=>"Annul",_=>""
        };
        var ask=new Ask(price,unit,m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 1,
            m.Groups[1].Value.Equals("b/o",StringComparison.OrdinalIgnoreCase));
        return ask.Valid ? ask : null;
    }
}

internal sealed record MerchantItem(string Name,string Base,string Fingerprint,Ask? Price)
{
    internal static MerchantItem? Parse(string raw)
    {
        if (raw.Length>32768) return null;
        var lines=raw.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        bool Note(string s)=>s.StartsWith("Note:",StringComparison.OrdinalIgnoreCase) || s.StartsWith('~');
        var notes=lines.Where(Note).ToArray();
        if (ItemSnapshot.Parse(string.Join("\n",lines.Where(s=>!Note(s)))) is not {} item) return null;
        var evidence=new List<string?>{item.ItemClass,item.Name,item.Base,item.Rarity,item.Level?.ToString()};
        evidence.AddRange(item.Item.States.Order(StringComparer.Ordinal));
        evidence.AddRange(lines.Where(l=>l.StartsWith("Sockets:") || l.StartsWith("Quality:")).Order(StringComparer.Ordinal));
        evidence.AddRange(item.Affixes.SelectMany(a=>a.Text.Split('\n').Select(t=>a.Source+" "+t)).Order(StringComparer.Ordinal));
        var canonical=string.Join("\n",evidence.Select(s=>Regex.Replace(s ?? "",@"\s+"," ").Trim()));
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        return new(item.Name,item.Base==item.Name ? "" : item.Base ?? "",key,notes is [var note] ? Ask.ParseNote(note) : null);
    }
}

internal sealed record RateQuote(string From,string To,decimal Rate,string Evidence,int Legs,long? Hour)
{
    internal bool Current => Hour==null || Hour==ExchangeHour.LastHour;
    internal static RateQuote? For(ExchangeHour? snapshot,string league,string from,string to)
    {
        if (snapshot?.Current!=true || !snapshot.Markets.TryGetValue(league,out var pairs) ||
            from==to || !Ask.Units.TryGetValue(from,out var a) || !Ask.Units.TryGetValue(to,out var b)) return null;
        (decimal Rate,string Volumes)? Read(string first,string second)
        {
            var matches=pairs.Where(p=>p.A==first && p.B==second || p.A==second && p.B==first).Take(2).ToArray();
            if (matches is not [var p] || Math.Min(p.UnitsA,p.UnitsB)<2) return null;
            var (x,y)=p.A==first ? (p.UnitsA,p.UnitsB) : (p.UnitsB,p.UnitsA);
            return ((decimal)y/x,$"{x} {first} → {y} {second}");
        }
        string source=$"Exchange · {snapshot.Stamp} · {league}";
        if (Read(a,b) is {} direct) return new(from,to,direct.Rate,$"{source}\n{direct.Volumes}",1,snapshot.Hour);
        if (pairs.Any(p=>p.A==a && p.B==b || p.A==b && p.B==a)) return null;
        foreach (var via in ExchangeHour.Units.Where(u=>u!=a && u!=b))
            if (Read(a,via) is {} left && Read(via,b) is {} right && left.Rate<=1000000000 && right.Rate<=1000000000)
                return new(from,to,left.Rate*right.Rate,$"{source} via {via}\n{left.Volumes} · {right.Volumes}",2,snapshot.Hour);
        return null;
    }
}

internal sealed record Suggestion(Ask Price,decimal Equivalent,decimal Cut,int Target,RateQuote? Quote)
{
    internal bool Distorted=>Math.Abs(Cut-Target)>5;
    internal static Suggestion[] Ladder(Ask current,int first,decimal floor,RateQuote? quote=null)
    {
        if (!current.Valid || first is <5 or >50 || floor<0) return [];
        var rates=new List<RateQuote?> { null };
        if (quote is { Current:true,Rate:>=0.000000001m and <=1000000000m } && quote.From==current.Unit &&
            quote.To!=current.Unit && Ask.Units.ContainsKey(quote.To)) rates.Add(quote);
        var seen=new HashSet<Ask>();
        var options=new List<Suggestion>();
        for (int target=first;target<=50;target+=5)
        {
            foreach (var path in rates)
            {
                decimal ratio=path?.Rate ?? 1m;
                decimal original=current.Amount*ratio;
                var nearest=decimal.Round(original*(100-target)/100,0,MidpointRounding.AwayFromZero);
                var minimum=Math.Max(1,decimal.Ceiling(floor*ratio));
                var maximum=Math.Min(1000000000,decimal.Ceiling(original)-1);
                if (minimum>maximum) continue;
                var amount=Math.Clamp(nearest,minimum,maximum);
                var equivalent=amount/ratio;
                var price=current with {Amount=amount,Unit=path?.To ?? current.Unit};
                if (equivalent>=current.Amount || equivalent<floor || !seen.Add(price)) continue;
                options.Add(new(price,equivalent,100*(current.Amount-equivalent)/current.Amount,target,path));
            }
        }
        // Compare actual reductions against the user's first cut. Later targets can
        // round more cleanly but still be much larger discounts than requested.
        return options.OrderBy(o=>Math.Abs(o.Cut-first)).ThenBy(o=>o.Cut).ThenBy(o=>o.Quote?.Legs ?? 0).ToArray();
    }
}
