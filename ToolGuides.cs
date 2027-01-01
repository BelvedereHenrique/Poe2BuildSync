using System.Windows;

namespace Poe2BuildSync;

// Describe the current surface only. Changing a subpage can start a new visit,
// but rebuilding lists, refreshing prices or advancing a timer never does.
internal static class ToolGuides
{
    internal static FrameworkElement[] Pages(CraftingView craft) =>
    [
        craft.Profit.Intro, craft.Profit.Bench, craft.Profit.Workspace,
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
            : "This copy runs from a folder. Download a new portable ZIP to update it, or use the installer for automatic updates."),
        Tip(checkApp, installed ? "Check for a release" : "Find a new version", installed
            ? "Check for updates downloads a newer release when available. Choose Later in the banner to keep working, or restart when your work is saved."
            : "View releases opens the latest Waymark download on GitHub. Finish the tour to use this button.")
    ];

    internal static GuideStep[] UpdateBanner(FrameworkElement message, FrameworkElement restart, FrameworkElement later) =>
    [
        Tip(message, "Review the download", "This banner shows the Waymark version ready to install. You can keep using the current version until you restart."),
        Tip(restart, "Restart when ready", "Save your work and pause any active scans or timers first. Restart to update closes Waymark and applies the download."),
        Tip(later, "Keep working", "Later hides the banner. Open Settings and choose Check for updates to bring it back. Finishing the tour leaves the choice to you.")
    ];

    internal static GuideStep[] Gear(GearDashboardView gear) =>
    [
        Tip(gear.Profiles,"Choose your character","Equipment, build and optional league belong to this character."),
        Tip(gear.Variants,"Choose a variant","Compare this character against the selected build variant."),
        Tip(gear.Board,"Inspect equipped gear","Choose an equipment slot to review its saved item.",true),
        Tip(gear.SelectedCard,"Check the selected slot","Review the equipped item and compare its modifiers before replacing it.")
    ];

    internal static GuideStep[] Crafting(CraftingView craft)
    {
        if (craft.Tablets.IsVisible) return Tablets(craft.Tablets);
        var p=craft.Profit;
        return [
            Tip(p.ImportBar,"Start with a base","Paste an advanced item copy or reuse your last inspection or price check. Scanning uses your configured shortcut."),
            Tip(p.MagicExample,"Try an essence","Start with an example magic amulet and try a virtual upgrade. Both examples work offline.",true),
            Tip(p.Example,"Improve a rare","Try a multi-step plan, or explore a replacement. Importing your own supported item saves a draft and checks comparable listings.",true),
            Tip(p.Saved,"Pick up a craft","Resume restores the saved rolls and checks fresh asking prices for the original item.",true),
            Tip(p.Recovery,"Return to the sandbox","This item supports price comparison only. Paste another item or choose New item to browse saved crafts and examples.",true),
            Tip(p.MatchHint,"Price similar items","Waymark ticks strong rolls on rares. Keep the ones a buyer would want and press Check market. Every search will require them.",true),
            Tip(p.AffixList,"Follow the item","Green shows new rolls. Crossed out modifiers were removed. See before compares the last two states.",true),
            Tip(p.Routes,"Choose your route","Conservative compares average gain with selling. Gamble chases valuable hits, even when the average is negative. Check both the gain and the loss risk.",true),
            Tip(p.Advice,"Your next step","Preview step selects the suggested currency. Simulate roll tries it for free. After each roll, look here for the next step or a reason to stop.",true),
            Tip(p.CompareTargets,"Compare upgrades","The guide counts every priced upgrade. See the sellers and profit for each one here. Choose a row to focus on just that roll.",true),
            Tip(p.Suggestion,"Compare a plan","Average gain and loss risk cover the selected start and its follow-ups compared with selling now. Each Vaal estimate includes the full outcome table.",true),
            Tip(p.Categories,"Choose a method","Upgrade to rare for Forgemark and Desecrate. Corrupt previews possible outcomes and ends the branch. Undo lets you try another.",true),
            Tip(p.Method,"Compare effects","Mint marks your selection. Click it again or switch tabs to clear it. Remove omen keeps the underlying currency.",true),
            Tip(p.Forgemark,"Choose what to replace","Mark one or more modifiers before reforging. Each replacement becomes a locked, fractured roll.",true),
            Tip(p.Desecrate,"Reveal a modifier","Choose a bone, optionally with an omen, then pick a roll at the Well of Souls. A full item loses a modifier.",true),
            Tip(p.TryRoll,"Simulate a step","Each roll recalculates both routes with the remaining budget. No game items or currency are changed.",true),
            Tip(p.PasteUpgrade,"Review a real upgrade","Copy the changed item in game with Ctrl+Alt+C. Paste it here and confirm the amount you spent to refresh both routes.",true),
            Tip(p.Repeat,"Test your path","Test plan adapts after each roll. Test sequence repeats your steps and selected currency. Blocked attempts count as misses.",true),
            Tip(p.Timeline,"Branch from a step","Undo and roll again. The arrow links keep earlier branches available.",true),
            Tip(p.SwitchMode,"Return to your item","Advanced has the price and risk settings. Back to guide returns to the same roll and currency cards.",true),
            Tip(p.TargetGroup,"Pick an upgrade","Waymark compares upgrades it has prices for. Turn off Let Waymark choose to pick your own modifier and minimum roll.",true),
            Tip(p.RiskLimit,"Set your tolerance","Conservative checks the chance of losing money after costs. Change the limit and recalculate. Gamble respects your budget at any risk.",true),
            Tip(p.SearchOptions,"Search a little wider","Set item levels and seller count here. Also check lower tiers tries up to two extra searches for upgrades that lacked prices.",true),
            Tip(p.Decision,"Read the recommendation","Compare the estimated sale price now and after upgrading. The difference must cover the cost of the craft. Expand the first step to see the odds.",true),
            Tip(p.Values,"Account for misses","Change what you think the item will sell for if the upgrade succeeds or misses. A zero assumes you get nothing back.",true),
            Tip(p.Rolls,"Check the odds","Explore the eligible rolls and compare currency grades before spending. Checking odds does not contact trade.",true),
            Tip(p.Solve,"Compare your options","Recalculate locally to see the best first action and what to do after each outcome. Selling now costs nothing.",true),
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
