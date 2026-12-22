using System.Text.Json.Nodes;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

internal static class MobalyticsEquipment
{
    private const string ItemFields =
        "commonItem { name isUnique stats { name value } requirements { name value } " +
        "implicitDescriptions { description } explicitDescriptions { description } }";

    private static readonly (string Field, string Slot)[] ArmourAndAccessories =
    [
        ("helmet", "Helm1"), ("body", "BodyArmour1"), ("gloves", "Gloves1"), ("boots", "Boots1"),
        ("amulet", "Amulet1"), ("leftRing", "Ring1"), ("rightRing", "Ring2"), ("belt", "Belt1")
    ];

    private static readonly (string Field, string Slot)[] Weapons = [("mainHand", "Weapon"), ("offHand", "Offhand")];

    public static string Selection { get; } =
        string.Join(" ", ArmourAndAccessories.Select(slot => $"{slot.Field} {{ {ItemFields} }}")
            .Concat(Weapons.Select(slot => $"{slot.Field} {{ set1 {{ {ItemFields} }} set2 {{ {ItemFields} }} }}")));

    public static Dictionary<string, IReadOnlyList<GuideEquipment>> ReadVariants(JsonNode? variants)
    {
        var result = new Dictionary<string, IReadOnlyList<GuideEquipment>>(StringComparer.Ordinal);
        if (variants is not JsonArray array) return result;

        foreach (var variant in array.OfType<JsonObject>())
        {
            if (ReadString(variant["id"]) is not { } id || variant["equipment"] is not JsonObject equipment) continue;
            var gear = new List<GuideEquipment>();
            foreach (var (field, slot) in ArmourAndAccessories)
                AddItem(gear, equipment[field], slot, null);
            foreach (var (field, slot) in Weapons)
            {
                if (equipment[field] is not JsonObject weapon) continue;
                AddItem(gear, weapon["set1"], slot + "1", 1);
                AddItem(gear, weapon["set2"], slot + "2", 2);
            }
            if (gear.Count > 0) result[id] = gear;
        }
        return result;
    }

    private static void AddItem(List<GuideEquipment> gear, JsonNode? slot, string slotId, int? weaponSet)
    {
        if (slot is not JsonObject slotData || slotData["commonItem"] is not JsonObject item ||
            ReadString(item["name"]) is not { } name) return;

        var unique = item["isUnique"] is JsonValue flag && flag.TryGetValue<bool>(out var value) && value;
        var mods = ReadDescriptions(item["implicitDescriptions"]).Select(text => new GuideModifier("Implicit", text))
            .Concat(ReadDescriptions(item["explicitDescriptions"]).Select(text => new GuideModifier("Explicit", text))).ToArray();
        gear.Add(new GuideEquipment(slotId, weaponSet, name, unique, mods.Select(row => row.Text).ToArray())
        {
            Sources = mods,
            Stats = ReadStats(item["stats"]),
            Requirements = ReadStats(item["requirements"])
        });
    }

    private static IReadOnlyList<GuideItemStat> ReadStats(JsonNode? node)
    {
        if (node is not JsonArray array) return [];
        var stats = new List<GuideItemStat>();
        foreach (var stat in array.OfType<JsonObject>())
        {
            if (ReadString(stat["name"]) is { } name && ReadString(stat["value"]) is { } value)
                stats.Add(new GuideItemStat(name, value));
        }
        return stats;
    }

    private static IEnumerable<string> ReadDescriptions(JsonNode? node) =>
        node is JsonArray array
            ? array.OfType<JsonObject>().Select(mod => ReadString(mod["description"])).OfType<string>()
            : [];

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}
