using System.Text.Json;

namespace Poe2BuildSync.Services;

internal sealed record SavedItem(ItemAnalysis.Item Item, DateTimeOffset SavedAt);

internal sealed class EquippedGear(string? directory = null, Guid profileId = default)
{
    private readonly string _path = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Poe2BuildSync"),
        profileId == Guid.Empty ? "equipped.json" : Path.Combine("Profiles", profileId.ToString("N"), "equipped.json"));

    public IReadOnlyDictionary<string, SavedItem> Read() =>
        File.Exists(_path)
            ? JsonSerializer.Deserialize<Dictionary<string, SavedItem>>(File.ReadAllText(_path))
                ?? throw new JsonException("Invalid equipment file.")
            : new Dictionary<string, SavedItem>();

    public void Save(string slot, ItemAnalysis.Item item)
    {
        if (!ItemAnalysis.SaveSlots(item).Contains(slot)) throw new ArgumentException("Invalid equipment slot.");
        var gear = new Dictionary<string, SavedItem>(Read()) { [slot] = new(item, DateTimeOffset.UtcNow) };
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(gear));
        File.Move(temp, _path, overwrite: true);
    }

    public void Clear() => File.Delete(_path);

    public static string Label(string slot) => slot switch
    {
        "Ring1" => "Left ring", "Ring2" => "Right ring",
        "Weapon1" => "Main hand · 1", "Weapon2" => "Main hand · 2",
        "Offhand1" => "Off hand · 1", "Offhand2" => "Off hand · 2",
        "Helm1" => "Helmet", "BodyArmour1" => "Body armour",
        _ => slot.TrimEnd('1')
    };
}
