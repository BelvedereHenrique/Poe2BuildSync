using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

internal static class ItemAnalysis
{
    private static readonly IReadOnlyDictionary<string, string> EquipmentSlots =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Body Armours"] = "BodyArmour", ["Boots"] = "Boots", ["Helmets"] = "Helm",
            ["Gloves"] = "Gloves", ["Belts"] = "Belt", ["Rings"] = "Ring", ["Amulets"] = "Amulet",
            ["Shields"] = "Offhand", ["Bucklers"] = "Offhand", ["Foci"] = "Offhand", ["Quivers"] = "Offhand",
            ["Bows"] = "Weapon", ["Crossbows"] = "Weapon", ["Wands"] = "Weapon", ["Staves"] = "Weapon",
            ["Quarterstaves"] = "Weapon", ["Sceptres"] = "Weapon", ["Spears"] = "Weapon",
            ["One Hand Maces"] = "Weapon", ["Two Hand Maces"] = "Weapon",
            ["One Hand Axes"] = "Weapon", ["Two Hand Axes"] = "Weapon",
            ["One Hand Swords"] = "Weapon", ["Two Hand Swords"] = "Weapon",
            ["Daggers"] = "Weapon", ["Flails"] = "Weapon", ["Claws"] = "Weapon"
        };

    // Match a small set of explicit gear priorities and report the wording that triggered each match.
    private static readonly (string Label, string Note, string Modifier)[] StatPatterns =
    [
        ("Maximum life", @"\b(?:maximum life|life|health)\b", @"^\+\d+ to maximum life\b"),
        ("Movement speed", @"\bmovement speed\b", @"^\d+% increased movement speed\b"),
        ("Attack speed", @"\battack speed\b", @"^\d+% increased attack speed\b"),
        ("Cast speed", @"\bcast speed\b", @"^\d+% increased cast speed\b"),
        ("Elemental resistances", @"\belemental resistances?\b|(?<!fire )(?<!cold )(?<!lightning )(?<!chaos )\bresistances?\b", @"^\+\d+% to (?:all elemental|fire|cold|lightning) resistance"),
        ("Fire resistance", @"\bfire resistance\b", @"^\+\d+% to (?:fire|all elemental) resistance"),
        ("Cold resistance", @"\bcold resistance\b", @"^\+\d+% to (?:cold|all elemental) resistance"),
        ("Lightning resistance", @"\blightning resistance\b", @"^\+\d+% to (?:lightning|all elemental) resistance"),
        ("Chaos resistance", @"\bchaos resistance\b", @"^\+\d+% to chaos resistance"),
        ("Strength", @"\bstrength\b", @"^\+\d+ to (?:strength|all attributes)\b"),
        ("Dexterity", @"\bdexterity\b", @"^\+\d+ to (?:dexterity|all attributes)\b"),
        ("Intelligence", @"\bintelligence\b", @"^\+\d+ to (?:intelligence|all attributes)\b"),
        ("Spirit", @"\bspirit\b", @"^\+\d+ to spirit\b"),
        ("Maximum mana", @"\b(?:maximum )?mana\b", @"^\+\d+ to maximum mana\b"),
        ("Armour", @"\barmour\b", @"^(?:armour: \d|(?:\+\d+ to|\d+% increased) armour\b)"),
        ("Evasion", @"\bevasion\b", @"^(?:evasion rating: \d|(?:\+\d+ to|\d+% increased) evasion rating\b)"),
        ("Energy shield", @"\benergy shield\b", @"^(?:energy shield: \d|(?:\+\d+ to|\d+% increased) (?:maximum )?energy shield\b)")
    ];

    internal sealed record Item(string Name, string Class, string? BaseType, string? UniqueName, IReadOnlyList<string> Lines);
    internal sealed record Priority(string Label, string Evidence, bool IsMatch, bool Below = false,
        string? Attribute = null, string? Actual = null, string? Target = null, bool Informational = false)
    {
        public string Symbol => IsMatch ? "✓" : "○";
    }

    internal sealed record SlotComparison(string Heading, string? UniqueName, string? Notes, IReadOnlyList<Priority> Priorities,
        GuideEquipment? Reference = null)
    {
        public string GuideColumn => Reference is null ? "Guide priorities" : "Mobalytics gear";
        public string Summary => Reference is not null ? "Guide example · rolls are shown for comparison"
            : Priorities.Count == 0
            ? "Build Planner notes"
            : $"Build Planner notes · {Priorities.Count(priority => priority.IsMatch)} of {Priorities.Count} recognized priorities matched";
    }

    public static BuildVariant ReadVariant(string id, string fallbackName, string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var name = ReadString(root, "name") ?? fallbackName;
            var gear = new List<GearRecommendation>();
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("inventory_slots", out var slots) && slots.ValueKind == JsonValueKind.Array)
            {
                foreach (var slot in slots.EnumerateArray())
                {
                    var slotId = ReadString(slot, "inventory_id");
                    var unique = ReadString(slot, "unique_name");
                    var notes = ReadString(slot, "additional_text");
                    if (slotId is null || (unique is null && notes is null)) continue;

                    var levels = slot.TryGetProperty("level_interval", out var interval)
                        ? ReadLevelRange(interval)
                        : null;
                    gear.Add(new GearRecommendation(slotId, unique, notes, levels));
                }
            }
            return new BuildVariant(id, name, gear);
        }
        catch (JsonException)
        {
            return new BuildVariant(id, fallbackName, []);
        }
    }

    private static string? ReadString(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text &&
        !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static string? ReadLevelRange(JsonElement interval)
    {
        if (interval.ValueKind == JsonValueKind.Number && interval.TryGetUInt32(out var level))
            return level.ToString();
        if (interval.ValueKind == JsonValueKind.Array && interval.GetArrayLength() == 2 &&
            interval[0].ValueKind == JsonValueKind.Number && interval[0].TryGetUInt32(out var min) &&
            interval[1].ValueKind == JsonValueKind.Number && interval[1].TryGetUInt32(out var max))
            return $"{min}–{max}";
        return null;
    }

    public static Item? ParseItem(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 3 || !lines[0].StartsWith("Item Class: ", StringComparison.OrdinalIgnoreCase) ||
            !lines[1].StartsWith("Rarity: ", StringComparison.OrdinalIgnoreCase))
            return null;

        var rarity = lines[1]["Rarity: ".Length..];
        var isUnique = rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase);
        var hasSeparateBase = isUnique || rarity.Equals("Rare", StringComparison.OrdinalIgnoreCase);
        var baseType = hasSeparateBase ? (lines.Length > 3 && lines[3] != "--------" ? lines[3] : null) : lines[2];
        return new Item(lines[2], lines[0]["Item Class: ".Length..], baseType, isUnique ? lines[2] : null,
            lines[(hasSeparateBase && baseType is not null ? 4 : 3)..]);
    }

    internal static string[] SaveSlots(Item item) => EquipmentSlots.GetValueOrDefault(item.Class) switch
    {
        "Ring" => ["Ring1", "Ring2"],
        "Weapon" when item.Class is "Wands" or "Sceptres" or "Daggers" or "Claws" ||
            item.Class.StartsWith("One Hand ", StringComparison.OrdinalIgnoreCase)
            => ["Weapon1", "Offhand1", "Weapon2", "Offhand2"],
        "Weapon" => ["Weapon1", "Weapon2"],
        "Offhand" => ["Offhand1", "Offhand2"],
        null => [],
        var slot => [slot + "1"]
    };

    internal static IReadOnlyList<Priority> CompareSlot(Item? item, GuideEquipment reference)
    {
        item ??= new Item("", "", null, null, []);
        return CompareReference(item, reference, item.Lines.Select(line => (line, WithoutRollRanges(line))).ToArray(), null).Priorities;
    }

    public static IReadOnlyList<SlotComparison> Compare(Item item, BuildVariant variant)
    {
        EquipmentSlots.TryGetValue(item.Class, out var itemSlot);
        // Advanced clipboard text puts the possible roll range immediately after the actual value.
        // Match against the rolled stat while keeping the original line for display.
        var stats = item.Lines.Select(line => (Original: line, Rolled: WithoutRollRanges(line))).ToArray();
        var comparisons = new List<SlotComparison>();
        var knownSlots = variant.ReferenceGear.Select(reference => reference.Slot).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var reference in variant.ReferenceGear)
        {
            if (!MatchesSlot(item, itemSlot, reference.Slot, reference.IsUnique ? reference.Name : null)) continue;
            var notes = variant.Gear.Where(guide => guide.Slot.Equals(reference.Slot, StringComparison.OrdinalIgnoreCase))
                .Select(guide => PlainNotes(guide.Notes)).OfType<string>().Distinct().ToArray();
            comparisons.Add(CompareReference(item, reference, stats, notes.Length > 0 ? string.Join("\n\n", notes) : null));
        }

        foreach (var recommendation in variant.Gear)
        {
            if (knownSlots.Contains(recommendation.Slot) ||
                !MatchesSlot(item, itemSlot, recommendation.Slot, recommendation.UniqueName)) continue;
            var exactUnique = item.UniqueName is not null &&
                string.Equals(item.UniqueName, recommendation.UniqueName, StringComparison.OrdinalIgnoreCase);

            var heading = recommendation.LevelRange is { } levels
                ? $"{recommendation.Slot} · Level {levels}"
                : recommendation.Slot;
            var priorities = new List<Priority>();
            if (recommendation.UniqueName is { } unique)
                priorities.Add(new Priority(unique, exactUnique ? "Recommended unique" : "Different item", exactUnique));

            var notes = PlainNotes(recommendation.Notes);
            if (!string.IsNullOrEmpty(notes))
            {
                var rules = StatPatterns.Select(rule => (Rule: rule, Mention: Regex.Match(notes, rule.Note, RegexOptions.IgnoreCase)))
                    .Where(entry => entry.Mention.Success)
                    .OrderBy(entry => entry.Mention.Index);
                foreach (var (rule, _) in rules)
                {
                    var evidence = stats.Where(stat => Regex.IsMatch(stat.Rolled, rule.Modifier, RegexOptions.IgnoreCase))
                        .Select(stat => stat.Original)
                        .Distinct().ToArray();
                    priorities.Add(new Priority(rule.Label,
                        evidence.Length == 0 ? "No matching stat" : string.Join("\n", evidence), evidence.Length > 0));
                }
            }
            comparisons.Add(new SlotComparison(heading, recommendation.UniqueName, notes, priorities));
        }
        return comparisons;
    }

    private static bool MatchesSlot(Item item, string? itemSlot, string slot, string? uniqueName) =>
        (item.UniqueName is not null && item.UniqueName.Equals(uniqueName, StringComparison.OrdinalIgnoreCase)) ||
        slot.TrimEnd("0123456789".ToCharArray()).Equals(itemSlot, StringComparison.OrdinalIgnoreCase);

    private static string? PlainNotes(string? notes) =>
        notes is null ? null : Regex.Replace(notes, @"<[a-zA-Z]+(?:\([^<>]*\))?>\{|\}", "").Trim();

    private static SlotComparison CompareReference(Item item, GuideEquipment reference,
        IReadOnlyList<(string Original, string Rolled)> stats, string? notes)
    {
        var parsed = stats.Select(stat => (stat.Original, Modifier: ReadModifier(stat.Rolled))).ToArray();
        var priorities = new List<Priority>();
        if (reference.IsUnique || (reference.Stats.Count == 0 && reference.Modifiers.Count == 0 && reference.Requirements.Count == 0))
        {
            var identity = reference.IsUnique ? item.UniqueName : item.BaseType;
            var matches = reference.Name.Equals(identity, StringComparison.OrdinalIgnoreCase);
            var label = reference.IsUnique ? "Unique item" : "Base type";
            priorities.Add(new Priority(label, matches ? $"Matches {reference.Name}" : $"Your item: {identity ?? item.Name}", matches));
        }

        var itemProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var itemRequirements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        ReadItemProperties(item.Lines, itemProperties, itemRequirements);
        AddNamedStats(priorities, reference.Stats, itemProperties, requirements: false);

        foreach (var description in reference.Modifiers)
        {
            var guide = ReadModifier(WithoutRollRanges(description));
            var matches = parsed.Where(stat => stat.Modifier.Key.Equals(guide.Key, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var evidence = matches.Length == 0 ? "No equivalent modifier" : string.Join("\n", matches.Select(match => match.Original));
            if (guide.Range is { } target)
            {
                var rolled = matches.Length == 1 ? matches[0].Modifier.Range : null;
                var below = rolled is { } pair && (pair.Min < target.Min || pair.Max < target.Max);
                priorities.Add(new Priority(description, evidence, matches.Length > 0, below,
                    guide.Key.Replace("Adds # to # ", "Adds "), rolled?.ToString(), target.ToString()));
                continue;
            }
            if (guide.Roll is { } expected)
            {
                var actual = matches.Length == 1 ? matches[0].Modifier.Roll : null;
                if (actual.HasValue) evidence += RollDifference(actual.Value, expected, guide.IsPercent);
                string Format(decimal roll) => roll.ToString(CultureInfo.InvariantCulture) + (guide.IsPercent ? "%" : "");
                var attribute = guide.Key.Replace("+#", "#").Replace("-#", "#").Replace("#%", "#").Replace("#", "").Replace("  ", " ").Trim();
                if (attribute.StartsWith("to ")) attribute = attribute[3..];
                priorities.Add(new Priority(description, evidence, matches.Length > 0, actual < expected,
                    attribute, actual.HasValue ? Format(actual.Value) : null, Format(expected)));
                continue;
            }
            priorities.Add(new Priority(description, evidence, matches.Length > 0));
        }
        AddNamedStats(priorities, reference.Requirements, itemRequirements, requirements: true);

        var slot = reference.WeaponSet is { } set
            ? $"{(reference.Slot.StartsWith("Offhand", StringComparison.Ordinal) ? "Off hand" : "Main hand")} · Weapon set {set}"
            : reference.Slot;
        return new SlotComparison(slot, reference.IsUnique ? reference.Name : null, notes, priorities, reference);
    }

    private static void ReadItemProperties(IReadOnlyList<string> lines, Dictionary<string, string> properties,
        Dictionary<string, string> requirements)
    {
        var inRequirements = false;
        foreach (var line in lines)
        {
            if (line.StartsWith('{')) break;
            if (line.StartsWith("Item Level:", StringComparison.OrdinalIgnoreCase))
            {
                properties.TryAdd("Item Level", line["Item Level:".Length..].Trim());
                break;
            }
            if (line == "--------")
            {
                inRequirements = false;
                continue;
            }
            if (line.Equals("Requirements:", StringComparison.OrdinalIgnoreCase))
            {
                inRequirements = true;
                continue;
            }
            if (line.StartsWith("Requires:", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var part in line["Requires:".Length..].Split(',', StringSplitOptions.TrimEntries))
                {
                    var match = Regex.Match(part, @"^(?:Level\s+(?<level>\d+)|(?<value>\d+)\s+(?<name>\w+))", RegexOptions.IgnoreCase);
                    if (match.Groups["level"].Success) requirements.TryAdd("Level", match.Groups["level"].Value);
                    else if (match.Success) requirements.TryAdd(RequirementKey(match.Groups["name"].Value), match.Groups["value"].Value);
                }
                continue;
            }
            var split = line.IndexOf(':');
            if (split <= 0 || split == line.Length - 1) continue;
            var name = line[..split].Trim();
            var value = line[(split + 1)..].Trim();
            if (inRequirements) requirements.TryAdd(RequirementKey(name), value);
            else properties.TryAdd(name, value);
        }
    }

    private static string RequirementKey(string name) => name.ToLowerInvariant() switch
    {
        "str" => "Strength",
        "dex" => "Dexterity",
        "int" => "Intelligence",
        _ => name
    };

    private static void AddNamedStats(List<Priority> priorities, IReadOnlyList<GuideItemStat> guideStats,
        Dictionary<string, string> itemStats, bool requirements)
    {
        foreach (var stat in guideStats)
        {
            var key = requirements ? RequirementKey(stat.Name) : stat.Name;
            var label = $"{(requirements ? "Requires " : "")}{stat.Name}: {stat.Value}";
            var found = itemStats.TryGetValue(key, out var value);
            var evidence = found ? value! : "Not listed on item";
            var below = false;
            if (found && TryReadPropertyValue(value!, out var actual, out var itemPercent) &&
                TryReadPropertyValue(stat.Value, out var expected, out var guidePercent) && itemPercent == guidePercent)
            {
                evidence += RollDifference(actual, expected, guidePercent);
                below = !requirements && actual < expected;
            }
            priorities.Add(new Priority(label, evidence, found, below,
                (requirements ? "Requires " : "") + stat.Name, value, stat.Value,
                requirements || key.Equals("Item Level", StringComparison.OrdinalIgnoreCase)));
        }
    }

    private static bool TryReadPropertyValue(string text, out decimal amount, out bool percent)
    {
        var value = Regex.Replace(text.Trim(), @"\s+\((?:augmented|unmet)\)$", "", RegexOptions.IgnoreCase);
        percent = value.EndsWith('%');
        return decimal.TryParse(percent ? value[..^1] : value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    private static string RollDifference(decimal actual, decimal expected, bool percent)
    {
        var change = (actual - expected).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture);
        return percent ? $" ({change} pp vs guide)" : $" ({change} vs guide)";
    }

    private readonly record struct DamageRange(decimal Min, decimal Max)
    {
        public override string ToString() => FormattableString.Invariant($"{Min}–{Max}");
    }

    private readonly record struct Modifier(string Key, decimal? Roll, bool IsPercent, DamageRange? Range = null);

    private static Modifier ReadModifier(string line)
    {
        // Keep the modifier's wording and conditions, while discarding keyword links and
        // advanced clipboard annotations that aren't part of the stat.
        var text = Regex.Replace(line.Trim(), @"\[(?:[^|\[\]]+\|)?([^\[\]]+)\]", "$1");
        text = Regex.Replace(text,
            @"(?:\s+(?:[-–—]\s+Unscalable Value|\((?:implicit|enchant|rune|crafted|fractured|desecrated|corrupted|unique)\)))+\.?$",
            "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\s+", " ").TrimEnd('.');
        var range = Regex.Match(text, @"^Adds (\d+(?:\.\d+)?) to (\d+(?:\.\d+)?) (?<tail>.+)$", RegexOptions.IgnoreCase);
        if (range.Success &&
            decimal.TryParse(range.Groups[1].Value, CultureInfo.InvariantCulture, out var min) &&
            decimal.TryParse(range.Groups[2].Value, CultureInfo.InvariantCulture, out var max))
            return new Modifier($"Adds # to # {range.Groups["tail"].Value}", null, false, new DamageRange(min, max));

        var leading = Regex.Match(text, @"^(?<sign>[+\-−]?)(?<value>\d+(?:\.\d+)?|#|\(\d+(?:\.\d+)?\s*[-–—]\s*\d+(?:\.\d+)?\))(?<percent>%?)(?<tail> .+)$");
        if (leading.Success) return WithComparableRoll(text, leading, leading.Groups["percent"].Length > 0);

        // Some modifiers put the percentage after the subject, e.g.
        // "Ignites you inflict on Blinded targets deal Damage 93% faster".
        // A threshold or duration in a condition is kept as part of the key.
        var embedded = Regex.Matches(text,
            @"(?<= )(?<sign>[+\-−]?)(?<value>\d+(?:\.\d+)?|#|\(\d+(?:\.\d+)?\s*[-–—]\s*\d+(?:\.\d+)?\))(?=% (?:faster|slower|increased|reduced|more|less)\b)",
            RegexOptions.IgnoreCase);
        return embedded.Count == 1 ? WithComparableRoll(text, embedded[0], true) : new Modifier(text, null, false);
    }

    private static Modifier WithComparableRoll(string text, Match match, bool percent)
    {
        var sign = match.Groups["sign"];
        var value = match.Groups["value"];
        var normalizedSign = sign.Value.Replace('−', '-');
        var key = text[..sign.Index] + normalizedSign + "#" + text[(value.Index + value.Length)..];
        var roll = decimal.TryParse(normalizedSign + value.Value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : (decimal?)null;
        return new Modifier(key, roll, percent);
    }

    private static string WithoutRollRanges(string line) =>
        Regex.Replace(line, @"(?<=\d)\([-−]?\d+(?:\.\d+)?\s*[-–—]\s*[-−]?\d+(?:\.\d+)?\)", "");

    public static string NoRecommendations(Item item, BuildVariant variant) =>
        variant.Gear.Count == 0 && variant.ReferenceGear.Count == 0
            ? "This variant has no gear recommendations."
            : $"No gear recommendation found for {item.Class} in this variant.";

    public static string Describe(Item item, BuildVariant variant)
    {
        var comparisons = Compare(item, variant);
        if (comparisons.Count == 0) return NoRecommendations(item, variant);
        return string.Join("\n\n", comparisons.Select(comparison =>
        {
            var output = new StringBuilder(comparison.Heading);
            if (comparison.Reference is { } reference) output.Append($" · Guide example: {reference.Name}");
            foreach (var priority in comparison.Priorities)
                output.AppendLine().Append($"{priority.Symbol} {priority.Label} — {priority.Evidence}");
            if (!string.IsNullOrEmpty(comparison.Notes))
                output.AppendLine().AppendLine().Append(comparison.Notes);
            return output.ToString();
        }));
    }
}
