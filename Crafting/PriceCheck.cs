using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Poe2BuildSync.Services;

namespace Poe2BuildSync.Crafting;

internal sealed record PriceRange(
    [property: JsonPropertyName("min"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Min = null,
    [property: JsonPropertyName("max"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Max = null);

internal sealed record PriceOption([property: JsonPropertyName("option")] string Option);

internal sealed record PriceFilter(string Label, string Group, string Field, object? Value, bool Default = false)
{
    internal bool Numeric { get; init; }
    internal bool Perfect { get; init; }
    internal string? Source { get; init; }
}

internal sealed record PriceItem(string Name, PriceFilter[] Filters, string? BaseType, string? UniqueName, bool Magic)
{
    internal TradeModifier[] Unsearchable { get; init; } = [];
    internal string[] States { get; init; } = [];
    private static readonly Regex RollRange = new(
        @"(?<value>[+-]?\d+(?:\.\d+)?)\(\s*(?<low>[+-]?\d+(?:\.\d+)?)\s*[-–—]\s*(?<high>[+-]?\d+(?:\.\d+)?)\s*\)");
    private static readonly Regex Number = new(@"[+-]?\d+(?:\.\d+)?");
    private static readonly Regex Requirement = new(@"\b(?:Level\s+(?<value>\d+)|(?<value>\d+)\s+(?<attribute>Str(?:ength)?|Dex(?:terity)?|Int(?:elligence)?))\b", RegexOptions.IgnoreCase);
    private static readonly Dictionary<string, (string Group, string Field)> Properties = new()
    {
        ["Item Level"] = ("type_filters","ilvl"), ["Quality"] = ("type_filters","quality"),
        ["Armour"] = ("equipment_filters","ar"), ["Evasion Rating"] = ("equipment_filters","ev"),
        ["Energy Shield"] = ("equipment_filters","es"), ["Runic Ward"] = ("equipment_filters","ward"),
        ["Spirit"] = ("equipment_filters","spirit"), ["Block Chance"] = ("equipment_filters","block"),
        ["Critical Hit Chance"] = ("equipment_filters","crit"), ["Attacks per Second"] = ("equipment_filters","aps"),
        ["Reload Time"] = ("equipment_filters","reload_time"), ["Waystone Tier"] = ("map_filters","map_tier"),
        ["Area Level"] = ("misc_filters","area_level"), ["Stack Size"] = ("misc_filters","stack_size")
    };
    private static readonly (string Flag, string Field, string Label)[] ItemStates =
    [
        ("Unidentified","identified","Unidentified"), ("Corrupted","corrupted","Corrupted"),
        ("Twice Corrupted","twice_corrupted","Twice corrupted"), ("Fractured Item","fractured_item","Fractured"),
        ("Desecrated","desecrated","Desecrated"), ("Sanctified","sanctified","Sanctified"),
        ("Mirrored","mirrored","Mirrored")
    ];
    private static readonly Dictionary<string, string> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Body Armours"] = "armour.chest", ["Boots"] = "armour.boots", ["Helmets"] = "armour.helmet",
        ["Gloves"] = "armour.gloves", ["Shields"] = "armour.shield", ["Rings"] = "accessory.ring",
        ["Amulets"] = "accessory.amulet", ["Belts"] = "accessory.belt", ["Bows"] = "weapon.bow",
        ["Crossbows"] = "weapon.crossbow", ["Wands"] = "weapon.wand", ["Staves"] = "weapon.staff",
        ["Daggers"] = "weapon.dagger", ["Quivers"] = "armour.quiver", ["Sceptres"] = "weapon.sceptre"
    };

    internal static PriceItem? Parse(string raw)
    {
        if (raw.Length > 32768 || ItemAnalysis.ParseItem(raw) is not { } item || item.Name.StartsWith("--")) return null;
        var rarity = raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)[1][8..].ToLowerInvariant();
        var filters = new List<PriceFilter>();
        var unsearchable = new List<TradeModifier>();
        var states = new HashSet<string>();
        if (item.BaseType != null && rarity != "magic")
            filters.Add(new($"Base type · {item.BaseType}", "identity", "type", item.BaseType, true));
        if (item.UniqueName != null) filters.Add(new(item.UniqueName, "identity", "name", item.UniqueName, true));
        if (Categories.TryGetValue(item.Class, out var category))
            filters.Add(new($"Class · {item.Class}", "type_filters", "category", new { option = category }));
        if (rarity is "normal" or "magic" or "rare" or "unique")
            filters.Add(new($"Rarity · {rarity}", "type_filters", "rarity", new { option = rarity }));

        var afterLevel = false;
        var inRequirements = false;
        string? modifierSource = null;
        bool perfectBlock = false;
        var advanced = item.Lines.ToArray();
        var pseudo = new PricePseudoTotals();
        for (int index = 0; index < advanced.Length; index++)
        {
            var original = advanced[index];
            if (original.StartsWith("--------")) { modifierSource = null; inRequirements = perfectBlock = false; continue; }
            if (original.StartsWith("Requires") || original.StartsWith("Requirements:")) inRequirements = true;
            if (inRequirements)
            {
                foreach (Match requirement in Requirement.Matches(original))
                {
                    if (!decimal.TryParse(requirement.Groups["value"].Value, CultureInfo.InvariantCulture, out var amount)) continue;
                    var attribute = requirement.Groups["attribute"].Value;
                    var field = attribute.Length == 0 ? "lvl" : attribute[..3].ToLowerInvariant();
                    filters.Add(Numeric(field == "lvl" ? $"Required level · {amount}" : $"Required {attribute} · {amount}",
                        "req_filters", field, new(Max: amount)));
                }
                continue;
            }
            if (original.StartsWith('{'))
            {
                var header = original.TrimStart('{', ' ');
                modifierSource = header.StartsWith("Implicit ") ? "implicit" :
                    header.StartsWith("Fractured ") ? "fractured" : header.StartsWith("Desecrated ") ? "desecrated" :
                    header.Contains("Forgemark",StringComparison.OrdinalIgnoreCase) ? "forgemarked" :
                    header.StartsWith("Corrupted ") ? "corrupted" :
                    header.StartsWith("Prefix ") || header.StartsWith("Suffix ") ? "explicit" :
                    header.StartsWith("Rune ") ? "rune" : header.StartsWith("Enchant ") ? "enchant" :
                    header.StartsWith("Crafted ") ? "crafted" : "unsupported";
                perfectBlock = IsPerfect(advanced.Skip(index + 1)
                    .TakeWhile(line => !line.StartsWith('{') && !line.StartsWith("--------")));
                continue;
            }
            if (original.StartsWith("Sockets: ", StringComparison.Ordinal))
            {
                var sockets = original[9..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (sockets.Length > 0 && sockets.All(s => s == "S"))
                    filters.Add(Numeric($"Augment sockets · {sockets.Length}", "equipment_filters", "total_augment_sockets", new(sockets.Length)));
                continue;
            }
            if (ItemStates.Any(state => state.Flag == original) || original is "Forgemarked" or "Unrevealed")
            {
                states.Add(original);
                continue;
            }
            var property = Regex.Match(original, @"^([^:]+):\s*\+?(\d+(?:\.\d+)?)");
            if (property.Success && Properties.TryGetValue(property.Groups[1].Value, out var definition) &&
                decimal.TryParse(property.Groups[2].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var min))
            {
                filters.Add(Numeric(original, definition.Group, definition.Field, new(min)));
                afterLevel |= definition.Field == "ilvl";
                continue;
            }
            if (!afterLevel || modifierSource == null && original.Contains(':')) continue;
            var display = RollRange.Replace(original, "${value}");
            var line = display;
            var source = modifierSource ?? "explicit";
            foreach (var suffix in new[] { "implicit", "rune", "enchant", "fractured", "desecrated", "crafted", "corrupted", "forgemarked" })
            {
                var marker = $" ({suffix})";
                if (!line.EndsWith(marker, StringComparison.OrdinalIgnoreCase)) continue;
                line = line[..^marker.Length];
                source = suffix;
                break;
            }
            var sourceLabel = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(source);
            if (source is "forgemarked" or "desecrated" or "fractured") states.Add(sourceLabel);
            if (source is not ("explicit" or "implicit" or "fractured" or "desecrated" or "rune" or "enchant" or "crafted"))
            {
                unsearchable.Add(new(source=="unsupported" ? "Special" : sourceLabel,line));
                continue;
            }
            var numbers = Number.Matches(line);
            PriceRange? value = null;
            if (numbers.Count == 1 && decimal.TryParse(numbers[0].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var minRoll)
                && minRoll >= 0 && !line.Contains(" reduced ", StringComparison.OrdinalIgnoreCase))
            {
                value = new(minRoll);
                pseudo.Add(line, minRoll);
            }
            bool perfect = perfectBlock && source is "explicit" or "fractured" or "desecrated";
            filters.Add(new PriceFilter(display, "stat:" + source, TradeMarket.Normalize(line), value, perfect)
                { Numeric = numbers.Count > 0, Perfect = perfect, Source = sourceLabel });
        }
        if (rarity is "normal" or "magic" or "rare" or "unique")
        {
            if (category != null && (category.StartsWith("armour.") || category.StartsWith("weapon.")) &&
                filters.All(filter => filter.Field != "quality"))
                filters.Add(Numeric("Quality · 0%", "type_filters", "quality", new(0)));
            foreach (var state in ItemStates)
            {
                bool present = item.Lines.Contains(state.Flag) || state.Flag == "Fractured Item" && filters.Any(f => f.Group == "stat:fractured")
                    || state.Flag == "Desecrated" && filters.Any(f => f.Group == "stat:desecrated");
                var match = state.Field == "identified" ? !present : present;
                filters.Add(new($"{state.Label} · {(present ? "Yes" : "No")}", "misc_filters", state.Field,
                    new PriceOption(match ? "true" : "false")));
            }
        }
        filters.AddRange(pseudo.Filters());
        return new(item.Name, filters.DistinctBy(f => (f.Group, f.Field)).ToArray(), item.BaseType, item.UniqueName, rarity == "magic")
        { States = states.ToArray(), Unsearchable = unsearchable.ToArray() };
    }

    private static bool IsPerfect(IEnumerable<string> lines)
    {
        bool hasVariableRoll = false;
        foreach (var line in lines)
        foreach (Match match in RollRange.Matches(line))
        {
            if (!Read("value",out var value) || !Read("low",out var low) || !Read("high",out var high) ||
                low < 0 || high < low || value != high) return false;
            hasVariableRoll |= low < high;
            bool Read(string group, out decimal amount) =>
                decimal.TryParse(match.Groups[group].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
        }
        return hasVariableRoll;
    }

    internal static PriceFilter Numeric(string label, string group, string field, PriceRange range) =>
        new(label, group, field, range) { Numeric = true };

    internal static string Query(IEnumerable<PriceFilter> selected, IReadOnlyDictionary<string,string> stats,
        string seller = "available", string? currency = null)
    {
        var query = new Dictionary<string, object?> { ["status"] = new { option = seller } };
        var groups = new Dictionary<string, Dictionary<string,object?>>();
        var modifiers = new List<object>();
        int count = 0;
        foreach (var filter in selected)
        {
            count++;
            if (filter.Group == "identity") query[filter.Field] = filter.Value;
            else if (filter.Group == "pseudo")
                modifiers.Add(new { id = filter.Field, value = filter.Value });
            else if (filter.Group.StartsWith("stat:", StringComparison.Ordinal))
            {
                var key = filter.Group[5..] + ":" + filter.Field;
                if (!stats.TryGetValue(key, out var id) && !stats.TryGetValue(key + " (local)", out id))
                    throw new NotSupportedException($"No unambiguous trade filter for {filter.Label}. Clear that filter to search.");
                modifiers.Add(filter.Value == null ? (object)new { id } : new { id, value = filter.Value });
            }
            else
            {
                if (!groups.TryGetValue(filter.Group, out var fields)) groups[filter.Group] = fields = [];
                fields[filter.Field] = filter.Value;
            }
        }
        if (count == 0) throw new NotSupportedException("Select at least one filter.");
        if (!string.IsNullOrEmpty(currency)) groups["trade_filters"] = new() { ["price"] = new { option = currency } };
        query["filters"] = groups.ToDictionary(g => g.Key, g => new { filters = g.Value });
        query["stats"] = new[] { new { type = "and", filters = modifiers } };
        return JsonSerializer.Serialize(new { query, sort = new { price = "asc" } });
    }

    internal static string CraftOfExileUrl(string raw) =>
        "https://beta.craftofexile.com/?game=poe2&eimport=" + Uri.EscapeDataString(raw);
}
