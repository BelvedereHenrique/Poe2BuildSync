using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

internal sealed record TabletBase(string Name, string Tag, int Uses);

internal sealed record TabletAffix(string Id, bool Prefix, string Group, string Tag, int Level,
    string[] Lines, string Range, bool LowerIsBetter, string[] Stats)
{
    public string Target => string.Join(" · ", Lines);
}

internal sealed record TabletCatalog(string Version, TabletBase[] Bases, TabletAffix[] Affixes)
{
    public string[] Unresolved { get; init; } = [];
    internal static readonly TabletCatalog Current = Load();

    private static TabletCatalog Load()
    {
        using var stream = typeof(TabletCatalog).Assembly.GetManifestResourceStream("Poe2BuildSync.Crafting.Tablets.json");
        return JsonSerializer.Deserialize<TabletCatalog>(stream!)!;
    }

    internal TabletPlan Plan(TabletBase item, string league, string platform = "PC", int level = 100) =>
        new(Version, item.Name, league, platform, item.Uses, level,
            Affixes.Where(a => (a.Tag == "default" || a.Tag == item.Tag) && a.Level <= level)
                .OrderBy(a => a.Id, StringComparer.Ordinal).ToArray());
}

internal sealed record TabletPlan(string Version, string Base, string League, string Platform, int Uses,
    int Level, TabletAffix[] Affixes, int PrefixLimit = 2, int SuffixLimit = 2)
{
    internal string Context => JsonSerializer.Serialize(new { Version, Base, League, Platform, Uses, Level,
        PrefixLimit, SuffixLimit, Conditions = "available/nonunique/perfect/v1",
        Filters = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Affixes))) });

    internal IEnumerable<string> Combinations(int size)
    {
        var chosen = new List<TabletAffix>();
        return Visit(0, 0);

        IEnumerable<string> Visit(int index, int prefixes)
        {
            if (chosen.Count == size)
            {
                yield return string.Join('|', chosen.Select(a => a.Id));
                yield break;
            }
            for (var i = index; i <= Affixes.Length - (size - chosen.Count); i++)
            {
                var next = Affixes[i];
                if (next.Prefix ? prefixes >= PrefixLimit : chosen.Count - prefixes >= SuffixLimit) continue;
                if (chosen.Any(a => a.Group == next.Group)) continue;
                chosen.Add(next);
                foreach (var key in Visit(i + 1, prefixes + (next.Prefix ? 1 : 0))) yield return key;
                chosen.RemoveAt(chosen.Count - 1);
            }
        }
    }

    internal string Label(string key) => string.Join(" + ", key.Split('|').Select(id =>
        Affixes.FirstOrDefault(a => a.Id == id)?.Target ?? id));

    // Singular/plural wording varies between trade listings and copied items.
    internal static string Canonical(string text) => Regex.Replace(text.Trim().ToLowerInvariant()
        .Replace("gold found in map (gold piles)", "gold found in map")
        .Replace("an additional ", "1 additional ").Replace("a single additional ", "1 additional ")
        .Replace("abysses", "abyss").Replace("strongboxes", "strongbox").Replace("chests", "chest")
        .Replace("bosses", "boss").Replace("sentries", "sentry").Replace("+", ""),
        @"\b(monster|shrine|essence|spirit|exile|circle|pack|relic|time|modifier|second)s\b", "$1");

    internal (Dictionary<string, string> Rolls, string[] Unknown) Match(IEnumerable<string> explicitLines)
    {
        var lines = explicitLines.SelectMany(line => line.Split('\n', StringSplitOptions.TrimEntries |
            StringSplitOptions.RemoveEmptyEntries)).Select(line => (Text: line, Value: Canonical(line))).ToList();
        var rolls = new Dictionary<string, string>();
        foreach (var mod in Affixes.OrderByDescending(a => a.Lines.Length))
        {
            var matched = new List<(string Text, string Value)>();
            foreach (var target in mod.Lines)
            {
                var shape = TradeMarket.Normalize(Canonical(target));
                var hits = lines.Where(l => TradeMarket.Normalize(l.Value) == shape).ToArray();
                if (hits.Length != 1 || matched.Contains(hits[0])) break;
                // A fixed +1 and a variable +1–2 can have identical text. Without a side,
                // count only the unambiguous roll, never assume that +1 is the perfect fixed mod.
                var candidates = Affixes.Where(a => a.Lines.Any(other =>
                    TradeMarket.Normalize(Canonical(other)) == shape &&
                    (Canonical(other) == hits[0].Value || a.Range.Contains('(')))).ToArray();
                if (candidates.Length != 1 || candidates[0] != mod) break;
                matched.Add(hits[0]);
            }
            if (matched.Count != mod.Lines.Length) continue;
            if (Affixes.Any(a => a != mod && a.Lines.Length == mod.Lines.Length &&
                a.Lines.Select(Canonical).SequenceEqual(mod.Lines.Select(Canonical)))) continue;
            rolls[mod.Id] = string.Join(" · ", matched.Select(l => l.Text));
            foreach (var entry in matched) lines.Remove(entry);
        }
        return (rolls, lines.Select(l => l.Text).ToArray());
    }

    internal string[] Perfect(Dictionary<string, string> rolls) =>
        Affixes.Where(a => rolls.TryGetValue(a.Id, out var value) && Canonical(value) == Canonical(a.Target))
            .Select(a => a.Id).ToArray();
}
