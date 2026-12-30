using System.Windows;

namespace Poe2BuildSync;

// Describe the current surface only. Changing a subpage can start a new visit,
// but rebuilding lists, refreshing prices or advancing a timer never does.
internal static class ToolGuides
{
    internal static FrameworkElement[] Pages(CraftingView craft) =>
    [
        craft.StartPage, craft.Workbench, craft.Lab, craft.ActionPage, craft.RoutePage,
        craft.MethodPage, craft.Review, craft.Profit.Intro, craft.Profit.Bench, craft.Profit.Workspace,
        craft.Tablets.Gallery, craft.Tablets.Report
    ];

    private static GuideStep Tip(FrameworkElement target, string title, string body, bool interactive=false) =>
        new(() => target,title,body,interactive);

    internal static GuideStep[] UpdateSettings(FrameworkElement checks, FrameworkElement resync,
        FrameworkElement version, FrameworkElement checkApp, bool installed) =>
    [
        Tip(checks, "Follow Mobalytics builds", "Waymark can check your saved builds every five minutes. Leave automatic resync off if you want to review changes first."),
        Tip(resync, "Choose when to resync", "Enable build checks to use this option. Automatic resync downloads changed builds for you. Restart the in-game planner to see the changes."),
        Tip(version, "Find your Waymark version", installed
            ? "This is the installed app version. Waymark checks for new releases separately from your saved builds."
            : "You’re running a local test build. Only an installed copy of Waymark can update itself."),
        Tip(checkApp, "Check for a release", installed
            ? "Check for updates downloads a newer release when available. Choose Later in the banner to keep working, or restart when your work is saved."
            : "In the installed app, this button checks for a release. When one is ready, you can restart or choose Later. This tour leaves your installation alone.")
    ];

    internal static GuideStep[] UpdateBanner(FrameworkElement message, FrameworkElement restart, FrameworkElement later) =>
    [
        Tip(message, "Review the download", "This banner shows the Waymark version ready to install. You can keep using the current version until you restart."),
        Tip(restart, "Restart when ready", "Save your work and pause any active scans or timers first. Restart to update closes Waymark and applies the download."),
        Tip(later, "Keep working", "Later hides the banner. Open Settings and choose Check for updates to bring it back. Finishing the tour leaves the choice to you.")
    ];

    private static GuideStep[] Rules(CraftingView craft)
    {
        var steps = new List<GuideStep>
        {
            Tip(craft.RuleSummary, "Check your crafting rules", "Review the source and version for this armour slot. The live game patch may differ.")
        };
        if (craft.BundleActions.IsVisible)
        {
            steps.Add(Tip(craft.CheckRules, "Check for boot rules", "Look for a signed boot rules bundle on the latest release. You can review it before applying it across characters."));
            steps.Add(Tip(craft.OpenRulesBundle, "Review a local bundle", "Choose a saved .rules.json file. Waymark checks the signature before showing the changes."));
            if (craft.ApplyRules.IsVisible)
                steps.Add(Tip(craft.ApplyRules, "Apply reviewed rules", "This switches boot rules across characters. Projects using older rules will need review."));
            steps.Add(Tip(craft.RollBackRules, "Return to previous rules", "Roll back switches to the previous boot rules if available. It keeps your original items and spending history."));
        }
        if (craft.Revalidate.IsVisible)
            steps.Add(Tip(craft.Revalidate, "Review the project again", "Revalidate updates this project to the active rules and recalculates its plan. Review the new route before crafting."));
        steps.Add(Tip(craft.CloseRules, "Return to crafting", "Close discards any unapplied bundle. You can reopen Rules and replay this tour at any time."));
        return steps.ToArray();
    }

    internal static GuideStep[] Gear(GearDashboardView gear) =>
    [
        Tip(gear.Profiles,"Choose your character","Equipment, build and optional league belong to this character."),
        Tip(gear.Variants,"Choose a variant","Compare this character against the selected build variant."),
        Tip(gear.Board,"Inspect equipped gear","Choose an equipment slot to review its saved item.",true),
        Tip(gear.SelectedCard,"Check the selected slot","Review the equipped item and compare its modifiers before replacing it.")
    ];

    internal static GuideStep[] Crafting(CraftingView craft)
    {
        if (craft.RulesPanel.IsVisible) return Rules(craft);
        if (craft.Tablets.IsVisible) return Tablets(craft.Tablets);
        if (craft.Profit.IsVisible)
        {
            var p=craft.Profit;
            return [
                Tip(p.ImportBar,"Start with a base","Paste an advanced item copy or reuse your last inspection or price check. Scanning uses your configured shortcut."),
                Tip(p.MagicExample,"Try an essence","Start with an example magic amulet and try a virtual upgrade. Both examples work offline.",true),
                Tip(p.Example,"Improve a rare","Try a multi-step plan, or explore a replacement. Importing your own supported item saves a draft and checks comparable listings.",true),
                Tip(p.Saved,"Pick up a craft","Resume restores the saved rolls and checks fresh asking prices for the original item.",true),
                Tip(p.AffixList,"Follow the item","Green shows new rolls. Crossed out modifiers were removed. See before compares the last two states.",true),
                Tip(p.Suggestion,"Check the forecast","Average gain compares crafting with selling now. Loss risk measures the chance of doing worse. Unknown means the evidence is incomplete.",true),
                Tip(p.Categories,"Choose a method","Switch between orbs, essences and omen pairs. Counts show the options available for the current item.",true),
                Tip(p.Method,"Compare effects","Read the effect beside each icon. Essences show the stat and tier. An omen pair shows the combined cost. Red means a modifier will be lost.",true),
                Tip(p.TryRoll,"Simulate a step","Roll once to update the virtual item. No game items or currency are changed.",true),
                Tip(p.Repeat,"Test your path","Test plan adapts to the first roll. Test sequence repeats your steps and selected currency. Blocked attempts count as misses.",true),
                Tip(p.Timeline,"Branch from a step","Undo and roll again. The arrow links keep earlier branches available.",true),
                Tip(p.SwitchMode,"Tune the forecast","Advanced lets you change the target, optional budget, asking prices and sale filters for the original item.",true),
                Tip(p.TargetGroup,"Pick a sale target","Choose one new affix and the weakest roll you would accept. The pool excludes blocked groups.",true),
                Tip(p.Scope,"Match the market","Adjust the item levels, seller count and existing rolls. Check market compares the current item with a finished rare."),
                Tip(p.Values,"Account for misses","Set a resale estimate for a miss. Leave the budget blank for no cap. Missing costs keep a method out of the ranking.",true),
                Tip(p.Rolls,"Check the odds","Explore the eligible rolls and compare currency grades before spending. Checking odds does not contact trade.",true),
                Tip(p.Solve,"Compare your options","Recalculate locally to see the best first action and what to do after each outcome. Selling now costs nothing.",true),
                Tip(p.Back,"Return to your projects","The profit calculator leaves your saved armour projects unchanged.")
            ];
        }
        if (craft.Review.IsVisible) return
        [
            Tip(craft.ReviewTitle,"Check the imported item","Confirm the item and base before choosing where to keep it."),
            Tip(craft.RawItem,"Paste a copy","Copy your item in game and paste its text here. Review any missing or ambiguous modifiers.",true),
            Tip(craft.EvidenceRows,"Check detected rolls","Confirm the matched tiers and look for uncertain rolls."),
            Tip(craft.Accept,"Confirm the import","Apply the scanned item only after you have checked the project and its targets.")
        ];
        if (craft.StartPage.IsVisible) return
        [
            Tip(craft.Projects,"Select a project","Reopen a saved plan or manage your projects."),
            Tip(craft.StartScan,"Start from an item","Choose Scan my armour, then use "+craft.ScanKey.Text+" over the armour in PoE2."),
            Tip(craft.SlotPicker,"Plan from scratch","Choose a slot here to start fresh. The guide will follow you to the next page.",true),
            Tip(craft.Resume,"Resume your project","Continue from the current goals without creating a new project.",true)
        ];
        if (craft.Workbench.IsVisible) return
        [
            Tip(craft.BasePicker,"Choose a base","Check the armour type for your build. A change here can affect your available modifiers.",true),
            Tip(craft.Level,"Check item level","Item level determines which tiers can roll.",true),
            Tip(craft.Slots,"Count the open slots","Check prefix and suffix space before selecting another target."),
            Tip(craft.Search,"Find a modifier","Search for a stat, then select the tier you want in the results.",true),
            Tip(craft.PlanButton,"Review crafting routes","Open the route comparison once your goals are ready. No currency is spent by viewing routes.",true)
        ];
        if (craft.Lab.IsVisible) return
        [
            Tip(craft.LabRoute,"Choose a route","Select the strategy you want to test.",true),
            Tip(craft.LabCost,"Check material costs","Review known prices and look for any missing costs before treating this as a budget."),
            Tip(craft.LabOdds,"Check the odds","These estimates depend on the modifiers and available data for this route."),
            Tip(craft.TryStep,"Simulate a roll","Try a roll on the simulated item without recording real currency spent.",true),
            Tip(craft.UndoStep,"Undo a simulation","Go back one simulation step to try a different outcome.",true)
        ];
        if (craft.MethodPage.IsVisible) return
        [
            Tip(craft.Methods,"Set the allowed methods","Select which materials and actions the planner can consider."),
            Tip(craft.Removal,"Review removal risk","Only include removal if you accept losing a modifier."),
            Tip(craft.MechanicSearch,"Look up a mechanic","Search the reference for a material or method.",true)
        ];
        if (craft.RoutePage.IsVisible) return
        [
            Tip(craft.BudgetBox,"Set your budget","Compare the expected costs with the currency you are willing to spend."),
            Tip(craft.LeadTitle,"Check the suggested route","Check the starting item, costs and warnings before choosing a route."),
            Tip(craft.LeadFollow,"Choose a route","When you are ready, open the route to see the next craft.",true),
            Tip(craft.Alternatives,"Compare alternatives","Other methods may trade lower costs for a higher risk.")
        ];
        if (craft.SpendEditor.IsVisible) return
        [
            Tip(craft.SpentMethod,"Record the material","Choose what you used on the item in game."),
            Tip(craft.Quantity,"Check the quantity","Include any consumed omen before confirming."),
            Tip(craft.ConfirmSpend,"Review spending","Confirm only when this matches the actual craft. The guide saves nothing.")
        ];
        return
        [
            Tip(craft.Completed,"Check the finished item","Review the final rolls against your goals."),
            Tip(craft.StepName,"Check the next step","Confirm the material and the modifier you are targeting."),
            Tip(craft.StepRisk,"Review the risk","Check what could change before applying a material."),
            Tip(craft.Preflight,"Verify the conditions","Compare your item and any locks with the conditions shown here."),
            Tip(craft.VerifyItem,"Verify your item","Only confirm after checking the actual item in game."),
            Tip(craft.HistoryPanel,"Review your history","Open the history to review the steps and currency already recorded.")
        ];
    }

    private static GuideStep[] Tablets(TabletAnalysisView tablets) => tablets.Report.IsVisible ?
    [
        Tip(tablets.Conditions,"Review the search","Check the league, tablet, uses and roll requirements."),
        Tip(tablets.Primary,"Control the analysis","Start or resume a scan here. The guide never starts market searches."),
        Tip(tablets.Progress,"Track the scan","Watch completed searches, requests and estimated time remaining."),
        Tip(tablets.FinishEarly,"Finish with current evidence","Stop fetching new offers and estimate combinations from the evidence collected so far."),
        Tip(tablets.Tabs,"Inspect combinations","Select singles, pairs, triples or quadruples to compare the price evidence.",true),
        Tip(tablets.Required,"Narrow the report","Filter the current results by modifier without starting another scan.",true),
        Tip(tablets.ExportButton,"Share the report","Export a copy to share with another Waymark user.")
    ] :
    [
        Tip(tablets.SearchMode,"Choose coverage","Check whether you are taking a quick sample or searching each single and pair."),
        Tip(tablets.DelayPanel,"Pace your requests","Configure the delay range. Server cooldowns still apply.",true),
        Tip(tablets.ImportButton,"Bring in a report","Open an exported analysis to review another player's findings."),
        Tip(tablets.Tiles,"Choose a tablet","Open a tablet to review a saved report or see the available search actions.",true)
    ];
}
