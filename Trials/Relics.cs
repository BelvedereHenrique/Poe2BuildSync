using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Trials;

internal sealed record RelicEffect(string Pattern,string Title,string Phrase)
{
    internal string Unit=>Pattern.Contains("#%") ? "%" : Pattern.Contains("metres") ? " m" : "";
    internal string Show(decimal value)=>value.ToString("0.##",CultureInfo.InvariantCulture)+Unit;
}

internal sealed record RelicRoll(string Pattern,decimal Value);
internal sealed record Relic(Guid Id,string Base,string Name,string[] Lines,RelicRoll[] Rolls,string[] Unknown)
{
    // Inventory dimensions from the same PoE2 base_items export as the item inspector.
    internal static readonly Dictionary<string,(int W,int H)> Sizes=new()
    {
        ["Urn"]=(1,2), ["Seal"]=(2,1), ["Amphora"]=(1,3), ["Tapestry"]=(3,1),
        ["Vase"]=(1,4), ["Coffer"]=(2,2), ["Incense"]=(4,1)
    };

    // English trial effects. Match the entire condition, including the subject.
    // The short phrases are literal fragments a player may copy into the locker.
    internal static readonly RelicEffect[] Effects=[
        new("+#% to honour resistance","Honour resistance","to Honour Resistance"),
        new("+#% to maximum honour resistance","Maximum Honour resistance","maximum Honour Resistance"),
        new("#% increased maximum honour","Increased maximum Honour","increased maximum Honour"),
        new("#% increased honour restored","Increased Honour restored","increased Honour restored"),
        new("restore # honour on room completion","Honour per room","Honour on Room Completion"),
        new("restore # honour on killing a boss","Honour per boss kill","Honour on killing a Boss"),
        new("restore # honour on venerating a maraketh shrine","Honour per Maraketh shrine","venerating a Maraketh Shrine"),
        new("restore # honour on picking up a key","Honour per key pickup","Honour on picking up a Key"),
        new("#% chance if you were to lose all your honour to have 1 honour instead","Chance to survive at 1 Honour","lose all your Honour"),
        new("#% increased maximum life","Increased maximum Life","increased maximum Life"),
        new("#% increased armour, evasion and energy shield","Increased Armour, Evasion and ES","Armour, Evasion and Energy"),
        new("#% increased movement speed","Increased movement speed","increased Movement Speed"),
        new("+# metres to dodge roll distance","Dodge roll distance","Dodge Roll Distance"),
        new("#% reduced slowing potency of debuffs on you","Reduced slowing potency","reduced Slowing Potency"),
        new("hits against you have #% reduced critical damage bonus","Reduced critical damage taken bonus","reduced Critical Damage Bonus"),
        new("traps deal #% reduced damage","Reduced trap damage","Traps deal"),
        new("monsters deal #% reduced damage","Reduced monster damage","Monsters deal"),
        new("rare monsters deal #% reduced damage","Reduced rare monster damage","Rare Monsters deal"),
        new("bosses deal #% reduced damage","Reduced boss damage","Bosses deal"),
        new("monsters take #% increased damage","Increased damage taken by monsters","Monsters take"),
        new("rare monsters take #% increased damage","Increased damage taken by rares","Rare Monsters take"),
        new("bosses take #% increased damage","Increased damage taken by bosses","Bosses take"),
        new("monsters have #% reduced attack, cast and movement speed","Reduced monster attack, cast and move speed","reduced Attack, Cast"),
        new("gain # sacred water at the start of the trial","Starting Sacred Water","Sacred Water at the start"),
        new("gain # sacred water when you complete a room","Sacred Water per room","when you complete a Room"),
        new("monsters have #% chance to drop double sacred water","Double water chance from monsters","drop double Sacred Water"),
        new("fountains have #% chance to grant double sacred water","Double water chance from fountains","grant double Sacred Water"),
        new("#% reduced merchant prices","Reduced merchant prices","reduced Merchant Prices"),
        new("the merchant has # additional choice","Additional merchant choices","additional choice"),
        new("# additional room is revealed on the trial map","Additional rooms revealed","revealed on the Trial Map"),
        new("#% chance to avoid gaining an affliction","Chance to avoid an affliction","avoid gaining an Affliction"),
        new("#% increased quantity of relics dropped by monsters","Increased relic quantity","quantity of Relics"),
        new("#% increased quantity of keys dropped by monsters","Increased key quantity","quantity of Keys"),
        new("when you gain a key #% chance to gain another","Chance to gain another key","when you gain a Key"),
        new("#% chance for each of your keys to upgrade on completing a floor","Key upgrade chance per floor","keys to upgrade")
    ];

    private static RelicRoll? Read(string line)
    {
        var clean=Regex.Replace(line.ToLowerInvariant(),@"\s+"," ").Replace("honor","honour")
            .Replace("key, ","key ").Replace("additional choices","additional choice")
            .Replace("additional rooms are","additional room is");
        clean=Regex.Replace(clean,@"(?<!\w)an additional (choice|room)\b","1 additional $1");
        clean=Regex.Replace(clean,@"(?<=\d)\([+-]?\d+(?:[.,]\d+)?\s*[-–]\s*[+-]?\d+(?:[.,]\d+)?\)","");
        clean=Regex.Replace(clean,@"\s+\((?:implicit|enchant|explicit|crafted|fractured|desecrated)\)$","");
        var m=Regex.Match(clean,@"\d+(?:[.,]\d+)?");
        if(!m.Success || !decimal.TryParse(m.Value.Replace(',','.'),NumberStyles.AllowDecimalPoint,
           CultureInfo.InvariantCulture,out var number) || number>1000000) return null;
        string pattern=clean[..m.Index]+"#"+clean[(m.Index+m.Length)..];
        if(pattern is "#% to honour resistance" or "#% to maximum honour resistance" or "# metres to dodge roll distance")
            pattern="+"+pattern;
        return Effects.Any(e=>e.Pattern==pattern)?new(pattern,number):null;
    }

    internal static Relic? Parse(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw) || raw.Length>32768) return null;
        var blocks=Regex.Split(raw.Replace("\r",""),@"(?m)^\s*-{5,}\s*$")
            .Select(s=>s.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)).ToArray();
        if(blocks.Length<2) return null;
        var header=blocks[0];
        if(!header.Any(l=>l.StartsWith("Rarity:",StringComparison.OrdinalIgnoreCase)) ||
            header.Any(l=>l.StartsWith("Item Class:") && l is not ("Item Class: Relics" or "Item Class: Relic"))) return null;
        var titles=header.Where(s=>!s.Contains(':')).ToArray();
        if(titles.Length==0) return null;
        var matches=Sizes.Keys.Where(k=>Regex.IsMatch(titles[^1],@"\b"+k+@" Relic\b",RegexOptions.IgnoreCase)).ToArray();
        if(matches is not [var type]) return null;
        var lines=blocks.Skip(1).SelectMany(b=>b).Where(l=>!l.StartsWith('{') &&
            !l.StartsWith("Item Level:") && !l.StartsWith("Requires") && !l.StartsWith("Level:") &&
            !l.StartsWith("Place this item") && !l.StartsWith("Place into") && !l.StartsWith("Right click") &&
            !l.StartsWith("Relic Size") && l is not ("Relic" or "Corrupted" or "Unidentified")).ToArray();
        List<RelicRoll> rolls=[];
        List<string> unknown=[];
        foreach(var line in lines)
        {
            if(Read(line) is {} effect) rolls.Add(effect);
            else unknown.Add(line);
        }
        return lines.Length==0 || header.Any(l=>l=="Unidentified")?null:
            new(Guid.NewGuid(),type,titles[0],lines,rolls.ToArray(),unknown.ToArray());
    }
}

internal sealed record Placed(Relic Item,int Cell)
{
    internal int[] Cells()
    {
        var (w,h)=Relic.Sizes[Item.Base];
        if(Cell is <0 or >=20 || Cell%5+w>5 || Cell/5+h>4) return [];
        return (from row in Enumerable.Range(0,h) from col in Enumerable.Range(0,w) select Cell+row*5+col).ToArray();
    }
}

internal sealed record Total(RelicEffect Effect,Dictionary<Guid,decimal> Owners)
{
    internal decimal Value=>Owners.Values.Sum();
}

internal sealed record Altar(Placed[] Items,int[] Locked)
{
    internal static readonly Altar Empty=new([],[]);
    internal Placed? At(int cell)=>Items.FirstOrDefault(i=>i.Cells().Contains(cell));
    internal Placed[] Conflicts(Placed item)=>Items.Where(i=>i.Item.Id!=item.Item.Id && i.Cells().Intersect(item.Cells()).Any()).ToArray();
    internal bool Fits(Placed item)=>item.Cells().Length>0 && !item.Cells().Intersect(Locked).Any();
    internal Altar Put(Placed item,bool replace=false)
    {
        var conflicts=Conflicts(item);
        if(!Fits(item) || !replace && conflicts.Length>0) throw new InvalidOperationException("Check the placement first.");
        return this with {Items=[..Items.Except(conflicts).Where(i=>i.Item.Id!=item.Item.Id),item]};
    }
    internal Altar Remove(Guid id)=>this with {Items=Items.Where(i=>i.Item.Id!=id).ToArray()};
    internal int[] Anchors(Relic item,int hover)=>Enumerable.Range(0,20).Where(i=>{
        var p=new Placed(item,i);
        return Fits(p) && p.Cells().Contains(hover) && Conflicts(p).Length==0;
    }).ToArray();
    internal Total[] Totals()=>Relic.Effects.Select(e=>new Total(e,Items.Where(i=>i.Item.Rolls.Any(r=>r.Pattern==e.Pattern))
        .ToDictionary(i=>i.Item.Id,i=>i.Item.Rolls.Where(r=>r.Pattern==e.Pattern).Sum(r=>r.Value))))
        .Where(t=>t.Owners.Count>0).ToArray();
    internal HashSet<Guid> Locate(string[] filters,bool both)
    {
        var selected=Totals().Where(t=>filters.Contains(t.Effect.Pattern)).ToArray();
        return Items.Where(i=>selected.Length==0 || (both ? selected.All(t=>t.Owners.ContainsKey(i.Item.Id)) :
            selected.Any(t=>t.Owners.ContainsKey(i.Item.Id)))).Select(i=>i.Item.Id).ToHashSet();
    }
    internal static int? Hover(int width,int height,int x,int y,bool inventory)
    {
        if(height<480 || width<height) return null;
        double left=(double)width/height/2+(inventory?-29d/60:2d/15)+.055;
        double dx=(double)x/height-left,dy=(double)y/height-.355,step=.045+1d/240;
        if(dx<0 || dy<0 || dx>=5*step || dy>=4*step || dx%step>.045 || dy%step>.045) return null;
        return (int)(dy/step)*5+(int)(dx/step);
    }
}
