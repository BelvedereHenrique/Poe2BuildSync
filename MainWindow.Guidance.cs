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
        InitializeLauncherEditor();
        Tour.SkipAll += DisableGuidance;
        Wheel.Selected += page =>
        {
            if (FindName("Nav"+page) is RadioButton nav) nav.IsChecked=true;
        };
        PreviewKeyDown += (_,e) =>
        {
            if (Wheel.IsVisible) e.Handled=Wheel.HandleKey(e);
            else if (Guide.Active) e.Handled=Guide.HandleKey(e);
            else if (!_loadingSettings && !Tour.IsVisible && !ShortcutEditors.IsKeyboardFocusWithin &&
                OverlayShortcut.TryParse(Shortcut(OverlayAction.Launcher),out var key) &&
                key.Modifiers==OverlayShortcut.FromKeyboard(Keyboard.Modifiers) &&
                key.Key==KeyInterop.VirtualKeyFromKey(e.Key==Key.System?e.SystemKey:e.Key))
            {
                e.Handled=true;
                if(!e.IsRepeat) Wheel_Click(this,new());
            }
        };
        Deactivated += (_,_)=>Wheel.Hide();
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
        CompactToolbar.IsChecked=_settings.CompactToolbar;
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
        _settings.CompactToolbar=CompactToolbar.IsChecked==true;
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
            ToolGuide(Guide,shared);
            return;
        }
        GuideStep[] other=NavSettings.IsChecked==true ?
        [
            Tip(ShowTours,"Control your guides","Skip all turns off automatic guides everywhere. You can always replay a page from the sidebar."),
            Tip(SizePicker,"Choose a comfortable size","The same size applies to the desktop and in-game tools."),
            Tip(LauncherEditor,"Arrange your tools","Swap positions in Arrange tools. Preview opens a practice launcher, so you can test it without leaving Settings."),
            Tip(DisplaySample,"Preview the display","Try an accent, spacing or contrast setting. Apply display and launcher saves your changes. Undo edits restores the saved choices."),
            Tip(ShortcutEditors,"Set your shortcuts","Press a combination in a shortcut box. Save after checking for conflicts."),
            Tip(PriceLeaguePicker,"Set the trade league","Keep a shared league or choose a separate one for the active character.")
        ] : NavBuilds.IsChecked==true ?
        [
            Tip(BuildNameTextBox,"Name your build","Use a label you will recognize when selecting a character’s build."),
            Tip(BuildUrlTextBox,"Link your guide","Paste the Mobalytics link here. You decide when to add and sync the build."),
            Tip(BuildsList,"Review synced builds","Your registered builds and available updates appear here.")
        ] :
        [
            Tip(AnalysisVariantBox,"Select a build variant","Choose the equipment you want to compare against."),
            Tip(AnalysisItemText,"Compare a drop","Hover over an item in game and press "+Shortcut(OverlayAction.Analyze)+" to compare it with your build."),
            Tip(DashboardButton,"View equipped gear","Open Gear to manage saved equipment for each character.")
        ];
        Guide.Start(other,_settings.ReduceMotion);
    }

    internal static void AddPriceSteps(List<GuideStep> steps,PriceCheckView price,Action? enter=null)
    {
        steps.Add(new(()=>price.ItemName,"Check the item","Verify the base, quality and item states before setting your filters.",Enter:enter));
        steps.Add(new(()=>price.FilterScroll,"Choose matching modifiers","Select the properties you care about. More filters includes base type and rarity. P and S mark prefixes and suffixes.",true));
        steps.Add(new(()=>price.GuideFilter,"Adjust the range","Drag a minimum or maximum left or right, or click to type. Leave a bound empty for no limit.",true));
        steps.Add(new(()=>price.SearchButton,"Search the market","",true,()=>price.HasCurrentResult,
            Hint:()=> price.HasCurrentResult ? "Your results are ready. Next explains the market response." :
                price.MarketLoader.IsVisible ? "Waiting for listings. Your search will only run once." :
                price.Review.IsVisible ? "Use Back to adjust your filters, or skip the tour to review this search." :
                !price.SearchButton.IsEnabled ? price.LeagueName.Text :
                "Click the highlighted Search listings button to request live prices. Next becomes available when the search completes."));
        steps.Add(new(()=>price.Results.HasItems ? price.MarketScroll : price.Status,"Read the results","",
            Hint:()=>price.Results.HasItems ? "These are asking prices. Compare seller, listing age and modifiers. Back keeps the current results." :
                "No matching listings. Go back and relax a minimum or clear a filter, then search again."));
    }

    private void ConnectGuide(ItemAnalysisOverlay overlay)
    {
        overlay.Preferences=_settings;
        overlay.Guide.SkipAll+=DisableGuidance;
        void Open()
        {
            overlay.Guide.Stop();
            overlay.Wheel.Hide();
            if (_settings.ToursDisabled || !overlay.IsVisible) return;
            if (overlay.PriceCheck.IsVisible && overlay.PriceCheck.HasItem)
            {
                var steps=new List<GuideStep>();
                AddPriceSteps(steps,overlay.PriceCheck);
                overlay.Guide.Start(steps,_settings.ReduceMotion);
            }
            else if (overlay.StartPanel.IsVisible)
                overlay.Guide.Start([Tip(overlay.PriceButton,"Price Check","Open a recent check or hover an item and press "+Shortcut(OverlayAction.PriceCheck)+"."),
                    Tip(overlay.CraftingButton,"Plan a craft","Set your targets or resume a saved project.")],_settings.ReduceMotion);
            else if (overlay.ItemPanel.IsVisible)
                overlay.Guide.Start([Tip(overlay.ItemText,"Compare an item","Check that Waymark detected the correct item."),
                    Tip(overlay.Comparisons,"Compare against your build","Review matching modifiers before saving as equipped."),
                    Tip(overlay.SaveSlot,"Choose the equipment slot","Only save items you actually equipped.")],_settings.ReduceMotion);
            else ToolGuide(overlay.Guide,overlay);
        }
        overlay.PageShown+=Open;
        overlay.Crafting.Tablets.Report.IsVisibleChanged+=(_,_) =>
        {
            if (!overlay.Crafting.Tablets.Report.IsVisible || _settings.ToursDisabled) return;
            Dispatcher.InvokeAsync(()=>
            {
                if (!overlay.Crafting.Tablets.Report.IsVisible || _settings.ToursDisabled) return;
                var host=DesktopHost.Children.Contains(overlay.Crafting) ? Guide : overlay.Guide;
                if (!host.Active) ToolGuide(host,overlay);
            },System.Windows.Threading.DispatcherPriority.Loaded);
        };
        overlay.Crafting.SectionChanged+=_=> {
            if (overlay.CraftingOpen) Open();
            else if (!_changingSection && DesktopHost.Children.Contains(overlay.Crafting) && !_settings.ToursDisabled)
                ToolGuide(Guide,overlay);
        };
    }

    private void ToolGuide(Spotlight guide,ItemAnalysisOverlay overlay)
    {
        var gear=overlay.Dashboard;
        var craft=overlay.Crafting;
        var tablets=craft.Tablets;
        GuideStep[] steps=gear.Visibility==Visibility.Visible ?
        [
            Tip(gear.Profiles,"Choose your character","Each profile keeps its own equipment, build and optional league."),
            Tip(gear.Variants,"Choose a variant","Compare this character against the selected build variant."),
            Tip(gear.Board,"Inspect equipped gear","Choose an equipment slot to review its saved item.")
        ] : tablets.Visibility==Visibility.Visible ?
        [
            Tip(tablets.SearchMode,"Choose coverage","Check the search mode before starting an analysis."),
            Tip(tablets.DelayPanel,"Pace your requests","Configure the delay range. Server cooldowns still apply."),
            Tip(tablets.Tiles,"Choose a tablet","Open a tablet to review a saved report or start an analysis."),
            Tip(tablets.SearchProgress,"Track the scan","Watch completed searches, requests and estimated time remaining."),
            Tip(tablets.FinishEarly,"Finish with current evidence","Stop fetching new offers and calculate combinations from the evidence collected so far."),
            Tip(tablets.Tabs,"Inspect combinations","Compare prices and evidence by number of modifiers."),
            Tip(tablets.ExportButton,"Share the report","Export a copy to share with another Waymark user.")
        ] :
        [
            Tip(craft.Projects,"Select a project","Reopen your existing plan or manage saved projects."),
            Tip(craft.StartScan,"Start from an item","Scan armour in game to plan around its current modifiers."),
            Tip(craft.SlotPicker,"Start from scratch","Choose a slot to plan an item without scanning one."),
            Tip(craft.Level,"Check item level","The item level determines which tiers can roll."),
            Tip(craft.PlanButton,"Review the plan","Compare available routes before spending any currency."),
            Tip(craft.StepRisk,"Review risk","Check the consequences before applying a material.")
        ];
        guide.Start(steps.Where(s=>s.Find()?.IsVisible==true).ToArray(),_settings.ReduceMotion);
    }
}
