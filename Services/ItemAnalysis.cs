using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    internal sealed record Priority(string Label, string Evidence, bool IsMatch)
    {
        public string Symbol => IsMatch ? "✓" : "○";
    }

    internal sealed record SlotComparison(string Heading, string? UniqueName, string? Notes, IReadOnlyList<Priority> Priorities)
    {
        public string Summary => Priorities.Count == 0
            ? "Read the guide notes for this slot"
            : $"{Priorities.Count(priority => priority.IsMatch)} of {Priorities.Count} recognized priorities matched";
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

    public static IReadOnlyList<SlotComparison> Compare(Item item, BuildVariant variant)
    {
        EquipmentSlots.TryGetValue(item.Class, out var itemSlot);
        // Advanced clipboard text puts the possible roll range immediately after the actual value.
        // Match against the rolled stat while keeping the original line for display.
        var stats = item.Lines.Select(line => (Original: line, Rolled: WithoutRollRanges(line))).ToArray();
        var comparisons = new List<SlotComparison>();
        foreach (var recommendation in variant.Gear)
        {
            var exactUnique = item.UniqueName is not null &&
                string.Equals(item.UniqueName, recommendation.UniqueName, StringComparison.OrdinalIgnoreCase);
            var slot = recommendation.Slot.TrimEnd("0123456789".ToCharArray());
            if (!exactUnique && !slot.Equals(itemSlot, StringComparison.OrdinalIgnoreCase)) continue;

            var heading = recommendation.LevelRange is { } levels
                ? $"{recommendation.Slot} · Level {levels}"
                : recommendation.Slot;
            var priorities = new List<Priority>();
            if (recommendation.UniqueName is { } unique)
                priorities.Add(new Priority(unique, exactUnique ? "Recommended unique" : "Different item", exactUnique));

            var notes = recommendation.Notes is { } rawNotes
                ? Regex.Replace(rawNotes, @"<[a-zA-Z]+(?:\([^<>]*\))?>\{|\}", "").Trim()
                : null;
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

    private static string WithoutRollRanges(string line) =>
        Regex.Replace(line, @"(?<=\d)\([-−]?\d+(?:\.\d+)?\s*[-–—]\s*[-−]?\d+(?:\.\d+)?\)", "");

    public static string NoRecommendations(Item item, BuildVariant variant) =>
        variant.Gear.Count == 0
            ? "This variant’s export contains no gear recommendations."
            : $"No gear recommendation found for {item.Class} in this variant.";

    public static string Describe(Item item, BuildVariant variant)
    {
        var comparisons = Compare(item, variant);
        if (comparisons.Count == 0) return NoRecommendations(item, variant);
        return string.Join("\n\n", comparisons.Select(comparison =>
        {
            var output = new StringBuilder(comparison.Heading);
            foreach (var priority in comparison.Priorities)
                output.AppendLine().Append($"{priority.Symbol} {priority.Label} — {priority.Evidence}");
            if (!string.IsNullOrEmpty(comparison.Notes))
                output.AppendLine().AppendLine().Append(comparison.Notes);
            return output.ToString();
        }));
    }
}
