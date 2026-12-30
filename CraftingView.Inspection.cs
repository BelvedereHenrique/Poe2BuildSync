using Poe2BuildSync.Crafting;
using System.Windows;
using System.Windows.Controls;

namespace Poe2BuildSync;

public partial class CraftingView
{
    private sealed record Choice(string? Id, string Label);
    private sealed class ReviewRow
    {
        public required Evidence Evidence { get; init; }
        public string Caption => $"{Evidence.Source} · {Evidence.Text}";
        public required string Explanation { get; init; }
        public required Choice[] Choices { get; init; }
        public required Choice Choice { get; set; }
        public bool Selectable => Choices.Length > 1;
    }

    private sealed record CurrentRow(Evidence Evidence, string Description, bool CanLock, string Action);
    private BootCatalog _reviewCatalog = null!;
    private Target ReviewTarget => new(_reviewCatalog.Version, null, null, [], _reviewCatalog.Slot);
    private string? _defaultDraft;
    private void ReviewSlot(ArmourSlot slot)
    {
        _reviewCatalog = CatalogFor(slot);
        if (DraftName.Text == _defaultDraft)
            DraftName.Text = _defaultDraft = $"{slot.Name()} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
    }
    private Inspection? _inspection;
    private GuideSnapshot? _guide;
    private ReviewRow[] _reviewRows = [];
    private bool _importing;
    private bool _savedGuide;
    private bool _switching;
    internal Func<GuideSnapshot[]> Guides { get; set; } = () => [];
    internal event Action? ScanRequested;
    internal ScanSession Session => new(_profile, _project?.Id, _project?.Revision, Profit.Visibility==Visibility.Visible);

    private void Scan_Click(object sender, RoutedEventArgs e) => ScanRequested?.Invoke();

    private void CloseReview()
    {
        Review.Visibility = Visibility.Collapsed;
        Header.Visibility = Visibility.Visible;
        ShowTab();
        _switching = true;
        GuidePicker.ItemsSource = ReviewBase.ItemsSource = EvidenceRows.ItemsSource = null;
        RawItem.Clear();
        _switching = false;
        _inspection = null;
        _guide = null;
        _reviewRows = [];
    }

    private void CloseReview_Click(object sender, RoutedEventArgs e) => CancelReview();

    private void CancelReview()
    {
        _prepared = null;
        CloseReview();
    }

    private void StartReview(bool importing, bool savedGuide = false)
    {
        CloseReview();
        _reviewCatalog = _catalog;
        _importing = importing;
        _savedGuide = savedGuide;
        StartPage.Visibility = Visibility.Collapsed;
        Header.Visibility = Workbench.Visibility = Guided.Visibility = Lab.Visibility = Visibility.Collapsed;
        Review.Visibility = Visibility.Visible;
        SaveDraft.Visibility = importing && !savedGuide ? Visibility.Visible : Visibility.Collapsed;
        ReviewTitle.Text = importing ? "Review guide armour" : "Inspect armour";
        ReviewTitle.Text += $"  ·  {Character.Text}  /  {((_start || importing) && !savedGuide ? "New project" : _project?.Name ?? "New project")}";
        Accept.Content = importing ? savedGuide ? "Replace target with reviewed tiers" : "Create project from guide" : "Accept inspection";
        SeparateProject.Visibility = !_start && !importing && _project != null ? Visibility.Visible : Visibility.Collapsed;
        SeparateProject.IsChecked = !importing && _project != null && Editor.Visibility == Visibility.Visible && !_renaming;
        DraftPanel.Visibility = (_start && !savedGuide || _project == null || importing && !savedGuide) ? Visibility.Visible : Visibility.Collapsed;
        if (SeparateProject.IsChecked == true) DraftPanel.Visibility = Visibility.Visible;
        _defaultDraft = $"{_catalog.Slot.Name()} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        DraftName.Text = !importing && Editor.Visibility == Visibility.Visible && !_renaming && ProjectName.Text.Trim().Length > 0
            ? ProjectName.Text.Trim() : _defaultDraft;
        PastePanel.Visibility = importing ? Visibility.Collapsed : Visibility.Visible;
        GuidePicker.Visibility = importing && !savedGuide ? Visibility.Visible : Visibility.Collapsed;
        ClearPreview();
    }

    private void Separate_Changed(object sender, RoutedEventArgs e)
    {
        DraftPanel.Visibility = SeparateProject.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Replace.Visibility = Visibility.Collapsed;
        Replace.IsChecked = false;
        ReviewStatus.Text = "";
    }

    private void ClearPreview()
    {
        SaveDraft.IsEnabled = false;
        Accept.IsEnabled = false;
        ReviewStatus.Text = ReviewHint.Text = EvidenceInfo.Text = "";
        ReviewBase.Visibility = Replace.Visibility = Visibility.Collapsed;
        ReviewBase.ItemsSource = EvidenceRows.ItemsSource = null;
        Replace.IsChecked = false;
        _reviewRows = [];
        _inspection = null;
    }

    private void Raw_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_switching && ReviewBase != null) ClearPreview();
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        StartReview(false);
        RawItem.Focus();
    }

    internal void ReviewScan(string? raw)
    {
        if (Profit.Visibility==Visibility.Visible)
        {
            _=Profit.Import(raw);
            return;
        }
        StartReview(false);
        if (string.IsNullOrWhiteSpace(raw))
        {
            ReviewStatus.Text = "No item copied. Paste the item here or cancel and try another scan.";
            return;
        }
        if (raw.Length > 32768)
        {
            ReviewStatus.Text = "Copied text is too long. The project is unchanged.";
            return;
        }
        RawItem.Text = raw;
        Parse_Click(this, new RoutedEventArgs());
    }

    private void Inspect_Click(object sender, RoutedEventArgs e) => ReviewScan(_project?.Details.Current?.Item.Raw);

    private void Parse_Click(object sender, RoutedEventArgs e)
    {
        ClearPreview();
        try
        {
            var slot = InspectionReader.DetectSlot(RawItem.Text);
            if (!_start && _project != null && slot != _catalog.Slot && SeparateProject.IsChecked != true)
                throw new InvalidDataException($"This project expects {_catalog.Slot.Name()}. Start a separate project for {slot.Name()}.");
            var item = InspectionReader.Parse(RawItem.Text, slot);
            ReviewSlot(slot);
            _inspection = item;
            EvidenceInfo.Text = $"{item.Rarity} · {item.Base} · iLvl {item.Level}\n" +
                string.Join(" · ", item.Properties.Concat(item.Requirements).Concat(item.Flags));
            SetBases(InspectionReader.Bases(_reviewCatalog, item.Base, item.Rarity == "Magic"));
        }
        catch (InvalidDataException ex) { ReviewStatus.Text = ex.Message; }
    }

    private void Import_Click(object sender, RoutedEventArgs e) => Import();
    internal void Import(GuideSnapshot? selected = null)
    {
        StartReview(true);
        var choices = selected == null ? Guides().OrderByDescending(g => Armour.GuideSlot(g.Item.Slot) == _catalog.Slot).ToArray() : [selected];
        if (choices.Length == 0)
        {
            GuidePicker.Visibility = Visibility.Collapsed;
            ReviewStatus.Text = "No synced armour. Sync a Mobalytics build or create a manual target.";
            return;
        }
        GuidePicker.ItemsSource = choices;
        GuidePicker.SelectedIndex = 0;
    }

    private void SavedGuide_Click(object sender, RoutedEventArgs e)
    {
        if (_project?.Details.Guide is not { } snapshot) return;
        StartReview(true, true);
        LoadGuide(snapshot);
    }

    private void Guide_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_switching && GuidePicker.SelectedItem is GuideSnapshot guide) LoadGuide(guide);
    }

    private void LoadGuide(GuideSnapshot guide)
    {
        ClearPreview();
        _guide = guide;
        var item = guide.Item;
        EvidenceInfo.Text = $"{guide.Label} · Set {item.WeaponSet ?? 1} · Revision {guide.Revision ?? "unknown"}\n" +
            string.Join(" · ", item.Stats.Select(s => $"{s.Name} {s.Value}").Concat(
                item.Requirements.Select(s => $"Requires {s.Name} {s.Value}")));
        if (item.IsUnique || Armour.GuideSlot(item.Slot) is not { } slot)
        {
            ReviewStatus.Text = "Choose non-unique body armour, a helmet, gloves or boots.";
            EvidenceInfo.Text += "\n" + string.Join("\n", item.Modifiers);
            return;
        }
        ReviewSlot(slot);
        SaveDraft.IsEnabled = !_savedGuide;
        SetBases(InspectionReader.Bases(_reviewCatalog, item.Name));
    }

    private void SetBases(BootBase[] bases)
    {
        if (bases.Length == 0)
        {
            ReviewStatus.Text = "Unknown base for this snapshot. Use a manual target or check the original text.";
            return;
        }
        ReviewBase.Visibility = Visibility.Visible;
        ReviewBase.ItemsSource = bases;
        if (bases.Length == 1) ReviewBase.SelectedIndex = 0;
        else ReviewStatus.Text = "Several bases match. Confirm the base by drop level.";
    }

    private void ReviewBase_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_switching || ReviewBase.SelectedItem is not BootBase basis) return;
        Accept.IsEnabled = false;
        ReviewStatus.Text = "";
        Replace.IsChecked = false;
        var rows = _inspection?.Rows ?? InspectionReader.GuideRows(_guide!.Item);
        try
        {
            _reviewRows = rows.Select(row => Resolve(row, basis)).ToArray();
            if (_savedGuide && _project?.Details.Imported is { } saved && saved.Length == rows.Length)
                for (int i = 0; i < saved.Length; ++i)
                {
                    var row = _reviewRows[i];
                    row.Choice = row.Choices.FirstOrDefault(c => c.Id == (saved[i].Mod ?? "")) ?? row.Choice;
                }
        }
        catch (Exception ex) when (ex is OverflowException or InvalidDataException)
        {
            ReviewStatus.Text = "Invalid modifier value or range. Check the original text.";
            return;
        }
        EvidenceRows.ItemsSource = _reviewRows;
        ReviewHint.Text = _importing
            ? "Choose exact tiers or explicitly exclude a line. Legacy rows lack source information. Resync for source labels."
            : "Confirm each uncertain line or keep it unknown. Only identified affixes can be locked. Previous spend is unknown.";
        if (basis.Runeforged)
            ReviewHint.Text += "\nRuneforged base · Inspection available. Crafting routes and odds are unverified.";
        if (!_importing && SeparateProject.IsChecked != true && _project?.Details.Current is { } previous)
        {
            var item = _inspection!;
            var removed = previous.Item.Rows.Select(r => r.Text).Except(item.Rows.Select(r => r.Text));
            var added = item.Rows.Select(r => r.Text).Except(previous.Item.Rows.Select(r => r.Text));
            ReviewHint.Text += $"\nPrevious · {previous.Item.Base} · iLvl {previous.Item.Level}" +
                string.Concat(removed.Select(t => $"\n− {t}")) + string.Concat(added.Select(t => $"\n+ {t}"));
            if (previous.BaseId != basis.Id || previous.Item.Level != item.Level)
                Replace.Visibility = Visibility.Visible;
        }
        Accept.IsEnabled = true;
    }

    private ReviewRow Resolve(Evidence row, BootBase basis)
    {
        var candidates = InspectionReader.Candidates(_reviewCatalog, row, basis, _inspection?.Level);
        var skip = new Choice("", _importing ? "Exclude from target" : "Keep unknown");
        var prompt = new Choice(null, "Choose a tier or review");
        var options = candidates.Select(a => new Choice(a.Id, $"{a.Side} · {a.Label}")).ToArray();
        var informational = row.Source is "Implicit" or "Rune" or "Enchant";
        var auto = candidates.Length == 1 && row.Source is "Prefix" or "Suffix" or "Explicit";
        return new ReviewRow
        {
            Evidence = row,
            Choices = informational ? [new Choice("", "Outside explicit slots")] : [prompt, ..options, skip],
            Choice = informational ? new Choice("", "Outside explicit slots") : auto ? options[0] : prompt,
            Explanation = informational ? "Separate effect" : candidates.Length == 0 ? "Unknown source, wording or tier for this base"
                : candidates.Length > 1 ? "Multiple tiers fit. Confirm one." : auto ? "One catalog match" : "Verify the source and tier"
        };
    }

    private void SaveDraft_Click(object sender, RoutedEventArgs e)
    {
        if (_guide == null || !SaveDraft.IsEnabled) return;
        var name = DraftName.Text.Trim();
        if (name.Length is 0 or > 48) { ReviewStatus.Text = "Name your guide draft."; return; }
        var project = NewCraft(name, ReviewTarget);
        if (Save(project with { Details = project.Details with { Guide = _guide } })) { _start = false; CloseReview(); }
        else ReviewStatus.Text = Message.Text;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (!Accept.IsEnabled || ReviewBase.SelectedItem is not BootBase basis) return;
        if (_reviewRows.Any(r => r.Choice?.Id == null))
        {
            ReviewStatus.Text = "Choose a tier or explicitly review each unresolved line before accepting.";
            return;
        }
        var rows = _reviewRows.Select(r => r.Evidence with { Mod = r.Choice.Id == "" ? null : r.Choice.Id }).ToArray();
        var ids = rows.Select(r => r.Mod).OfType<string>().ToArray();
        var project = DraftPanel.Visibility == Visibility.Visible
            ? NewCraft(DraftName.Text.Trim(), ReviewTarget) : _project!;
        if (project.Name.Length is 0 or > 48 || project.Target.Slot != _reviewCatalog.Slot || project.Target.Version != _reviewCatalog.Version)
        {
            ReviewStatus.Text = "Use a current project with a name of 1–48 characters.";
            return;
        }
        if (_inspection is { Rarity: "Magic" or "Normal" } start &&
            ids.GroupBy(id => _reviewCatalog.Mods[id].Side).Any(side => side.Count() > (start.Rarity == "Magic" ? 1 : 0)))
        {
            ReviewStatus.Text = "These ordinary slots conflict with the copied rarity. Check the source or keep uncertain lines unknown.";
            return;
        }
        var pool = _reviewCatalog.Evaluate(new(_reviewCatalog.Version, basis.Id, _inspection?.Level, ids, _reviewCatalog.Slot),
            _inspection == null ? null : _inspection with { Rows = rows });
        if (pool.Status is PoolStatus.Conflict or PoolStatus.Unknown || (_importing && ids.Length == 0))
        {
            ReviewStatus.Text = ids.Length == 0 ? "Choose at least one exact tier." : pool.Reason;
            return;
        }
        var planned = !_importing && project.Id == _project?.Id && _prepared?.Session == Session
            ? _prepared.Step : null;
        if (_importing)
        {
            if (project.Details.Current is { } existing && existing.BaseId != basis.Id)
            {
                ReviewStatus.Text = "This guide uses a different base. Import into a new project instead.";
                return;
            }
            project = project with
            {
                Target = project.Target with { BaseId = basis.Id, Mods = ids },
                Details = project.Details with { Guide = _guide, Imported = rows }
            };
        }
        else
        {
            var item = _inspection! with { Rows = rows };
            var details = project.Details;
            var changed = project.Target.BaseId != null && basis.Id != project.Target.BaseId ||
                project.Target.Level != null && item.Level != project.Target.Level;
            var lostLock = details.LockLost(item);
            if ((changed || lostLock) && Replace.IsChecked != true)
            {
                ReviewStatus.Text = "Base, item level or a locked roll changed. Confirm to update constraints or save as a new project.";
                Replace.Visibility = Visibility.Visible;
                return;
            }
            var locks = changed ? [] : (details.Locks ?? []).Where(rows.Contains).ToArray();
            var replaced = changed || lostLock;
            var resetRisk = details.Current != null && replaced;
            var delta = RoutePlanner.Compare(details.Current?.Item, item, planned, replaced, project.Target.Mods);
            project = project with
            {
                Target = project.Target with { BaseId = basis.Id, Level = item.Level },
                Details = details with
                {
                    Current = new(Guid.NewGuid(), DateTimeOffset.UtcNow, basis.Id, item),
                    Locks = locks, AllowRemoval = details.AllowRemoval && !resetRisk && locks.Length == 0,
                    AllowReveals = details.AllowReveals && !resetRisk,
                    ReviewRequired = delta.Pause, LastOutcome = delta.Outcome,
                    Strategy = replaced ? null : details.Strategy
                }
            };
        }
        var proposed = project.Details.ReviewRequired == null ? planned?.Method : null;
        if (Save(project, proposed))
        {
            if (_start || _importing || DraftPanel.Visibility == Visibility.Visible)
            {
                _start = _lab = _guided = false;
                _compare = true;
            }
            else if (_inspection != null && project.Target.Mods.Length > 0)
            {
                _guided = true;
                _compare = project.Details.LastOutcome?.StartsWith("Hit",StringComparison.Ordinal) != true;
            }
            if (_lab && _inspection != null) { _lab = false; _guided = true; }
            CloseReview();
        }
        else ReviewStatus.Text = Message.Text;
    }

    private PoolResult WithLocks(Target target, bool checkingReveal = false)
    {
        var result = _catalog.Evaluate(target,_project?.Details.Current?.Item, checkingReveal);
        if (_project?.Details.Locks is not { Length: > 0 } locks ||
            result.Status == PoolStatus.Conflict || target.Mods.Length == 0) return result;
        var combined = target.Mods.Concat(locks.Select(r => r.Mod).OfType<string>()).Distinct().ToArray();
        var check = _catalog.Evaluate(target with { Mods = combined },_project.Details.Current?.Item,checkingReveal);
        return check.Status == PoolStatus.Conflict
            ? check with { Reason = $"Blocked by locked affixes ({string.Join(", ", locks.Select(l => l.Text))}). {check.Reason}" }
            : result;
    }

    private void ShowCurrent(CraftProject? project, bool editable)
    {
        SavedGuide.Visibility = project?.Details.Guide == null ? Visibility.Collapsed : Visibility.Visible;
        SavedGuide.IsEnabled = editable;
        CurrentPanel.Visibility = Visibility.Collapsed;
        StartingConstraints.Visibility = Visibility.Visible;
        ItemProgress.Text = "";
        CurrentRows.ItemsSource = null;
        if (project?.Details.Current is not { } current) return;
        CurrentPanel.Visibility = Visibility.Visible;
        StartingConstraints.Visibility = Visibility.Collapsed;
        BasePicker.IsEnabled = Level.IsEnabled = false;
        var item = current.Item;
        CurrentInfo.Text = $"{item.Rarity} · {item.Base} · iLvl {item.Level}\nPrevious spend unknown";
        var known = item.Rows.Select(r => r.Mod).OfType<string>().Where(_catalog.Mods.ContainsKey).ToArray();
        var met = project.Target.Mods.Count(known.Contains);
        ItemProgress.Text = project.Target.Mods.Length == 0 ? "" : $"{met} of {project.Target.Mods.Length} exact tiers matched";
        var uncertain = item.Rows.Any(r => r.Mod == null && r.Source is not ("Implicit" or "Rune" or "Enchant"));
        if (item.Flags.Any(f=>!RoutePlanner.Explained(f,item)) || uncertain || !editable)
            ItemProgress.Text += "\n? Current item safety unknown. Pool check covers the base only.";
        else if (item.Rarity is "Rare" or "Magic")
        {
            var slots = item.Rarity == "Magic" ? 1 : 3;
            var prefixes = known.Count(id => _catalog.Mods[id].Side == "prefix");
            ItemProgress.Text += (ItemProgress.Text.Length > 0 ? "\n" : "") + $"Open slots · {slots - prefixes} prefix / {slots - (known.Length - prefixes)} suffix";
        }
        CurrentWarning.Text = string.Join(" · ", item.Flags.Concat(uncertain ? ["Unknown modifiers"] : Array.Empty<string>()));
        CurrentRows.ItemsSource = item.Rows.Select(r =>
        {
            var locked = project.Details.Locks?.Contains(r) == true;
            var matched = r.Mod != null && project.Target.Mods.Contains(r.Mod);
            var label = r.Mod != null && _catalog.Mods.TryGetValue(r.Mod, out var mod)
                ? (r.Fractured ? "Fractured " : r.Desecrated ? "Desecrated " : "") + (mod.Special ?? $"{mod.Side} T{mod.Tier}") : r.Source;
            return new CurrentRow(r, $"{(matched ? "✓ " : "")}{label} · {r.Text}", editable && r.Mod != null, locked ? "Unlock" : "Keep");
        }).ToArray();
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || sender is not FrameworkElement { DataContext: CurrentRow row } || !row.CanLock) return;
        var locks = (_project.Details.Locks ?? []).ToList();
        if (!locks.Remove(row.Evidence)) locks.Add(row.Evidence);
        Save(_project with { Details = _project.Details with { Locks = locks.ToArray(), AllowRemoval = false } });
    }
}
