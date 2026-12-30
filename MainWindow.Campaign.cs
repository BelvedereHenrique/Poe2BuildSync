using Poe2BuildSync.Campaign;
using Poe2BuildSync.Services;
using System.IO;
using System.Windows.Threading;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private CampaignSession? _campaign;
    private CampaignWindow? _campaignWindow;
    private readonly DispatcherTimer _campaignTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };

    private CampaignSession CampaignForProfile()
    {
        if (_campaign != null && (_campaign.Data.Profile != ActiveProfile.Id || _campaign.Data.League != _settings.EffectiveLeague))
            ResetCampaign(false);
        if (_campaign == null)
        {
            _campaign = new CampaignSession(ActiveProfile.Id, _settings.EffectiveLeague,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poe2BuildSync", "Campaign"));
            _campaignTimer.Tick += CampaignTick;
            _campaignTimer.Start();
        }
        return _campaign;
    }

    private void CampaignTick(object? sender, EventArgs args) => _campaign?.Pulse();

    private void ResetCampaign(bool reopen = true)
    {
        _campaignTimer.Stop();
        _campaignTimer.Tick -= CampaignTick;
        _campaignWindow?.Close();
        if (Guide.Page == DesktopCampaign) Guide.Stop();
        DesktopCampaign.End();
        _campaign?.Dispose();
        _campaign = null;
        if (reopen && !_exiting && NavCampaign.IsChecked == true) OpenDesktopCampaign();
    }

    private void OpenDesktopCampaign()
    {
        try
        {
            DesktopCampaign.IsEnabled = true;
            DesktopCampaign.Open(CampaignForProfile(), ActiveProfile.Name, Shortcut(OverlayAction.Campaign));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            DesktopCampaign.IsEnabled = false;
            SetStatus("Couldn’t load local campaign data. Check the Campaign folder in local app data.");
        }
    }

    private void ToggleCampaign(IntPtr foreground)
    {
        if (_campaignWindow != null) { _campaignWindow.Close(); return; }
        if (_exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        var game = _analysisOverlay?.OwnsWindow(foreground) == true ? _analysisOverlay.ResolveGameWindow() : foreground;
        if (!ItemAnalysisHotkey.IsGameWindow(game)) return;
        try
        {
            CloseLoot();
            CloseTrials();
            Guide.Stop();
            if (_analysisOverlay is { IsVisible: true } overlay) overlay.Dismiss();
            var session = CampaignForProfile();
            if (session.Editing || session.Previewing)
            {
                DesktopCampaign.Open(session, ActiveProfile.Name, Shortcut(OverlayAction.Campaign));
            }
            var window = new CampaignWindow(game, ItemAnalysisOverlay.ClientArea(game), _settings);
            _campaignWindow = window;
            ConnectPanelToolbar(window.Toolbar, window, game);
            window.Closed += (_, _) => _campaignWindow = null;
            window.Guide.SkipAll += DisableGuidance;
            void Tour() => window.View.StartTour(window.Guide, _settings.ReduceMotion);
            window.View.ReplayRequested += Tour;
            window.View.Open(session, ActiveProfile.Name, Shortcut(OverlayAction.Campaign), true);
            window.Present();
            if (!_settings.ToursDisabled) Tour();
        }
        catch (Exception ex)
        {
            _campaignWindow?.Close();
            Loot.LootFiles.Log("Opening campaign " + ex.GetType().Name);
            SetStatus("Couldn’t open the campaign guide. Check Campaign on desktop.");
        }
    }
}
