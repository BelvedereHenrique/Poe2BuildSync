using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

// A family can have multiple tiers, but rolling any tier blocks every family
// sharing one of its groups. Non-targetable hybrids still contribute their full weight.
internal sealed record SaleTier(int Level, int Weight, int? Low, int? High, int? Rank=null)
{
    internal string? Ranges { get; init; }
    internal string? Interval => Low is int low && High is int high ?
        (low==high ? low.ToString(CultureInfo.InvariantCulture) : $"{low}–{high}") : null;
}
internal sealed record SaleFamily(string Id, string Text, bool Prefix, string[] Groups, SaleTier[] Tiers)
{
    internal string Side => Prefix ? "Prefix" : "Suffix";
    public override string ToString() => $"{(Prefix ? "P" : "S")}   {Text}";
}

internal sealed record SaleGrant(string Currency, string Family, int Level);
internal sealed record SalePool(string Base, string Rarity, int Prefixes, int Suffixes, int Limit,
    SaleFamily[] Families, SaleGrant[] Grants)
{
    internal SaleFamily[] Targets => Families.Where(f =>
        f.Text.Count(c=>c=='#') == 1 && f.Tiers.All(t => t.Low > 0) &&
        !f.Text.Contains("reduced",StringComparison.OrdinalIgnoreCase) &&
        !f.Text.Contains("less ",StringComparison.OrdinalIgnoreCase))
        .OrderBy(f=>(f.Prefix ? Prefixes : Suffixes)>=Limit)
        .ThenBy(f=>f.Text switch { "+# to maximum Life" => 0, "+# to maximum Energy Shield" => 1,
            "#% increased Movement Speed" => 2, _ => 3 }).ThenBy(f=>f.Text).ToArray();
}

internal sealed record SaleBase(string Name, SalePool? Pool, string Note)
{
    internal ForgeRules? Sandbox { get; init; }
}

internal static class ProfitCatalog
{
    private static string Shape(string s) => Regex.Replace(
        Regex.Replace(s, @"[+]?(?:#|\d+(?:\.\d+)?)", "#"), @"[\s,]+"," ").Trim().ToLowerInvariant();

    private static string Field(JsonElement element,string name) => element.GetProperty(name).GetString()!;
    private static int Number(JsonElement element,string name) =>
        int.Parse(Field(element,name),CultureInfo.InvariantCulture);

    internal static SaleBase Read(ItemSnapshot item,string data)
    {
        var offset=data.IndexOf('{');
        if (offset<0) throw new InvalidDataException("Unrecognised modifier data.");
        using var document=JsonDocument.Parse(data[offset..].TrimEnd().TrimEnd(';'));
        var root=document.RootElement;
        JsonElement.ArrayEnumerator Rows(string name) => root.GetProperty(name).GetProperty("seq").EnumerateArray();
        var name=item.PriorityBase ?? item.Base ?? item.Name;
        var candidates=Rows("bitems").Where(x=>Field(x,"is_legacy")=="0" &&
            (item.Item.Magic && item.PriorityBase==null
                ? (" "+item.Name+" ").Contains(" "+Field(x,"name_bitem")+" ",StringComparison.OrdinalIgnoreCase)
                : Field(x,"name_bitem").Equals(name,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(x=>Field(x,"name_bitem").Length).ToArray();
        if (candidates.Length==0 || candidates.Length>1 &&
            Field(candidates[0],"name_bitem").Length==Field(candidates[1],"name_bitem").Length)
            return new(item.PriorityBase ?? "",null,"No single base matches the modifier data.");
        var basis=candidates[0];
        name=Field(basis,"name_bitem");
        SaleBase Unavailable(string reason) => new(name,null,reason);
        var id=Field(basis,"id_base");
        var type=Rows("bases").Single(b=>Field(b,"id_base")==id);
        var group=Rows("bgroups").Single(g=>Field(g,"id_bgroup")==Field(type,"id_bgroup"));
        if (item.Rarity is not ("Rare" or "Magic" or "Normal") || Field(group,"is_rare")!="1" ||
            Field(group,"is_craftable")!="1" || Number(group,"max_affix")!=6)
            return Unavailable("This rarity or item class has no supported rare upgrade model.");
        if (item.Level is not (>0 and <=100) || item.Level<Number(basis,"drop_level"))
            return Unavailable("Check the item level against the base requirement.");
        // The trade filter has a single source. A copied modifier can be both
        // crafted and fractured, and must keep its lock in the sandbox.
        static bool Fractured(InspectAffix a) => a.Source=="Fractured" ||
            a.Header?.StartsWith("{ Crafted Fractured ",StringComparison.Ordinal)==true;
        static bool Crafted(InspectAffix a) => a.Source=="Crafted" ||
            a.Header?.StartsWith("{ Fractured Crafted ",StringComparison.Ordinal)==true;
        bool UnsupportedState(PriceFilter filter)
        {
            if (filter.Group!="misc_filters" || filter.Value is not PriceOption p) return false;
            if (filter.Field=="identified") return p.Option=="false";
            if (p.Option!="true") return false;
            return filter.Field switch
            {
                "fractured_item"=>!item.Affixes.Any(Fractured),
                "desecrated"=>!item.Affixes.Any(a=>a.Source=="Desecrated"),
                _=>true
            };
        }
        if (item.Item.Filters.FirstOrDefault(UnsupportedState) is {} state)
            return Unavailable($"Sandbox unavailable for this item. {state.Label}");
        if (item.Item.Unsearchable.FirstOrDefault() is {} unknown)
            return Unavailable($"Unsupported {unknown.Source.ToLowerInvariant()} modifier · {unknown.Text}");
        if (item.Raw.Contains("Unrevealed",StringComparison.Ordinal))
            return Unavailable("Reveal the hidden modifier and inspect the item again.");

        var pool=new List<SaleFamily>();
        var abyss=new List<SaleFamily>();
        var enchants=new List<SaleFamily>();
        var byMod=root.GetProperty("tiers");
        foreach (var m in Rows("modifiers"))
        {
            var key=Field(m,"id_modifier");
            var destination=(Field(m,"id_mgroup"),Field(m,"affix")) switch
            {
                ("1","prefix" or "suffix")=>pool,
                ("10","prefix" or "suffix")=>abyss,
                ("1","corrupted")=>enchants,
                _=>null
            };
            if (destination==null || !byMod.TryGetProperty(key,out var perBase) || perBase.ValueKind!=JsonValueKind.Object ||
                !perBase.TryGetProperty(id,out var tiers)) continue;
            // The catalogue is ordered weakest to strongest. Rank before filtering:
            // an item one level short of T1 still rolls T2 as its best tier.
            int count=tiers.GetArrayLength();
            var rows=tiers.EnumerateArray().Select((t,i)=>(Tier:t,Rank:count-i))
                .Where(x=>destination==abyss || Number(x.Tier,"ilvl")<=item.Level)
                .Select(x=>ReadTier(x.Tier) with {Rank=x.Rank}).ToArray();
            if (rows.Length==0) continue;
            var groups=JsonSerializer.Deserialize<string[]>(Field(m,"modgroups"));
            if (groups is not {Length:>0} || rows.Any(t=>t.Weight<=0))
            {
                if (destination!=pool) continue;
                return Unavailable("A modifier lacks a group or weight. Odds would be incomplete.");
            }
            destination.Add(new(key,Field(m,"name_modifier"),Field(m,"affix")=="prefix",groups,rows));
        }

        int prefixes=0,suffixes=0;
        var initial=new List<ForgeMod>();
        var existing=new HashSet<string>();
        foreach (var a in item.Affixes.Where(a=>a.Section=="Modifiers"))
        {
            if (a.Source is not ("Explicit" or "Fractured" or "Desecrated" or "Crafted"))
                return Unavailable($"Unsupported {a.Source.ToLowerInvariant()} modifier · {a.Text}");
            if (a.Side==null)
                return Unavailable($"Missing prefix or suffix details for {a.Text}. Copy with Ctrl+Alt+C and paste again.");
            var source=a.Source=="Desecrated" ? pool.Concat(abyss) : pool;
            var matches=source.Where(f=>f.Side==a.Side && Shape(f.Text)==Shape(a.Text)).ToArray();
            if (matches is not [var matched] || matched.Groups.Any(existing.Contains))
                return Unavailable($"Cannot match this {a.Source.ToLowerInvariant()} {a.Side.ToLowerInvariant()} to a single available group · {a.Text}");
            existing.UnionWith(matched.Groups);
            initial.Add(new(matched.Id,matched.Prefix,a.Text,null,a.Tier)
                {Crafted=Crafted(a),Fractured=Fractured(a),Desecrated=a.Source=="Desecrated"});
            if (matched.Prefix) prefixes++; else suffixes++;
        }
        if (initial.Count(x=>x.Crafted)>1)
            return Unavailable("The copy contains more than one crafted modifier.");
        bool special=initial.Any(x=>x.Fractured || x.Desecrated);
        if (special && (item.Rarity!="Rare" || initial.Count(x=>x.Desecrated)>1) ||
            item.Rarity=="Normal" && prefixes+suffixes!=0 ||
            item.Rarity=="Magic" && (prefixes>1 || suffixes>1 || prefixes+suffixes==0) ||
            item.Rarity=="Rare" && (prefixes>3 || suffixes>3 || prefixes+suffixes==0))
            return Unavailable("The copied modifiers do not match this rarity.");
        var natural=pool.ToArray();
        pool.RemoveAll(f=>f.Groups.Any(existing.Contains));
        var grants=new List<SaleGrant>();
        if (item.Rarity!="Rare" && !initial.Any(x=>x.Crafted) && Field(group,"is_ess")=="1")
        {
            // Exceptional essences can replace an existing rare affix. Only the
            // three graded magic-to-rare families share the Regal transition.
            var graded=Rows("essences").Select(x=>Field(x,"name_essence"))
                .Where(x=>x.StartsWith("Greater Essence of ",StringComparison.Ordinal))
                .Select(x=>x["Greater ".Length..]).ToHashSet();
            foreach (var e in Rows("essences"))
            {
                var currency=Field(e,"name_essence");
                if (!graded.Contains(Regex.Replace(currency,@"^(Lesser |Greater )","")) ||
                    e.GetProperty("tiers").GetString() is not {} encoded) continue;
                using var map=JsonDocument.Parse(encoded);
                if (map.RootElement.ValueKind!=JsonValueKind.Object || !map.RootElement.TryGetProperty(id,out var tiers) ||
                    tiers.GetArrayLength()!=1 || tiers[0].GetArrayLength()!=1) continue;
                var grant=tiers[0][0];
                var family=pool.SingleOrDefault(f=>f.Id==Field(grant,"mod"));
                int level=Number(grant,"ilvl");
                if (family!=null && family.Tiers.Count(t=>t.Level==level)==1)
                    grants.Add(new(currency,family.Id,level));
            }
        }
        var equipment=ForgeEquipment.For(Field(type,"id_bgroup"),Field(type,"name_base"),
            type.TryGetProperty("is_martial",out var martial) && martial.GetString()=="1",item.Level.Value,
            abyss.ToArray(),enchants.ToArray());
        var rules=new ForgeRules(new(item.Rarity,initial.ToArray()),natural,grants.ToArray(),equipment);
        if (pool.Count==0)
            return Unavailable("No room for an addition. Try a removal or replacement in the sandbox.") with {Sandbox=rules};
        return new(name,new(name,item.Rarity,prefixes,suffixes,3,pool.ToArray(),grants.ToArray()),""){Sandbox=rules};
    }

    private static SaleTier ReadTier(JsonElement row)
    {
        int level=Number(row,"ilvl"), weight=Number(row,"weighting");
        using var json=JsonDocument.Parse(Field(row,"nvalues"));
        var rolls=json.RootElement;
        if (rolls.ValueKind==JsonValueKind.Array && rolls.GetArrayLength()==1)
        {
            var v=rolls[0];
            if (v.ValueKind==JsonValueKind.Number && v.TryGetInt32(out int n)) return new(level,weight,n,n);
            if (v.ValueKind==JsonValueKind.Array && v.GetArrayLength()==2 &&
                v[0].TryGetInt32(out int a) && v[1].TryGetInt32(out int b) && a<=b)
                return new(level,weight,a,b);
        }
        return new(level,weight,null,null){Ranges=rolls.GetRawText()};
    }
}
