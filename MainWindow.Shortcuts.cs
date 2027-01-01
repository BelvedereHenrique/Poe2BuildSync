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

    private void ConnectPanelToolbar(OverlayToolbar toolbar, Window window, IntPtr game)
    {
        toolbar.SetShortcuts(Shortcut);
        toolbar.OpenLauncher.Click += (_,_) => LeavePanel(window,game,null,fromKey:false);
        toolbar.Selected += page =>
        {
            if (page != toolbar.ActivePage) LeavePanel(window, game, page);
        };
    }

    private async void LeavePanel(Window panel, IntPtr game, ToolPage? page, bool fromKey=true)
    {
        if (_exiting || _changingProfile || !panel.IsVisible || !ItemAnalysisHotkey.IsGameWindow(game)) return;
        var token = _overlayLifetime.Token;
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(panel).Handle;
            if (!ItemAnalysisHotkey.IsForeground(game) &&
                !await ItemAnalysisHotkey.FocusGameAsync(handle,game,token)) return;
            if (!panel.IsVisible || _exiting || _changingProfile) return;
            panel.Close();
            // Let the old panel disappear before a tool reads the game screen.
            if (page is ToolPage.Loot or ToolPage.Rewards or ToolPage.Trials) await Task.Delay(100,token);
            if (_exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(game)) return;
            if (page is {} target) GetOverlay().LaunchFromPanel(game,target);
            else GetOverlay().ToggleWheel(game,fromKey);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void HandleOverlayShortcut(OverlayAction action, IntPtr foreground)
    {
        if (action == OverlayAction.Launcher)
        {
            if (_trialWindow?.Owns(foreground)==true) { LeavePanel(_trialWindow,_trialWindow.Game,null); return; }
            if (_campaignWindow?.Owns(foreground)==true) { LeavePanel(_campaignWindow,_campaignWindow.Game,null); return; }
            if (_loot?.Owns(foreground)==true) { LeavePanel(_loot,_loot.Game,null); return; }
        }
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
        if (action==OverlayAction.PriceCheck && TryStashPrice(foreground)) return;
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
