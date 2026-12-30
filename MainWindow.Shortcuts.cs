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
                OverlayAction.Inspect => "Inspect item or refresh pinned copy",
                OverlayAction.TrialRelic => "Inspect a relic at the Sekhemas altar",
                OverlayAction.TrialMap => "Open the Sekhemas floor planner",
                OverlayAction.Campaign => "Show or hide the campaign guide",
                OverlayAction.Stash => "Show stash prices or hold to peek",
                OverlayAction.Rewards => "Read visible Runic Remnant rewards",
                OverlayAction.TradePanel => "Trading sidebar or calibrated screen check",
                OverlayAction.TradeItem => "Open merchant price editor, hold to track, or copy exchange amount",
                OverlayAction.CraftOfExile => "Import item into Craft of Exile 2",
                OverlayAction.Crafting => "Toggle Crafting",
                OverlayAction.Launcher => "Open tool launcher",
                _ => "Open gear dashboard"
            };
            var row = new DockPanel { Margin = new Thickness(0,0,0,5) };
            var input = new TextBox { Text = Shortcut(action), Width = 150 };
            System.Windows.Automation.AutomationProperties.SetName(input,label + " shortcut");
            DockPanel.SetDock(input,Dock.Right);
            row.Children.Add(input);
            var reset = new System.Windows.Controls.Button { Content="Reset", Padding=new Thickness(9,3,9,3) };
            reset.Click += (_,_)=>input.Text=OverlayShortcut.Defaults[action];
            DockPanel.SetDock(reset,Dock.Right);
            row.Children.Add(reset);
            input.PreviewKeyDown += (_,args)=>
            {
                var key=args.Key == System.Windows.Input.Key.System ? args.SystemKey : args.Key;
                var modifiers=System.Windows.Input.Keyboard.Modifiers;
                if (key == System.Windows.Input.Key.Tab || key == System.Windows.Input.Key.Escape) return;
                var candidate=new OverlayShortcut(System.Windows.Input.KeyInterop.VirtualKeyFromKey(key),
                    OverlayShortcut.FromKeyboard(modifiers));
                if (OverlayShortcut.TryParse(candidate.ToString(),out var parsed) && parsed==candidate)
                {
                    input.Text=candidate.ToString();
                    args.Handled=true;
                }
            };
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
        if (action == OverlayAction.Campaign)
        {
            ToggleCampaign(foreground);
            return;
        }
        if (action == OverlayAction.Dismiss && _campaignWindow is { } campaign)
        {
            if (campaign.Guide.Active) campaign.Guide.Stop();
            else if (!campaign.View.Escape()) campaign.Close();
            return;
        }
        _campaignWindow?.Close();
        if (action is OverlayAction.TrialRelic or OverlayAction.TrialMap)
        {
            ShowTrials(foreground,action==OverlayAction.TrialRelic);
            return;
        }
        if (action==OverlayAction.Dismiss && _trialWindow is {} trial)
        {
            if (trial.Guide.Active) trial.Guide.Stop();
            else if (!trial.View.Escape()) CloseTrials();
            return;
        }
        CloseTrials();
        if (action is OverlayAction.Stash or OverlayAction.Rewards)
        {
            ShowLoot(foreground,action==OverlayAction.Rewards);
            return;
        }
        if (action==OverlayAction.Dismiss && _loot!=null)
        {
            if (_loot.Guide.Active) _loot.Guide.Stop();
            else CloseLoot();
            return;
        }
        CloseLoot();
        if (action == OverlayAction.TradePanel)
            OpenTradeShortcut(foreground,false,false);
        else if (action == OverlayAction.Launcher)
        {
            if (!_exiting && ItemAnalysisHotkey.IsForeground(foreground))
                GetOverlay().ToggleWheel(foreground);
        }
        else if (action == OverlayAction.Dismiss)
        {
            if (!_exiting && ItemAnalysisHotkey.IsForeground(foreground))
                _analysisOverlay?.DismissTopLayer();
        }
        else if (action is OverlayAction.Crafting or OverlayAction.Gear)
            OpenFromShortcut(foreground, action == OverlayAction.Crafting);
        else AnalyzeHoveredItem(foreground, action);
    }
}
