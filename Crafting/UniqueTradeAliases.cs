using System.Text.Json;

namespace Poe2BuildSync.Crafting;

// Some unique modifiers have different clipboard and trade descriptions.
// Require the selected name, complete text, source, and current catalog ID.
internal static class UniqueTradeAliases
{
    private sealed record Alias(string[] Names, string Pattern, string Id, string Template);
    private static readonly Lazy<ILookup<string, Alias>> ByName = new(() =>
    {
        using var stream = typeof(UniqueTradeAliases).Assembly.GetManifestResourceStream(
            "Poe2BuildSync.Crafting.UniqueTradeAliases.json")!;
        var aliases = JsonSerializer.Deserialize<Alias[]>(stream, JsonSerializerOptions.Web)!;
        return aliases.SelectMany(alias => alias.Names.Select(name => (name, alias)))
            .ToLookup(pair => pair.name, pair => pair.alias);
    });

    internal static (string Id, object? Range)? Find(IReadOnlyDictionary<string, TradeStat[]> stats,
        string unique, PriceFilter filter)
    {
        if (filter.RolledText == null) return null;
        var source = filter.Group[5..];
        foreach (var alias in ByName.Value[unique])
        {
            if (!alias.Id.StartsWith(source + ".", StringComparison.Ordinal)) continue;
            var parts = alias.Pattern.Split('\n');
            var lines = filter.ModifierLines ?? [filter.RolledText];
            var index = filter.LineIndex;
            for (int start = Math.Max(0, index - parts.Length + 1); start <= Math.Min(index, lines.Length - parts.Length); start++)
            {
                if (!VerifiedTradeStats.Matches(alias.Pattern, string.Join(" ", lines, start, parts.Length))) continue;
                var key = source + ":" + TradeMarket.Normalize(alias.Template);
                if (!stats.TryGetValue(key, out var candidates) || !candidates.Any(c => c.Id == alias.Id)) continue;
                // Trade exposes one range for the whole stat. A shared multi-roll
                // effect can only be checked for presence, never by a single line.
                bool ranged = parts[index - start].Contains('#') && alias.Pattern.Count(c => c == '#') == 1;
                if (!ranged && filter.Value != null && !Equals(filter.Value, filter.CopiedRange))
                    throw new NotSupportedException($"Trade cannot filter this line separately. Clear the range for {filter.Label}.");
                return (alias.Id, ranged ? filter.Value : null);
            }
        }
        return null;
    }
}
