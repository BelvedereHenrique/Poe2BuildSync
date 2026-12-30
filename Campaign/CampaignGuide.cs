using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poe2BuildSync.Campaign;

internal record Area(string Id, string Name, int? Level, string? Recommended)
{
    public override string ToString() => Name;
}

[JsonConverter(typeof(JsonStringEnumConverter<ObjectiveKind>))]
internal enum ObjectiveKind { Required, Encounter, Loot, Character, League }
internal record Objective(string Id, ObjectiveKind Kind, string Text);
internal record RouteStep(string Id, int Act, string Area, string Title)
{
    public string Hint { get; set; } = "";
    public bool Manual { get; set; }
    public List<Objective> Tasks { get; set; } = [];
    [JsonIgnore] public Area Location => CampaignGuide.Areas[Area];
    public override string ToString() => $"Act {Act}  ·  {Location.Name}  ·  {Title}";
}

// A route is linear. The next step's area is the only possible automatic destination.
// Repeated visits have distinct step IDs. Hint text can never trigger a transition.
internal sealed class CampaignGuide
{
    internal const string Source = "Adapted from Lailloken’s Exile UI 7070974 (MIT)";
    public int Format { get; init; } = 1;
    public string Id { get; init; } = "waymark-en";
    public int Revision { get; init; } = 1;
    public string Name { get; set; } = "Waymark · English";
    public string Credit { get; init; } = Source;
    public List<RouteStep> Steps { get; init; } = [];

    internal static readonly Dictionary<string, Area> Areas = Resource<Area>("Areas")
        .ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
    internal static readonly CampaignGuide Default = new CampaignGuide { Steps = Resource<RouteStep>("Route") }.Validate();
    internal static string Key() => Guid.NewGuid().ToString("N");
    internal static string AreaName(string id) => Areas.TryGetValue(id, out var zone) ? zone.Name : id;
    internal static JsonSerializerOptions Json { get; } = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 12,
        RespectNullableAnnotations = true
    };
    private static List<T> Resource<T>(string name)
    {
        using var stream = typeof(CampaignGuide).Assembly.GetManifestResourceStream($"Poe2BuildSync.Campaign.{name}.json")!;
        return JsonSerializer.Deserialize<List<T>>(stream)!;
    }

    internal CampaignGuide Draft(bool import = false) => new()
    {
        Name = Id == Default.Id && !import ? "My campaign" : Name,
        Id = import || Id == Default.Id ? Key() : Id,
        Revision = import || Id == Default.Id ? 1 : Revision + 1,
        Credit = Credit,
        Steps = Steps.Select(s => s with { Tasks = [..s.Tasks] }).ToList()
    };

    internal CampaignGuide Validate()
    {
        static void Plain(string? value, int limit, bool empty = false)
        {
            if (value is null || value.Length > limit || (!empty && string.IsNullOrWhiteSpace(value)) ||
                value.Any(char.IsControl) || value.Contains("://") || value.Contains(@"\\") ||
                value.IndexOfAny(['<','>']) >= 0)
                throw new InvalidDataException($"Use plain text up to {limit} characters without markup or links.");
        }
        var keys = new HashSet<string>();
        void Unique(string? key)
        {
            if (key is null || !Regex.IsMatch(key, @"\A[a-zA-Z0-9_-]{1,64}\z") || !keys.Add(key))
                throw new InvalidDataException("Every step and task needs a unique ID.");
        }
        if (Format != 1 || Revision is < 1 or > 100000 || Steps is null || Steps.Count is < 1 or > 400)
            throw new InvalidDataException("Choose a Waymark format 1 guide with 1 to 400 steps.");
        Unique(Id);
        Plain(Name, 64);
        Plain(Credit, 160);
        int act = 0;
        foreach (var step in Steps)
        {
            if (step is null || step.Area is null || !Areas.ContainsKey(step.Area) ||
                step.Act is < 1 or > 6 || step.Act < act || step.Tasks is null || step.Tasks.Count > 12)
                throw new InvalidDataException("Keep acts in order and choose a known area and up to 12 objectives per step.");
            act = step.Act;
            Unique(step.Id);
            Plain(step.Title, 140);
            Plain(step.Hint, 280, true);
            foreach (var task in step.Tasks)
            {
                if (task is null || !Enum.IsDefined(task.Kind)) throw new InvalidDataException("Unknown task type.");
                Unique(task.Id);
                Plain(task.Text, 120);
            }
        }
        return this;
    }

    internal static CampaignGuide Import(Stream stream)
    {
        if (stream.Length is < 1 or > 1048576) throw new InvalidDataException("Guides must be under 1 MB.");
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 10 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Format", out _))
            throw new InvalidDataException("Expected a versioned Waymark guide.");
        return doc.Deserialize<CampaignGuide>(Json)!.Validate().Draft(true);
    }

    internal byte[] Export() => JsonSerializer.SerializeToUtf8Bytes(Validate(), Json);
}

internal static class CampaignExperience
{
    internal static (double Percent, int Upper, int Distance)? Estimate(int level, int? zone)
    {
        if (level is < 1 or > 100 || zone is null or < 1 or > 100) return null;
        var upper = level + 3 + level / 16;
        var distance = Math.Max(0, Math.Max(level - zone.Value, zone.Value - upper));
        var fraction = (level + 5d) / (level + 5 + Math.Pow(distance, 2.5));
        return (Math.Max(1, Math.Pow(fraction, 1.3) * 100), upper, distance);
    }
}
