using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record UniqueDrop(string Name,string Base,string Source)
{
    internal string Label => Source.StartsWith('T') ? $"Drop tier {Source}" : Source=="vaal" ? "Vaal" : Source;
    internal string Description => Source switch
    {
        "Boss"=>"Boss-specific drop",
        "Global"=>"General drop pool",
        "Pinnacle"=>"Pinnacle encounter",
        "Recipe"=>"Recipe reward",
        "League"=>"League-specific reward",
        "Retired"=>"Retired in this snapshot",
        "vaal"=>"Vaal-specific source",
        _=>"Relative drop tier in the reference table"
    };
}

internal sealed record EquipmentBase(string Class,string Name,int Level,int Armour=0,int Evasion=0,
    int Shield=0,int Min=0,int Max=0,int Time=0,int Crit=0)
{
    internal bool Weapon => Time>0;
    internal bool SamePool(EquipmentBase b) => Class==b.Class && Weapon==b.Weapon &&
        (Armour>0)==(b.Armour>0) && (Evasion>0)==(b.Evasion>0) && (Shield>0)==(b.Shield>0);

    internal BaseMetric[] Compare(IEnumerable<EquipmentBase> equipment)
    {
        var peers=equipment.Where(SamePool).ToArray();
        if (peers.Length==0) return [];
        var result=new List<BaseMetric>();
        void Metric(string title,Func<EquipmentBase,decimal> read)
        {
            var value=read(this);
            if (value<=0) return;
            var max=peers.Max(read);
            if (max<=0 || value>max) return;
            result.Add(new(title,value,max,peers.Where(p=>read(p)==max).Select(p=>p.Name).Order().ToArray()));
        }
        if (Weapon)
        {
            Metric("Avg. physical hit",b=>(b.Min+b.Max)/2m);
            Metric("Attacks/s",b=>1000m/b.Time);
            Metric("Critical chance %",b=>b.Crit/100m);
            Metric("Physical DPS",b=>(b.Min+b.Max)*500m/b.Time);
        }
        else
        {
            Metric("Armour",b=>b.Armour);
            Metric("Evasion",b=>b.Evasion);
            Metric("Energy Shield",b=>b.Shield);
        }
        return result.ToArray();
    }
}

internal sealed record BaseMetric(string Name,decimal Value,decimal Max,string[] Leaders)
{
    internal decimal Fraction => Value/Max;
}

internal sealed record IronGrade(string Name,int Armour,int Weapon);

internal sealed record InspectData(string Revision,string DropRevision,UniqueDrop[] Uniques,EquipmentBase[] Equipment,IronGrade[] Iron)
{
    private static readonly Lazy<InspectData> Data=new(() =>
    {
        using var stream=typeof(InspectData).Assembly.GetManifestResourceStream("Poe2BuildSync.Crafting.InspectData.json");
        return JsonSerializer.Deserialize<InspectData>(stream!)!;
    });
    internal static InspectData Current => Data.Value;

    internal UniqueDrop? Drop(ItemSnapshot item) => item.Rarity=="Unique" &&
        Uniques.Where(d=>d.Name==item.Item.UniqueName && d.Base==item.Base).Take(2).ToArray() is [var match] ? match : null;

    internal EquipmentBase? BaseOf(ItemSnapshot item)
    {
        if (item.Base==null || item.Rarity is not ("Rare" or "Magic" or "Normal" or "Unique")) return null;
        if (item.Item.Magic && (item.Name.Contains("Runeforged ") || item.Name.Contains("Runemastered "))) return null;
        var available=Equipment.Where(b=>b.Class==item.ItemClass ||
            item.ItemClass=="Shields" && b.Class is "Tower Shields" or "Crest Shields");
        if (available.Where(b=>b.Name==item.Base).Take(2).ToArray() is [var exact]) return exact;
        if (!item.Item.Magic) return null;
        return available.Where(b=>$" {item.Name} ".Contains($" {b.Name} ",StringComparison.Ordinal)).Take(2)
            .ToArray() is [var one] ? one : null;
    }
}

internal sealed record UniqueRollSummary(decimal? Score,int Scored,int Variable,int Unknown)
{
    // Restrict direction to unambiguous templates. An unknown roll still has a visible position.
    private static readonly Regex Higher=new(@"^(?:[+-]?[\d.]+ to (?:Strength|Dexterity|Intelligence|all Attributes|maximum (?:Life|Mana|Energy Shield)|Accuracy Rating|Armour|Evasion Rating|Stun Threshold)|[\d.]+% increased (?:Attack Speed|Cast Speed|Movement Speed|Arrow Speed|Block chance|Critical Hit Chance|Physical Damage|Armour|Evasion Rating|maximum Energy Shield|Rarity of Items found)|\+?[\d.]+% to (?:Fire|Cold|Lightning|Chaos|all Elemental) Resistance[s]?|Adds [\d.]+ to [\d.]+ (?:Physical|Fire|Cold|Lightning|Chaos) Damage(?: to Attacks)?)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool? Lower(InspectAffix a)
    {
        if (a.Text.Split('\n').All(Higher.IsMatch)) return false;
        if (Regex.IsMatch(a.Text,@"^[\d.]+% (?:less|reduced) (?:Attack Damage|Attack Speed|Cast Speed|Movement Speed|maximum Life)$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)) return true;
        return null;
    }

    internal static UniqueRollSummary Measure(IEnumerable<InspectAffix> affixes,Func<InspectAffix,bool?> direction)
    {
        var values=new List<decimal>();
        int variable=0,unknown=0;
        foreach (var affix in affixes.Where(a=>a.Source=="Explicit"))
        {
            var parts=affix.Rolls.Where(r=>r.Low!=r.High).ToArray();
            if (parts.Length==0)
            {
                if (affix.Rolls.Any(r=>r.Conflict) || affix.Rolls.Length==0 && affix.Header==null && Regex.IsMatch(affix.Text,@"\d"))
                    unknown++;
                continue;
            }
            variable++;
            if (direction(affix) is not {} lower || affix.Rolls.Any(r=>r.Conflict)) continue;
            values.Add(parts.Average(r=>r.Fraction(lower)!.Value));
        }
        return new(values.Count==0 ? null : values.Average(),values.Count,variable,unknown);
    }
}
