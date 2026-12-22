using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Crafting;

// Roll weights are absent from the game files. Craft of Exile publishes community estimates derived
// from recombinators and trade listings. They are downloaded on request, cached locally and never bundled.
// ByTag maps a base tag such as int_armour to affix ID and weight.
// Types maps the same affixes to their modifier types, which the Homogenising omens match on.
internal sealed record RollWeights(string Source, DateTimeOffset Fetched, Dictionary<string, Dictionary<string, int>> ByTag,
    Dictionary<string, Dictionary<string, int[]>>? Types = null, string? CatalogKey = null, string? SourceHash = null)
{
    internal static string Fingerprint(BootCatalog catalog) => Hash(JsonSerializer.Serialize(new
    {
        catalog.Version, catalog.Bases, catalog.Mods, catalog.Changes
    }));

    private static string Hash(string data) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(data)));

    internal bool Usable(BootCatalog catalog) => Source == "Craft of Exile" && SourceHash is { Length: 64 } &&
        CatalogKey == Fingerprint(catalog) && Fetched <= DateTimeOffset.UtcNow &&
        DateTimeOffset.UtcNow - Fetched <= TimeSpan.FromDays(7);

    internal const string Origin = "https://www.craftofexile.com/json/poe2/main/poec_data.json";
    internal string Label => $"Community estimates · {Source} · fetched {Fetched:dd MMM yyyy}";

    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 24 * 1024 * 1024 };

    internal static async Task<RollWeights> Download(BootCatalog catalog, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Origin);
        var version = typeof(RollWeights).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        request.Headers.UserAgent.ParseAdd($"Poe2BuildSync/{version} (+https://github.com/BelvedereHenrique/Poe2BuildSync)");
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(token), catalog, DateTimeOffset.UtcNow);
    }

    private static string Shape(string text) => Regex.Replace(
        Regex.Replace(text, @"\(?[+-]?\d+(\.\d+)?(\s*[-–—]\s*\d+(\.\d+)?)?\)?", "#"), @"\s+", " ").Trim().ToLowerInvariant();

    private static string? BaseName(string tag) => tag switch
    {
        "str_armour" => "Boots (STR)", "dex_armour" => "Boots (DEX)", "int_armour" => "Boots (INT)",
        "str_dex_armour" => "Boots (STR/DEX)", "str_int_armour" => "Boots (STR/INT)", "dex_int_armour" => "Boots (DEX/INT)",
        _ => null
    };

    // Match by group set, side and item level, then by wording when several families share those.
    // An affix without exactly one match gets no weight. Nothing is interpolated.
    internal static RollWeights Parse(string text, BootCatalog catalog, DateTimeOffset fetched)
    {
        var start = text.IndexOf('{');
        if (start < 0) throw new InvalidDataException("Unrecognized weight data.");
        using var json = JsonDocument.Parse(text[start..].TrimEnd().TrimEnd(';'));
        var root = json.RootElement;
        var bases = root.GetProperty("bases").GetProperty("seq").EnumerateArray()
            .ToDictionary(b => b.GetProperty("name_base").GetString()!, b => b.GetProperty("id_base").GetString()!);
        var tiers = root.GetProperty("tiers");
        var result = new Dictionary<string, Dictionary<string, int>>();
        var kinds = new Dictionary<string, Dictionary<string, int[]>>();
        foreach (var tag in catalog.Bases.Select(b => b.Tags[0]).Distinct())
        {
            if (BaseName(tag) is not { } name || !bases.TryGetValue(name, out var baseId)) continue;
            var found = new Dictionary<string, (string Shape, int Weight, int[] Types)[]>();
            foreach (var mod in root.GetProperty("modifiers").GetProperty("seq").EnumerateArray())
            {
                var side = mod.GetProperty("affix").GetString();
                if (side is not ("prefix" or "suffix") || mod.GetProperty("id_mgroup").GetString() != "1" ||
                    mod.GetProperty("modgroups").GetString() is not { } groupText ||
                    !tiers.TryGetProperty(mod.GetProperty("id_modifier").GetString()!, out var byBase) ||
                    byBase.ValueKind != JsonValueKind.Object || !byBase.TryGetProperty(baseId, out var list)) continue;
                var groups = string.Join("+", JsonSerializer.Deserialize<string[]>(groupText)!.Order(StringComparer.Ordinal));
                var shape = Shape(mod.GetProperty("name_modifier").GetString() ?? "");
                var types = (mod.TryGetProperty("mtypes", out var listed) && listed.ValueKind == JsonValueKind.String ? listed.GetString()! : "")
                    .Split('|', StringSplitOptions.RemoveEmptyEntries).Select(t => int.TryParse(t, out var n) ? n : -1).Where(n => n >= 0).ToArray();
                foreach (var tier in list.EnumerateArray())
                {
                    if (!int.TryParse(tier.GetProperty("ilvl").GetString(), out var level) ||
                        !int.TryParse(tier.GetProperty("weighting").GetString(), out var weight) || weight <= 0) continue;
                    var key = $"{side}|{groups}|{level}";
                    found[key] = [..found.GetValueOrDefault(key) ?? [], (shape, weight, types)];
                }
            }
            var weights = new Dictionary<string, int>();
            var typed = new Dictionary<string, int[]>();
            foreach (var affix in catalog.Mods.Values.Where(a => a.Natural && a.Tags.Contains(tag)))
            {
                var key = $"{affix.Side}|{string.Join("+", affix.Groups.Order(StringComparer.Ordinal))}|{affix.Level}";
                if (!found.TryGetValue(key, out var candidates)) continue;
                candidates = candidates.Where(c => c.Shape == Shape(affix.Text)).ToArray();
                if (candidates.Length != 1) continue;
                weights[affix.Id] = candidates[0].Weight;
                if (candidates[0].Types is { Length: > 0 } types && types.All(t => t < 64)) typed[affix.Id] = types;
            }
            if (weights.Count > 0) { result[tag] = weights; kinds[tag] = typed; }
        }
        if (result.Count == 0) throw new InvalidDataException("No boot weights matched this catalog.");
        return new("Craft of Exile", fetched, result, kinds, Fingerprint(catalog), Hash(text));
    }
}

internal sealed partial class ProjectStore
{
    internal RollWeights? Weights()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT data FROM RollWeights WHERE id=1";
        return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<RollWeights>(json) : null;
    }

    internal void CacheWeights(RollWeights weights)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO RollWeights VALUES(1,$data)";
        cmd.Parameters.AddWithValue("$data", JsonSerializer.Serialize(weights));
        cmd.ExecuteNonQuery();
    }
}
