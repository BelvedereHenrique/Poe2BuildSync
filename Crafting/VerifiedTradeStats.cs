using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record TradeStat(string Id, string Template);

internal static class VerifiedTradeStats
{
    // The trade catalog gives two IDs this label. QueryMods confirms the ordinary armour and amulet roll.
    internal static string? EquipmentSpiritId(string source, string shape, string? category) =>
        source == "explicit" && shape == "# to spirit" && category is "armour.chest" or "accessory.amulet"
            ? "explicit.stat_3981240776" : null;

    private static readonly Lazy<Dictionary<string, string[]>> Classes = new(() =>
    {
        using var stream = typeof(VerifiedTradeStats).Assembly.GetManifestResourceStream(
            "Poe2BuildSync.Crafting.TradeStatClasses.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    });

    internal static string? Resolve(IReadOnlyDictionary<string, TradeStat[]> stats, string source, string shape,
        PriceStatScope scope, string? category, string? rolledText = null, string? knownId = null)
    {
        var candidates = Candidates(stats,source,shape,scope);
        if (candidates == null) return null;
        if (knownId != null) return candidates.Any(candidate => candidate.Id == knownId) ? knownId : null;
        if (rolledText != null)
            candidates = candidates.Where(candidate => Matches(candidate.Template, rolledText)).ToArray();
        candidates = candidates.DistinctBy(candidate => candidate.Id).ToArray();
        if (candidates is [var only]) return only.Id;

        var itemClass = ItemClass(category);
        if (itemClass.Length == 0) return null;
        var compatible = new List<string>();
        foreach (var candidate in candidates)
        {
            // Fracturing preserves the original explicit modifier.
            var id = source == "fractured" ? "explicit." + candidate.Id["fractured.".Length..] : candidate.Id;
            if (!Classes.Value.TryGetValue(id, out var classes)) return null;
            if (classes.Contains(itemClass)) compatible.Add(candidate.Id);
        }
        return compatible is [var match] ? match : null;
    }

    // Keep an exact catalog entry authoritative, even if it is ambiguous. Only
    // try alternate wording when the original key is absent in this source.
    internal static PriceFilter SelectTemplate(IReadOnlyDictionary<string, TradeStat[]> stats, PriceFilter filter)
    {
        if (filter.RolledText is not { } text || filter.KnownTradeId != null) return filter;
        var source = filter.Group[5..] + ":";
        bool Exists(string field) => stats.ContainsKey(source + field) || stats.ContainsKey(source + field + " (local)");
        PriceFilter Rewrite(string line) => filter with { Field = TradeMarket.Normalize(line), RolledText = line };

        if (filter.TradeQualifier is { } qualifier && stats.ContainsKey(source + filter.Field + " (" + qualifier.ToLowerInvariant() + ")"))
            return Rewrite($"{text} ({qualifier})");
        if (Exists(filter.Field)) return filter;
        if (filter.Field == "#% to amount of damage prevented by deflection")
            return Rewrite("Prevent " + text.Split(' ')[0] + " of Damage from Deflected Hits");
        if (filter.Field == "the next # fire spells you cast after gaining a fire infusion are ancestrally boosted")
            return Rewrite(text.Replace("Fire Spells", "Fire Spell").Replace(" are ", " is "));
        if (filter.PositiveText is { } positive)
            return Rewrite(positive) with { PositiveText = null };
        if (filter.Field == "# charm slot" && stats.ContainsKey(source + filter.Field + " (global)"))
            return Rewrite(text + " (Global)");
        if (filter.Field is "#% increased mana cost of skills" or "#% increased flask charges used" or "#% increased charm charges used")
            return Rewrite(text.Replace(" increased ", " reduced ", StringComparison.OrdinalIgnoreCase)) with { PositiveText = text };

        if (text.Contains("an additional ", StringComparison.OrdinalIgnoreCase))
        {
            var one = Rewrite(text.Replace("an additional ", "1 additional ", StringComparison.OrdinalIgnoreCase));
            if (Exists(one.Field)) return one;
        }
        if (filter.CopiedRange == new PriceRange(1) && Equals(filter.Value, filter.CopiedRange))
        {
            var one = Regex.Replace(TradeMarket.NormalizeCounts(text), @"(?<![\d.])\+?1 additional ", "an additional ");
            if (one != text && Exists(TradeMarket.Normalize(one))) return Rewrite(one) with { Value = null };
        }
        return filter;
    }

    private static TradeStat[]? Candidates(IReadOnlyDictionary<string,TradeStat[]> stats,
        string source,string shape,PriceStatScope scope)
    {
        var key = source + ":" + shape;
        stats.TryGetValue(key, out var global);
        stats.TryGetValue(key + " (local)", out var local);
        return scope switch
        {
            PriceStatScope.Local => local ?? global,
            PriceStatScope.Global => global,
            _ => global == null ? local : local == null ? global : null
        };
    }

    internal static string[] EquivalentIds(IReadOnlyDictionary<string,TradeStat[]> stats, PriceFilter filter)
    {
        if (filter.KnownTradeId!=null || filter.RolledText==null) return [];
        var candidates=Candidates(stats,filter.Group[5..],filter.Field,filter.Scope);
        if (candidates==null) return [];
        var matches=candidates.Where(c=>Matches(c.Template,filter.RolledText)).ToArray();
        if (matches.Length<2 || matches.Any(c=>c.Template!=matches[0].Template)) return [];
        return matches.Select(c=>c.Id).Distinct().ToArray();
    }

    // Require the complete, ordered template in the same modifier section. A single
    // familiar phrase is not enough to identify a multi-line trade modifier.
    internal static (string[] Ids,object? Range)? ResolveMultiline(
        IReadOnlyDictionary<string,TradeStat[]> stats, PriceFilter filter, int longest)
    {
        if (filter.ModifierLines is not {} lines || filter.KnownTradeId!=null) return null;
        var source=filter.Group[5..];
        // Avoid generating arbitrarily long substrings on large clipboard inputs.
        for (int length=Math.Min(lines.Length,longest);length>=2;length--)
        for (int start=Math.Max(0,filter.LineIndex-length+1);start<=Math.Min(filter.LineIndex,lines.Length-length);start++)
        {
            var text=string.Join(" ",lines,start,length);
            var shape=TradeMarket.Normalize(text);
            if (!stats.TryGetValue(source+":"+shape,out var candidates)) continue;
            var exact=candidates.Where(c=>c.Template.Contains('\n') && Matches(c.Template,text)).ToArray();
            if (exact.Length==0) continue;
            var id=Resolve(stats,source,shape,PriceStatScope.Global,filter.TradeCategory,text);
            // Some catalog IDs have literally identical wording. Require one of
            // those IDs instead of choosing one arbitrarily or requiring both.
            if (id==null && exact.Any(c=>c.Template!=exact[0].Template))
                throw new NotSupportedException($"Multiple trade filters match {filter.Label}. Clear that filter to search.");
            var ids=id==null ? exact.Select(c=>c.Id).Distinct().ToArray() : [id];
            var template=exact.FirstOrDefault(c=>c.Id==ids[0])?.Template;
            if (template==null) continue;
            // A literal number (e.g. "every 5 seconds") is not a trade bound.
            // One variable maps to a range. Multiple variables share one trade
            // stat and cannot be constrained by independent per-line bounds.
            var parts=template.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            bool ranged=parts.Length==length && parts[filter.LineIndex-start].Contains('#') &&
                template.Count(c=>c=='#')==1;
            if (!ranged && filter.Value!=null && !Equals(filter.Value,filter.CopiedRange))
                throw new NotSupportedException($"Trade cannot filter this line separately. Clear the range for {filter.Label}.");
            return (ids,ranged?filter.NativeValue:null);
        }
        return null;
    }

    internal static bool Matches(string template, string rolledText)
    {
        static string Clean(string text) => TradeMarket.NormalizeCounts(Regex.Replace(
            Regex.Replace(text.Trim(), @"\s+\(local\)$", "", RegexOptions.IgnoreCase),
            @"\s+", " "));
        var pattern = string.Join(@"[+-]?\d+(?:\.\d+)?",
            Clean(template).Replace("+#", "#").Split('#').Select(Regex.Escape));
        return Regex.IsMatch(Clean(rolledText), "^" + pattern + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string ItemClass(string? category) => category switch
    {
        "armour.chest" => "Chest", "armour.boots" => "Boots", "armour.helmet" => "Helmet",
        "armour.gloves" => "Gloves", "armour.shield" or "armour.buckler" => "Shield",
        "armour.focus" => "Focus", "armour.quiver" => "Quiver",
        "accessory.amulet" => "Amulet", "accessory.ring" => "Ring", "accessory.belt" => "Belt",
        "weapon.staff" => "Staff", "weapon.warstaff" => "Quarterstaff", "weapon.wand" => "Wand",
        "weapon.sceptre" => "Sceptre", "weapon.bow" => "Bow", "weapon.crossbow" => "Crossbow",
        "weapon.dagger" => "Dagger", "weapon.claw" => "Claw", "weapon.spear" => "Spear",
        "weapon.flail" => "Flail", "weapon.talisman" => "Talisman",
        "weapon.oneaxe" => "1HAxe", "weapon.twoaxe" => "2HAxe", "weapon.onemace" => "1HMace",
        "weapon.twomace" => "2HMace", "weapon.onesword" => "1HSword", "weapon.twosword" => "2HSword",
        _ => ""
    };
}
