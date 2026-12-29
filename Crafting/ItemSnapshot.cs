using System.Globalization;
using System.Text.RegularExpressions;
using Poe2BuildSync.Services;

namespace Poe2BuildSync.Crafting;

internal sealed record CopiedModifier(int Section, int Line, string? Header, string? Side, string Source,
    string Text, string Raw);

internal sealed record InspectRoll(decimal Value,decimal Low,decimal High)
{
    internal bool Conflict => Value < Low || Value > High;
    internal decimal? Fraction(bool inverse)
    {
        if (Conflict || High==Low) return null;
        var fraction=(Value-Low)/(High-Low);
        return inverse ? 1-fraction : fraction;
    }

    internal static InspectRoll Create(decimal value,decimal start,decimal end) =>
        new(value,Math.Min(start,end),Math.Max(start,end));

    internal static IEnumerable<InspectRoll> Read(string line)
    {
        foreach (Match m in PriceItem.RollRange.Matches(line))
        {
            decimal Number(string name) => decimal.Parse(m.Groups[name].Value,CultureInfo.InvariantCulture);
            decimal value=Number("value"), low=Number("low"), high=Number("high");
            // Some copies put the sign outside both positive magnitudes.
            if (value<0 && low>=0 && high>=0) { low=-low; high=-high; }
            yield return Create(value,low,high);
        }
    }
}

internal sealed record InspectAffix(string Source,string? Side,int? Tier,string? Header,string Text,InspectRoll[] Rolls)
{
    internal InspectFamily? Catalog { get; init; }
    private static readonly Regex Number=new(@"[+-]?\d+(?:\.\d+)?");
    internal string Family => $"{Source}|{Side}|{Number.Replace(Text,"#")}";
    internal string Signature => $"{Family}|{Tier}|{Text}|{string.Join(";",Rolls.Select(r=>r.ToString()))}";
    internal string Section => Source switch
    {
        "Implicit" or "Enchant" => "Implicits",
        "Rune" or "Socketed" => "Augments",
        _ => "Modifiers"
    };

    internal static InspectAffix From(IEnumerable<CopiedModifier> group)
    {
        var row=group.First();
        var tier=Regex.Match(row.Header ?? "",@"\(Tier:\s*(\d+)\)");
        return new(row.Source,row.Side,
            int.TryParse(tier.Groups[1].Value,out int t) && t>0 ? t : null,row.Header,
            string.Join("\n",group.Select(r=>r.Text)),group.SelectMany(r=>InspectRoll.Read(r.Raw)).ToArray());
    }
}

internal sealed record ItemSnapshot(string Raw,string ItemClass,string Rarity,PriceItem Item,int? Level,
    string[] Stats,InspectAffix[] Affixes)
{
    internal string Name => Item.Name;
    internal string? Base => Item.BaseType;
    private static readonly Regex DamageRange=new(@"^(\d+(?:\.\d+)?)\s*[-–]\s*(\d+(?:\.\d+)?)$");
    internal CraftPotential? Potential { get; init; }
    // Magic names can include modifier names. Never persist one as a base identifier.
    internal string? PriorityBase { get; init; }

    internal static ItemSnapshot? Parse(string? raw,Func<BootCatalog?>? activeBoots=null)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length>32768 || ItemAnalysis.ParseItem(raw) is not {} item ||
            string.IsNullOrWhiteSpace(item.Class) || item.Lines.Count==0) return null;
        try
        {
            var rows=new List<CopiedModifier>();
            if (PriceItem.Parse(raw,rows) is not {} price) return null;
            var rarity=raw.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)[1][8..];
            decimal? Property(string name) =>
                (price.Filters.FirstOrDefault(f=>f.Field==name)?.Value as PriceRange)?.Min;
            int? level=Property("ilvl") is decimal ilvl ? (int)ilvl : null;
            var stats=price.Defences().Select(d=>$"{d.Name}  {d.Current}").ToList();
            foreach (var (field,title,unit) in new (string,string,string)[]
                {("quality","Quality","%"),("ward","Runic Ward",""),("spirit","Spirit",""),
                 ("block","Block","%"),("crit","Crit","%"),("aps","Attacks/s",""),("total_augment_sockets","Sockets","")})
                if (Property(field) is >0 and {} n) stats.Add($"{title}  {n}{unit}");
            if (Property("aps") is >0 and {} speed)
                stats.AddRange(Damage(item.Lines,speed).Select(d=>$"{d.Key} DPS  {d.Value:0.##}"));
            stats.AddRange(price.GrantedSkills);
            // Without advanced headers, even identical adjacent text cannot prove a hybrid.
            var affixes=rows.GroupBy(r=>(r.Section,Line:r.Header==null ? r.Line : -1,r.Source))
                .Select(g=>InspectAffix.From(g)).ToArray();
            var snapshot=new ItemSnapshot(raw,item.Class,rarity,price,level,stats.ToArray(),affixes)
            {
                PriorityBase=price.Magic ? null : price.BaseType
            };
            if (rarity is not ("Rare" or "Magic") || price.BaseType==null || level is not (>0 and <=100)) return snapshot;
            var armour=InspectFamily.Resolve(affixes,item.Class,price.BaseType,price.Magic,level.Value,activeBoots);
            string? baseName=armour?.Base.Name ?? snapshot.PriorityBase;
            if (price.Magic && item.Class is "Tablet" or "Tablets" or "Precursor Tablets" &&
                TabletCatalog.Current.Bases.Any(b=>b.Name==price.BaseType)) baseName=price.BaseType;
            if (price.Magic && item.Class is "Jewel" or "Jewels" &&
                new[]{"Sapphire","Emerald","Ruby"}.Where(b=>$" {item.Name} ".Contains($" {b} ")).ToArray() is [var jewel])
                baseName=jewel;
            return snapshot with { PriorityBase=baseName,Potential=CraftPotential.Evaluate(snapshot,armour) };
        }
        catch (Exception ex) when (ex is OverflowException or FormatException or InvalidDataException)
        {
            return null;
        }
    }

    private static Dictionary<string,decimal> Damage(IEnumerable<string> lines,decimal speed)
    {
        var totals=new Dictionary<string,decimal>();
        foreach (var line in lines.TakeWhile(l=>!l.StartsWith("Item Level:")))
        {
            var parts=line.Split(" Damage:",2);
            if (parts.Length!=2 || parts[0] is not ("Physical" or "Chaos" or "Elemental" or "Fire" or "Cold" or "Lightning")) continue;
            var ranges=parts[1].Replace("(augmented)","").Split(',',StringSplitOptions.TrimEntries);
            decimal average=0;
            foreach (var range in ranges)
            {
                var m=DamageRange.Match(range);
                if (!m.Success) { average=0; break; }
                var min=decimal.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                var max=decimal.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
                if (min>max) { average=0; break; }
                average+=(min+max)/2;
            }
            if (average>0) totals[parts[0]]=average*speed;
        }
        if (!totals.ContainsKey("Elemental"))
        {
            decimal elements=0;
            foreach (var key in new[]{"Fire","Cold","Lightning"})
                if (totals.Remove(key,out var value)) elements+=value;
            if (elements>0) totals["Elemental"]=elements;
        }
        return totals;
    }

    internal bool CanCompare(ItemSnapshot other) => ItemClass==other.ItemClass && Base!=null &&
        Base==other.Base && Level==other.Level && Item.UniqueName==other.Item.UniqueName;

    internal static string[] Changes(ItemSnapshot before,ItemSnapshot after)
    {
        var lost=before.Affixes.ToList();
        var gained=after.Affixes.ToList();
        foreach (var current in after.Affixes)
        {
            int index=lost.FindIndex(a=>a.Signature==current.Signature);
            if (index<0) continue;
            lost.RemoveAt(index);
            gained.Remove(current);
        }
        var changes=new List<string>();
        static string Detail(InspectAffix a) => (a.Tier is {} t ? $"T{t}  " : "")+a.Text;
        foreach (var old in lost)
        {
            var next=gained.Where(a=>a.Family==old.Family).ToArray();
            if (next.Length==1 && lost.Count(a=>a.Family==old.Family)==1)
            {
                changes.Add($"{Detail(old)}  →  {Detail(next[0])}");
                gained.Remove(next[0]);
            }
            else changes.Add("−  "+Detail(old));
        }
        changes.AddRange(gained.Select(a=>"+  "+Detail(a)));
        return changes.Count==0 ? ["No modifier changes."] : changes.ToArray();
    }
}

internal sealed class InspectSession(Func<BootCatalog?>? activeBoots=null)
{
    internal InspectPriorities Priorities { get; }=new();
    internal ItemSnapshot? Current { get; private set; }
    internal ItemSnapshot? Pending { get; private set; }
    internal bool Pinned { get; private set; }
    internal long Revision { get; private set; }
    internal string? Notice { get; private set; }
    internal string[] Changes { get; private set; }=[];
    internal event Action? Changed;

    private void Publish()
    {
        Revision++;
        Changed?.Invoke();
    }

    internal bool CompleteCopy(long revision,string? raw)
    {
        if (revision!=Revision) return false;
        Read(raw);
        return true;
    }

    internal void Read(string? raw)
    {
        Pending=null;
        Notice=null;
        Changes=[];
        if (ItemSnapshot.Parse(raw,activeBoots) is not {} next)
            Notice=Current==null ? "No item detected. Copy one English item and try again." :
                "Could not read the new item. Showing the previous inspection.";
        else if (!Pinned || Current==null) Current=next;
        else if (Current.Raw==next.Raw) Notice="No changes in the copied item.";
        else Pending=next;
        Publish();
    }

    internal void Accept(bool compare)
    {
        if (Pending is not {} next || Current is not {} previous || compare && !previous.CanCompare(next)) return;
        Changes=compare ? ItemSnapshot.Changes(previous,next) : [];
        Pending=null;
        Current=next;
        Publish();
    }

    internal void Keep()
    {
        Pending=null;
        Notice=null;
        Publish();
    }

    internal void TogglePin()
    {
        if (Current==null || Pending!=null) return;
        Pinned=!Pinned;
        if (!Pinned) Changes=[];
        Publish();
    }

    internal void Clear()
    {
        Current=Pending=null;
        Pinned=false;
        Changes=[];
        Notice=null;
        Publish();
    }
}
