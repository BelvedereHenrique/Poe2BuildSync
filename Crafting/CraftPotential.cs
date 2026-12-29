using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record TierLimit(string Name,int Tier,int Required,int Best,int? NextTier,int? NextLevel,bool Fractured);
internal sealed record Addition(string Side,string Text,int? Tier,int Level);

// Inspect only reads evidence. Never ask the route planner to simulate a promotion or a removal.
internal sealed record CraftPotential(int Prefixes,int Suffixes,int PrefixLimit,int SuffixLimit,
    string Revision,bool Armour,string? Block,string? PoolNote,TierLimit[] Limits,Addition[] Additions)
{
    internal int OpenPrefixes => Block==null ? PrefixLimit-Prefixes : 0;
    internal int OpenSuffixes => Block==null ? SuffixLimit-Suffixes : 0;
    internal string Summary
    {
        get
        {
            if (Block!=null) return Block;
            if (OpenPrefixes>0 && OpenSuffixes>0)
                return $"{Count(OpenPrefixes,"prefix")} open · {Count(OpenSuffixes,"suffix")} open";
            var open=new List<string>();
            if (OpenPrefixes>0) open.Add(Count(OpenPrefixes,"prefix"));
            if (OpenSuffixes>0) open.Add(Count(OpenSuffixes,"suffix"));
            return $"{Count(Prefixes,"prefix")} · {Count(Suffixes,"suffix")} · "+
                (open.Count==0 ? "Full" : string.Join(" + ",open)+" open");
        }
    }

    private static string Count(int n,string side) => $"{n} {side}"+(n==1 ? "" : "es");

    // Standard limits only. See docs/inspect.md for sources and cases outside this rule set.
    private const string Standard="Standard limits v1";
    private static readonly string[] Equipment=["Amulets","Rings","Belts","Shields","Targes","Foci","Quivers",
        "Bows","Crossbows","Wands","Staves","Quarterstaves","Sceptres","Spears","Daggers","Claws","Flails",
        "One Hand Maces","Two Hand Maces","One Hand Axes","Two Hand Axes","One Hand Swords","Two Hand Swords"];

    internal static CraftPotential? Evaluate(ItemSnapshot item,(BootCatalog Catalog,BootBase Base)? armour)
    {
        bool isArmour=InspectFamily.Supports(item.ItemClass);
        bool jewel=item.ItemClass is "Jewel" or "Jewels";
        bool tablet=item.ItemClass is "Tablet" or "Tablets" or "Precursor Tablets";
        if (!isArmour && !tablet && !jewel && !Equipment.Contains(item.ItemClass)) return null;
        if (item.Rarity is not ("Rare" or "Magic") || item.Base==null || item.Level is not int level) return null;
        var plan=tablet ? TabletCatalog.Current.Bases.FirstOrDefault(b=>b.Name==item.Base) : null;
        var pool=plan==null ? null : TabletCatalog.Current.Plan(plan,"",level:level);
        int capacity=item.Item.Magic ? 1 : jewel ? 2 : 3;
        int pLimit=item.Item.Magic ? 1 : pool?.PrefixLimit ?? capacity;
        int sLimit=item.Item.Magic ? 1 : pool?.SuffixLimit ?? capacity;
        string version=armour?.Catalog.Version ?? pool?.Version ?? Standard;
        int p=0,s=0,unresolved=0;
        var tiers=new List<TierLimit>();
        var additions=new List<Addition>();
        var occupied=new HashSet<string>();
        string? note=null;
        CraftPotential Finish(string? block=null) => new(p,s,pLimit,sLimit,version,isArmour,block,note,
            tiers.ToArray(),block==null && note==null ? additions.ToArray() : []);

        var lines=item.Raw.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        string? locked=lines.FirstOrDefault(l=>l is "Corrupted" or "Twice Corrupted" or "Mirrored" or
            "Sanctified" or "Unmodifiable" or "Unidentified" or "Unrevealed");
        if (locked!=null) return Finish($"{locked} · No additions verified");
        if (lines.Count(l=>l.StartsWith("Item Class:"))!=1 || lines.Count(l=>l.StartsWith("Item Level:"))!=1 ||
            lines.Any(l=>l.StartsWith('{') && !l.EndsWith('}')))
            return Finish("Incomplete item · Copy again");
        if (lines.Any(l=>Regex.IsMatch(l,@"\b(prefix|suffix)(es)? (modifiers? )?allowed\b",RegexOptions.IgnoreCase)) ||
            item.Base.Contains("Runeforged ") || item.Base.Contains("Runemastered "))
            return Finish("Special base · Slot limits unverified");
        if (isArmour && armour==null || tablet && pool==null)
            return Finish("No matching base or local rules");
        if (jewel && !new[]{"Sapphire","Emerald","Ruby"}.Any(b=>item.Base==b ||
            item.Item.Magic && $" {item.Base} ".Contains($" {b} ")))
            return Finish("Special jewel · Slot limits unverified");

        var mods=item.Affixes.Where(a=>a.Section=="Modifiers").ToArray();
        if (mods.Length==0 || lines.Count(l=>l.StartsWith('{') && Regex.IsMatch(l,@"\b(Prefix|Suffix) Modifier\b"))>
            mods.Count(m=>m.Side!=null)) return Finish("Incomplete modifiers · Copy again");
        if (mods.Any(a=>a.Source is "Special" or "Forgemarked" or "Corrupted" ||
            a.Header?.Contains("Unrevealed",StringComparison.OrdinalIgnoreCase)==true))
            return Finish("Special modifiers · Slots unverified");
        foreach (var mod in mods)
        {
            var side=mod.Side;
            if (pool!=null)
            {
                var match=pool.Match([mod.Text]);
                if (match.Unknown.Length==0 && match.Rolls.Count==1)
                {
                    var affix=pool.Affixes.Single(a=>a.Id==match.Rolls.Keys.Single());
                    var expected=affix.Prefix ? "Prefix" : "Suffix";
                    if (side!=null && side!=expected) return Finish("Tablet side conflicts with local data");
                    side=expected;
                    if (!occupied.Add(affix.Group)) return Finish("Conflicting tablet modifiers");
                }
                else note="An existing tablet modifier could not be matched. Possible additions are hidden.";
            }
            if (side=="Prefix") p++;
            else if (side=="Suffix") s++;
            else unresolved++;
        }
        if (unresolved>0)
            return Finish($"{unresolved} unresolved {(unresolved==1?"line":"lines")} · Use Ctrl+Alt+C");
        if (p>pLimit || s>sLimit) return Finish("Copied modifiers exceed standard limits");

        if (armour is {} verified)
        {
            // BuildCatalog includes a base tag only after checking a positive spawn weight.
            var natural=verified.Catalog.Mods.Values.Where(a=>a.Natural && a.Tier>0 &&
                a.Tags.Contains(verified.Base.Tags[0])).ToArray();
            foreach (var mod in mods)
            {
                if (mod.Catalog==null)
                {
                    note="Some modifier groups are unverified. Possible additions are hidden.";
                    continue;
                }
                var current=mod.Catalog.Modifier;
                if (current.Groups.Any(occupied.Contains)) return Finish("Conflicting armour modifiers");
                occupied.UnionWith(current.Groups);
                var family=natural.Where(a=>a.Family==current.Family && a.Side==current.Side &&
                    a.Stats.SequenceEqual(current.Stats)).OrderBy(a=>a.Tier).ToArray();
                var best=family.First(a=>a.Level<=level);
                var next=family.Where(a=>a.Level>level && a.Tier<best.Tier).MinBy(a=>a.Level);
                tiers.Add(new(mod.Text,current.Tier,current.Level,best.Tier,next?.Tier,next?.Level,mod.Source=="Fractured"));
            }
            if (note==null)
                foreach (var family in natural.Where(a=>a.Level<=level && !a.Groups.Any(occupied.Contains) &&
                    (a.Side=="prefix" ? p<pLimit : s<sLimit)).GroupBy(a=>(a.Side,a.Family)))
                {
                    var best=family.MinBy(a=>a.Tier)!;
                    additions.Add(new(best.Side,best.Text,best.Tier,best.Level));
                }
        }
        else if (pool!=null)
        {
            foreach (var a in pool.Affixes.Where(a=>!occupied.Contains(a.Group) && (a.Prefix ? p<pLimit : s<sLimit)))
                additions.Add(new(a.Prefix?"prefix":"suffix",a.Range,null,a.Level));
        }
        else note="Only slot limits are available for this item class.";
        return Finish();
    }
}
