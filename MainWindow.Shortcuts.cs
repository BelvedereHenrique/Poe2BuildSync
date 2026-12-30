using System.Windows;
using Poe2BuildSync.Services;
using System.IO;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private string Shortcut(OverlayAction action) =>
        _settings.OverlayShortcuts?.GetValueOrDefault(action.ToString()) ?? OverlayShortcut.Defaults[action];

    private void EditShortcuts_Click(object sender, RoutedEventArgs e)
    {
        SettingsPage.ScrollToVerticalOffset(ShortcutEditors.TranslatePoint(new System.Windows.Point(), (UIElement)SettingsPage.Content).Y);
        ShortcutEditors.Keycap(OverlayAction.PriceCheck).Focus();
    }

    private async Task<string?> SaveBindingsAsync(Dictionary<OverlayShortcut,OverlayAction> bindings)
    {
        var previous = _settings.OverlayShortcuts;
        _settings.OverlayShortcuts = bindings.Where(p => p.Value != OverlayAction.Dismiss)
            .ToDictionary(pair => pair.Value.ToString(), pair => pair.Key.ToString());
        try { await _configuration.SaveSettingsAsync(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.OverlayShortcuts = previous;
            return $"Could not save shortcuts. {ex.Message}";
        }
        RegisterAnalysisHotkey();
        return _analysisHotkey!.RegistrationError == 0 ? null : AnalysisShortcutHint.Text;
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
