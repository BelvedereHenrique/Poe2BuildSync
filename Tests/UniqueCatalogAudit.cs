using System.IO;
using System.Text.Json;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

// Optional integration test. Inputs are local snapshots. No searches are sent.
public class UniqueCatalogAudit
{
    private sealed record Example(string Name, string Base, string Variant, bool High, string Raw);

    [Fact]
    public void CheckEverySelectionAgainstTradeCatalog()
    {
        if (Environment.GetEnvironmentVariable("PRICE_CHECK_UNIQUES") is not { } path) return;
        var stats = TradeMarket.ParsePriceStats(File.ReadAllText(Environment.GetEnvironmentVariable("PRICE_CHECK_TEST_CATALOG")!));
        var examples = JsonSerializer.Deserialize<Example[]>(File.ReadAllText(path), JsonSerializerOptions.Web)!;
        Assert.NotEmpty(examples);
        using var report = new StreamWriter(Path.ChangeExtension(path, "results.jsonl"));
        foreach (var example in examples)
        {
            var item = Assert.IsType<PriceItem>(PriceItem.Parse(example.Raw));
            var identity = item.Filters.Where(f => f.Group == "identity").ToArray();
            Assert.Contains(identity, f => f.Field == "name" && Equals(example.Name, f.Value));
            var mods = item.Filters.Where(f => f.Group.StartsWith("stat:")).ToArray();
            Assert.InRange(mods.Length, 0, 20);
            var errors = new HashSet<string>();
            int failed = 0, checks = (1 << mods.Length) - 1;
            for (int mask = 1; mask <= checks; mask++)
            {
                var selection = mods.Where((_, i) => (mask & (1 << i)) != 0);
                try
                {
                    using var query = JsonDocument.Parse(PriceItem.Query(identity.Concat(selection), stats));
                    var groups = query.RootElement.GetProperty("query").GetProperty("stats");
                    Assert.Contains(groups.EnumerateArray(), g => g.GetProperty("filters").GetArrayLength() > 0);
                }
                catch (NotSupportedException ex) when (ex.Data[nameof(PriceFilter)] is PriceFilter problem)
                {
                    failed++;
                    errors.Add(problem.Label);
                }
            }
            report.WriteLine(JsonSerializer.Serialize(new
            {
                example.Name, example.Base, example.Variant, example.High, checks, failed, errors,
                modifiers = mods.Length, unavailable = item.Unsearchable.Select(m => m.Text)
            }));
        }
    }
}
