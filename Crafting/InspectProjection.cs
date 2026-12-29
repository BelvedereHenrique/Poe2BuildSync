using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record ProjectionRow(string Name,decimal Now,decimal Quality,decimal? WithRune);

internal sealed record InspectProjection(decimal Target,ProjectionRow[] Rows,string? Action,string? Reason)
{
    private static readonly Regex Physical=new(@"^Physical Damage: (\d{1,6})\s*[-–]\s*(\d{1,6})(?: \(augmented\))?$");
    private static readonly Regex Increase=new(@"^(\d{1,4})% increased (.+)$");
    private static readonly Regex Flat=new(@"^\+(\d{1,5}) to (Armour|Evasion Rating|maximum Energy Shield|Energy Shield)$");
    private static readonly Regex Damage=new(@"^Adds (\d{1,5}) to (\d{1,5}) Physical Damage$");
    private const string Defences="Armour, Evasion and Energy Shield";
    private static readonly string[] Groups=["Armour","Evasion","Energy Shield","Armour and Evasion",
        "Armour and Energy Shield","Evasion and Energy Shield",Defences];

    internal static decimal Simulate(decimal total,decimal quality,decimal local,decimal target,int added,int removed) =>
        decimal.Round(total*(100+target)/(100+quality)*(100+local-removed+added)/(100+local));

    private sealed class Axis(string name,decimal now,int native)
    {
        internal readonly string Name=name;
        internal readonly decimal Current=now;
        internal int Base=native, Local;
        internal decimal At(decimal quality,int change=0) =>
            Base*(100m+Local+change)*(100+quality)/10000;
    }

    internal static InspectProjection? Create(ItemSnapshot item,EquipmentBase? basis,IronGrade grade)
    {
        decimal Stat(string field) => (item.Item.Filters.FirstOrDefault(f=>f.Field==field)?.Value as PriceRange)?.Min ?? 0;
        var lines=item.Raw.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var axes=new List<Axis>();
        var speed=Stat("aps");
        var physical=lines.Select(l=>Physical.Match(l)).FirstOrDefault(m=>m.Success);
        bool weapon=physical!=null && speed>0;
        if (weapon)
        {
            axes.Add(new("Min",int.Parse(physical!.Groups[1].Value),basis?.Min ?? 0));
            axes.Add(new("Max",int.Parse(physical.Groups[2].Value),basis?.Max ?? 0));
        }
        else foreach (var (name,current,_) in item.Item.Defences())
            axes.Add(new(name,current,name switch { "Armour"=>basis?.Armour, "Evasion"=>basis?.Evasion, _=>basis?.Shield } ?? 0));
        if (axes.Count==0) return null;
        decimal q=Stat("quality"),target=Math.Max(20,q);
        InspectProjection Block(string reason) => new(target,[],null,reason);
        if (item.Rarity=="Unique") return Block("Unique item effects can change how these totals scale.");
        if (basis==null || basis.Weapon!=weapon || item.Rarity is not ("Rare" or "Magic" or "Normal"))
            return Block("No matching base for a reliable projection.");
        if (lines.Any(l=>l.Contains("Quality",StringComparison.OrdinalIgnoreCase) &&
            !Regex.IsMatch(l,@"^Quality: \+?\d{1,2}%(?: \(augmented\))?$")) ||
            lines.Count(l=>l.StartsWith("Quality:"))>1 || q is <0 or >99)
            return Block("Quality has an altered or unknown effect.");
        if (speed>100 || axes.Any(a=>a.Current is <=0 or >1000000) || weapon && axes[0].Current>axes[1].Current)
            return Block("The copied totals are outside the supported range.");

        string? reason=null;
        if (item.Item.States.Any(s=>s is not ("Fractured" or "Fractured Item" or "Desecrated")) ||
            lines.Any(l=>l=="Unmodifiable" || l.Contains("Cannot be modified",StringComparison.OrdinalIgnoreCase)))
            reason="This item’s state may prevent changes. Quality is theoretical.";
        else if (Stat("total_augment_sockets")<=0) reason="No compatible socket in the copy.";
        else if (item.Level==null || item.Affixes.Any(a=>a.Source is "Special" or "Socketed") ||
            lines.Any(l=>l.Contains("Bonded:") || l.Contains("effect of Socketed",StringComparison.OrdinalIgnoreCase)))
            reason="Socket effects could not be verified.";

        // A combined bonus doesn't identify individual sockets. Only model a single known replacement.
        var runes=item.Affixes.Where(a=>a.Source=="Rune").ToArray();
        int Bonus(IronGrade rune) => weapon ? rune.Weapon : rune.Armour;
        string suffix=weapon ? "Physical Damage" : Defences;
        var old=runes is [var rune] ? InspectData.Current.Iron.FirstOrDefault(r=>
            rune.Text==$"{Bonus(r)}% increased {suffix}") : null;
        if (runes.Length>0 && old==null) reason??="Cannot isolate a single Iron Rune to replace.";
        int removed=old!=null ? Bonus(old) : 0;
        int change=Bonus(grade)-removed;
        foreach (var text in item.Affixes.SelectMany(a=>a.Text.Split('\n')))
        {
            if (Increase.Match(text) is { Success:true } pct)
            {
                string group=pct.Groups[2].Value.Replace("Evasion Rating","Evasion").Replace("maximum Energy Shield","Energy Shield");
                if (weapon ? group=="Physical Damage" : Groups.Contains(group))
                    foreach (var axis in axes.Where(a=>weapon || group.Contains(a.Name))) axis.Local+=int.Parse(pct.Groups[1].Value);
            }
            else if (weapon && Damage.Match(text) is { Success:true } added)
            {
                axes[0].Base+=int.Parse(added.Groups[1].Value);
                axes[1].Base+=int.Parse(added.Groups[2].Value);
            }
            else if (!weapon && Flat.Match(text) is { Success:true } flat)
            {
                foreach (var axis in axes.Where(a=>flat.Groups[2].Value.Contains(a.Name)))
                    axis.Base+=int.Parse(flat.Groups[1].Value);
            }
        }

        bool verified=axes.All(a=>a.Base>0 && a.Local>=removed && Math.Abs(a.At(q)-a.Current)<1m);
        if (!verified) reason??="Local modifiers do not explain the copied totals.";
        decimal Quality(Axis a) => target==q ? a.Current : verified ? decimal.Round(a.At(target)) :
            Simulate(a.Current,q,0,target,0,0);
        decimal WithRune(Axis a) => change==0 ? Quality(a) : decimal.Round(a.At(target,change));
        decimal Dps(Func<Axis,decimal> read) => axes.Average(read)*speed;
        ProjectionRow[] rows=weapon
            ? [new("Physical DPS",Dps(a=>a.Current),Dps(Quality),reason==null ? Dps(WithRune) : null)]
            : axes.Select(a=>new ProjectionRow(a.Name,a.Current,Quality(a),reason==null ? WithRune(a) : null)).ToArray();
        string action=old==null ? "Add one rune to an empty socket" : $"Replace {old.Name} (+{removed}%)";
        return new(target,rows,reason==null ? action : null,reason);
    }
}
