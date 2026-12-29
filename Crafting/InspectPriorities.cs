using Poe2BuildSync.Models;

namespace Poe2BuildSync.Crafting;

internal sealed record PriorityMatch(ModifierPreference Rule,bool Active)
{
    internal string Description
    {
        get
        {
            string scope=Rule.Scope switch { "Base"=>Rule.Target, "Class"=>Rule.Target, _=>"All items" };
            string threshold=Rule.Threshold is {} n ? $" · {(Rule.AtMost?"at most":"at least")} {n}" : "";
            return $"{Rule.Choice} · {scope}{threshold}"+(Active ? "" : " · Threshold not met");
        }
    }
}

internal sealed class InspectPriorities
{
    private ModifierPreferences _prefs=new();
    private (ModifierPreset Preset,ModifierPreference[] Rules)? _last;
    internal event Action? Changed;
    internal bool Compatible => _prefs.Version==1 && _prefs.Presets is { Count:>0 } &&
        _prefs.Presets.All(p=>p?.Rules!=null && !string.IsNullOrWhiteSpace(p.Name)) &&
        _prefs.Presets.Count(p=>p.Name==_prefs.Active)==1;
    internal bool CanUndo => _last!=null;
    internal string Active => _prefs.Active;
    internal string[] Names => Compatible ? _prefs.Presets.Select(p=>p.Name).ToArray() : [];
    private ModifierPreset Current => _prefs.Presets.Single(p=>p.Name==Active);
    internal bool HasUnknownRules => !Compatible || Current.Rules.Any(r=>!Supported(r));

    internal void Use(ModifierPreferences prefs)
    {
        _prefs=prefs;
        _last=null;
    }

    internal bool AddPreset(string name)
    {
        name=name.Trim();
        if (!Compatible || name.Length is 0 or >32 || name.Any(char.IsControl) ||
            Names.Contains(name,StringComparer.OrdinalIgnoreCase)) return false;
        _prefs.Presets.Add(new(name));
        Select(name);
        return true;
    }

    internal void Select(string name)
    {
        if (!Compatible || name==Active || !Names.Contains(name)) return;
        _prefs.Active=name;
        _last=null;
        Changed?.Invoke();
    }

    private static bool Supported(ModifierPreference? rule) => rule!=null &&
        rule.Family?.StartsWith("v1|",StringComparison.Ordinal)==true &&
        rule.Scope is "Base" or "Class" or "All" && rule.Choice is "Prefer" or "Avoid" or "Neutral";

    private static string Key(InspectAffix a) => "v1|"+a.Family;

    internal static string? Target(ItemSnapshot item,string scope) => scope switch
    {
        "Base" => item.PriorityBase,
        "Class" => item.ItemClass,
        "All" => "*",
        _ => null
    };

    internal static decimal? Roll(InspectAffix a) => a.Rolls is [{ Conflict:false } r] && r.Low!=r.High ? r.Value : null;

    internal ModifierPreference? Direct(ItemSnapshot item,InspectAffix a,string scope)
    {
        if (!Compatible || Target(item,scope) is not {} target) return null;
        string key=Key(a);
        return Current.Rules.FirstOrDefault(r=>Supported(r) && r.Scope==scope && r.Target==target && r.Family==key);
    }

    internal PriorityMatch? Match(ItemSnapshot item,InspectAffix a)
    {
        var rule=Direct(item,a,"Base") ?? Direct(item,a,"Class") ?? Direct(item,a,"All");
        if (rule==null) return null;
        var active=rule.Threshold is not {} threshold || Roll(a) is {} n &&
            (rule.AtMost ? n<=threshold : n>=threshold);
        return new(rule,active);
    }

    internal bool Set(ItemSnapshot item,InspectAffix a,string scope,string choice,decimal? threshold=null,bool atMost=false)
    {
        if (!Compatible || Target(item,scope) is not {} target ||
            choice is not ("Prefer" or "Avoid" or "Neutral" or "Reset") ||
            threshold!=null && Roll(a)==null) return false;
        var existing=Direct(item,a,scope);
        var next=choice=="Reset" ? null : new ModifierPreference(Key(a),scope,target,choice,
            choice=="Neutral" ? null : threshold,choice!="Neutral" && threshold!=null && atMost);
        if (existing==next) return false;
        var preset=Current;
        _last=(preset,preset.Rules.ToArray());
        if (existing!=null) preset.Rules.Remove(existing);
        if (next!=null) preset.Rules.Add(next);
        Changed?.Invoke();
        return true;
    }

    internal void Undo()
    {
        if (_last is not {} edit || !Compatible || !ReferenceEquals(Current,edit.Preset)) return;
        _last=null;
        Current.Rules.Clear();
        Current.Rules.AddRange(edit.Rules);
        Changed?.Invoke();
    }
}
