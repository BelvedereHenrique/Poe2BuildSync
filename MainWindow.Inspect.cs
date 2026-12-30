using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private readonly InspectSession _inspection=new(InspectBootRules);

    private async void SavePriorities()
    {
        try { await _configuration.SaveSettingsAsync(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Priorities updated for this session only. {ex.Message}");
        }
    }

    private static BootCatalog? InspectBootRules()
    {
        try { return ProjectStore.Tablets.LoadRules(); }
        catch (Exception ex) when (CraftingView.RuleFailure(ex)) { return null; }
    }

    private void AttachInspector(InspectView view,ItemAnalysisOverlay? overlay)
    {
        view.LastCheck=()=>_recent.FirstOrDefault()?.Raw;
        view.Connect(_inspection,Shortcut(OverlayAction.Inspect));
        if (overlay!=null) overlay.Closed+=(_,_)=>view.Disconnect();

        view.ReviewRequested+=item=>
        {
            if (overlay!=null) OpenCrafting(overlay.DashboardAnchor);
            else NavCrafting.IsChecked=true;
            GetOverlay().Crafting.ShowPlanner();
            GetOverlay().Crafting.ReviewScan(item.Raw);
        };
        view.ProfitRequested+=item=>
        {
            if (overlay!=null) OpenCrafting(overlay.DashboardAnchor);
            else NavCrafting.IsChecked=true;
            var craft=GetOverlay().Crafting;
            craft.ShowProfit();
            craft.ReviewScan(item.Raw);
        };
        view.PriceRequested+=item=>
        {
            if (overlay!=null)
                overlay.PresentPriceCheck(overlay.DashboardAnchor,item.Raw,_settings.EffectiveLeague,resume:true);
            else
            {
                _desktopItem=item.Raw;
                NavPrice.IsChecked=true;
            }
        };
        view.CompareRequested += item => CompareCopy(item.Raw, overlay);
    }

    private void CompareCopy(string raw, ItemAnalysisOverlay? overlay)
    {
        if (overlay!=null)
        {
            if (AnalysisVariantBox.SelectedItem is AnalysisVariant target &&
                ItemAnalysis.ParseItem(raw) is {} parsed)
            {
                var comparisons=ItemAnalysis.Compare(parsed,target.Variant);
                var message=comparisons.Count==0 ? ItemAnalysis.NoRecommendations(parsed,target.Variant) : null;
                PresentAnalysisOverlay(overlay.DashboardAnchor,parsed.Name,target.Label,message,
                    $"Item analyzed against {target.Label}.",comparisons,parsed);
                return;
            }
            overlay.Dismiss();
            ShowFromTray();
        }
        AnalysisItemText.Text=raw;
        NavAnalysis.IsChecked=true;
        AnalyzeActive_Click(this,new());
    }

    private void GuideInspector(Spotlight guide,InspectView view)
    {
        var steps=new List<GuideStep>();
        if (!view.HasItem)
            steps.Add(new(()=>view.ItemSources,"Inspect a drop",
                $"Hover over an item in PoE2 and press {Shortcut(OverlayAction.Inspect)}, or copy it with Ctrl+Alt+C and choose Paste item. You can also use your last price check when available.",
                true,()=>view.HasItem));
        steps.Add(Tip(view.Header,"Check the item","Confirm the base, item level and any special properties before comparing rolls."));
        steps.Add(new(()=>view.UniquePanel,"Read a unique",
            "Expand the drop label to see how many variable modifiers contributed. Click a Position bar to choose lower, higher or undecided.",true));
        steps.Add(new(()=>view.Potential,"Check crafting potential",
            "Expand this line for slot limits and item level requirements. On supported armour, Review in Crafting opens a preview without saving a project.",true));
        steps.Add(new(()=>view.BasisPanel,"Compare the base",
            "Expand Base comparison to see which unmodified bases lead each stat. The comparison includes every required level.",true));
        steps.Add(new(()=>view.ProjectionPanel,"Preview upgrades",
            "Open Quality to compare current stats with a quality estimate. Where the copy supports a rune preview, select a grade and check which socket would change.",true));
        steps.Add(new(()=>view.ScaleRow,"Choose a range",
            "This tier uses the copied range. Wider comparisons need a verified match in the local armour data.",true));
        steps.Add(new(()=>view.Rows,"Read the rolls",
            "P and S mark prefixes and suffixes. The number is the tier. The bar shows the roll within the range. Click it to reverse direction when lower is better.",true));
        steps.Add(new(()=>view.Pin,"Track a craft",
            $"Pin the item and inspect it again with {Shortcut(OverlayAction.Inspect)} or Paste item after crafting. Choose Same item to see what changed.",true));
        steps.Add(new(()=>view.PriorityPanel,"Mark your priorities",
            "Choose a preset, modifier and scope. Prefer and Avoid mark the row. Neutral masks a broader choice and Reset restores it. Undo reverses your last rule edit.",true));
        steps.Add(Tip(view.Footer,"Continue with the item","Open Price Check or Compare with the same item. Inspect does not search the market."));
        guide.Start(steps,_settings.ReduceMotion);
    }
}
