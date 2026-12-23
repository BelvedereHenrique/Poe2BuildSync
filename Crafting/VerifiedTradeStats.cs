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
        var key = source + ":" + shape;
        stats.TryGetValue(key, out var global);
        stats.TryGetValue(key + " (local)", out var local);
        var candidates = scope switch
        {
            PriceStatScope.Local => local ?? global,
            PriceStatScope.Global => global,
            _ => global == null ? local : local == null ? global : null
        };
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

    private static bool Matches(string template, string rolledText)
    {
        static string Clean(string text) => Regex.Replace(
            Regex.Replace(text.Trim(), @"\s+\(local\)$", "", RegexOptions.IgnoreCase),
            @"\s+", " ");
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
