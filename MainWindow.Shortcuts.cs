using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Services;
using TextBox = System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private readonly Dictionary<OverlayAction,TextBox> _shortcutEditors = [];

    private string Shortcut(OverlayAction action) =>
        _settings.OverlayShortcuts?.GetValueOrDefault(action.ToString()) ?? OverlayShortcut.Defaults[action];

    private void BindShortcutEditors()
    {
        ShortcutEditors.Children.Clear();
        _shortcutEditors.Clear();
        foreach (var action in OverlayShortcut.Defaults.Keys)
        {
            var label = action switch
            {
                OverlayAction.Analyze => "Analyze item or scan for crafting",
                OverlayAction.PriceCheck => "Price check",
                OverlayAction.CraftOfExile => "Import item into Craft of Exile 2",
                OverlayAction.Crafting => "Toggle Crafting",
                _ => "Open gear dashboard"
            };
            var row = new DockPanel { Margin = new Thickness(0,0,0,5) };
            var input = new TextBox { Text = Shortcut(action), Width = 150 };
            System.Windows.Automation.AutomationProperties.SetName(input,label + " shortcut");
            DockPanel.SetDock(input,Dock.Right);
            row.Children.Add(input);
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            _shortcutEditors.Add(action,input);
            ShortcutEditors.Children.Add(row);
        }
    }

    private void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        foreach (var (action,input) in _shortcutEditors) input.Text = OverlayShortcut.Defaults[action];
        ShortcutStatus.Text = "Defaults loaded. Save shortcuts to apply them.";
    }

    private async void SaveShortcuts_Click(object sender, RoutedEventArgs e)
    {
        var entries = _shortcutEditors.ToDictionary(entry => entry.Key, entry => entry.Value.Text.Trim());
        if (!OverlayShortcut.TryBuild(entries, out var bindings, out var error))
        {
            ShortcutStatus.Text = error;
            return;
        }
        var previous = _settings.OverlayShortcuts;
        _settings.OverlayShortcuts = bindings.ToDictionary(pair => pair.Value.ToString(), pair => pair.Key.ToString());
        try { await _configuration.SaveSettingsAsync(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.OverlayShortcuts = previous;
            ShortcutStatus.Text = $"Could not save shortcuts. {ex.Message}";
            return;
        }
        BindShortcutEditors();
        RegisterAnalysisHotkey();
        ShortcutStatus.Text = "Shortcuts saved.";
    }

    private void HandleOverlayShortcut(OverlayAction action, IntPtr foreground)
    {
        if (action == OverlayAction.Dismiss)
        {
            if (!_exiting && ItemAnalysisHotkey.IsForeground(foreground))
                _analysisOverlay?.DismissTopLayer();
        }
        else if (action is OverlayAction.Crafting or OverlayAction.Gear)
            OpenFromShortcut(foreground, action == OverlayAction.Crafting);
        else AnalyzeHoveredItem(foreground, action);
    }
}
