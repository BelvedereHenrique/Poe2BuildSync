namespace Poe2BuildSync.Models;

public sealed record BuildVariant(string Id, string Name, IReadOnlyList<GearRecommendation> Gear);

public sealed record GearRecommendation(string Slot, string? UniqueName, string? Notes, string? LevelRange);
