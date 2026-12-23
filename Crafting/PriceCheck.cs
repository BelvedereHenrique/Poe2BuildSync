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
internal enum PriceStatScope { Unknown, Local, Global }

internal sealed record PriceFilter(string Label, string Group, string Field, object? Value, bool Default = false)
{
    internal bool Numeric { get; init; }
    internal bool Perfect { get; init; }
    internal string? Source { get; init; }
    internal PriceStatScope Scope { get; init; }
    internal string? KnownTradeId { get; init; }
    internal string? TradeCategory { get; init; }
    internal string? RolledText { get; init; }
}

internal sealed record PriceItem(string Name, PriceFilter[] Filters, string? BaseType, string? UniqueName, bool Magic)
{
    internal TradeModifier[] Unsearchable { get; init; } = [];
    internal string[] GrantedSkills { get; init; } = [];
    internal string[] States { get; init; } = [];
    private static readonly Regex UnscalableAnnotation = new(@"\s+[-–—]\s+Unscalable Value$", RegexOptions.IgnoreCase);
    private static readonly Regex RollRange = new(
        @"(?<value>[+-]?\d+(?:\.\d+)?)\(\s*(?<low>[+-]?\d+(?:\.\d+)?)\s*[-–—]\s*(?<high>[+-]?\d+(?:\.\d+)?)\s*\)");
    private static readonly Regex Number = new(@"[+-]?\d+(?:\.\d+)?");
    private static readonly Regex TabletUses = new(@"^(?<uses>\d+) uses? remaining$", RegexOptions.IgnoreCase);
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
        ["Daggers"] = "weapon.dagger", ["Quivers"] = "armour.quiver", ["Sceptres"] = "weapon.sceptre",
        ["One Hand Swords"] = "weapon.onesword", ["Two Hand Swords"] = "weapon.twosword",
        ["One Hand Axes"] = "weapon.oneaxe", ["Two Hand Axes"] = "weapon.twoaxe",
        ["One Hand Maces"] = "weapon.onemace", ["Two Hand Maces"] = "weapon.twomace",
        ["Spears"] = "weapon.spear", ["Claws"] = "weapon.claw", ["Flails"] = "weapon.flail",
        ["Warstaves"] = "weapon.warstaff", ["Quarterstaves"] = "weapon.warstaff",
        ["Foci"] = "armour.focus", ["Focuses"] = "armour.focus", ["Bucklers"] = "armour.buckler",
        ["Talismans"] = "weapon.talisman", ["Fishing Rods"] = "weapon.rod",
        ["Tablets"] = "map.tablet", ["Tablet"] = "map.tablet", ["Precursor Tablets"] = "map.tablet"
    };
    private static readonly Dictionary<string, string> TabletEncounters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Abyss Tablet"] = "Adds Abysses to a Map",
        ["Breach Tablet"] = "Adds an Otherworldy Breach to a Map",
        ["Delirium Tablet"] = "Adds a Mirror of Delirium to a Map",
        ["Expedition Tablet"] = "Adds a Kalguuran Expedition to a Map",
        ["Irradiated Tablet"] = "Adds Irradiated to a Map",
        ["Overseer Tablet"] = "Empowers the Map Boss of a Map",
        ["Ritual Tablet"] = "Adds Ritual Altars to a Map",
        ["Temple Tablet"] = "Adds Vaal Beacons to a Map"
    };

    internal static PriceItem? Parse(string raw)
    {
        if (raw.Length > 32768 || ItemAnalysis.ParseItem(raw) is not { } item || item.Name.StartsWith("--")) return null;
        var rarity = raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)[1][8..].ToLowerInvariant();
        var filters = new List<PriceFilter>();
        var unsearchable = new List<TradeModifier>();
        var grantedSkills = new List<string>();
        var states = new HashSet<string>();
        Categories.TryGetValue(item.Class, out var category);
        bool tablet = category == "map.tablet";
        var baseType = item.BaseType;
        if (tablet && rarity == "magic")
        {
            var matches = TabletEncounters.Keys.Where(name =>
                $" {item.Name} ".Contains($" {name} ", StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches is [var match]) baseType = match;
        }
        var hasBaseFilter = baseType != null && (rarity != "magic" || tablet && TabletEncounters.ContainsKey(baseType));
        if (hasBaseFilter)
            filters.Add(new($"Base type · {baseType}", "identity", "type", baseType, true));
        if (item.UniqueName != null) filters.Add(new(item.UniqueName, "identity", "name", item.UniqueName, true));
        var needsDefault = !hasBaseFilter && item.UniqueName == null;
        if (category != null)
            filters.Add(new($"Class · {item.Class}", "type_filters", "category", new { option = category }, needsDefault));
        if (rarity is "normal" or "magic" or "rare" or "unique")
            filters.Add(new($"Rarity · {rarity}", "type_filters", "rarity", new { option = rarity }, needsDefault && category == null));

        var afterLevel = false;
        var inRequirements = false;
        var sawUniqueModifiers = false;
        var pastUniqueModifiers = false;
        string? modifierSource = null;
        bool perfectBlock = false;
        var advanced = item.Lines.ToArray();
        var properties = advanced.TakeWhile(line => !line.StartsWith("Item Level:",StringComparison.Ordinal)).ToArray();
        var pseudo = new PricePseudoTotals();
        for (int index = 0; index < advanced.Length; index++)
        {
            var original = advanced[index];
            if (original.StartsWith("--------"))
            {
                pastUniqueModifiers = sawUniqueModifiers;
                modifierSource = null;
                inRequirements = perfectBlock = false;
                continue;
            }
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
                    header.StartsWith("Prefix ") || header.StartsWith("Suffix ") ||
                    header.StartsWith("Unique Modifier", StringComparison.OrdinalIgnoreCase) ? "explicit" :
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
            if (original.StartsWith("Grants Skill:", StringComparison.OrdinalIgnoreCase))
            {
                grantedSkills.Add(original);
                continue;
            }
            if (tablet && TryTabletFilter(advanced, ref index) is { } tabletFilter)
            {
                filters.Add(tabletFilter);
                continue;
            }
            if (tablet && original == "Can be used in a personal Map Device to add modifiers to a Map.") continue;
            var property = Regex.Match(original, @"^([^:]+):\s*\+?(\d+(?:\.\d+)?)");
            if (property.Success && Properties.TryGetValue(property.Groups[1].Value, out var definition) &&
                decimal.TryParse(property.Groups[2].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var min))
            {
                filters.Add(Numeric(original, definition.Group, definition.Field, new(min)));
                afterLevel |= definition.Field == "ilvl";
                continue;
            }
            if (!afterLevel || modifierSource == null && original.Contains(':')) continue;
            var unscalable = UnscalableAnnotation.IsMatch(original);
            var display = RollRange.Replace(UnscalableAnnotation.Replace(original, ""), "${value}");
            var line = display;
            var source = modifierSource;
            foreach (var suffix in new[] { "implicit", "rune", "enchant", "fractured", "desecrated", "crafted", "corrupted", "forgemarked", "unique" })
            {
                var marker = $" ({suffix})";
                if (!line.EndsWith(marker, StringComparison.OrdinalIgnoreCase)) continue;
                line = line[..^marker.Length];
                source = suffix == "unique" ? "explicit" : suffix;
                if (suffix == "unique") display = line;
                break;
            }
            // Both clipboard formats put the unique's flavour in a separate, unmarked section.
            if (source == null && pastUniqueModifiers) continue;
            source ??= "explicit";
            sawUniqueModifiers |= item.UniqueName != null && source == "explicit";
            var sourceLabel = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(source);
            if (source is "forgemarked" or "desecrated" or "fractured") states.Add(sourceLabel);
            if (source is not ("explicit" or "implicit" or "fractured" or "desecrated" or "rune" or "enchant" or "crafted"))
            {
                unsearchable.Add(new(source=="unsupported" ? "Special" : sourceLabel,line));
                continue;
            }
            var numbers = Number.Matches(line);
            PriceRange? value = null;
            if (!unscalable && numbers.Count == 1 && decimal.TryParse(numbers[0].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var minRoll)
                && minRoll >= 0 && !line.Contains(" reduced ", StringComparison.OrdinalIgnoreCase))
            {
                value = new(minRoll);
                pseudo.Add(line, minRoll);
            }
            bool perfect = perfectBlock && source is "explicit" or "fractured" or "desecrated";
            var shape = TradeMarket.Normalize(line);
            var knownTradeId = rarity is "magic" or "rare" ? VerifiedTradeStats.EquipmentSpiritId(source, shape, category) : null;
            filters.Add(new PriceFilter(display, "stat:" + source, shape, value, perfect)
                { Numeric = !unscalable && numbers.Count > 0, Perfect = perfect, Source = sourceLabel,
                  Scope = ScopeFor(shape, category, properties), KnownTradeId = knownTradeId,
                  TradeCategory = category, RolledText = line });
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
        return new(item.Name, CombineFilters(filters).ToArray(), baseType, item.UniqueName, rarity == "magic")
        { States = states.ToArray(), Unsearchable = unsearchable.ToArray(), GrantedSkills = grantedSkills.Distinct().ToArray() };
    }

    private static PriceFilter? TryTabletFilter(string[] lines, ref int index)
    {
        static string WithoutImplicit(string line) => line.EndsWith(" (implicit)", StringComparison.OrdinalIgnoreCase)
            ? line[..^" (implicit)".Length] : line;
        static int? Uses(string line) => int.TryParse(TabletUses.Match(WithoutImplicit(line)).Groups["uses"].Value,
            NumberStyles.None, CultureInfo.InvariantCulture, out var uses) ? uses : null;

        var current = WithoutImplicit(lines[index]);
        if (Uses(current) is int remaining)
            return Numeric($"{remaining} uses remaining", "pseudo", "pseudo.pseudo_number_of_uses_remaining", new(remaining));
        var encounter = current.Equals("Adds an Otherworldly Breach to a Map", StringComparison.OrdinalIgnoreCase)
            ? TabletEncounters["Breach Tablet"]
            : TabletEncounters.Values.FirstOrDefault(value => value.Equals(current, StringComparison.OrdinalIgnoreCase));
        if (encounter == null) return null;

        // The trade catalog uses the singular form for every numerical roll.
        var shape = TradeMarket.Normalize($"{encounter} # use remaining");
        if (index + 1 >= lines.Length || Uses(lines[index + 1]) is not int count)
            return new(current, "stat:implicit", shape, null) { Source = "Implicit", TradeCategory = "map.tablet" };

        index++;
        return Numeric($"{current} · {count} {(count == 1 ? "use" : "uses")} remaining",
            "stat:implicit", shape, new(count)) with
        {
            Source = "Implicit", TradeCategory = "map.tablet",
            RolledText = FormattableString.Invariant($"{encounter} {count} use remaining")
        };
    }

    // The trade catalog shares these exact descriptions between local and global IDs.
    // Weapon properties belong to the martial weapon itself, while flat defences are
    // local only when the corresponding defence is present on the equipment.
    private static PriceStatScope ScopeFor(string shape, string? category, string[] properties)
    {
        bool Has(string property) => properties.Any(line => line.StartsWith(property + ":",StringComparison.OrdinalIgnoreCase));
        PriceStatScope Scope(bool local) => local ? PriceStatScope.Local : PriceStatScope.Global;
        bool martial = Has("Physical Damage") || Has("Elemental Damage") || Has("Attacks per Second");
        bool armour = category?.StartsWith("armour.",StringComparison.Ordinal) == true && category != "armour.quiver";
        return shape switch
        {
            "#% increased attack speed" or "# to accuracy rating" => Scope(martial),
            "#% increased armour" or "# to armour" => Scope(armour && Has("Armour")),
            "#% increased evasion rating" or "# to evasion rating" => Scope(armour && Has("Evasion Rating")),
            "# to maximum energy shield" or "#% increased energy shield" => Scope(armour && Has("Energy Shield")),
            "#% increased block chance" => Scope(armour && (Has("Block Chance") || Has("Chance to Block"))),
            _ => PriceStatScope.Unknown
        };
    }

    private static IEnumerable<PriceFilter> CombineFilters(IEnumerable<PriceFilter> filters)
    {
        foreach (var group in filters.GroupBy(filter=>(filter.Group,filter.Field,filter.Scope)))
        {
            var first = group.First();
            if (group.Count() == 1 || !group.Key.Group.StartsWith("stat:",StringComparison.Ordinal) ||
                group.Key.Field is not ("# to accuracy rating" or "# to armour" or "# to evasion rating" or "# to maximum energy shield") ||
                group.Any(filter => filter.Value is not PriceRange { Min: not null }))
            {
                yield return first;
                continue;
            }
            decimal total = group.Sum(filter=>((PriceRange)filter.Value!).Min!.Value);
            var label = FormattableString.Invariant($"+{total}") + Number.Replace(first.Label,"",1) + " · combined";
            yield return first with { Label = label, Value = new PriceRange(total),
                Perfect = group.All(filter=>filter.Perfect), Default = group.All(filter=>filter.Perfect) };
        }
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

    internal static string Query(IEnumerable<PriceFilter> selected, IReadOnlyDictionary<string,TradeStat[]> stats,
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
                var id = VerifiedTradeStats.Resolve(stats, filter.Group[5..], filter.Field, filter.Scope,
                    filter.TradeCategory, filter.RolledText, filter.KnownTradeId);
                if (string.IsNullOrEmpty(id))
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
