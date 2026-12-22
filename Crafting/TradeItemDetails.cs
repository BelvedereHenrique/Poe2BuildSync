using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Poe2BuildSync.Crafting;

internal sealed record TradeModifier(string Source, string Text, string Side = "", string Tier = "")
{
    public bool IsSocketEffect => Source is "Rune" or "Socketed";
    public string? RollTooltip { get; init; }
}

internal sealed record TradeSocket(int Index, string? Name, string? Icon, bool Occupied = false);

internal sealed record TradeItemDetails(string[] Properties, string[] Requirements, string[] States, TradeModifier[] Modifiers)
{
    internal static readonly TradeItemDetails Empty = new([], [], [], []);
    internal TradeSocket[] Sockets { get; init; } = [];

    private static readonly (string Key, string Label)[] Flags =
    [
        ("corrupted","Corrupted"), ("twiceCorrupted","Twice corrupted"), ("fractured","Fractured"),
        ("desecrated","Desecrated"), ("sanctified","Sanctified"), ("mirrored","Mirrored"),
        ("forgemarked","Forgemarked"), ("forgeMarked","Forgemarked"), ("mutated","Mutated"),
        ("split","Split"), ("veiled","Veiled"), ("crafted","Crafted")
    ];

    private static readonly (string Key, string Label)[] ModifierArrays =
    [
        ("implicitMods","Implicit"), ("enchantMods","Enchant"), ("runeMods","Rune"),
        ("socketedMods","Socketed"), ("explicitMods","Explicit"), ("craftedMods","Crafted"),
        ("fracturedMods","Fractured"), ("desecratedMods","Desecrated"), ("mutatedMods","Mutated"),
        ("corruptedMods","Corrupted"), ("forgemarkMods","Forgemarked"), ("forgemarkedMods","Forgemarked"),
        ("sanctifiedMods","Sanctified"), ("veiledMods","Veiled")
    ];

    internal static TradeItemDetails Parse(JsonElement item)
    {
        var states = new HashSet<string>();
        foreach (var (key, label) in Flags)
            if (True(item,key)) states.Add(label);
        if (item.TryGetProperty("identified",out var identified) && identified.ValueKind == JsonValueKind.False)
            states.Add("Unidentified");
        var mods = new List<TradeModifier>();
        foreach (var (key, label) in ModifierArrays)
        foreach (var entry in Array(item,key))
        {
            var text = entry.ValueKind switch
            {
                JsonValueKind.String => entry.GetString(),
                JsonValueKind.Object => ReadText(entry,"description") ?? ReadText(entry,"text"),
                _ => null
            };
            if (string.IsNullOrWhiteSpace(text)) continue;
            var source = label;
            if (entry.ValueKind == JsonValueKind.Object)
            {
                var tags = Array(entry,"flags").Where(flag=>flag.ValueKind==JsonValueKind.String)
                    .Select(flag=>flag.GetString()).Append(ReadText(entry,"domain"))
                    .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                var flags = entry.TryGetProperty("flags",out var flagObject) ? flagObject : default;
                var labels = Flags.Where(flag=>tags.Contains(flag.Key) || True(entry,flag.Key) || True(flags,flag.Key))
                    .Select(flag=>flag.Label).Distinct().ToArray();
                if (labels.Length != 0) source = string.Join(" · ",labels);
                foreach (var state in labels) states.Add(state);
            }
            if (Flags.Any(flag=>flag.Label==source)) states.Add(source);
            var details = Array(entry,"mods").ToArray();
            var tiers = details.Select(detail=>ReadText(detail,"tier")).OfType<string>()
                .Select(tier=>tier.Trim().ToUpperInvariant()).Where(tier=>Regex.IsMatch(tier,@"^[PST][1-9]\d*$"))
                .Distinct().ToArray();
            var sides = tiers.Where(tier=>tier[0] is 'P' or 'S').Select(tier=>tier[0]).Distinct().ToArray();
            var side = sides.Length == 1 ? (sides[0] == 'P' ? "Prefix" : "Suffix") : "";
            mods.Add(new TradeModifier(source,Clean(text),side,string.Join(" + ",tiers))
                { RollTooltip = RollTooltip(details) });
        }
        return new(ReadProperties(item,"properties").Concat(ReadProperties(item,"additionalProperties")).Distinct().ToArray(),
            ReadProperties(item,"requirements").ToArray(),states.ToArray(),mods.Distinct().ToArray())
            { Sockets = ReadSockets(item) };
    }

    private static string? RollTooltip(IEnumerable<JsonElement> details)
    {
        var lines = new List<string>();
        foreach (var detail in details)
        {
            var ranges = new List<string>();
            foreach (var magnitude in Array(detail,"magnitudes"))
            {
                if (!TryMagnitude(magnitude,"min",out var min) || !TryMagnitude(magnitude,"max",out var max) || min > max)
                    continue;
                ranges.Add(min == max ? min.ToString(CultureInfo.InvariantCulture) :
                    FormattableString.Invariant($"{min}–{max}"));
            }
            if (ranges.Count == 0) continue;
            var tier = ReadText(detail,"tier");
            lines.Add($"{(string.IsNullOrWhiteSpace(tier) ? "Tier range" : tier.Trim())} · {string.Join("  /  ",ranges)}");
        }
        return lines.Count == 0 ? null : string.Join("\n",lines);
    }

    private static bool TryMagnitude(JsonElement magnitude, string key, out decimal amount)
    {
        amount = 0;
        if (magnitude.ValueKind != JsonValueKind.Object || !magnitude.TryGetProperty(key,out var value)) return false;
        return value.ValueKind == JsonValueKind.Number ? value.TryGetDecimal(out amount) :
            value.ValueKind == JsonValueKind.String &&
            decimal.TryParse(value.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out amount);
    }

    private static TradeSocket[] ReadSockets(JsonElement item)
    {
        var slots = Array(item,"sockets").ToArray();
        var runeSlots = Enumerable.Range(0, slots.Length).Where(i=>ReadText(slots[i],"type") == "rune").ToArray();
        if (runeSlots.Length == 0) return [];
        var augments = Array(item,"socketedItems").ToArray();
        var assigned = new Dictionary<int,JsonElement>();
        var unassigned = new List<JsonElement>();
        foreach (var augment in augments)
        {
            if (augment.ValueKind != JsonValueKind.Object) continue;
            if (augment.TryGetProperty("socket",out var index) && index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out int slot))
            {
                if (runeSlots.Contains(slot)) assigned.TryAdd(slot,augment);
            }
            else unassigned.Add(augment);
        }
        // The positional representation may include non-rune entries or empty slots.
        // Only use it when the positions are explicit or the occupied slots are known.
        if (augments.Length == slots.Length)
        {
            foreach (int slot in runeSlots)
                if (augments[slot].ValueKind == JsonValueKind.Object && !augments[slot].TryGetProperty("socket",out _))
                    assigned.TryAdd(slot,augments[slot]);
        }
        else
        {
            var occupied = runeSlots.Where(slot=>!assigned.ContainsKey(slot) && ReadText(slots[slot],"item") is not null).ToArray();
            if (occupied.Length == unassigned.Count)
                for (int i = 0; i < occupied.Length; i++) assigned.Add(occupied[i],unassigned[i]);
        }
        return runeSlots.Select(slot=>
        {
            var augment = assigned.GetValueOrDefault(slot);
            var name = new[] { ReadText(augment,"name"), ReadText(augment,"typeLine"), ReadText(augment,"baseType") }
                .FirstOrDefault(name=>!string.IsNullOrWhiteSpace(name));
            var icon = ReadText(augment,"socketedIcon") ?? ReadText(augment,"icon");
            return new TradeSocket(slot,name,icon,
                !string.IsNullOrWhiteSpace(ReadText(slots[slot],"item")) || name != null || icon != null);
        }).ToArray();
    }

    private static IEnumerable<string> ReadProperties(JsonElement item,string key)
    {
        foreach (var property in Array(item,key))
        {
            var name = Clean(ReadText(property,"name") ?? "");
            var values = Array(property,"values").Where(value=>value.ValueKind==JsonValueKind.Array && value.GetArrayLength()>0)
                .Select(value=>value[0].ValueKind==JsonValueKind.String ? Clean(value[0].GetString()!) : "").ToArray();
            if (values.Length == 0) { if (name.Length != 0) yield return name; continue; }
            if (property.TryGetProperty("displayMode",out var mode) && mode.ValueKind == JsonValueKind.Number &&
                mode.TryGetInt32(out int displayMode) && displayMode == 3)
            {
                yield return Regex.Replace(name,@"\{(\d+)\}",match=>int.TryParse(match.Groups[1].Value,out int index) &&
                    index < values.Length ? values[index] : match.Value);
                continue;
            }
            yield return name.Length == 0 ? string.Join(" · ",values) : $"{name} · {string.Join(" / ",values)}";
        }
    }

    private static IEnumerable<JsonElement> Array(JsonElement parent,string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key,out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray() : [];
    private static string? ReadText(JsonElement parent,string key) => parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(key,out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool True(JsonElement parent,string key) => parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(key,out var value) && value.ValueKind == JsonValueKind.True;
    private static string Clean(string text) => Regex.Replace(text,@"\[(?:[^|\]]+\|)?([^\]]+)\]","$1");
}
