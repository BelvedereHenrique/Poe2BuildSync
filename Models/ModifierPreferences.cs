namespace Poe2BuildSync.Models;

// Only rule keys and user choices are persisted, never the clipboard text or inspected item history.
public sealed class ModifierPreferences
{
    public int Version { get; set; }=1;
    public string Active { get; set; }="Default";
    public List<ModifierPreset> Presets { get; set; }=[new("Default")];
}

public sealed record ModifierPreset(string Name)
{
    public List<ModifierPreference> Rules { get; init; }=[];
}

public sealed record ModifierPreference(string Family,string Scope,string Target,string Choice,
    decimal? Threshold=null,bool AtMost=false);
