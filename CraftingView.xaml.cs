using Microsoft.Data.Sqlite;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Brush = System.Windows.Media.Brush;

namespace Poe2BuildSync;

public partial class CraftingView : System.Windows.Controls.UserControl
{
    private BootCatalog _catalog = new();
    private readonly ProjectStore _store;
    private Guid _profile;
    private CraftProject? _project;
    private bool _loading = true;
    private bool _renaming;

    public CraftingView() : this(new ProjectStore(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Poe2BuildSync", "crafting.db"))) { }

    internal CraftingView(ProjectStore store)
    {
        _store = store;
        InitializeComponent();
        Priority.ItemsSource = new[] { "Fewer materials", "Narrower roll pool" };
        Priority.SelectedIndex = 0;
        Filter.ItemsSource = new[] { "All sources", "Prefixes", "Suffixes", "Special sources" };
        Filter.SelectedIndex = 0;
        BasePicker.ItemsSource = _catalog.Craftable.Prepend(new BootBase("", "Any standard boots", 0, [])
            ).Select(b => new { b.Id, Label = b.Id.Length == 0 ? b.Name : b.Label }).ToArray();
        BasePicker.SelectedValuePath = "Id";
        Level.ItemsSource = Enumerable.Range(1, 100).Select(n => n.ToString()).Prepend("Any item level").ToArray();
        RuleLabel(null);
    }

    private Target Blank => new(_catalog.Version, null, null, []);

    internal void Open(CharacterProfile profile)
    {
        _analysisCancel?.Cancel();
        _analyzed = null;
        _start = true;
        _family = null;
        _lab = _guided = _compare = false;
        CloseRulePanel();
        try { _catalog = _store.LoadRules(); _ruleError = null; }
        catch (Exception ex) when (RuleFailure(ex)) { _ruleError = ex.Message; _catalog = new(); }
        CloseDelete();
        CloseReview();
        _profile = profile.Id;
        Character.Text = profile.Name;
        ReloadProjects();
    }

    private void ReloadProjects()
    {
        Message.Text = "";
        _loading = true;
        Search.Clear();
        Filter.SelectedIndex = 0;
        Editor.Visibility = Visibility.Collapsed;
        try
        {
            var projects = _store.List(_profile);
            Projects.ItemsSource = projects;
            LoadProject(projects.FirstOrDefault());
            StartCraft();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Projects.ItemsSource = null;
            LoadProject(null);
            Message.Text = $"Could not load projects. {ex.Message}";
        }
    }

    private static bool IsStorageError(Exception ex) => ex is SqliteException or IOException or
        UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or InvalidDataException;

    private void LoadProject(CraftProject? project)
    {
        _loading = true;
        if (_project?.Id != project?.Id) _family = null;
        _project = project;
        RuleLabel(project);
        Projects.Visibility = project == null ? Visibility.Collapsed : Visibility.Visible;
        Projects.SelectedItem = project;
        var target = project?.Target ?? Blank;
        BasePicker.SelectedValue = target.BaseId ?? "";
        Level.SelectedIndex = target.Level is < 1 or > 100 ? -1 : target.Level ?? 0;
        Rename.IsEnabled = DeleteProject.IsEnabled = project != null;
        Manage.IsEnabled = project != null;
        Management.Visibility = Visibility.Collapsed;
        PlanButton.IsEnabled = project != null && target.Mods.Length > 0;
        PlanButton.Content = target.Mods.Length == 0 ? "Choose an affix to plan" : "Compare routes";
        _loading = false;
        RefreshTarget(target);
        ShowTab();
    }

    private void RefreshTarget(Target target)
    {
        var result = WithLocks(target);
        var rows = target.Mods.Where(_catalog.Mods.ContainsKey).Select(id => _catalog.Mods[id]).ToArray();
        var editable = _project != null && target.Version == _catalog.Version &&
            rows.Length == target.Mods.Length && BasePicker.SelectedIndex >= 0 && Level.SelectedIndex >= 0;
        Options.IsEnabled = BasePicker.IsEnabled = Level.IsEnabled = Selected.IsEnabled = editable;
        Selected.ItemsSource = rows;
        ShowCurrent(_project, editable);
        Slots.Text = $"Prefixes  {rows.Count(a => a.Side == "prefix")} / 3     Suffixes  {rows.Count(a => a.Side == "suffix")} / 3";
        var (label, brush) = result.Status switch
        {
            PoolStatus.Eligible when rows.Any(a => a.Special != null) => ("Special source · check Guided Craft", "PendingBrush"),
            PoolStatus.Eligible => ("✓ Eligible in natural pool", "SuccessBrush"),
            PoolStatus.Conflict => ("× Natural pool blocked", "DangerBrush"),
            PoolStatus.Unknown => ("? Unknown", "PendingBrush"),
            _ => ("Choose your first target", "MutedBrush")
        };
        Verdict.Text = label;
        Verdict.Foreground = (Brush)FindResource(brush);
        Reason.Text = result.Status != PoolStatus.Empty ? result.Reason :
            _project?.Details.Current == null ? "Add an exact tier from the list. Scan boots to filter by their current rolls." :
            "Choose the exact tiers you want on these boots.";
        if (result.Status == PoolStatus.Empty && _project?.Details.Current?.Item is { Rarity: "Rare" } item &&
            item.Flags.Length == 0 && item.Rows.All(r => r.Source == "Implicit" || r.Mod != null && _catalog.Mods.ContainsKey(r.Mod)))
        {
            var rolls = item.Rows.Where(r => r.Mod != null).Select(r => _catalog.Mods[r.Mod!]).ToArray();
            if (rolls.Length == 5)
                Reason.Text = rolls.Count(a => a.Side == "prefix") == 2
                    ? "Choose a prefix for the last open slot." : "Choose a suffix for the last open slot.";
            else if (rolls.Length == 6)
                Reason.Text = "All slots are occupied. Clear the compatibility filter to choose a replacement target.";
        }
        MatchCount.Text = $"{result.Bases.Length} matching {(result.Bases.Length == 1 ? "base" : "bases")}";
        BaseResults.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        var matches = result.Bases.OrderBy(b => Math.Max(result.Minimum, b.Drop))
            .Select(b => new { b.Name, Minimum = $"iLvl {Math.Max(result.Minimum, b.Drop)}+" });
        var excluded = _catalog.Craftable.Except(result.Bases)
            .Where(b => target.BaseId == null || b.Id == target.BaseId)
            .Select(b => new { Name = $"{b.Label}\n{WithLocks(target with { BaseId = b.Id }).Reason}", Minimum = "Excluded" });
        Matches.ItemsSource = editable ? matches.Concat(excluded).ToArray() : Array.Empty<object>();
        if (!editable) MatchCount.Text = "";
        FilterOptions();
    }

    private void FilterOptions()
    {
        if (_loading) return;
        var words = Search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var options = _catalog.Mods.Values.Where(a => Filter.SelectedIndex switch
        {
            1 => a.Side == "prefix", 2 => a.Side == "suffix", 3 => !a.Natural || a.Alternative != null, _ => true
        }).Where(a => words.All(word => $"{a.Label} {a.Detail} {a.Source}".Contains(word, StringComparison.OrdinalIgnoreCase)))
          .Where(a => _project?.Target.Mods.Contains(a.Id) != true)
          .OrderByDescending(a => a.Family == "MovementVelocity").ThenBy(a => a.Family).ThenBy(a => a.Tier)
          .Select(a =>
          {
              var target = _project?.Target ?? Blank;
              var proposed = target with { Mods = [..target.Mods, a.Id] };
              var preview = WithLocks(proposed);
              var reason = preview.Status == PoolStatus.Eligible
                  ? _catalog.AdditionBlock(proposed, a, _project?.Details.Current?.Item)
                  : preview.Reason;
              return reason == null ? a : a with { BlockedReason = reason };
          }).Where(a => CompatibleOnly.IsChecked != true || a.BlockedReason == null).ToArray();

        Count.Text = options.Length == 0 ? CompatibleOnly.IsChecked == true
            ? "No compatible matches. Clear the checkbox to see all tiers and reasons."
            : "No more matches in this snapshot. Other sources are unknown."
            : Filter.SelectedIndex == 3 && CompatibleOnly.IsChecked == true
                ? "Clear the checkbox for unverified sources."
                : $"{options.Length} {(options.Length == 1 ? "available tier" : "available tiers")}";
        BindStats(options);
    }

    private void Compatible_Click(object sender, RoutedEventArgs e)
    {
        FilterOptions();
        CatalogScroll.ScrollToTop();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        _family = null;
        FilterOptions();
        CatalogScroll?.ScrollToTop();
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e) { _family = null; FilterOptions(); }

    private void Project_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && Projects.SelectedItem is CraftProject project) { _compare = true; LoadProject(project); }
    }

    private void Constraint_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _project == null || BasePicker.SelectedValue is not string id || Level.SelectedIndex < 0) return;
        Save(_project with { Target = _project.Target with
        {
            Level = Level.SelectedIndex == 0 ? null : Level.SelectedIndex,
            BaseId = id.Length == 0 ? null : id
        }});
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || sender is not FrameworkElement { DataContext: Affix affix }) return;
        var target = _project.Target;
        _family = null;
        if (!target.Mods.Contains(affix.Id))
            Save(_project with { Target = target with { Mods = [..target.Mods, affix.Id] } });
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || sender is not FrameworkElement { DataContext: Affix affix }) return;
        var target = _project.Target;
        Save(_project with { Target = target with { Mods = target.Mods.Where(id => id != affix.Id).ToArray() } });
    }

    private void EditName(bool rename)
    {
        Management.Visibility = Visibility.Collapsed;
        _renaming = rename;
        ProjectName.Text = rename ? _project?.Name : "";
        Editor.Visibility = Visibility.Visible;
        Message.Text = "";
        ProjectName.Focus();
        ProjectName.SelectAll();
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        Management.Visibility = Management.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        Editor.Visibility = Visibility.Collapsed;
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        StartCraft();
    }
    private void DeleteProject_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        DeleteWarning.Text = $"Permanently delete “{_project.Name}” for {Character.Text}? Its target, guide snapshot, inspection history, locks and spending records will be lost. This cannot be undone.";
        ProjectContent.IsEnabled = false;
        DeleteConfirmation.Visibility = Visibility.Visible;
        CancelDelete.Focus();
    }

    private void CloseDelete()
    {
        DeleteConfirmation.Visibility = Visibility.Collapsed;
        ProjectContent.IsEnabled = true;
    }

    private void CancelDelete_Click(object sender, RoutedEventArgs e) => CloseDelete();

    private void DeleteConfirmation_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseDelete();
    }

    private void ConfirmDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || DeleteConfirmation.Visibility != Visibility.Visible) return;
        CloseDelete();
        try { _store.Delete(_profile, _project); }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Message.Text = $"Could not delete project. {ex.Message}";
            return;
        }
        ReloadProjects();
    }
    private void Rename_Click(object sender, RoutedEventArgs e) => EditName(true);
    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Editor.Visibility = Visibility.Collapsed;
        Message.Text = "";
    }

    private void Name_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SaveName_Click(sender, e);
    }

    private void SaveName_Click(object sender, RoutedEventArgs e)
    {
        var name = ProjectName.Text.Trim();
        if (name.Length == 0) { Message.Text = "Enter a project name."; return; }
        if (!_renaming) _start = false;
        Save(_renaming && _project != null ? _project with { Name = name }
            : new CraftProject(Guid.NewGuid(), _profile, name, Blank));
    }

    private bool Save(CraftProject candidate, CraftMethod? proposed = null)
    {
        try
        {
            if (_project?.Id == candidate.Id && _project.Target != candidate.Target && candidate.Details.Current == _project.Details.Current)
                candidate = candidate with { Details = candidate.Details with { Strategy = null } };
            var saved = _store.Save(_profile, candidate, proposed);
            var others = Projects.Items.OfType<CraftProject>().Where(p => p.Id != saved.Id).ToArray();
            _loading = true;
            Projects.ItemsSource = others.Prepend(saved).ToArray();
            Editor.Visibility = Visibility.Collapsed;
            Message.Text = "";
            LoadProject(saved);
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LoadProject(_project);
            Message.Text = ex is SqliteException { SqliteExtendedErrorCode: 2067 }
                ? "This character already has a project with that name." : $"Could not save. {ex.Message}";
            return false;
        }
    }
}
