using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

// Sum unconditional flat bonuses. Conditional modifiers and percentage increases do not
// establish an item-wide total by themselves.
internal sealed class PricePseudoTotals
{
    private static readonly Regex FlatBonus = new(@"^[+-]?\d+(?:\.\d+)?%? to (.+)$", RegexOptions.IgnoreCase);
    private readonly Dictionary<string, decimal> _totals = new(StringComparer.Ordinal);

    internal void Add(string line, decimal value)
    {
        var stat = FlatBonus.Match(line).Groups[1].Value.ToLowerInvariant();
        if (stat is "maximum life" or "maximum mana")
        {
            AddTotal(stat.EndsWith("life") ? "life" : "mana", value);
            return;
        }
        if (stat == "all elemental resistances")
        {
            AddTotal("elemental_resistance", value * 3);
            return;
        }
        if (stat.EndsWith(" resistance") || stat.EndsWith(" resistances"))
        {
            foreach (var element in stat[..stat.LastIndexOf(' ')].Split(" and ", StringSplitOptions.TrimEntries))
            {
                if (element is "fire" or "cold" or "lightning") AddTotal("elemental_resistance", value);
                else if (element == "chaos") AddTotal("chaos_resistance", value);
            }
            return;
        }
        var attributes = stat == "all attributes" ? new[] { "strength", "dexterity", "intelligence" } : stat.Split(" and ");
        if (!attributes.All(attribute => attribute is "strength" or "dexterity" or "intelligence")) return;
        foreach (var attribute in attributes)
        {
            AddTotal(attribute, value);
            if (attribute == "strength") AddTotal("life", 2 * value);
            if (attribute == "intelligence") AddTotal("mana", 2 * value);
        }
    }

    private void AddTotal(string stat, decimal value) => _totals[stat] = _totals.GetValueOrDefault(stat) + value;

    internal IEnumerable<PriceFilter> Filters()
    {
        foreach (var (stat, value) in _totals.OrderBy(pair => pair.Key))
        {
            var label = stat switch
            {
                "life" => "Total maximum life", "mana" => "Total maximum mana",
                "elemental_resistance" => "Total elemental resistance", "chaos_resistance" => "Total chaos resistance",
                _ => $"Total {stat}"
            };
            var suffix = stat.EndsWith("resistance") ? "%" : "";
            yield return PriceItem.Numeric($"{label} · +{value:0.##}{suffix}", "pseudo", $"pseudo.pseudo_total_{stat}", new(value));
        }
    }
}
