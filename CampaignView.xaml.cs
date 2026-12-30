using Poe2BuildSync.Campaign;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using UserControl = System.Windows.Controls.UserControl;
using RadioButton = System.Windows.Controls.RadioButton;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Poe2BuildSync;

public partial class CampaignView : UserControl
{
    private CampaignSession? _session;
    private CampaignSession Session => _session!;
    private CampaignCharacter Data => Session.Data;
    private CampaignRun Run => Data.Run;
    private List<RouteStep> Steps => Run.Guide.Steps;
    private RadioButton _tab;
    private bool _compact, _rendering, _recovering;
    private string _profile = "", _key = "";
    private int? _browse;
    private int _draftStep;
    private Action? _confirm;
    private double _progress;
    private bool _isTouring;
    private long _previewVersion;
    internal event Action? CloseRequested, ReplayRequested, PageChanged;

    public CampaignView()
    {
        InitializeComponent();
        _tab = RouteTab;
        foreach (RadioButton tab in Tabs.Children) tab.Click += (_, _) => SelectPage(tab);
        Hide.Click += (_, _) => CloseRequested?.Invoke();
        Replay.Click += (_, _) => ReplayRequested?.Invoke();
        Setup.Click += (_, _) => SelectPage(TrackingTab);
        Return.Click += (_, _) => SelectPage(RouteTab);
        Confirm.Click += (_, _) => Resolve(true);
        Cancel.Click += (_, _) => Resolve(false);
        PathLine.SizeChanged += (_, _) => SetProgress();
        ActPicker.SelectionChanged += (_, _) =>
        {
            if (_rendering || ActPicker.SelectedItem is not string act) return;
            Browse(Steps.FindIndex(s => $"Act {s.Act}" == act));
        };
        ToLive.Click += (_, _) => Browse(Run.Position);
        Back.Click += (_, _) => Browse((_browse ?? Run.Position) - 1);
        Skip.Click += (_, _) => Ask($"Skip “{Run.Current.Title}”? Its tasks will stay unresolved.", "Skip step", () => Advance(true));
        Next.Click += (_, _) =>
        {
            if (_browse != null || _recovering) { Browse(Run.Position); return; }
            if (Run.Finished)
            {
                if (_compact) CloseRequested?.Invoke(); else SelectPage(SplitsTab);
                return;
            }
            if (Run.Next == null) Ask("Finish this run and close the final split?", "Finish run", () => Advance(false));
            else if (Run.Next.Act > Run.Current.Act + 1)
                Ask("This route skips an act. Leave its split blank?", "Continue", () => Advance(false));
            else Advance(false);
        };
        Sync.Click += (_, _) => BeginSync();
        SyncArea.SelectionChanged += (_, _) => { if (_recovering && !_rendering) ShowCandidates(); };
        Undo.Click += (_, _) => { Run.Undo(); Browse(Run.Position); Session.Save(); };
        TimerButton.Click += (_, _) => ToggleTime();
        BindTracking();
        BindEditor();
        BindTiming();
    }

    internal void Open(CampaignSession session, string profile, string key, bool compact = false)
    {
        End();
        _session = session;
        _profile = profile;
        _key = key;
        _compact = compact;
        Show(Tabs, !compact);
        Show(Hide, compact);
        Show(Itinerary, !compact);
        PageTitle.FontSize = compact ? 22 : 24;
        Location.FontSize = compact ? 20 : 25;
        Instruction.FontSize = compact ? 16 : 19;
        _tab = RouteTab;
        _draftStep = 0;
        session.Changed += Refresh;
        session.Tick += UpdateTime;
        Refresh();
    }

    internal void End()
    {
        if (_session == null) return;
        Session.Changed -= Refresh;
        Session.Tick -= UpdateTime;
        if (_tab == GuideTab)
        {
            Session.Editing = false;
            Session.Save(false);
        }
        if (_isTouring) Session.Touring = false;
        if (_recovering || _confirm != null) Session.Previewing = false;
        _confirm = null;
        _recovering = _isTouring = false;
        _browse = null;
        _session = null;
        Show(Prompt, false);
        Pages.IsEnabled = Header.IsEnabled = Setup.IsEnabled = true;
    }

    internal bool Escape()
    {
        if (_confirm != null) Resolve(false);
        else if (_recovering || _browse != null) Browse(Run.Position);
        else return false;
        return true;
    }

    private void SelectPage(RadioButton tab)
    {
        if (_tab == tab || _session == null) return;
        if (_tab == GuideTab) Session.Save(false);
        _tab = tab;
        _recovering = false;
        _browse = null;
        Session.Previewing = false;
        Session.Editing = tab == GuideTab;
        if (Session.Editing && Data.Draft == null)
        {
            Data.Draft = Run.Guide.Draft();
            _draftStep = Run.Position;
            Session.Save(false);
        }
        Refresh();
        PageChanged?.Invoke();
    }

    private void Ask(string message, string action, Action confirm)
    {
        _confirm = confirm;
        _previewVersion = Session.AreaVersion;
        Question.Text = message;
        Confirm.Content = action;
        Show(Prompt, true);
        Session.Previewing = true;
        Pages.IsEnabled = Header.IsEnabled = Setup.IsEnabled = false;
        Cancel.Focus();
    }

    private void Resolve(bool ok)
    {
        var callback = _confirm;
        _confirm = null;
        Session.Previewing = _recovering;
        Show(Prompt, false);
        Pages.IsEnabled = Header.IsEnabled = Setup.IsEnabled = true;
        Refresh();
        if (ok && _recovering && _previewVersion != Session.AreaVersion)
        {
            BeginSync();
            Feedback.Text = "Your area changed. Review the new matches before syncing.";
        }
        else if (ok && callback != null) Try(callback);
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        { Feedback.Text = ex.Message; }
        catch (System.Text.Json.JsonException) { Feedback.Text = "Invalid guide. Check the file format and step fields."; }
    }

    private void Refresh()
    {
        if (_session == null || _rendering || _confirm != null || _isTouring) return;
        _rendering = true;
        try
        {
            _tab.IsChecked = true;
            Show(RoutePanel, _tab == RouteTab);
            Show(Tracking, _tab == TrackingTab);
            Show(Editor, _tab == GuideTab);
            Show(Splits, _tab == SplitsTab);
            Show(Setup, !_compact && _tab == RouteTab);
            Setup.Content = Session.Connected ? "Tracking" : "Set up tracking";
            Feed.Text = Session.Feed;
            Feed.ToolTip = Feed.Text;
            var name = Data.Name.Length == 0 ? _profile : Data.Name;
            Context.Text = _compact ? $"{name}   ·   {_key} to hide" :
                $"{name}   ·   {(Data.League == "" ? "Local" : Data.League)}   ·   {Run.Guide.Name}   ·   {_key} in game";
            Context.ToolTip = Context.Text;
            Feedback.Text = Session.StorageError != "" ? Session.StorageError : Session.Note;
            if (_tab == RouteTab) ShowRoute();
            if (_tab == TrackingTab) ShowTracking();
            if (_tab == GuideTab) ShowEditor();
            if (_tab == SplitsTab) ShowTiming();
            UpdateTime();
        }
        finally { _rendering = false; }
    }

    private void Advance(bool skip)
    {
        if (!Run.Advance(Session.Now, skip)) return;
        StepScroll.ScrollToTop();
        Session.Save();
        if (Run.Finished && !_compact) SelectPage(SplitsTab);
    }

    private void Browse(int index)
    {
        if (index < 0 || index >= Steps.Count) return;
        _recovering = Session.Previewing = false;
        _browse = index == Run.Position ? null : index;
        StepScroll.ScrollToTop();
        Refresh();
    }

    private void ShowRoute()
    {
        int position = _browse ?? Run.Position;
        var step = Steps[position];
        var act = Steps.Where(s => s.Act == step.Act).ToList();
        var ordinal = act.IndexOf(step) + 1;
        bool live = !_recovering && !_browse.HasValue && !Run.Finished;
        if (!_compact)
        {
            ActPicker.ItemsSource = Steps.Select(s => $"Act {s.Act}").Distinct();
            ActPicker.SelectedItem = $"Act {step.Act}";
            Show(ToLive, _browse != null);
            Stops.Children.Clear();
            for (var i = 0; i < act.Count; i++)
            {
                var place = act[i];
                int index = Steps.IndexOf(place);
                var state = Run.Progress.GetValueOrDefault(place.Id);
                string label = index == Run.Position && !Run.Finished ? "Current" :
                    state is "Sync" or "Skipped" ? "Skipped" : state ?? "";
                var stop = Stop(place, i + 1, position == index, label, () => Browse(index));
                Stops.Children.Add(stop);
            }
            Stops.UpdateLayout();
            Timeline.ScrollToVerticalOffset(Math.Max(0, (ordinal - 3) * 55));
        }
        Show(StepScroll, !_recovering);
        Show(Recovery, _recovering);
        Show(ClockBar, !_recovering);
        Show(Sync, !_recovering && !Run.Finished);
        Show(Skip, live && Run.Next != null);
        Show(Back, !_recovering);
        Show(Undo, live && Run.UndoPoint != null);
        Back.IsEnabled = position > 0;
        Next.Content = _recovering || _browse != null ? "Return to live" : Run.Finished ? _compact ? "Hide" : "View splits" :
            Run.Next == null ? "Finish run" : "Next";
        Next.IsEnabled = !live || Run.Ready;
        Count.Text = $"{(_browse != null ? "Preview   ·   " : "")}Act {step.Act}   ·   {ordinal} / {act.Count}";
        Location.Text = step.Location.Name;
        _progress = (double)ordinal / act.Count;
        SetProgress();
        Instruction.Text = Run.Finished && !_browse.HasValue ? "Campaign complete" : step.Title;
        HintText.Text = step.Hint;
        Show(HintText, step.Hint.Length != 0 && !Run.Finished);
        var next = Steps.ElementAtOrDefault(position + 1);
        Destination.Text = next == null ? "End of route" : $"Next   ·   {next.Location.Name}";
        Objectives.Children.Clear();
        foreach (var obj in step.Tasks.Where(t => t.Kind == ObjectiveKind.Required || !Data.Hidden.Contains(t.Kind)))
            Objectives.Children.Add(TaskBox(obj, live));
        if (live && !Run.Ready) Objectives.Children.Add(Label("Check the required tasks to continue.", "PendingBrush"));
        if (step.Manual || next?.Area == step.Area) Objectives.Children.Add(Label("Confirm this step with Next."));
        GuideInfo.Text = _browse != null ? "Preview only. Sync to move your checkpoint." :
            Run.Guide.Id != CampaignGuide.Default.Id ? $"Custom guide   ·   Revision {Run.Guide.Revision}" :
            step.Act >= 5 ? "Provisional route. Check objectives in game." : "";
        Show(GuideInfo, !_compact && GuideInfo.Text != "");
        ShowExperience(step);
        if (_recovering) ShowCandidates();
    }

    private void SetProgress() => JourneyLine.Width = Math.Max(12, PathLine.ActualWidth * _progress);

    private void ShowExperience(RouteStep step)
    {
        bool observed = Session.Connected && Session.Zone != "" && _browse == null;
        var area = observed ? CampaignGuide.Areas.GetValueOrDefault(Session.Zone) : step.Location;
        bool combat = area?.Level != null;
        int? level = combat ? observed ? Session.ZoneLevel : area!.Level : null;
        string character = Data.Level > 0 ? $"Level {Data.Level}" : "Level unset";
        Zone.Text = $"{character}   ·   {(combat ? $"{(observed ? "Zone" : "Guide zone")} {level}" : "No combat estimate")}";
        var xp = CampaignExperience.Estimate(Data.Level, level);
        var shortEstimate = "";
        Estimate.Text = Data.Level == 0 ? "Set a level in Tracking for XP guidance." : "";
        if (xp is { } e && (!Session.Connected || observed || _browse != null) && Session.SuggestedLevel == null)
        {
            shortEstimate = $"Est. XP {e.Percent:0.#}%";
            Estimate.Text = $"{shortEstimate}   ·   Full at {Data.Level}–{e.Upper}" +
                (e.Distance > 0 ? $"   ·   {e.Distance} {(level < Data.Level ? "below" : "above")}" : "");
        }
        Recommendation.Text = area?.Recommended is string range ? $"Route suggestion   ·   Level {range}" : "";
        Show(Recommendation, Recommendation.Text != "");
        Show(Estimate, Estimate.Text != "");
        Show(Experience, !_compact);
        Show(CompactXp, _compact && !_recovering);
        CompactXp.Text = Zone.Text + (shortEstimate != "" ? $"   ·   {shortEstimate}" : "");
        CompactXp.ToolTip = string.Join("\n", new[] { Zone.Text, Estimate.Text, Recommendation.Text }.Where(t => t != ""));
    }

    private CheckBox TaskBox(Objective obj, bool enabled, string prefix = "")
    {
        var title = Label($"{prefix}{obj.Kind}   ·   {obj.Text}", "TextBrush", 14);
        title.MaxWidth = _compact ? 294 : 414;
        var box = new CheckBox { Content = title,
            IsChecked = Session.Done(obj), IsEnabled = enabled };
        box.Click += (_, _) =>
        {
            box.IsChecked = Session.Done(obj);
            if (obj.Kind == ObjectiveKind.League)
                Ask($"{(Session.Done(obj) ? "Undo" : "Mark")} “{obj.Text}” for {ScopeText()}?", "Confirm", () => Session.Toggle(obj));
            else Session.Toggle(obj);
        };
        return box;
    }

    private void BeginSync()
    {
        _recovering = Session.Previewing = true;
        _rendering = true;
        SyncArea.ItemsSource = Steps.Select(s => s.Location).Distinct().OrderBy(a => a.Name);
        SyncArea.SelectedItem = CampaignGuide.Areas.GetValueOrDefault(Session.Zone) ?? Steps[_browse ?? Run.Position].Location;
        _rendering = false;
        Refresh();
    }

    private void ShowCandidates()
    {
        Candidates.Children.Clear();
        if (SyncArea.SelectedItem is Area zone)
        {
            foreach (var i in Run.Find(zone.Id))
            {
                var place = Steps[i];
                var before = i == 0 ? "Start" : Steps[i - 1].Location.Name;
                string detail = $"{before} → {place.Location.Name} → {Steps.ElementAtOrDefault(i + 1)?.Location.Name ?? "Finish"}";
                var item = new Button { Style = (Style)FindResource("WaymarkRow"), IsEnabled = i != Run.Position,
                    Content = new StackPanel { Children = { Label($"Act {place.Act}   ·   {place.Title}", "GoldBrush", 15),
                        Label($"{detail}   ·   {(i == Run.Position ? "Current" : $"Step {i+1}")}") } } };
                item.Click += (_, _) => Ask($"Move from {Run.Current.Location.Name} to {place.Location.Name}? " +
                    (i > Run.Position ? $"Pass {i - Run.Position} steps without claiming rewards." : "Timing and checked tasks will be kept."),
                    "Sync here", () =>
                    {
                        Run.Recover(i, "Area selection", Data.Cursor, Session.Now);
                        Browse(Run.Position);
                        Session.Save();
                    });
                Candidates.Children.Add(item);
            }
        }
        if (Candidates.Children.Count == 0) Candidates.Children.Add(Label("No match in this route. Choose another area."));
    }

    private Button Stop(RouteStep step, int number, bool selected, string state, Action choose)
    {
        var row = new DockPanel();
        var icon = new Grid { Width = 22, Margin = new Thickness(0,0,8,0) };
        icon.Children.Add(new Border { Background = Paint("GoldDimBrush"), Width = 1 });
        icon.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,6 L6,0 12,6 6,12 Z"),
            Stroke = Paint(selected ? "GoldBrush" : "GoldDimBrush"), Fill = Paint(selected ? "GoldBrush" : "PanelBrush"),
            StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
        row.Children.Add(icon);
        var text = new StackPanel { Margin = new Thickness(0,7,5,7) };
        text.Children.Add(Label($"{number:00}   {step.Location.Name}", selected ? "GoldBrush" : "TextBrush", 15));
        var title = Label((state == "" ? "" : state + "   ·   ") + step.Title);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(title);
        row.Children.Add(text);
        var button = new Button { Style = (Style)FindResource("RouteStop"), ToolTip = step.Title,
            Background = Paint(selected ? "NavActiveBrush" : "PanelBrush"), Content = row };
        button.Click += (_, _) => choose();
        return button;
    }

    private Brush Paint(string name) => (Brush)FindResource(name);
    private TextBlock Label(string text, string brush = "MutedBrush", double size = 13) =>
        new() { Text = text, Foreground = Paint(brush), TextWrapping = TextWrapping.Wrap, FontSize = size };
    private static void Show(UIElement target, bool visible) => target.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
