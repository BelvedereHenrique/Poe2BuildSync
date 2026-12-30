namespace Poe2BuildSync.Services;

internal enum OverlayAction { Analyze, PriceCheck, CraftOfExile, Crafting, Gear, Launcher, Dismiss, Inspect, TradePanel, TradeItem, Stash, Rewards, TrialRelic, TrialMap, Campaign }

[Flags]
internal enum ShortcutModifiers { None = 0, Ctrl = 1, Shift = 2, Alt = 4, Win = 8 }

internal readonly record struct OverlayShortcut(int Key, ShortcutModifiers Modifiers)
{
    internal static ShortcutModifiers FromKeyboard(System.Windows.Input.ModifierKeys modifiers) =>
        (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control) ? ShortcutModifiers.Ctrl : 0) |
        (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? ShortcutModifiers.Shift : 0) |
        (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt) ? ShortcutModifiers.Alt : 0) |
        (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Windows) ? ShortcutModifiers.Win : 0);
    internal static IReadOnlyDictionary<OverlayAction, string> Defaults { get; } = new Dictionary<OverlayAction, string>
    {
        [OverlayAction.Analyze] = "Ctrl+Shift+D",
        [OverlayAction.PriceCheck] = "Ctrl+D",
        [OverlayAction.Inspect] = "F8",
        [OverlayAction.TrialRelic] = "F2",
        [OverlayAction.TrialMap] = "F3",
        [OverlayAction.Campaign] = "F1",
        [OverlayAction.Stash] = "F4",
        [OverlayAction.Rewards] = "F5",
        [OverlayAction.TradePanel] = "F6",
        [OverlayAction.TradeItem] = "F7",
        [OverlayAction.CraftOfExile] = "Ctrl+Shift+E",
        [OverlayAction.Crafting] = "F10",
        [OverlayAction.Gear] = "F11",
        [OverlayAction.Launcher] = "F9"
    };

    internal static bool TryParse(string text, out OverlayShortcut shortcut)
    {
        shortcut = default;
        var parts = text.ToUpperInvariant().Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ShortcutModifiers.None;
        foreach (var part in parts[..^1])
        {
            var flag = part switch
            {
                "CTRL" => ShortcutModifiers.Ctrl, "SHIFT" => ShortcutModifiers.Shift, "ALT" => ShortcutModifiers.Alt,
                _ => ShortcutModifiers.None
            };
            if (flag == 0 || modifiers.HasFlag(flag)) return false;
            modifiers |= flag;
        }
        var key = parts[^1];
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') &&
            (modifiers & (ShortcutModifiers.Ctrl | ShortcutModifiers.Alt)) != 0)
            shortcut = new(key[0], modifiers);
        else if (key.StartsWith('F') && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 24)
            shortcut = new(0x6F + number, modifiers);
        return shortcut.Key != 0;
    }

    public override string ToString() =>
        (Modifiers.HasFlag(ShortcutModifiers.Ctrl) ? "Ctrl+" : "") +
        (Modifiers.HasFlag(ShortcutModifiers.Shift) ? "Shift+" : "") +
        (Modifiers.HasFlag(ShortcutModifiers.Alt) ? "Alt+" : "") +
        (Key >= 0x70 ? $"F{Key - 0x6F}" : ((char)Key).ToString());

    internal static bool TryBuild(IReadOnlyDictionary<OverlayAction, string> entries,
        out Dictionary<OverlayShortcut, OverlayAction> bindings, out string error)
    {
        bindings = [];
        foreach (var (action, fallback) in Defaults)
        {
            var input = entries.GetValueOrDefault(action, fallback);
            if (!TryParse(input, out var shortcut))
            {
                error = $"Invalid shortcut: {input}. Use a function key or Ctrl/Alt with a letter or digit.";
                return false;
            }
            if (!bindings.TryAdd(shortcut, action))
            {
                error = $"Two actions use {shortcut}. Choose a different shortcut.";
                return false;
            }
        }
        bindings.Add(new(0x1B, ShortcutModifiers.None), OverlayAction.Dismiss);
        error = "";
        return true;
    }
}
