namespace Poe2BuildSync.Models;

public sealed record BuildVariant(string Id, string Name, IReadOnlyList<GearRecommendation> Gear)
{
    public IReadOnlyList<GuideEquipment> ReferenceGear { get; init; } = [];
}

public sealed record GearRecommendation(string Slot, string? UniqueName, string? Notes, string? LevelRange);

public sealed record GuideEquipment(string Slot, int? WeaponSet, string Name, bool IsUnique,
    IReadOnlyList<string> Modifiers)
{
    public IReadOnlyList<GuideItemStat> Stats { get; init; } = [];
    public IReadOnlyList<GuideItemStat> Requirements { get; init; } = [];
    public IReadOnlyList<GuideModifier>? Sources { get; init; }
}

public sealed record GuideModifier(string Kind, string Text);
public sealed record GuideItemStat(string Name, string Value);
