using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed record BootBase(string Id, string Name, int Drop, string[] Tags)
{
    // Some bases exist only as the base of a unique item, so no normal, magic or rare copy can be crafted.
    // The export marks most of them in the identifier. The single three-attribute base is the base of Ab Aeterno.
    // The catalog drops them on load.
    public bool UniqueOnly => Id.Contains("Unique", StringComparison.Ordinal) || Tags is ["str_dex_int_armour", ..];
    // Bases from the removed Cruel difficulty. On 22 December 2026 the trade site listed none of the 20 distinct
    // names in the league, and none of the one checked in Standard. A scanned copy is still accepted.
    public bool Legacy => Id.EndsWith("Cruel", StringComparison.Ordinal);
    public string Label => $"{Name} · drop {Drop}";
}

internal sealed record Affix(string Id, string Family, string[] Groups, string Side, int Level,
    string[] Tags, string[] Stats, string Text, int Tier)
{
    public string? Special { get; init; }
    public bool Fractured { get; init; }
    public bool Desecrated { get; init; }
    public bool Natural => Special == null && Side is "prefix" or "suffix";
    public bool Supported => Natural || Special is "Essence of Horror" or "Mystic Alloy" or "Cyclonic Alloy" or "Expansive Alloy" or "Sovereign Alloy";
    public string Label => Natural ? $"T{Tier}  ·  {Text}" : Text;
    public string? Alternative { get; init; }
    public string Source => Special != null ? $"{Side} · {Special}" : Natural
        ? $"{Side}  ·  iLvl {Level}+" + (Alternative == null ? "" : $"\n{Alternative}")
        : $"{Side}  ·  Unknown";
    public string Detail => $"{Id} · {string.Join(", ", Groups)}";
    public string? BlockedReason { get; init; }
}

internal sealed record Target(string Version, string? BaseId, int? Level, string[] Mods);
internal enum PoolStatus { Empty, Eligible, Conflict, Unknown }
internal sealed record PoolResult(PoolStatus Status, string Reason, BootBase[] Bases, int Minimum);

internal sealed partial class BootCatalog
{
    internal sealed record Socket(string Name, string Text);
    internal sealed record Material(string Id, string Class, string Name);
    internal sealed record Mechanics(string Version, string[] Materials, Affix[] Sources, Socket[] Sockets,
        Dictionary<string,string> MarketIds, Material[] Inventory);
    public Mechanics Rules { get; }
    private sealed record Export(string Version, BootBase[] Bases, Affix[] Affixes);
    public string Version { get; }
    public BootBase[] Bases { get; }
    // Bases a new craft can start from. Bases holds everything a scanned item can be.
    internal BootBase[] Craftable => Bases.Where(b => !b.Legacy).ToArray();
    public IReadOnlyDictionary<string, Affix> Mods { get; }

    public RuleDelta? Changes { get; }
    internal bool Enabled(CraftMethod method) => Changes == null ||
        !method.Materials.Any(m=>Changes.Disabled.Contains(m));

    public BootCatalog(RuleDelta? changes = null)
    {
        using var stream = typeof(BootCatalog).Assembly.GetManifestResourceStream("Poe2BuildSync.Crafting.Boots.json");
        var data = JsonSerializer.Deserialize<Export>(stream!)!;
        Version = data.Version;
        Bases = data.Bases.Where(b => !b.UniqueOnly).OrderBy(b => b.Name).ThenBy(b => b.Drop).ToArray();
        // Keep this frequently requested stat searchable even though it has no ordinary boot source.
        var spell = new Affix("query:spell_skill_gem_level_+:2", "Spell levels", [], "Special source", 0,
            [], ["spell_skill_gem_level_+"], "+2 to Level of all Spell Skills", 0);
        using var rules = typeof(BootCatalog).Assembly.GetManifestResourceStream("Poe2BuildSync.Crafting.Mechanics.json");
        Rules = JsonSerializer.Deserialize<Mechanics>(rules!)!;
        if (Rules.Version != Version) throw new InvalidOperationException("Crafting data versions disagree.");
        // Conquerors of Wraeclast forging materials. They are traded on the exchange but missing from the generated market list.
        foreach (var item in Rules.Inventory.Where(i => i.Name is "Scarlet Hide" or "Incurable Hide" or "Undying Hide"))
            Rules.MarketIds.TryAdd(item.Id, item.Name);
        var alternatives = BootActions.All.Where(m => m.Grants != null && m.Omen == null)
            .SelectMany(m => m.Grants!.Split('|').Select(id => (id, m)))
            .ToDictionary(pair => pair.id, pair => pair.m.Currency +
                (pair.m.Removes ? " · removal risk" : pair.m.Currency.Contains("Infinite") ? " · an attribute this base can roll" : " · magic upgrade"));
        Mods = data.Affixes.Select(a => a with { Alternative = alternatives.GetValueOrDefault(a.Id) })
            .Concat(Rules.Sources).Append(spell).ToDictionary(a => a.Id);
        if (changes != null)
        {
            changes.Validate(this);
            Changes = changes;
            Version += "+" + changes.Revision;
            Mods = Mods.Values.Select(a => changes.MinimumLevels.TryGetValue(a.Id,out var level)
                ? a with { Level = level } : a).ToDictionary(a => a.Id);
        }
    }

    // Checks whether the proposed targets fit alongside the current rolls. No currency route is implied.
    internal string? AdditionBlock(Target proposed, Affix candidate, Inspection? item)
    {
        if (item == null) return null;
        if (item.Rows.Any(r => r.Mod == candidate.Id)) return "Already on this item.";
        if (item.Flags.Any(f=>!RoutePlanner.Explained(f,item))) return "Item flags require review before adding modifiers.";
        var existing = new List<Affix>();
        foreach (var row in item.Rows)
        {
            if (row.Source is "Implicit" or "Rune" or "Enchant") continue;
            if (row.Mod == null || !Mods.TryGetValue(row.Mod, out var mod) ||
                !mod.Supported && !(row.Desecrated && mod.Special == "Desecration"))
                return "Unresolved modifiers. Review the copied item to verify free slots.";
            existing.Add(mod);
        }
        var combined = proposed.Mods.Union(existing.Select(a => a.Id)).ToArray();
        // The target is rare. Promotion can open a second slot on the same side.
        var conflict = existing.FirstOrDefault(a => a.Groups.Intersect(candidate.Groups).Any());
        if (conflict != null) return $"Shares a group with {conflict.Text} on this item.";
        if (existing.Count(a => a.Side == candidate.Side) >= 3) return $"No open {candidate.Side} slots.";
        var result = Evaluate(proposed with { Mods = combined },item);
        return result.Status == PoolStatus.Eligible ? null : $"Current rolls and targets · {result.Reason}";
    }

    public PoolResult Evaluate(Target target, Inspection? item = null, bool checkingReveal = false)
    {
        if (target.Level is < 1 or > 100)
            return new(PoolStatus.Unknown, "Item level outside the supported range.", [], 0);
        if (target.Version != Version || target.Mods.Any(id => !Mods.ContainsKey(id)) ||
            target.BaseId != null && !Bases.Any(b => b.Id == target.BaseId))
            return new(PoolStatus.Unknown, "Rules changed. Review the saved target before continuing.", [], 0);

        var selected = target.Mods.Select(id => Mods[id]).ToArray();
        bool Known(Affix a) => a.Supported || a.Special == "Desecration" &&
            (checkingReveal || item?.Rows.Any(r=>r.Desecrated && r.Mod == a.Id) == true);
        var ordinary = selected.Where(Known).ToArray();
        var minimum = ordinary.Select(a => a.Level).DefaultIfEmpty(1).Max();
        PoolResult Conflict(string reason) => new(PoolStatus.Conflict, reason, [], minimum);

        foreach (var side in ordinary.GroupBy(a => a.Side))
            if (side.Count() > 3) return Conflict($"Rare boots have three ordinary {side.Key} slots. Remove a target.");

        var clash = ordinary.SelectMany(a => a.Groups).GroupBy(g => g).FirstOrDefault(g => g.Count() > 1);
        if (clash != null)
            return Conflict($"Shares a group with {ordinary.First(a => a.Groups.Contains(clash.Key)).Text}. Choose one.");

        // BuildCatalog verifies that each defence family has identical ordered tag results.
        // A named base is taken as given. Otherwise only bases that still drop as craftable items count.
        var pool = target.BaseId == null ? Craftable : Bases;
        var stranded = ordinary.FirstOrDefault(a => !pool.Any(b => a.Tags.Contains(b.Tags[0])));
        if (stranded != null) return Conflict($"{stranded.Text} only rolls on a base that exists as a unique item, so it cannot be crafted.");
        var compatible = pool.Where(b => ordinary.All(a => a.Tags.Contains(b.Tags[0]))).ToArray();
        if (compatible.Length == 0) return Conflict("These affixes require incompatible defence types.");
        var candidates = compatible.Where(b => target.BaseId == null || b.Id == target.BaseId).ToArray();
        if (candidates.Length == 0)
            return Conflict($"The selected base excludes an affix. Matching defence type on {compatible[0].Name}.");
        if (target.Level < minimum && selected.Any(a => a.Special != null && a.Level > target.Level))
            return new(PoolStatus.Unknown, "Below a listed special modifier level. Eligibility unverified.", [], minimum);
        if (target.Level < minimum)
            return Conflict($"Item level {target.Level} is below the ordinary pool requirement of {minimum}.");
        var available = candidates.Where(b => target.Level == null || b.Drop <= target.Level).ToArray();
        if (available.Length == 0)
            return Conflict($"Below the listed drop level of {candidates.Min(b => b.Drop)} for these bases.");
        if (selected.Any(a => a.Id.StartsWith("query:", StringComparison.Ordinal)))
            return new(PoolStatus.Unknown, "No ordinary boot roll for +2 to all Spell Skills in this catalog. Special sources unverified. Bases reflect ordinary affixes only.", available, minimum);
        if (selected.Any(a => a.Special == "Desecration" && !Known(a)))
            return new(PoolStatus.Unknown, "Desecrated suffix. See Guided Craft for slot and reveal checks. Odds unknown.", available, minimum);
        if (selected.Any(a => !Known(a)))
            return new(PoolStatus.Unknown, "Special source unverified. Base matches cover ordinary affixes only.", available, minimum);
        if (selected.Length == 0)
            return new(PoolStatus.Empty, "Select a prefix or suffix to check the natural pool.", available, minimum);
        return new(PoolStatus.Eligible, selected.Any(a => a.Special != null)
            ? "Special target. Check Guided Craft for a reviewed path."
            : "Selected tiers share a natural pool. Higher levels can add competing tiers.", available, minimum);
    }
}
