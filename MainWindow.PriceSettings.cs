using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private sealed record PriceLeagueChoice(string Id, string Label);
    private bool _loadingPriceLeagues;
    private Guid _leagueEditorProfile;
    private void LeagueScope_Click(object sender,RoutedEventArgs e)
    {
        PriceLeaguePicker.SelectedValue = InheritLeague.IsChecked == true
            ? _settings.PriceCheckLeagueOverride : _settings.EffectiveLeague;
    }

    private async Task LoadPriceLeaguesAsync()
    {
        if (_loadingPriceLeagues) return;
        _loadingPriceLeagues = true;
        PriceLeagueStatus.Text = "";
        var choices = new List<PriceLeagueChoice> { new("", "Follow current league") };
        var saved = _settings.EffectiveLeague;
        _leagueEditorProfile = ActiveProfile.Id;
        CharacterAlias.Text = ActiveProfile.CharacterAlias ?? "";
        LeagueProfile.Text = $"Trade settings for {ActiveProfile.Name}   ·   Shared changes apply to all profiles without an override.";
        InheritLeague.IsChecked = ActiveProfile.TradeLeague == null;
        try
        {
            PriceLeaguePicker.IsEnabled = false;
            var leagues = await TradeMarket.Leagues(_overlayLifetime.Token);
            choices.AddRange(leagues.Select(league => new PriceLeagueChoice(league, league)));
        }
        catch (OperationCanceledException) when (_overlayLifetime.IsCancellationRequested) { return; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or
            KeyNotFoundException or InvalidOperationException or OperationCanceledException)
        {
            PriceLeagueStatus.Text = "Could not load the trade leagues. Reopen Settings to retry.";
        }
        finally { _loadingPriceLeagues = false; PriceLeaguePicker.IsEnabled = true; }
        if (_leagueEditorProfile != ActiveProfile.Id) { await LoadPriceLeaguesAsync(); return; }
        foreach (var id in new[]{saved,_settings.PriceCheckLeagueOverride})
            if (!string.IsNullOrEmpty(id) && choices.All(choice => choice.Id != id))
                choices.Add(new(id, id));
        PriceLeaguePicker.ItemsSource = choices;
        PriceLeaguePicker.SelectedValue = saved ?? "";
    }

    private async void SavePriceLeague_Click(object sender, RoutedEventArgs e)
    {
        if (_loadingPriceLeagues || PriceLeaguePicker.SelectedValue is not string league) return;
        var previous = _settings.PriceCheckLeagueOverride;
        var profile = ActiveProfile;
        if (profile.Id != _leagueEditorProfile) { await LoadPriceLeaguesAsync(); return; }
        var oldLeague = profile.TradeLeague;
        var oldAlias = profile.CharacterAlias;
        profile.CharacterAlias = CharacterAlias.Text.Trim();
        profile.TradeLeague = InheritLeague.IsChecked == true ? null : league;
        if (profile.TradeLeague == null) _settings.PriceCheckLeagueOverride = league;
        try
        {
            await _configuration.SaveSettingsAsync(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.PriceCheckLeagueOverride = previous;
            profile.TradeLeague = oldLeague;
            profile.CharacterAlias = oldAlias;
            PriceLeagueStatus.Text = $"Could not save the league. {ex.Message}";
            return;
        }
        PriceLeagueStatus.Text = league.Length == 0 ? "Price checks and Crafting will follow the current league."
            : $"Price checks and Crafting will use {league}.";
        UpdateHome();
        if (oldLeague != profile.TradeLeague || previous != _settings.PriceCheckLeagueOverride)
        {
            _desktopLeague=null;
            DesktopPrice.BindItem(null,"");
            if (_analysisOverlay is { } current && current.PriceCheck.IsVisible)
                current.Dismiss();
            _analysisOverlay?.PriceCheck.BindItem(null,"");
            if (_analysisOverlay?.Trading.IsVisible==true) _analysisOverlay.Dismiss();
            _analysisOverlay?.Trading.Forget();
            CloseLoot();
            DesktopLoot.End();
            ResetTrials();
            ResetCampaign();
        }
        if (_analysisOverlay is { } overlay) await RefreshCraftingLeagueAsync(overlay);
    }

    private async Task RefreshCraftingLeagueAsync(ItemAnalysisOverlay overlay)
    {
        var setting = _settings.EffectiveLeague;
        if (!string.IsNullOrEmpty(setting))
        {
            overlay.Crafting.UpdateTradeLeague(setting);
            return;
        }
        overlay.Crafting.UpdateTradeLeague(null);
        try
        {
            var leagues = await TradeMarket.Leagues(_overlayLifetime.Token);
            if (ReferenceEquals(_analysisOverlay, overlay) && _settings.EffectiveLeague == setting)
                overlay.Crafting.UpdateTradeLeague(TradeMarket.DefaultLeague(leagues));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or
            KeyNotFoundException or InvalidOperationException or OperationCanceledException)
        {
            // Crafting remains usable with raw costs while the trade league is unavailable.
        }
    }
}
