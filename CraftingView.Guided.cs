using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class CraftingView
{
    private sealed record Prepared(ScanSession Session, RouteStep Step);
    private sealed record HistoryRow(Attempt Attempt, string Label, string Action);
    private static readonly ItemIconService CurrencyIcons = new();
    private Prepared? _prepared;
    private Attempt? _editing;
    private bool _guided;
    private CraftRoute[] _choices = [];
    private CraftRoute? _chosen;
    private int _iconRequest;

    private void Workbench_Click(object sender, RoutedEventArgs e)
    {
        _lab = false;
        _start = false;
        _guided = false;
        _prepared = null;
        ShowTab();
    }

    private void Guided_Click(object sender, RoutedEventArgs e)
    {
        _lab = false;
        _start = false;
        _compare = true;
        _prepared = null;
        _guided = true;
        ShowTab();
    }

    private void ShowTab()
    {
        if (Review.Visibility == Visibility.Visible) return;
        MethodPage.Visibility = Visibility.Collapsed;
        StartPage.Visibility = When(_start);
        Navigation.Visibility = When(!_start);
        NewTarget.Visibility = When(!_start);
        if (_start)
        {
            Workbench.Visibility = Guided.Visibility = Lab.Visibility = Visibility.Collapsed;
            NewProjectIntro.Visibility = When(_project == null);
            ResumePanel.Visibility = When(_project != null);
            ResumeName.Text = _project?.Name;
            ResumeStatus.Text = _project?.Target.Mods.Length == 0 ? "Choose your first target" : _project?.Details.Current?.Item is { } boots
                ? $"{boots.Base} · iLvl {boots.Level} · {_project.Target.Mods.Count(id => boots.Rows.Any(r => r.Mod == id))} of {_project.Target.Mods.Length} targets met"
                : $"{_project?.Target.Mods.Length} exact targets · Planning";
            return;
        }
        var lab = _lab && _project != null;
        var active = !lab && _guided && _project != null;
        LabTab.IsEnabled = _project != null;
        LabTab.Style = (Style)FindResource(lab ? "NavActive" : "Nav");
        Lab.Visibility = lab ? Visibility.Visible : Visibility.Collapsed;
        GuidedTab.IsEnabled = _project != null;
        GuidedTab.Style = (Style)FindResource(active ? "NavActive" : "Nav");
        WorkbenchTab.Style = (Style)FindResource(active || lab ? "Nav" : "NavActive");
        ScanExisting.Content = active && _project?.Details.Current != null ? "Scan result" : "Scan item";
        ScanExisting.Style = (Style)FindResource("PrimaryButton");
        Workbench.Visibility = active || lab ? Visibility.Collapsed : Visibility.Visible;
        Guided.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ScanExisting.Visibility = PasteExisting.Visibility = ImportExisting.Visibility = Visibility.Visible;
        if (_prepared?.Session != Session) _prepared = null;
        if (lab) { OpenLab(); return; }
        if (!active || _project is not { } project)
        {
            GuidedTab.Content = "Routes";
            if (_project?.Details.Current != null)
            {
                try
                {
                    if (_store.History(_profile, _project.Id).Any(a => a.Confirmation == null))
                        GuidedTab.Content = "Routes · pending";
                }
                catch (Exception ex) when (IsStorageError(ex)) { Message.Text = $"History unavailable. {ex.Message}"; }
            }
            return;
        }
        GuidedTab.Content = "Routes";
        var plan = new RoutePlanner(_catalog).Plan(project);
        GuideBase.Text = plan.Base.Length == 0 ? "Review required" : plan.Base;
        GuideStatus.Text = plan.Complete ? project.Details.LastOutcome ?? "All exact tiers matched"
            : (project.Details.LastOutcome is { } outcome ? outcome + "\n" : "") + plan.Status;
        Completed.Visibility = plan.Complete ? Visibility.Visible : Visibility.Collapsed;
        if (plan.Complete) ScanExisting.Content = "Scan again";
        Methods.Visibility = plan.Complete ? Visibility.Collapsed : Visibility.Visible;
        FinalRows.ItemsSource = plan.Complete ? project.Details.Current!.Item.Rows.Select(row => new
        {
            Tier = row.Mod != null && _catalog.Mods.TryGetValue(row.Mod, out var affix)
                ? affix.Special ?? $"{row.Source} T{affix.Tier}" : row.Source,
            Description = row.Text,
            Ink = FindResource(row.Mod != null && project.Target.Mods.Contains(row.Mod) ? "SuccessBrush" : "TextBrush")
        }).ToArray() : null;
        VerifyItem.Visibility = project.Details.ReviewRequired == null ? Visibility.Collapsed : Visibility.Visible;
        Tiered.IsChecked = project.Details.AllowTiered;
        Batch.IsChecked = project.Details.AllowBatch;
        ShowMechanics();
        Omens.IsChecked = project.Details.AllowOmens;
        Reveals.IsChecked = project.Details.AllowReveals;
        Removal.IsEnabled = project.Details.Locks?.Length is not > 0;
        Removal.IsChecked = Removal.IsEnabled && project.Details.AllowRemoval;
        MethodNote.Text = (Removal.IsEnabled ? "Removal can lose any roll. With multiple rolls and omens, two can be lost. " : "Locks block removal. ") +
            "Matching upgrade essences appear automatically. Enable removal for Chaos, rare essences, alloys and Forgemarks.";
        TargetList.Text = string.Join("\n", project.Target.Mods.Select(id =>
            (project.Details.Current?.Item.Rows.Any(r => r.Mod == id) == true ? "✓ " : "○ ") +
            (_catalog.Mods.TryGetValue(id, out var mod) ? mod.Label : "Unknown tier")));
        _choices = plan.Routes;
        StartAnalysis(project,plan);
        _chosen = _choices.FirstOrDefault(r => r.Name == project.Details.Strategy);
        Restart.Visibility = project.Details.Current != null && !plan.Complete ? Visibility.Visible : Visibility.Collapsed;
        TargetList.Text += string.Concat((project.Details.Locks ?? []).Select(l => "\nKeep · " + l.Text));
        DisplayStep(_chosen);
        LoadHistory();
        BindDecision(plan);
    }

    private void VerifyItem_Click(object sender, RoutedEventArgs e)
    {
        if (_project?.Details.ReviewRequired == null) return;
        Save(_project with { Details = _project.Details with { ReviewRequired = null } });
    }

    private void Methods_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        _compare = true;
        Save(_project with { Details = _project.Details with
        {
            AllowTiered = Tiered.IsChecked == true,
            AllowBatch = Batch.IsChecked == true,
            AllowOmens = Omens.IsChecked == true,
            AllowReveals = Reveals.IsChecked == true,
            AllowRemoval = Removal.IsEnabled && Removal.IsChecked == true,
            Strategy = null
        }});
        if (Message.Text.Length == 0) Options_Click(sender,e);
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        _compare = true;
        var name = $"Fresh {_catalog.Slot.Name()} {DateTime.Now:HH-mm-ss}";
        var target = _project.Target with { Level = null };
        if (Save(NewCraft(name, target)))
            Message.Text = "Separate project created. Inspect a fresh base here. Your original item and locks are unchanged.";
    }

    private void DisplayStep(CraftRoute? route)
    {
        ++_iconRequest;
        StepIcon.Source = null;
        StepIcon.Visibility = Visibility.Collapsed;
        StepPanel.Visibility = RouteSummary.Visibility = route == null ? Visibility.Collapsed : Visibility.Visible;
        Ready.IsChecked = false;
        Instruction.Text = "";
        Outcomes.IsExpanded = false;
        GuideScroll.ScrollToTop();
        if (route == null) return;
        var step = route.Steps[0];
        var method = step.Method;
        Materials.Text = route.Materials + (route.Fresh ? "\nPlus a separate normal base. Acquisition cost unknown." : "");
        if (Settings.League.Length != 0 || Settings.Budget != null)
        {
            try
            {
                _prices = _store.Latest();
                Materials.Text = route.Materials + (route.Fresh ? "\nPlus a separate base · " + Money(Settings.BaseCost,Settings.Unit) : "") +
                    "\n" + CostText(route) + (_prices == null ? "" : $" · {Settings.League} · {(_prices.Current ? "" : "stale ")}{_prices.Stamp}") +
                    (Settings.Budget == null ? "" : "\nBudget · " + Money(Settings.Budget,Settings.Unit) +
                        (_left == null ? "" : " · " + Money(_left,Settings.Unit) + " left"));
            }
            catch (Exception ex) when (IsStorageError(ex)) { Materials.Text += "\nPrices unavailable."; }
        }
        PathSummary.ItemsSource = route.Steps.Select((s,i) => new
        {
            Name = $"{i+1}. {s.Method.Label}", s.Goal,
            Rolls = string.Join("\n", s.Pool.Select(a => $"{a.Side} · {a.Label}"))
        }).ToArray();
        StepKicker.Text = route.Fresh ? "Preview" : $"Step 1 of {route.Steps.Length}";
        StepName.Text = method.Label;
        if (IsVisible) _ = LoadCurrencyIcon(method.Currency, _iconRequest);
        StepGoal.Text = step.Goal;
        StepEffect.Text = (method.From == method.To ? "" : $"{method.From} → {method.To}. ") +
            (method.Replaces ? method.Grants != null ? "Removes one modifier and adds the listed effect." :
                 "Removes one modifier, then adds a random modifier from the resulting pool."
                : method.Removes && method.Draws == 2 ? "Removes two random modifiers at once. Both can be valuable."
                : method.Removes ? "Removes a modifier to free a slot or group."
                : method.Grants != null ? step.Pool.Length == 1 ? "Adds this exact tier. Values within the range may vary." :
                  "Adds one of the listed attributes. The exact attribute is random."
                : method.Draws > 1 && method.Side != null ? $"Adds four modifiers including three {method.Side} rolls."
                : method.Draws > 1 ? $"Adds {method.Draws} random modifiers. Each roll changes the remaining pool."
                : method.Side != null ? $"Adds one random {method.Side}. The omen limits the side only."
                : "Adds one random modifier. Existing rolls stay.");
        if (method.Floor > 0) StepEffect.Text += $" Minimum modifier level {method.Floor}. Families excluded entirely may roll lower. Pool is an upper bound.";
        StepRisk.Text = method.Removes
            ? "Permanent loss risk. " + (method.Side != null ? $"Any {method.Side} can disappear." :
                method.Omen == "Omen of Whittling" ? "The lowest-level modifier is at risk. Ties are uncertain." :
                "Any explicit modifier can disappear.") + " Check the loss list below."
            : method.Grants != null && step.Pool.Length == 1
                ? "Promotion consumes the essence and ends magic-only crafting."
                : "A miss consumes the materials and can fill the last slot or block the target tier.";
        if (!method.Removes && route.Steps.Any(s => s.Method.Removes))
            StepRisk.Text += " A later replacement risks existing rolls. Recheck after each scan.";
        Preflight.Text = route.Fresh
            ? "Inspect a normal base matching the example above before using any materials."
            : $"For this step, have {string.Join(" and ", method.Materials.Select(m => "1 × " + m))}. Verify the same {method.From.ToLowerInvariant()} item, standard rules matching {BootActions.Version} and no active omens or special effects. Stop if unsure.";
        Ready.Visibility = route.Fresh ? Visibility.Collapsed : Visibility.Visible;
        Recovery.Text = method.Removes
            ? "Stop after one attempt and rescan. If a desired roll disappears, review the revised target gaps before proceeding."
            : "After one attempt, scan the result before using more currency.";
        Outcomes.Header = $"{step.Pool.Length} modeled {(method.Removes ? "removals" : "tier rolls")} · odds unknown";
        if (Policy.Certain(step)) Outcomes.Header = "Modeled goal guaranteed · review outcomes";
        if (method.Reveals)
        {
            StepEffect.Text = $"Adds an unrevealed {method.Side}. At the Well of Souls, look for the exact target in the offered choices.";
            StepRisk.Text = $"The target may be absent. The {method.Side} slot is consumed. Never repeat the Rib on a desecrated item.";
            Recovery.Text = "If absent, stop and inspect the choices. Rescan after selecting. Do not spend another currency on an unrevealed result.";
            Outcomes.Header = "Candidate modifiers · actual choices unknown";
        }
        if (method.MarkedId != null)
        {
            StepEffect.Text = $"Replace only {method.Mark} with one random fractured {method.Side}.";
            StepRisk.Text = "The replacement is permanent, even on a miss. You cannot reforge this item again.";
            Preflight.Text += " Confirm that your league supports Forgemarks and the item has no other marks.";
            Recovery.Text = "Check that only the chosen roll is marked. Reforge once and scan the result.";
            Outcomes.Header = "Marked roll and possible permanent replacements";
        }
        if (method.Omen == "Omen of Light")
            StepRisk.Text = "This removes the desecrated modifier permanently. Check the listed loss.";
        else if (method.Removes && _project?.Details.Current?.Item.Rows.Any(r=>r.Fractured) == true)
            StepRisk.Text = "Permanent loss risk among the listed modifiers. Fractured rolls remain.";
        var goals = _project!.Target.Mods;
        if (method.Draws > 1) Outcomes.Header = method.Removes ? "At risk · two random losses" : "Initial pool · later rolls depend on earlier rolls";
        RollList.ItemsSource = step.Pool.OrderByDescending(a => goals.Contains(a.Id)).Select(a =>
            $"{(goals.Contains(a.Id) ? "Target · " : "")}{a.Side} · {a.Label}" +
            (step.AfterLoss == null ? "" : "\nAfter loss · " + step.AfterLoss[a.Id].Length + " possible tiers\n" +
                string.Join("\n", step.AfterLoss[a.Id].Select(g => "  + " + g.Label)))).ToArray();
        if (route.Fresh && _project.Details.Current != null)
        {
            Preflight.Text = "Preview for a different item. Create a separate project below to keep your current item and locks.";
            ScanExisting.Content = "Scan current item";
        }
    }

    private void MechanicSearch_Changed(object sender, TextChangedEventArgs e) => ShowMechanics();

    private void ShowMechanics()
    {
        if (_project == null || MechanicResults == null) return;
        var terms = MechanicSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _catalog.Reference(_project,terms.Length>0).Where(line =>
            terms.All(t => line.Contains(t, StringComparison.OrdinalIgnoreCase))).ToArray();
        MechanicResults.Text = matches.Length == 0 ? "No entry in this snapshot." : string.Join("\n\n", matches);
    }

    private async Task LoadCurrencyIcon(string name, int request)
    {
        var image = await CurrencyIcons.GetAsync(name, null, CancellationToken.None);
        if (request != _iconRequest || image == null) return;
        StepIcon.Source = image;
        StepIcon.Visibility = Visibility.Visible;
    }

    private void Ready_Click(object sender, RoutedEventArgs e)
    {
        _prepared = null;
        Instruction.Text = "";
        if (_compare || SpendEditor.Visibility == Visibility.Visible || Ready.IsChecked != true || _project == null ||
            _chosen is not CraftRoute { Fresh: false } route) return;
        try
        {
            if (ActiveRuleError != null || (_catalog.Slot == ArmourSlot.Boots && _store.LoadRules().Version != _catalog.Version))
            {
                Ready.IsChecked = false;
                Instruction.Text = "Rules changed or unavailable. Reopen Crafting and review Rules.";
                return;
            }
            var latest = _store.List(_profile).FirstOrDefault(p => p.Id == _project.Id);
            var replay = latest == null || latest.Revision != _project.Revision ? null :
                new RoutePlanner(_catalog).Plan(latest).Routes.FirstOrDefault(r => r.Name == route.Name);
            if (replay == null || replay.Steps[0].Method != route.Steps[0].Method)
            {
                ReloadProjects();
                Message.Text = "Project changed. Review the refreshed route.";
                return;
            }
            var method = replay.Steps[0].Method;
            if (BudgetBlock(latest!, method) is string blocked)
            {
                Ready.IsChecked = false;
                Instruction.Text = blocked;
                return;
            }
            _prepared = new(Session, replay.Steps[0]);
            Instruction.Text = method.MarkedId != null
                ? $"Use one {method.Currency} and mark only {method.Mark}. Verify that single mark at the Reforging Bench. Reforge once and rescan."
                : (method.Omen != null ? $"Activate only {method.Omen}. " : "") +
                $"Right-click one {method.Currency}, then left-click this item once. " +
                (method.Reveals ? "Reveal at the Well of Souls. Choose the exact target only if offered. Rescan." : "Rescan before continuing.");
        }
        catch (Exception ex) when (RuleFailure(ex))
        {
            Ready.IsChecked = false;
            Instruction.Text = $"Paused. {ex.Message}";
        }
    }

    private void LoadHistory()
    {
        ScanExisting.Style = (Style)FindResource(Completed.Visibility == Visibility.Visible ? typeof(Button) : "PrimaryButton");
        _editing = null;
        SpendEditor.Visibility = Visibility.Collapsed;
        HistoryPanel.IsExpanded = false;
        HistoryRows.ItemsSource = null;
        if (_project == null) return;
        Attempt[] history;
        try { history = _store.History(_profile, _project.Id); }
        catch (Exception ex) when (IsStorageError(ex))
        {
            SpendTotal.Text = $"History unavailable. {ex.Message}";
            HistoryPanel.Visibility = Visibility.Collapsed;
            return;
        }
        var totals = history.SelectMany(a => a.Lines).GroupBy(l => l.Material, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{g.Sum(l => (long)l.Quantity)} × {g.Key}").ToArray();
        SpendTotal.Text = totals.Length > 0 ? string.Join("\n", totals) : "Nothing recorded";
        HistoryPanel.Visibility = history.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var pending = history.Where(a => a.Confirmation == null).ToArray();
        HistoryPanel.Header = $"History · {pending.Length} pending";
        HistoryRows.ItemsSource = history.Select(a => new HistoryRow(a,
            $"#{a.Revision} · " + (a.Confirmation == null ? "Unconfirmed" : a.Lines.Length == 0 ? "No spend" : a.Summary),
            a.Confirmation == null ? "Review" : "Correct")).ToArray();
        if (pending.Length > 0) EditSpend(pending[0]);
    }

    private void EditSpend_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: HistoryRow row }) { EditSpend(row.Attempt); UpdateDecision(); }
    }

    private void EditSpend(Attempt attempt)
    {
        _prepared = null;
        Ready.IsChecked = false;
        Instruction.Text = "";
        _editing = attempt;
        SpendError.Text = "";
        SpendTitle.Text = attempt.Confirmation == null ? "Record this attempt" : $"Correct spend #{attempt.Revision}";
        SpendEditor.Visibility = Visibility.Visible;
        ScanExisting.Style = (Style)FindResource(typeof(Button));
        SpendScroll.ScrollToTop();
        var ribs = new[] { OddsModel.GnawedRib, OddsModel.PreservedRib, OddsModel.AncientRib }
            .SelectMany(m => new[] { m, m with { Omen = "Omen of Sinistral Necromancy" }, m with { Omen = "Omen of Dextral Necromancy" } });
        var proposal = attempt.Confirmation == null ? _catalog.Methods.Concat(ribs).FirstOrDefault(m => m.Label == attempt.Proposed) : null;
        var first = attempt.Lines.FirstOrDefault(l => !l.Material.StartsWith("Omen of ")) ?? attempt.Lines.FirstOrDefault();
        var currency = first?.Material ?? proposal?.Currency;
        var hides = new[] { OddsModel.ScarletHide, OddsModel.IncurableHide, OddsModel.UndyingHide };
        if (attempt.Confirmation == null && proposal == null)
            currency ??= hides.FirstOrDefault(h => attempt.Proposed?.StartsWith(h.Currency + " · mark ",StringComparison.Ordinal) == true)?.Currency;
        var names = _catalog.Methods.Concat(hides).Select(a => a.Currency)
            .Concat(_catalog.Rules.Materials.Where(n => !n.StartsWith("Omen of ")))
            .Concat(_catalog.Rules.Sockets.Select(s => s.Name)).Distinct().Order().Prepend("Choose currency").Append("Other").ToArray();
        SpentMethod.ItemsSource = names;
        SpentMethod.SelectedItem = currency == null ? names[0] : names.Contains(currency) ? currency : "Other";
        OtherMaterial.Text = SpentMethod.SelectedItem as string == "Other" ? currency ?? "" : "";
        Quantity.Text = (first?.Quantity ?? 1).ToString();
        SpentOmen.Text = attempt.Lines.FirstOrDefault(l => l != first)?.Material ?? proposal?.Omen ?? "";
    }

    private void SpentMethod_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (OtherMaterial == null) return;
        OtherMaterial.Visibility = SpentMethod.SelectedItem as string == "Other" ? Visibility.Visible : Visibility.Collapsed;
        SpentOmen.Clear();
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        SpendEditor.Visibility = Visibility.Collapsed;
        UpdateDecision();
        if (Completed.Visibility != Visibility.Visible) ScanExisting.Style = (Style)FindResource("PrimaryButton");
    }
    private void NoSpend_Click(object sender, RoutedEventArgs e) => RecordSpend([]);
    private void ConfirmSpend_Click(object sender, RoutedEventArgs e)
    {
        var name = SpentMethod.SelectedItem as string == "Other" ? OtherMaterial.Text.Trim() : SpentMethod.SelectedItem as string;
        if (SpentMethod.SelectedIndex < 1 || string.IsNullOrWhiteSpace(name) ||
            !int.TryParse(Quantity.Text, out int quantity) || quantity is < 1 or > 9999)
        {
            SpendError.Text = "Choose a currency and a positive quantity.";
            return;
        }
        var lines = new List<SpendLine> { new(name, quantity) };
        if (SpentOmen.Text.Trim() is { Length: > 0 } omen) lines.Add(new(omen, 1));
        RecordSpend(lines.ToArray());
    }

    private void RecordSpend(SpendLine[] lines)
    {
        if (_editing == null || _project == null) return;
        try
        {
            if (!_store.Record(_profile, _project.Id, _editing.Id, _editing.Confirmation, lines, _league))
                Message.Text = "This entry already changed. History refreshed.";
            _analyzed = null;
            ShowTab();
        }
        catch (Exception ex) when (IsStorageError(ex)) { SpendError.Text = ex.Message; }
    }
}
