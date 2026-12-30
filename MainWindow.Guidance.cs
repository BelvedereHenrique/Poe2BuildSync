using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Poe2BuildSync.Services;
using RadioButton = System.Windows.Controls.RadioButton;
using Color = System.Windows.Media.Color;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private bool _returningTool;

    private void InitializeGuidance()
    {
        Guide.SkipAll += DisableGuidance;
        DesktopLoot.ReplayRequested+=()=>VisitDesktop(true);
        DesktopLoot.TabChanged+=()=>VisitDesktop();
        DesktopTrials.ReplayRequested+=()=>VisitDesktop(true);
        DesktopTrials.PageChanged+=()=>VisitDesktop();
        DesktopCampaign.ReplayRequested += () => VisitDesktop(true);
        DesktopCampaign.PageChanged += () => VisitDesktop();
        InitializeLauncherEditor();
        Tour.SkipAll += DisableGuidance;
        Wheel.Selected += page =>
        {
            if (page is ToolPage.Loot or ToolPage.Rewards)
            {
                NavLoot.IsChecked = true;
                DesktopLoot.Switch(page == ToolPage.Rewards);
            }
            else if (FindName("Nav"+page) is RadioButton nav) nav.IsChecked=true;
        };
        PreviewKeyDown += (_,e) =>
        {
            if (Wheel.IsVisible) e.Handled=Wheel.HandleKey(e);
            else if (Guide.Active) e.Handled=Guide.HandleKey(e);
            else if (!_loadingSettings && !Tour.IsVisible && !ShortcutEditors.IsRecording &&
                OverlayShortcut.TryParse(Shortcut(OverlayAction.Launcher),out var key) &&
                key.Modifiers==OverlayShortcut.FromKeyboard(Keyboard.Modifiers) &&
                key.Key==KeyInterop.VirtualKeyFromKey(e.Key==Key.System?e.SystemKey:e.Key))
            {
                e.Handled=true;
                if(!e.IsRepeat) Wheel_Click(this,new());
            }
        };
        Deactivated += (_,_)=> { Wheel.Hide(); ShortcutEditors.CancelCapture(); };
    }

    private void Wheel_Click(object sender,RoutedEventArgs e)
    {
        if (_loadingSettings || Tour.IsVisible) return;
        Guide.Stop();
        Wheel.Open(_settings.LauncherList,order:_settings.LauncherOrder);
    }

    private void DisableGuidance()
    {
        ShowTours.IsChecked=false;
        Guidance_Click(this,new());
    }

    private async void Guidance_Click(object sender,RoutedEventArgs e)
    {
        _settings.ToursDisabled=ShowTours.IsChecked!=true;
        if (_settings.ToursDisabled)
        {
            Guide.Stop();
            _analysisOverlay?.Guide.Stop();
        }
        await SaveAppearanceAsync();
    }

    private void LoadDisplay()
    {
        ShowTours.IsChecked=!_settings.ToursDisabled;
        Contrast.IsChecked=_settings.StrongContrast;
        Motion.IsChecked=_settings.ReduceMotion;
        Compact.IsChecked=_settings.CompactControls;
        ListLauncher.IsChecked=_settings.LauncherList;
        HoldLauncher.IsChecked=_settings.HoldLauncher;
        ToolbarLabels.IsChecked=_settings.ShowToolbarLabels;
        SetLauncherOrder(_settings.LauncherOrder);
        AccentPicker.SelectedItem=Palette(_settings.Accent).Name;
        GameBounds.IsChecked=_settings.FollowGameBounds;
        OpacityPicker.Value=_settings.OverlayOpacity;
        InsetPicker.Value=_settings.OverlayInset;
        UpdateDisplayPreview();
    }

    private void UndoDisplay_Click(object sender,RoutedEventArgs e) => LoadDisplay();

    private async void ApplyDisplay_Click(object sender,RoutedEventArgs e)
    {
        _settings.StrongContrast=Contrast.IsChecked==true;
        _settings.ReduceMotion=Motion.IsChecked==true;
        _settings.CompactControls=Compact.IsChecked==true;
        _settings.LauncherList=ListLauncher.IsChecked==true;
        _settings.HoldLauncher=HoldLauncher.IsChecked==true;
        _settings.ShowToolbarLabels=ToolbarLabels.IsChecked==true;
        _settings.LauncherOrder=EditedOrder();
        _settings.Accent=SelectedAccent.Name;
        _settings.FollowGameBounds=GameBounds.IsChecked==true;
        _settings.OverlayOpacity=(int)OpacityPicker.Value;
        _settings.OverlayInset=(int)InsetPicker.Value;
        ApplyDisplay();
        SetStatus("Display and launcher updated.");
        await SaveAppearanceAsync();
    }

    private void ApplyDisplay()
    {
        var resources=System.Windows.Application.Current.Resources;
        resources["ReduceMotion"]=_settings.ReduceMotion;
        ApplyAccent(resources,Palette(_settings.Accent));
        bool contrast=_settings.StrongContrast;
        resources["WaymarkText"]=contrast ? Color.FromRgb(255,255,255) : Color.FromRgb(240,236,229);
        resources["WaymarkMuted"]=contrast ? Color.FromRgb(233,231,227) : Color.FromRgb(190,187,181);
        resources["WaymarkLine"]=contrast ? Color.FromRgb(154,147,132) : Color.FromRgb(58,56,51);
        resources["WaymarkContent"]=contrast ? Color.FromRgb(5,5,5) : Color.FromRgb(21,21,20);
        resources["WaymarkPadding"]=_settings.CompactControls ? new Thickness(10,4,10,4) : new Thickness(16,7,16,7);
        _analysisOverlay?.SetInterfaceSize(_settings.InterfaceSize);
    }

    private async void RestoreWindows_Click(object sender,RoutedEventArgs e)
    {
        _settings.OverlayPositions.Clear();
        _analysisOverlay?.SetInterfaceSize(_settings.InterfaceSize);
        SetStatus("Restored default positions and sizes for all overlay views.");
        await SaveAppearanceAsync();
    }

    private void Guide_Click(object sender,RoutedEventArgs e)=>VisitDesktop(true);
    private GuideStep[] UpdateBannerSteps() => ToolGuides.UpdateBanner(AppUpdateBannerText, RestartUpdate, LaterUpdate);
    private GuideStep[] UpdateSteps() =>
    [
        ..ToolGuides.UpdateSettings(CheckUpdatesCheck, AutoResyncCheck, VersionTextBlock, CheckAppUpdateButton, AppUpdater.IsInstalled),
        ..(AppUpdateBanner.IsVisible ? UpdateBannerSteps() : Array.Empty<GuideStep>())
    ];

    private void UpdatesTour_Click(object sender, RoutedEventArgs e) =>
        Guide.Start(UpdateSteps(), _settings.ReduceMotion, SettingsPage);

    private void UpdateBannerTour_Click(object sender, RoutedEventArgs e) =>
        Guide.Start(UpdateBannerSteps(), _settings.ReduceMotion, AppUpdateBanner);

    private void TryPrice_Click(object sender,RoutedEventArgs e)
    {
        _returningTool=true;
        try { NavHome.IsChecked=true; }
        finally { _returningTool=false; }
        VisitDesktop(true);
    }

    private static GuideStep Tip(FrameworkElement target,string title,string body) => new(()=>target,title,body);

    private void VisitDesktop(bool replay=false)
    {
        Guide.Stop();
        if (!replay && _settings.ToursDisabled || Tour.IsVisible || _loadingSettings) return;
        _analysisOverlay?.Guide.Stop();
        if (NavCampaign.IsChecked == true)
        {
            DesktopCampaign.StartTour(Guide, _settings.ReduceMotion);
            return;
        }
        if (NavTrials.IsChecked==true)
        {
            DesktopTrials.StartTour(Guide,_settings.ReduceMotion);
            return;
        }
        if (NavLoot.IsChecked==true)
        {
            DesktopLoot.StartTour(Guide,_settings.ReduceMotion);
            return;
        }
        if (NavInspect.IsChecked==true)
        {
            GuideInspector(Guide,DesktopInspect);
            return;
        }
        if (NavPrice.IsChecked==true || NavHome.IsChecked==true)
        {
            var steps=new List<GuideStep>();
            if (NavHome.IsChecked==true)
                steps.Add(new(()=>PriceAction,"Check your first item","Next opens Price Check. You can paste an item there or open it directly in game with "+Shortcut(OverlayAction.PriceCheck)+".",
                    Enter:()=>NavHome.IsChecked=true));
            void EnterPrice()
            {
                if (NavPrice.IsChecked!=true) NavPrice.IsChecked=true;
            }
            if (!DesktopPrice.HasItem || NavHome.IsChecked==true && _recent.Count==0)
                steps.Add(new(()=>PasteButton,"Bring an item into Waymark","",
                    true,()=>DesktopPrice.HasItem,EnterPrice,
                    ()=>DesktopPrice.HasItem ? "Item loaded. Select Next to choose the modifiers you want to compare." : PasteHint.Text));
            AddPriceSteps(steps,DesktopPrice,EnterPrice);
            Guide.Start(steps,_settings.ReduceMotion);
            return;
        }
        if (DesktopHost.Visibility==Visibility.Visible && _analysisOverlay is {} shared)
        {
            if (shared.Trading.IsVisible) { shared.Trading.StartTradingTour(Guide,_settings.ReduceMotion); return; }
            ToolGuide(Guide,shared);
            return;
        }
        GuideStep[] other=NavSettings.IsChecked==true ?
        [
            Tip(ShowTours,"Control your guides","Skip all turns off automatic guides everywhere. You can always replay a page from the sidebar."),
            Tip(SizePicker,"Choose a comfortable size","The same size applies to the desktop and in-game tools."),
            Tip(LauncherEditor,"Arrange your tools",$"Press {Shortcut(OverlayAction.Launcher)} or click Tools to open the launcher. Your toolbar follows the wheel clockwise from the top. Preview lets you try it before saving."),
            Tip(DisplaySample,"Preview the display","Try an accent, spacing or contrast setting. Apply display and launcher saves your changes. Undo edits restores the saved choices."),
            Tip(ShortcutEditors.Keycap(OverlayAction.PriceCheck),"Record a shortcut","Click a shortcut, then press the new keys together. Esc cancels. If two actions use the same shortcut, change one or swap their keys."),
            Tip(ShortcutEditors.Save,"Apply the new keys","Save shortcuts updates the game controls and hints immediately. Undo edits keeps your saved keys."),
            Tip(PriceLeaguePicker,"Set the trade league","Keep a shared league or choose a separate one for the active character."),
            ..UpdateSteps()
        ] : NavBuilds.IsChecked==true ?
        [
            Tip(BuildNameTextBox,"Name your build","Use a label you will recognize when selecting a character’s build."),
            Tip(BuildUrlTextBox,"Link your guide","Paste the Mobalytics link here. You decide when to add and sync the build."),
            Tip(BuildsList,"Review synced builds","Your registered builds and available updates appear here.")
        ] :
        [
            Tip(AnalysisVariantBox,"Select a build variant","Choose the equipment you want to compare against."),
            Tip(AnalysisItemText,"Compare a drop","Choose Use last price check when available, paste an item, or press "+Shortcut(OverlayAction.Analyze)+" over a drop in game."),
            Tip(AnalysisResult,"Read the comparison","Look for the modifiers that match your build and check what you would give up."),
            Tip(DashboardButton,"View equipped gear","Open Gear to manage saved equipment for each character.")
        ];
        Guide.Start(other,_settings.ReduceMotion);
    }

    internal static void AddPriceSteps(List<GuideStep> steps,PriceCheckView price,Action? enter=null)
    {
        steps.Add(new(()=>price.ItemName,"Check the item","Verify the base, quality and item states before setting your filters.",Enter:enter));
        steps.Add(new(()=>price.FilterScroll,"Choose matching modifiers","Select the properties you care about. More filters includes base type and rarity. P and S mark prefixes and suffixes.",true));
        steps.Add(new(()=>price.GuideFilter,"Adjust the range","Drag a minimum or maximum left or right, or click to type. Leave a bound empty for no limit.",true));
        steps.Add(new(()=>price.Review.IsVisible ? price.Review : price.SearchButton,"Search the market","",true,()=>price.HasCurrentResult,
            Hint:()=> price.HasCurrentResult ? "Your results are ready. Next explains the market response." :
                price.MarketLoader.IsVisible ? "Waiting for listings. Your search will only run once." :
                price.Review.IsVisible ? "Review the highlighted filter. Choose the suggested fix yourself, or go Back to adjust the values. Skipping a filter broadens your search." :
                !price.SearchButton.IsEnabled ? price.LeagueName.Text :
                "Click the highlighted Search listings button to request live prices. Next becomes available when the search completes."));
        steps.Add(new(()=>price.Results.HasItems ? price.MarketScroll : price.Status,"Read the results","",
            Hint:()=>price.Results.HasItems ? "These are asking prices. Compare seller, listing age and modifiers. Back keeps the current results." :
                "No matching listings. Go back and relax a minimum or clear a filter, then search again."));
    }

    private void GuideTrading(Spotlight guide,TradingView view)
    {
        List<GuideStep> steps=[];
        if (view.Compact)
        {
            steps.Add(new(()=>view.Modes,"Trade beside PoE2",$"Open the sidebar with {view.PanelKey}. Choose the matching game panel. The shortcut reads one frame only after you set up screen checks.",true));
            if (view.Mode==Trading.TradePanel.Exchange)
            {
                steps.Add(new(()=>view.Pair,"Set both amounts",$"Type or scroll, or select a number in PoE2. Tap {view.ItemKey} to copy what you pay. Hold to copy what you receive.",true));
                steps.Add(new(()=>view.RatioBox,"Scale an order","Scroll here to change both amounts by one whole lot. Click Copy beside a field or right-click it to paste into a selected field in PoE2.",true));
                steps.Add(new(()=>view.LogOrder,"Keep a receipt","Optionally attach a crop of the order. Record the order after placing it and mark it filled when complete. Both currencies update together.",true));
            }
            else if (view.Mode==Trading.TradePanel.Sell)
            {
                steps.Add(new(()=>view.SideTips,"Reprice a listing",$"Hover a priced item in your merchant tab. Hold {view.ItemKey} to track it or tap to open its price editor. Set submits immediately. For another currency, click Fill, then Switch. Waymark checks the dropdown once and accepts the orb. You confirm the listing in PoE2.",true));
                steps.Add(new(()=>view.SideList,"Find a listing", (view.InGame
                    ? "With your merchant tab open, click a name to replace the search in PoE2."
                    : "Click a name to copy it. In the game sidebar, the same click fills merchant search.")+
                    " Click the price for discounts and history. Sold records proceeds. Stop keeps the history without adding income.",true));
            }
            else steps.Add(new(()=>view.SideTips,"Log a purchase",$"Hover a merchant offer and tap {view.ItemKey}. Check the price, then confirm after buying. Waymark never buys for you.",true));
            steps.Add(new(()=>view.SideSetup,"Recognize this panel","Teach Waymark a fixed heading from each game panel. You can always select the tab yourself.",true));
            guide.Start(steps,_settings.ReduceMotion);
            return;
        }
        if (view.JournalPage.Visibility==Visibility.Visible && view.Workspace.IsVisible)
        {
            guide.Start([new(()=>view.JournalFilter,"Review trades","Filter by sales, purchases or orders. Search by item or currency. Reversals keep the original record and remove its value from Balance.",true)],_settings.ReduceMotion);
            return;
        }
        if (view.Workspace.IsVisible)
            steps.Add(new(()=>view.CompanionTab,"In-game trading",$"Use {view.PanelKey} in PoE2 for the merchant sidebar and exchange calculator. Use {view.ItemKey} over a listing to copy it.",true));
        if (view.ChooseLeague.Visibility==Visibility.Visible)
            steps.Add(new(()=>view.ChooseLeague,"Choose your league","History belongs to this character and league. Enter the league if offline.",true,
                ()=>view.Workspace.IsVisible));
        if (view.BalanceOpen)
        {
            steps.Add(new(()=>view.PeriodRow,"Choose a currency and period","Each period starts at zero. Add movements manually to chart received and spent currency.",true));
            steps.Add(new(()=>view.Chart,"Read the candles","Choose an hour, day or week. The wick shows the high and low. The body shows how the balance changed.",true));
            steps.Add(new(()=>view.Contributors,"Check the entries","Only confirmed movements affect the chart. Reverse an incorrect entry and add the correction.",true));
        }
        else if (!view.HasListing)
        {
            steps.Add(new(()=>view.Paste,"Track a listing","Paste an English item or fill in the details yourself. Matching items can be tracked separately.",true));
            steps.Add(new(()=>view.InitialAmount,"Keep the whole lot","Enter the price for the entire lot and check its currency and quantity.",true));
            steps.Add(new(()=>view.StartTracking,"Start the clock","Save only after listing in game. You can also enter a known listing time.",true));
        }
        else
        {
            steps.Add(new(()=>view.Clocks,"Read both clocks","Tracking starts when you save. The price clock restarts only when you confirm a different ask."));
            steps.Add(new(()=>view.Targets,"Plan a reduction","Choose a first reduction and a minimum in the current currency. Each price shows the actual cut after rounding.",true));
            steps.Add(new(()=>view.ManualRate,"Compare currencies","Enter the alternative currency per one original unit or refresh hourly exchange volumes. The source appears below.",true));
            steps.Add(new(()=>view.Options,"Preview a price","Choose a price. Copy amount only copies the number. Set the currency and price yourself in game.",true));
            steps.Add(new(()=>view.Confirm,"Keep an accurate history","Record the price you actually set. Rechecking an unchanged price leaves its age intact.",true));
            steps.Add(new(()=>view.History,"Review the listing","Stopping tracking keeps the history. Relisting starts a new clock.",true));
        }
        guide.Start(steps,_settings.ReduceMotion);
    }

    private void ConnectGuide(ItemAnalysisOverlay overlay)
    {
        overlay.Preferences=_settings;
        overlay.Guide.SkipAll+=DisableGuidance;
        void Open(bool replay)
        {
            overlay.Guide.Stop();
            overlay.Wheel.Hide();
            if ((!replay && _settings.ToursDisabled) || !overlay.IsVisible) return;
            if (overlay.Trading.IsVisible && overlay.PageBody.Children.Contains(overlay.Trading))
                overlay.Trading.StartTradingTour(overlay.Guide,_settings.ReduceMotion);
            else if (overlay.Inspector.IsVisible)
                GuideInspector(overlay.Guide,overlay.Inspector);
            else if (overlay.PriceCheck.IsVisible && overlay.PriceCheck.HasItem)
            {
                var steps=new List<GuideStep>();
                AddPriceSteps(steps,overlay.PriceCheck);
                overlay.Guide.Start(steps,_settings.ReduceMotion);
            }
            else if (overlay.StartPanel.IsVisible)
                overlay.Guide.Start([Tip(overlay.Toolbar[ToolPage.Price],"Price Check","Open a recent check or hover an item and press "+Shortcut(OverlayAction.PriceCheck)+"."),
                    Tip(overlay.StashLink,"Use the visible game panel","Open your stash, Runic Remnants or the Sekhemas map in game first, then choose its tool. Campaign opens your guide directly."),
                    Tip(overlay.Toolbar[ToolPage.Crafting],"Plan a craft","Set your targets or resume a saved project.")],_settings.ReduceMotion);
            else if (overlay.ItemPanel.IsVisible)
                overlay.Guide.Start([Tip(overlay.ItemText,"Compare an item","Check that Waymark detected the correct item."),
                    Tip(overlay.Comparisons,"Compare against your build","Review matching modifiers before saving as equipped."),
                    Tip(overlay.SaveSlot,"Choose the equipment slot","Only save items you actually equipped.")],_settings.ReduceMotion);
            else ToolGuide(overlay.Guide,overlay);
        }
        overlay.PageShown+=()=>Open(false);
        overlay.ReplayRequested+=()=>Open(true);
        // Explicit replay remains available after Skip all. Tab changes use the
        // shorter contextual guides instead of restarting the whole walkthrough.
        overlay.Trading.ReplayRequested+=()=>
        {
            if (!overlay.Trading.IsVisible) return;
            var host=DesktopHost.Children.Contains(overlay.Trading) ? Guide : overlay.Guide;
            overlay.Trading.StartTradingTour(host,_settings.ReduceMotion);
        };
        overlay.Trading.GuideRequested+=()=>
        {
            if (_settings.ToursDisabled || !overlay.Trading.IsVisible || overlay.Trading.Touring) return;
            GuideTrading(DesktopHost.Children.Contains(overlay.Trading) ? Guide : overlay.Guide,overlay.Trading);
        };
        // A refresh can reopen Rules after a bundle change. Only a deliberate
        // visit or explicit replay should start a tour.
        var craft = overlay.Crafting;
        void RulesGuide(bool replay)
        {
            if ((!replay && _settings.ToursDisabled) || !craft.RulesPanel.IsVisible) return;
            var host = DesktopHost.Children.Contains(craft) ? Guide : overlay.Guide;
            host.Start(ToolGuides.Crafting(craft), _settings.ReduceMotion, craft.RulesPanel);
        }
        craft.RulesButton.Click += (_, _) => RulesGuide(false);
        craft.RulesTour.Click += (_, _) => RulesGuide(true);
        var pages=ToolGuides.Pages(overlay.Crafting);
        foreach (var page in pages)
            page.IsVisibleChanged+=(_,_) =>
            {
                if (!page.IsVisible || _settings.ToursDisabled || _changingSection) return;
                Dispatcher.InvokeAsync(()=>
                {
                    if (!page.IsVisible || _settings.ToursDisabled || overlay.Wheel.IsVisible || Wheel.IsVisible ||
                        !ReferenceEquals(overlay,_analysisOverlay)) return;
                    var host=DesktopHost.Children.Contains(overlay.Crafting) ? Guide : overlay.Guide;
                    if (host.Page != page) ToolGuide(host,overlay);
                },System.Windows.Threading.DispatcherPriority.Loaded);
            };
        overlay.Crafting.SectionChanged+=_=> {
            if (overlay.CraftingOpen) Open(false);
            else if (!_changingSection && DesktopHost.Children.Contains(overlay.Crafting) && !_settings.ToursDisabled)
                ToolGuide(Guide,overlay);
        };
    }

    private void ToolGuide(Spotlight guide,ItemAnalysisOverlay overlay)
    {
        var gear = overlay.Dashboard;
        var craft = overlay.Crafting;
        var page = gear.IsVisible ? (FrameworkElement)gear :
            craft.RulesPanel.IsVisible ? craft.RulesPanel : ToolGuides.Pages(craft).FirstOrDefault(p => p.IsVisible);
        var steps = gear.IsVisible ? ToolGuides.Gear(gear) : ToolGuides.Crafting(craft);
        guide.Start(steps.Where(s=>s.Find()?.IsVisible==true).ToArray(),_settings.ReduceMotion,page);
    }
}
