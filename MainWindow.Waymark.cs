using System.Collections.ObjectModel;
using System.Windows;
using Button = System.Windows.Controls.Button;
using RadioButton = System.Windows.Controls.RadioButton;
using Clipboard = System.Windows.Clipboard;
using System.Windows.Media;
using Poe2BuildSync.Services;

namespace Poe2BuildSync;

public partial class MainWindow
{
    internal sealed record RecentCheck(string Raw, string Name, string Base, string Time, ImageSource? Icon);
    private readonly ObservableCollection<RecentCheck> _recent = [];
    private bool _changingSection;
    private string? _desktopItem;
    private string? _desktopLeague;

    private void UpdateHome()
    {
        var shortcut = Shortcut(OverlayAction.PriceCheck);
        ProfileRecovery.Visibility = ActiveProfile.NeedsReview ? Visibility.Visible : Visibility.Collapsed;
        HomeContext.ToolTip = ActiveProfile.TradeLeague != null ? "Character league preference" : "Shared league preference";
        HomeContext.Text = $"{(ActiveProfile.CharacterAlias is {Length:>0} character ? character : ActiveProfile.Name)}   ·   {(_settings.EffectiveLeague is { Length: > 0 } league ? league : "Current league")}";
        PriceAction.Content = $"Price Check    {shortcut}";
        InspectAction.Content = $"Inspect    {Shortcut(OverlayAction.Inspect)}";
        CompareAction.Content = $"Compare    {Shortcut(OverlayAction.Analyze)}";
        NavPrice.ToolTip = $"Check a drop in game with {shortcut}";
        HistoryHint.Text = $"Hover over an item in PoE2 and press {shortcut}, or paste an item in Price Check. Your last eight items will appear here.";
        PasteHint.Text = $"Copy an item in PoE2 with Ctrl+C, then paste it here. For the overlay, use {shortcut}.";
        HistoryHint.Visibility = _recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Remember(string raw, Crafting.PriceItem item, ImageSource? icon)
    {
        var old = _recent.FirstOrDefault(entry => entry.Raw == raw);
        if (old != null) _recent.Remove(old);
        _recent.Insert(0, new(raw, item.Name, item.BaseType == item.Name ? "" : item.BaseType ?? "",
            DateTime.Now.ToString("HH:mm") + "   ↗", icon));
        if (_recent.Count > 8) _recent.RemoveAt(8);
        UseRecentCheck.Visibility = Visibility.Visible;
        UseRecentCheck.ToolTip = item.Name;
        HistoryHint.Visibility = Visibility.Collapsed;
    }

    private void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page } && FindName("Nav" + page) is RadioButton nav)
            nav.IsChecked = true;
    }

    private void Recent_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: RecentCheck entry }) return;
        if (sender == RecentChecks)
        {
            _desktopItem = entry.Raw;
            NavPrice.IsChecked = true;
        }
        else if (_analysisOverlay is { } overlay)
            overlay.PresentPriceCheck(overlay.DashboardAnchor, entry.Raw, _settings.EffectiveLeague, resume:true);
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var raw = Clipboard.GetText();
            if (raw.Length > 65536 || !raw.Contains("Rarity:") || Crafting.PriceItem.Parse(raw) == null)
            {
                PasteHint.Text = "No item found. Hover over an item in PoE2, press Ctrl+C and try again.";
                return;
            }
            _desktopItem = raw;
            ShowDesktopPrice(resume:false);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            PasteHint.Text = "The clipboard is busy. Try pasting again.";
        }
    }

    private void CompareRecent_Click(object sender, RoutedEventArgs e)
    {
        if (_recent.FirstOrDefault() is {} check) CompareCopy(check.Raw, null);
    }

    private void ShowDesktopPrice(bool resume = true)
    {
        UpdateHome();
        var raw = _desktopItem ?? _recent.FirstOrDefault()?.Raw ?? DesktopPrice.ItemCopy;
        _desktopItem = null;
        var league = _settings.EffectiveLeague;
        if (raw == null && league == _desktopLeague) return;
        _desktopLeague = league;
        DesktopPrice.ShowItem(raw, league, resume);
        if (raw == null) DesktopPrice.ItemName.Text = "Paste an item to start";
    }

    // One instance owns each project, scan and character editor across both windows.
    internal void ReturnTool(ItemAnalysisOverlay overlay)
    {
        if (DesktopHost.Children.Count == 0) return;
        var tool = DesktopHost.Children[0];
        DesktopHost.Children.Remove(tool);
        tool.Visibility = Visibility.Collapsed;
        overlay.PageBody.Children.Add(tool);
    }

    private void SelectPage(object sender)
    {
        if (_changingSection) return;
        var gear = sender == NavGear;
        var trading = sender == NavTrading;
        if (sender==NavInspect && PricePage.IsVisible && DesktopPrice.ItemCopy is {} copy &&
            copy!=_inspection.Current?.Raw) _inspection.Read(copy);
        var crafting = sender == NavCrafting || sender == NavTablets;
        HomePage.Visibility = sender == NavHome ? Visibility.Visible : Visibility.Collapsed;
        PricePage.Visibility = sender == NavPrice ? Visibility.Visible : Visibility.Collapsed;
        DesktopInspect.Visibility = sender == NavInspect ? Visibility.Visible : Visibility.Collapsed;
        if (DesktopLoot.Visibility==Visibility.Visible && sender!=NavLoot) DesktopLoot.End();
        DesktopLoot.Visibility=sender==NavLoot ? Visibility.Visible : Visibility.Collapsed;
        if (sender==NavLoot) DesktopLoot.Open(_settings.EffectiveLeague,Shortcut(OverlayAction.Stash),Shortcut(OverlayAction.Rewards));
        if (DesktopTrials.Visibility==Visibility.Visible && sender!=NavTrials) DesktopTrials.End();
        DesktopTrials.Visibility=sender==NavTrials ? Visibility.Visible : Visibility.Collapsed;
        if (sender==NavTrials) OpenDesktopTrials();
        if (DesktopCampaign.Visibility == Visibility.Visible && sender != NavCampaign) DesktopCampaign.End();
        DesktopCampaign.Visibility = sender == NavCampaign ? Visibility.Visible : Visibility.Collapsed;
        if (sender == NavCampaign) OpenDesktopCampaign();
        UpdateScrolling(_settings.InterfaceSize / 100d);
        DesktopHost.Visibility = gear || crafting || trading ? Visibility.Visible : Visibility.Collapsed;
        if (sender == NavHome) UpdateHome();
        if (sender == NavPrice && !(Guide.Navigating && DesktopPrice.HasItem && _desktopLeague == _settings.EffectiveLeague))
            ShowDesktopPrice();
        if (_analysisOverlay is { } existing && !(crafting && DesktopHost.Children.Contains(existing.Crafting)))
            ReturnTool(existing);
        if (!gear && !crafting && !trading) return;
        var overlay = GetOverlay();
        if (overlay.IsVisible) overlay.Dismiss();
        UIElement tool = gear ? overlay.Dashboard : trading ? overlay.Trading : overlay.Crafting;
        _changingSection = true;
        try
        {
            if (DesktopHost.Children.Count == 0)
            {
                overlay.PageBody.Children.Remove(tool);
                DesktopHost.Children.Add(tool);
                tool.Visibility = Visibility.Visible;
                if (gear) RefreshDashboard();
                else if (trading)
                {
                    overlay.Trading.InGame=false;
                    overlay.Trading.LeaveSide();
                    overlay.Trading.Open(ActiveProfile.Id,ActiveProfile.Name,_settings.EffectiveLeague);
                }
                else
                {
                    var league = _settings.EffectiveLeague;
                    overlay.Crafting.Open(ActiveProfile, league);
                    if (league.Length == 0) _ = RefreshCraftingLeagueAsync(overlay);
                }
            }
            if (crafting)
            {
                overlay.Crafting.SelectSection(sender == NavTablets);
                if (sender==NavCrafting) overlay.Crafting.ShowProfit();
            }
        }
        finally { _changingSection = false; }
    }

    private void ConnectWaymark(ItemAnalysisOverlay overlay)
    {
        ConnectGuide(overlay);
        overlay.CompareRequested += raw => CompareCopy(raw, overlay);
        overlay.GameToolRequested += action =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(overlay).Handle;
            var foreground = ItemAnalysisHotkey.IsForeground(handle) ? handle : overlay.DashboardAnchor;
            if (foreground == IntPtr.Zero || !ItemAnalysisHotkey.IsForeground(foreground) ||
                !ItemAnalysisHotkey.IsGameWindow(foreground == handle ? overlay.ResolveGameWindow() : foreground))
            {
                overlay.ShowShortcutWarning($"Focus PoE2 and press {Shortcut(action)} to open this tool.");
                return;
            }
            HandleOverlayShortcut(action, foreground);
        };
        overlay.Trading.LastInspection=()=>_inspection.Current?.Raw;
        ConnectTrading(overlay);
        overlay.TradingRequested+=()=>overlay.PresentTrading(ActiveProfile.Id,ActiveProfile.Name,_settings.EffectiveLeague);
        AttachInspector(overlay.Inspector,overlay);
        overlay.InspectRequested+=()=>
        {
            if (overlay.Inspector.IsVisible) return;
            if (overlay.PriceCheck.IsVisible && overlay.PriceCheck.ItemCopy is {} copy &&
                copy!=_inspection.Current?.Raw) _inspection.Read(copy);
            overlay.PresentInspector(overlay.DashboardAnchor);
        };
        overlay.EmptyRecent.Text = HistoryHint.Text;
        overlay.RecentChecks.ItemsSource = _recent;
        overlay.RecentChecks.AddHandler(Button.ClickEvent, new RoutedEventHandler(Recent_Click));
        overlay.PriceCheck.ItemOpened += Remember;
        overlay.Opening += () =>
        {
            Guide.Stop();
            Wheel.Hide();
            _returningTool=true;
            try { if (DesktopHost.Children.Count != 0) NavHome.IsChecked = true; }
            finally { _returningTool=false; }
        };
        overlay.Crafting.SectionChanged += tablets =>
        {
            if (_changingSection || !DesktopHost.Children.Contains(overlay.Crafting)) return;
            _changingSection = true;
            try { (tablets ? NavTablets : NavCrafting).IsChecked = true; }
            finally { _changingSection = false; }
        };
        overlay.BuildRequested += () =>
        {
            overlay.Dismiss();
            NavBuilds.IsChecked = true;
            ShowFromTray();
        };
        overlay.PriceRequested += () =>
        {
            if (_recent.FirstOrDefault() is { } entry)
                overlay.PresentPriceCheck(overlay.DashboardAnchor, entry.Raw, _settings.EffectiveLeague, resume:true);
            else overlay.ShowShortcutWarning($"Hover over a drop in PoE2 and press {Shortcut(OverlayAction.PriceCheck)}.");
        };
    }
}
