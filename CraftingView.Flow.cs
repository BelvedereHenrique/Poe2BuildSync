using Poe2BuildSync.Crafting;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using Brush = System.Windows.Media.Brush;

namespace Poe2BuildSync;

public partial class CraftingView
{
    private bool _start = true;
    private bool _compare;
    private string? _family;
    private CraftAnalysis? _analysis;
    private CraftProject? _analyzed;
    private CancellationTokenSource? _analysisCancel;
    private OddsReport? _odds;
    private RollWeights? _weights;
    private string? _oddsError;
    private bool _busy;
    private sealed record Stat(string Key, string Label, string Count);
    private sealed record Swap(string Target, string Actual);

    private static Visibility When(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void StartCraft()
    {
        _start = true;
        _compare = _lab = _guided = false;
        _prepared = null;
        _family = null;
        Search.Clear();
        Filter.SelectedIndex = 0;
        FilterOptions();
        Editor.Visibility = Management.Visibility = MethodPage.Visibility = Visibility.Collapsed;
        ShowTab();
    }

    private void Resume_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        _start = false;
        _guided = _project.Target.Mods.Length > 0;
        _compare = _project.Details.Strategy == null || _project.Details.LastOutcome?.StartsWith("Miss",StringComparison.Ordinal) == true;
        ShowTab();
    }

    private CraftProject NewCraft(string name, Target target) =>
        new(Guid.NewGuid(), _profile, name, target)
        {
            Details = new()
            {
                AllowTiered = true, AllowOmens = true, AllowReveals = true, AllowBatch = true, AllowRemoval = true
            }
        };

    private void Scratch_Click(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Filter.SelectedIndex = 0;
        if (sender is not Button { Tag: ArmourSlot slot }) return;
        var target = new Target(CatalogFor(slot).Version, null, null, [], slot);
        if (Save(NewCraft($"{slot.Name()} {DateTime.Now:yyyy-MM-dd HH-mm-ss}", target)))
            Workbench_Click(sender,e);
    }

    private void Family_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Stat stat }) return;
        _family = stat.Key;
        FilterOptions();
        CatalogScroll.ScrollToTop();
    }

    private void AllStats_Click(object sender, RoutedEventArgs e)
    {
        _family = null;
        Search.Clear();
        FilterOptions();
        CatalogScroll.ScrollToTop();
    }

    private void BindStats(Affix[] options)
    {
        static string Title(string family) => family switch
        {
            "MovementVelocity" => "Movement speed",
            "IncreasedLife" => "Maximum life",
            "IncreasedMana" => "Maximum mana",
            _ => System.Text.RegularExpressions.Regex.Replace(family, "([a-z])([A-Z])", "$1 $2")
        };
        var groups = options.GroupBy(a => a.Family).OrderBy(g => g.Key switch
        {
            "MovementVelocity" => 0, "IncreasedLife" => 1,
            "FireResistance" or "LightningResistance" or "ColdResistance" => 2, _ => 3
        }).Select(g => new Stat(g.Key, Title(g.Key), $"{g.Count()} tiers")).ToArray();
        var browse = _family == null && string.IsNullOrWhiteSpace(Search.Text) && options.Length > 4;
        Families.Visibility = When(browse);
        Families.ItemsSource = browse ? groups : null;
        Options.Visibility = When(!browse);
        AllStats.Visibility = When(_family != null);
        Options.ItemsSource = _family == null ? options : options.Where(a => a.Family == _family).ToArray();
        if (browse) Count.Text = $"{groups.Length} stats · Choose a stat to see exact tiers";
        else if (_family != null) Count.Text = $"{Title(_family)} · {Options.Items.Count} tiers";
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        MethodPage.Visibility = Visibility.Visible;
        RoutePage.Visibility = ActionPage.Visibility = Visibility.Collapsed;
        Methods.IsExpanded = true;
        MethodPage.ScrollToHome();
        if (sender == Replacement && Removal.IsEnabled) Removal.Focus();
    }

    private void Priority_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_project != null && RoutePage.Visibility == Visibility.Visible) DrawRoutes();
    }

    private void DrawRoutes()
    {
        var routes = _choices;
        _prices = null;
        if (Settings.League.Length > 0)
        {
            try { _prices = _store.Latest(); }
            catch (Exception ex) when (IsStorageError(ex)) { Message.Text = "Prices unavailable."; }
        }
        var hasItem = _project!.Details.Current != null;
        BestFit.Visibility = When(routes.Length > 1);
        var analysis = _analysis;
        var ranked = RouteChoices.Rank(routes,Priority.SelectedIndex == 1,
            analysis == null ? null : r => analysis.Safety(r,hasItem));
        Cards.Children.Clear();
        OtherRoutes.Children.Clear();
        BestFit.Text = "";
        var seen = new HashSet<string>();
        foreach (var route in ranked)
        {
            var key = RouteChoices.Group(route,hasItem);
            if (Cards.Children.Count < 3 && seen.Add(key))
                Cards.Children.Add(RouteColumn(route,key,Cards.Children.Count == 0));
            else
                OtherRoutes.Children.Add(RouteButton(route,route.Label + " · " + route.Steps[0].Method.Label));
        }
        if (ranked.FirstOrDefault() is { } first)
        {
            var reason = Policy.Certain(first.Steps[0]) ? "The first step secures its modeled goal." :
                Priority.SelectedIndex == 1 ? "Prefer fewer possible first rolls while protecting existing stats." :
                "Prefer fewer materials while protecting existing stats.";
            BestFit.Text = first.Steps.Any(s => s.Method.Removes) ? "Loss possible · Review each outcome before choosing." :
                $"Best fit among enabled routes · {reason}";
        }
        Alternatives.Visibility = When(OtherRoutes.Children.Count > 0);
        FreshPair.Visibility = When(hasItem && !routes.Any(r => r.Fresh));
        Replacement.Visibility = When(hasItem);
        Priority.Visibility = When(routes.Length > 1);
        DrawPlan();
    }

    private Button RouteButton(CraftRoute route, string caption)
    {
        var button = new Button { Content = caption, Margin = new Thickness(0,4,0,0), ToolTip = route.Materials };
        button.Click += (_,_) =>
        {
            if (_project == null || !_choices.Contains(route)) return;
            if (route.Fresh && _project.Details.Current != null)
            {
                Restart_Click(button,new RoutedEventArgs());
                return;
            }
            _compare = false;
            if (!Save(_project with { Details = _project.Details with { Strategy = route.Name } }))
            {
                _compare = true;
                ShowTab();
            }
        };
        return button;
    }

    private Border RouteColumn(CraftRoute route,string title,bool first)
    {
        var step = route.Steps[0];
        var separate = route.Fresh && _project!.Details.Current != null;
        var panel = new DockPanel();
        var choose = RouteButton(route,separate ? "Copy goals" : route.Fresh ? "Preview route" : "Choose route");
        if (first && !route.Steps.Any(s => s.Method.Removes)) choose.Style = (Style)FindResource("PrimaryButton");
        DockPanel.SetDock(choose,Dock.Bottom);
        panel.Children.Add(choose);
        var body = new StackPanel();
        void Line(string text,string brush = "TextBrush",int size = 14) =>
            body.Children.Add(new TextBlock { Text = text, Foreground = (Brush)FindResource(brush),
                FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,8) });
        Line(title,"GoldBrush",17);
        Line(step.Method.Label,"TextBrush",15);
        Line(RouteChoices.Reason(route,_project!.Details.Current != null),"MutedBrush");
        Line($"Next · {step.Method.Materials.Length} {(step.Method.Materials.Length == 1 ? "material" : "materials")}\nFull route · {route.Steps.Sum(s=>s.Method.Materials.Length)} on a hit","MutedBrush");
        if (Settings.League.Length > 0)
        {
            var prices = _prices?.Current == true ? _prices : null;
            var cost = Quote.Route(route,Settings,prices,Settings.Display);
            Line($"On a hit · {Money(cost.Total,Settings.Display)}","MutedBrush");
        }
        if (!Policy.Certain(step)) Line("Next odds unknown","MutedBrush");
        if (_analysis is { } analysis)
        {
            var safety = analysis.Safety(route,_project.Details.Current != null);
            Line(analysis.Note(route,_project.Details.Current != null),
                safety >= MoveSafety.Safe ? "SuccessBrush" : safety is MoveSafety.Risky or MoveSafety.DeadEnd ? "GoldBrush" : "MutedBrush");
        }
        panel.Children.Add(body);
        return new Border { Child = panel, Padding = new Thickness(12), Margin = new Thickness(0,0,2,0),
            Background = (Brush)FindResource(first ? "NavActiveBrush" : "PanelBrush"),
            BorderThickness = new Thickness(0,2,0,0), BorderBrush = (Brush)FindResource(first ? "GoldBrush" : "LineBrush") };
    }

    private void BindDecision(CraftPlan plan)
    {
        var project = _project!;
        var item = project.Details.Current?.Item;
        var mismatch = (from target in project.Target.Mods
                        where _catalog.Mods.ContainsKey(target)
                        from row in item?.Rows ?? []
                        where row.Mod != null && row.Mod != target && _catalog.Mods.ContainsKey(row.Mod)
                           && _catalog.Mods[row.Mod].Family == _catalog.Mods[target].Family
                           && _catalog.Mods[row.Mod].Groups.Intersect(_catalog.Mods[target].Groups).Any()
                        select new Swap(target,row.Mod!)).FirstOrDefault();
        BlockedRoll.Visibility = When(mismatch != null);
        Adopt.Tag = mismatch;
        if (mismatch != null)
        {
            var actual = _catalog.Mods[mismatch.Actual].Label;
            ConflictNote.Text = $"{actual} occupies the group needed for {_catalog.Mods[mismatch.Target].Label}. Another Exalted Orb cannot add it.";
            Adopt.Content = $"Keep T{_catalog.Mods[mismatch.Actual].Tier} and change my goal";
        }
        RouteQuestion.Text = mismatch != null ? "What would you like to keep?" : "How do you want to get there?";
        if (!plan.Complete && project.Details.ReviewRequired == null && _chosen == null)
            _compare = true;
        UpdateDecision();
    }

    private void UpdateDecision()
    {
        var pending = SpendEditor.Visibility == Visibility.Visible;
        ActionTitle.Text = Completed.Visibility == Visibility.Visible ? "Finished item" :
            VerifyItem.Visibility == Visibility.Visible ? "Review this item" :
            pending ? "Review the last roll" : "Your next step";
        var compare = _compare && !pending && Completed.Visibility != Visibility.Visible && VerifyItem.Visibility != Visibility.Visible;
        GuidedTab.Content = compare ? "Routes" : "Compare routes";
        RoutePage.Visibility = When(compare);
        ActionPage.Visibility = When(!compare);
        StepPanel.Visibility = RouteSummary.Visibility = When(!pending && !compare && _chosen != null);
        if (compare)
        {
            DrawRoutes();
            RoutePage.ScrollToHome();
        }
    }

    private void Adopt_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || Adopt.Tag is not Swap swap) return;
        var target = _project.Target with { Mods = _project.Target.Mods.Select(id => id == swap.Target ? swap.Actual : id).ToArray() };
        if (WithLocks(target).Status != PoolStatus.Eligible)
        {
            Message.Text = "Review conflicting goals or locks before changing this tier.";
            return;
        }
        Save(_project with { Target = target, Details = _project.Details with { Strategy = null, AllowRemoval = false } });
    }
}
