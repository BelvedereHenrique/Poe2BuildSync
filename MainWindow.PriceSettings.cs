using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private sealed record PriceLeagueChoice(string Id, string Label);
    private bool _loadingPriceLeagues;

    private async Task LoadPriceLeaguesAsync()
    {
        if (_loadingPriceLeagues) return;
        _loadingPriceLeagues = true;
        PriceLeagueStatus.Text = "";
        var choices = new List<PriceLeagueChoice> { new("", "Follow current league") };
        var saved = _settings.PriceCheckLeagueOverride;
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
        if (!string.IsNullOrEmpty(saved) && choices.All(choice => choice.Id != saved))
            choices.Add(new(saved, saved));
        PriceLeaguePicker.ItemsSource = choices;
        PriceLeaguePicker.SelectedValue = saved ?? "";
    }

    private async void SavePriceLeague_Click(object sender, RoutedEventArgs e)
    {
        if (_loadingPriceLeagues || PriceLeaguePicker.SelectedValue is not string league) return;
        var previous = _settings.PriceCheckLeagueOverride;
        _settings.PriceCheckLeagueOverride = league;
        try
        {
            await _configuration.SaveSettingsAsync(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.PriceCheckLeagueOverride = previous;
            PriceLeagueStatus.Text = $"Could not save the league. {ex.Message}";
            return;
        }
        PriceLeagueStatus.Text = league.Length == 0 ? "Price checks and Crafting will follow the current league."
            : $"Price checks and Crafting will use {league}.";
        if (_analysisOverlay is { } overlay) await RefreshCraftingLeagueAsync(overlay);
    }

    private async Task RefreshCraftingLeagueAsync(ItemAnalysisOverlay overlay)
    {
        var setting = _settings.PriceCheckLeagueOverride;
        if (!string.IsNullOrEmpty(setting))
        {
            overlay.Crafting.UpdateTradeLeague(setting);
            return;
        }
        overlay.Crafting.UpdateTradeLeague(null);
        try
        {
            var leagues = await TradeMarket.Leagues(_overlayLifetime.Token);
            if (ReferenceEquals(_analysisOverlay, overlay) && _settings.PriceCheckLeagueOverride == setting)
                overlay.Crafting.UpdateTradeLeague(TradeMarket.DefaultLeague(leagues));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or
            KeyNotFoundException or InvalidOperationException or OperationCanceledException)
        {
            // Crafting remains usable with raw costs while the trade league is unavailable.
        }
    }
}
