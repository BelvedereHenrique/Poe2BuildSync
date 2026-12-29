using System.Globalization;
using System.Text.RegularExpressions;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Crafting;

internal sealed record GuideSnapshot(Guid Build, string Variant, string Label, string? Revision, GuideEquipment Item)
{
    internal static GuideSnapshot From(BuildRegistration build, BuildVariant variant, GuideEquipment item, int set) =>
        new(build.Id, variant.Id, $"{Armour.GuideSlot(item.Slot)?.Name()} · {build.Name} · {variant.Name} · {item.Name}", build.RemoteStamp ?? build.LastSyncedUtc,
            item with { WeaponSet = item.WeaponSet ?? set });
}

internal sealed record Evidence(string Source, string Text, string? Header = null, string? Mod = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Fractured => Header?.Contains("Fractured",StringComparison.OrdinalIgnoreCase) == true;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Desecrated => Header?.Contains("Desecrated",StringComparison.OrdinalIgnoreCase) == true;
}
internal sealed record Inspection(string Raw, string Rarity, string Base, int Level, string[] Properties,
    string[] Requirements, string[] Flags, Evidence[] Rows);
internal sealed record Observation(Guid Id, DateTimeOffset Accepted, string BaseId, Inspection Item);
internal sealed record CraftDetails(Observation? Current = null, Evidence[]? Locks = null, GuideSnapshot? Guide = null,
    Evidence[]? Imported = null)
{
    internal bool LockLost(Inspection item) => Locks?.Any(l => !item.Rows.Contains(l)) == true;
    public bool AllowOmens { get; init; }
    public bool AllowReveals { get; init; }
    public bool AllowTiered { get; init; }
    public bool AllowBatch { get; init; }
    public bool AllowRemoval { get; init; }
    public string? Strategy { get; init; }
    public string? ReviewRequired { get; init; }
    public string? LastOutcome { get; init; }
    public LabSettings Lab { get; init; } = new();
}

internal static class InspectionReader
{
    private static readonly Regex Number = new(@"(?<roll>\d+(?:\.\d+)?)?(?:\((?<lo>\d+(?:\.\d+)?)\s*[-–—]\s*(?<hi>\d+(?:\.\d+)?)\))|(?<roll>\d+(?:\.\d+)?)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    internal sealed record Shape(string Key, List<(decimal Low, decimal High)> Values);

    internal static Shape Normalize(string text)
    {
        var values = new List<(decimal, decimal)>();
        text = Regex.Replace(text, @"\[(?:[^|\[\]]+\|)?([^\[\]]+)\]", "$1");
        text = Regex.Replace(text.Trim(), @"\s*(?:\r?\n|·)\s*", " · ");
        text = Regex.Replace(text, @"\s+", " ");
        var key = Number.Replace(text, match =>
        {
            decimal Read(string name) => decimal.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture);
            if (match.Groups["lo"].Success)
            {
                var a = Read("lo");
                var b = Read("hi");
                if (match.Groups["roll"].Success && (Read("roll") < Math.Min(a,b) || Read("roll") > Math.Max(a,b)))
                    throw new InvalidDataException("A roll falls outside its stated range. Check the original item.");
                values.Add((Math.Min(a,b), Math.Max(a,b)));
            }
            else values.Add((Read("roll"), Read("roll")));
            return "#";
        });
        return new(key, values);
    }

    internal static Affix[] Candidates(BootCatalog catalog, Evidence row, BootBase basis, int? level)
    {
        if (row.Source is not ("Prefix" or "Suffix" or "Explicit" or "Legacy" or "Unclassified")) return [];
        var input = Normalize(row.Text);
        var tier = Regex.Match(row.Header ?? "", @"\(Tier:\s*(\d+)\)");
        return catalog.Mods.Values.Where(mod =>
        {
            if (tier.Success && tier.Groups[1].Value != mod.Tier.ToString(CultureInfo.InvariantCulture)) return false;
            if ((row.Desecrated ? !mod.Natural && mod.Special != "Desecration" : !mod.Supported) ||
                row.Fractured && !mod.Natural || !mod.Tags.Contains(basis.Tags[0]) || mod.Level > level ||
                (row.Source is "Prefix" or "Suffix" && !mod.Side.Equals(row.Source, StringComparison.OrdinalIgnoreCase))) return false;
            var shape = Normalize(mod.Text);
            if (!shape.Key.Equals(input.Key, StringComparison.OrdinalIgnoreCase) || input.Values.Count != shape.Values.Count)
                return false;
            return input.Values.Zip(shape.Values).All(pair =>
                row.Header != null && pair.First.Low != pair.First.High
                    ? pair.First == pair.Second
                    : pair.First.Low <= pair.Second.High && pair.First.High >= pair.Second.Low);
        }).ToArray();
    }

    internal static BootBase[] Bases(BootCatalog catalog, string name, bool magic = false)
    {
        var exact = catalog.Bases.Where(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        var padded = $" {name} ";
        if (padded.Contains(" Runemastered ", StringComparison.OrdinalIgnoreCase)) return [];
        var runeforged = padded.Contains(" Runeforged ", StringComparison.OrdinalIgnoreCase);
        var hits = exact.Length > 0 || !magic ? exact : catalog.Bases.Where(b => b.Runeforged == runeforged &&
            padded.Contains($" {b.Name} ", StringComparison.OrdinalIgnoreCase)).ToArray();
        // A legacy base can share its name with one that still drops. The current one is the likelier match.
        return hits.Any(b => !b.Legacy) ? hits.Where(b => !b.Legacy).ToArray() : hits;
    }

    internal static Evidence[] GuideRows(GuideEquipment guide) =>
        guide.Sources?.Select(s => new Evidence(s.Kind, s.Text)).ToArray()
        ?? guide.Modifiers.Select(text => new Evidence("Legacy", text)).ToArray();

    internal static ArmourSlot DetectSlot(string raw)
    {
        var header = raw.TrimStart().Split('\n', 2)[0].Trim();
        foreach (var slot in Enum.GetValues<ArmourSlot>())
            if (header == $"Item Class: {slot.ItemClass()}") return slot;
        throw new InvalidDataException("Copy body armour, a helmet, gloves or boots in English.");
    }

    internal static Inspection Parse(string raw, ArmourSlot slot = ArmourSlot.Boots)
    {
        if (raw.Length > 32768) throw new InvalidDataException("Copy just one item.");
        var blocks = Regex.Split(raw.Replace("\r", "").Trim(), @"(?m)^-{6,}[ \t]*$")
            .Select(block => block.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(block => block.Length > 0).ToArray();
        if (blocks.Length < 2 || blocks[0].Length < 3 || blocks[0][0] != $"Item Class: {slot.ItemClass()}" ||
            !blocks[0][1].StartsWith("Rarity: ") || blocks.SelectMany(b => b).Count(s => s.StartsWith("Item Class:")) != 1)
            throw new InvalidDataException($"Copy one complete English {slot.Name()} item, including class and item level.");
        var rarity = blocks[0][1][8..];
        if (rarity is not ("Normal" or "Magic" or "Rare"))
            throw new InvalidDataException("Use normal, magic or rare armour. Unique items have separate modifiers.");
        var level = 0;
        var properties = new List<string>();
        var requirements = new List<string>();
        var flags = new List<string>();
        var rows = new List<Evidence>();
        foreach (var block in blocks.Skip(1))
        {
            if (block[0].StartsWith("Item Level: "))
            {
                if (level != 0 || block.Length != 1 || !int.TryParse(block[0][12..], out level) || level is < 1 or > 100)
                    throw new InvalidDataException("Invalid item level. Copy the full item again.");
                continue;
            }
            if (block[0].StartsWith("Requires") || block[0].StartsWith("Requirements"))
            {
                requirements.AddRange(block);
                continue;
            }
            if (level == 0 || block[0].StartsWith("Sockets:") || block[0].StartsWith("Quality:"))
            {
                properties.AddRange(block);
                continue;
            }
            for (int i = 0; i < block.Length; i++)
            {
                var line = block[i];
                if (line is "Corrupted" or "Mirrored" or "Unidentified" or "Fractured Item" or "Desecrated" or "Unmodifiable" or "Sanctified" or "Unrevealed")
                {
                    flags.Add(line);
                    continue;
                }
                if (!line.StartsWith('{'))
                {
                    var kind = line.EndsWith("(implicit)") ? "Implicit" : line.EndsWith("(rune)") ? "Rune" : "Unclassified";
                    rows.Add(new(kind, line));
                    continue;
                }
                if (!line.EndsWith('}')) throw new InvalidDataException("Incomplete modifier header.");
                var parts = new List<string>();
                while (i + 1 < block.Length && !block[i + 1].StartsWith('{')) parts.Add(block[++i]);
                if (parts.Count == 0) throw new InvalidDataException("Incomplete modifier block.");
                var source = Regex.Match(line, @"^\{\s*(Prefix|Suffix|Implicit|Rune|Enchant) Modifier\b").Groups[1].Value;
                if (Regex.IsMatch(line, @"^\{\s*Fractured (Prefix|Suffix) Modifier\b"))
                    source = line.Contains("Fractured Prefix") ? "Prefix" : "Suffix";
                if (Regex.IsMatch(line, @"^\{\s*Desecrated (Prefix|Suffix) Modifier\b"))
                    source = line.Contains("Desecrated Prefix") ? "Prefix" : "Suffix";
                if (source.Length == 0 || Regex.IsMatch(line, "Corrupted|Veiled|Unrevealed|Forgemark", RegexOptions.IgnoreCase) ||
                    line.Contains("Fractured") && line.Contains("Desecrated"))
                    source = "Special";
                rows.Add(new(source, string.Join(" · ", parts), line));
            }
        }
        if (level == 0 || (rarity != "Normal" && rows.Count == 0 && !flags.Contains("Unidentified")))
            throw new InvalidDataException("Missing item level or modifiers. Copy the complete item again.");
        return new(raw, rarity, blocks[0][^1], level, properties.ToArray(), requirements.ToArray(), flags.ToArray(), rows.ToArray());
    }
}
