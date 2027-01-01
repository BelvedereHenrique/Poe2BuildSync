using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Poe2BuildSync.Services;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;

namespace Poe2BuildSync;

public partial class ShortcutEditor : UserControl
{
    private sealed record Row(string Title, Button Keycap, Button Reset, TextBlock Hint);
    private readonly Dictionary<OverlayAction,Row> _rows = [];
    private readonly Dictionary<OverlayAction,string> _saved = [];
    private readonly Dictionary<OverlayAction,string> _draft = [];
    private OverlayAction? _listening;
    internal bool IsRecording => _listening.HasValue;
    internal Func<Dictionary<OverlayShortcut,OverlayAction>, Task<string?>>? SaveBindings { get; set; }
    internal Button Keycap(OverlayAction action) => _rows[action].Keycap;

    public ShortcutEditor()
    {
        InitializeComponent();
        Add(Items, OverlayAction.PriceCheck, "Price Check", "Check the item under the cursor");
        Add(Items, OverlayAction.Inspect, "Inspect", "Inspect a drop or refresh a pinned item");
        Add(Items, OverlayAction.Analyze, "Compare or scan", "Compare a drop or scan armour for Crafting");
        Add(Items, OverlayAction.Gear, "Gear", "Open your character’s equipment");
        Add(Items, OverlayAction.Crafting, "Crafting", "Open or close the planner");
        Add(Items, OverlayAction.CraftOfExile, "Craft of Exile 2", "Import the hovered item into Craft of Exile");
        Add(Items, OverlayAction.Launcher, "Tool launcher", "Open the wheel or list");
        Add(Game, OverlayAction.TradePanel, "Merchant sidebar", "Open Trading or read one rate in Market Flip’s scanner");
        Add(Game, OverlayAction.TradeItem, "Merchant item", "Tap to reprice, hold to track, or copy an exchange amount");
        Add(Game, OverlayAction.Stash, "Stash prices", "Tap to toggle prices or hold to peek");
        Add(Game, OverlayAction.Rewards, "Runic Remnants", "Read the visible rewards");
        Add(Game, OverlayAction.TrialRelic, "Sekhemas relic", "Read the relic under the cursor");
        Add(Game, OverlayAction.TrialMap, "Sekhemas floor", "Scan the map and plan a route");
        Add(Game, OverlayAction.Campaign, "Campaign", "Show or hide the campaign guide");
        IsVisibleChanged += (_,_) => { if (!IsVisible) CancelCapture(); };
    }

    private void Columns_Changed(object sender, SizeChangedEventArgs e) =>
        Columns.Columns = e.NewSize.Width < 752 ? 1 : 2;

    private void Add(StackPanel group, OverlayAction action, string title, string purpose)
    {
        var row = new DockPanel { Margin = new(0,3,0,3), ToolTip = purpose };
        var reset = new Button { Content = "↶", FontSize = 17, Padding = new(4,0,4,0), Width = 28, Height = 28,
            Margin = new(6,0,0,0), ToolTip = "Restore " + OverlayShortcut.Defaults[action] };
        AutomationProperties.SetName(reset, "Reset " + title);
        var keycap = new Button { MinWidth = 128, MinHeight = 30, Padding = new(6,3,6,3), Margin = new(5,0,0,0),
            ToolTip = purpose + ". Click to change the shortcut." };
        AutomationProperties.SetAutomationId(keycap, "Bind" + action);
        foreach (var b in new[] {reset, keycap})
        {
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children =
            { new TextBlock {Text = title, TextWrapping = TextWrapping.Wrap}, hint } });
        _rows.Add(action, new(title, keycap, reset, hint));
        group.Children.Add(row);
        reset.Click += (_,_) => { _draft[action] = OverlayShortcut.Defaults[action]; Render(); };
        keycap.Click += (_,_) =>
        {
            keycap.Focus();
            _listening = _listening == action ? null : action;
            Render();
        };
        keycap.LostKeyboardFocus += (_,_) => { if (_listening == action) CancelCapture(); };
        keycap.PreviewKeyDown += (_,e) =>
        {
            if (_listening != action) return;
            e.Handled = Capture(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, e.IsRepeat);
        };
    }

    internal void LoadBindings(Func<OverlayAction,string> read)
    {
        foreach (var action in _rows.Keys)
        {
            var value = read(action);
            _saved[action] = OverlayShortcut.TryParse(value, out var key) ? key.ToString() : value;
        }
        Undo_Click(this, new());
    }

    internal void CancelCapture()
    {
        if (_listening == null) return;
        _listening = null;
        Render();
    }

    internal bool Capture(Key key, ModifierKeys modifiers, bool repeat = false)
    {
        if (_listening is not {} action) return false;
        if (key is Key.Escape or Key.Tab)
        {
            CancelCapture();
            return key == Key.Escape;
        }
        if (repeat || key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift)
            return true;
        var candidate = new OverlayShortcut(KeyInterop.VirtualKeyFromKey(key), OverlayShortcut.FromKeyboard(modifiers));
        if (key == Key.F4 && modifiers.HasFlag(ModifierKeys.Alt))
            Render("Alt+F4 closes windows. Choose another shortcut.");
        else if (!OverlayShortcut.TryParse(candidate.ToString(), out var parsed) || parsed != candidate)
            Render("Use F1–F24 or Ctrl or Alt with a letter or number. Shift is optional.");
        else
        {
            _draft[action] = candidate.ToString();
            _listening = null;
            Render();
        }
        return true;
    }

    private Brush Ink(string key) => (Brush)FindResource(key + "Brush");

    private void Render(string? warning = null)
    {
        string? conflict = null;
        int edits = 0;
        foreach (var (action,row) in _rows)
        {
            var key = _draft[action];
            var duplicate = _draft.Where(p => p.Key != action && p.Value == key).Select(p => _rows[p.Key].Title).FirstOrDefault();
            bool armed = _listening == action, changed = key != _saved[action];
            if (changed) edits++;
            if (duplicate != null) conflict ??= $"{row.Title} and {duplicate} both use {key}. Change one before saving.";
            row.Keycap.Content = armed ? "Press keys…" : key;
            row.Keycap.Background = Ink(armed ? "NavActive" : "Panel");
            row.Keycap.BorderBrush = Ink(armed ? "Gold" : duplicate != null ? "Danger" : changed ? "GoldDim" : "Line");
            row.Keycap.Foreground = Ink(duplicate != null && !armed ? "Danger" : armed || changed ? "Gold" : "Text");
            AutomationProperties.SetName(row.Keycap, $"{row.Title} shortcut, {row.Keycap.Content}");
            row.Reset.IsEnabled = key != OverlayShortcut.Defaults[action];
            row.Hint.Text = armed ? warning ?? "Esc to cancel" : duplicate != null ? "Also used by " + duplicate : "";
            row.Hint.Foreground = Ink(armed && warning == null ? "Gold" : "Danger");
            row.Hint.Visibility = row.Hint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Save.IsEnabled = edits > 0 && conflict == null && _listening == null;
        Undo.IsEnabled = edits > 0;
        Defaults.IsEnabled = _rows.Values.Any(r => r.Reset.IsEnabled);
        Feedback.Foreground = Ink(conflict != null ? "Danger" : edits > 0 ? "Pending" : "Muted");
        Feedback.Text = conflict ?? (edits > 0 ? "Save to apply your changes in game." :
            "Use F1–F24, or hold Ctrl or Alt with a letter or number. You can also add Shift.");
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        _listening = null;
        foreach (var (action,key) in _saved) _draft[action] = key;
        Render();
    }

    private void Defaults_Click(object sender, RoutedEventArgs e)
    {
        _listening = null;
        foreach (var (action,key) in OverlayShortcut.Defaults) _draft[action] = key;
        Render();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (SaveBindings == null || !Save.IsEnabled || !OverlayShortcut.TryBuild(_draft, out var bindings, out _)) return;
        IsEnabled = false;
        string? error;
        try { error = await SaveBindings(bindings); }
        finally { IsEnabled = true; }
        if (error == null)
        {
            foreach (var (action,key) in _draft) _saved[action] = key;
            Render();
        }
        Feedback.Text = error ?? "Shortcuts saved and active in game.";
        Feedback.Foreground = Ink(error == null ? "Success" : "Danger");
    }
}
