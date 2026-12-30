using Poe2BuildSync.Campaign;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CheckBox = System.Windows.Controls.CheckBox;

namespace Poe2BuildSync;

public partial class CampaignView
{
    private void BindTracking()
    {
        Assign.Click += (_, _) => AssignName(CharacterName.Text);
        Rename.Click += (_, _) =>
        {
            var name = CharacterName.Text;
            Ask($"Rename this campaign character to {name}? Progress stays here. This pauses timing and disconnects the log.", "Rename", () => Session.Assign(name, true));
        };
        Characters.SelectionChanged += (_, _) =>
        {
            if (!_rendering && Characters.SelectedItem is string name && name != Data.Name) AssignName(name);
        };
        SetLevel.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(Level.Text)) Session.SetLevel(0);
            else if (int.TryParse(Level.Text, out int level) && level is >= 1 and <= 100) Session.SetLevel(level);
            else Feedback.Text = "Enter level 1–100 or clear the field to remove your level.";
        };
        UseLevel.Click += (_, _) => { if (Session.SuggestedLevel is int n) Session.SetLevel(n); };
        ChooseLog.Click += (_, _) => Try(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PoE2 log|Client.txt", Title = "Choose PoE2’s logs\\Client.txt" };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) ConfirmLog(dialog.FileName);
        });
        Reconnect.Click += (_, _) => ConfirmLog(Data.LogPath);
        Forget.Click += (_, _) => { Session.Disconnect(true); Session.Save(); };
        LeagueStart.Click += (_, _) => { Data.Hidden.Clear(); Session.Save(); };
        Repeat.Click += (_, _) => { Data.Hidden = [ObjectiveKind.Loot, ObjectiveKind.League]; Session.Save(); };
        SaveGroup.Click += (_, _) =>
        {
            string group = Group.Text.Trim();
            Ask(group == "" ? "Return to profile-only league rewards?" :
                $"Share marked league rewards with other profiles using “{group}” in this PC league?", "Save group", () =>
            {
                Data.Group = group;
                Session.Save();
            });
        };
        Review.Expanded += (_, _) => ShowReview();
    }

    private void AssignName(string name)
    {
        if (Data.Name == "") Try(() => Session.Assign(name, false));
        else Ask($"Switch to {name}? This pauses your current run and disconnects the log. You can switch back later.", "Switch", () =>
        {
            _draftStep = 0;
            Session.Assign(name, false);
        });
    }

    private void ConfirmLog(string path) => Ask($"Are you playing {Data.Name} now? Follow new area changes in {Path.GetFileName(path)} until you disconnect or exit. Reconnect after changing characters.", "Connect", () =>
    {
        Session.Connect(path);
        SelectPage(RouteTab);
    });

    private string ScopeText() => Data.Group.Length > 0 && Data.League.Length > 0
        ? $"{Data.Group}   ·   PC   ·   {Data.League}" : "this profile only";

    private void ShowTracking()
    {
        CharacterHelp.Text = $"Campaign runs are separate from builds. Enter the exact PoE2 name for {_profile}.";
        if (!CharacterName.IsKeyboardFocusWithin) CharacterName.Text = Data.Name;
        Assign.Content = Data.Name == "" ? "Set character" : "Switch or add";
        Show(Rename, Data.Name != "");
        Characters.ItemsSource = Session.Names.ToList();
        Characters.SelectedItem = Data.Name;
        Show(Characters, Characters.Items.Count > 1);
        if (!Level.IsKeyboardFocusWithin) Level.Text = Data.Level > 0 ? Data.Level.ToString() : "";
        Show(UseLevel, Session.SuggestedLevel != null);
        UseLevel.Content = $"Use log level {Session.SuggestedLevel}";
        Show(Forget, Data.LogPath != "");
        Show(Reconnect, Data.LogPath != "");
        ChooseLog.IsEnabled = Data.Name.Length > 0;
        LogStatus.Text = Data.Name.Length == 0 ? "Set a character name to enable tracking." :
            Session.Connected ? $"Connected   ·   {Session.Feed}" : Data.LogPath == "" ? "Manual progression" : "Saved file   ·   Reconnect to follow this character";
        Options.Children.Clear();
        foreach (var kind in Enum.GetValues<ObjectiveKind>().Skip(1))
        {
            var option = new CheckBox { Content = kind switch
            {
                ObjectiveKind.Character => "Character rewards",
                ObjectiveKind.League => "League rewards",
                ObjectiveKind.Encounter => "Encounters",
                _ => "Loot"
            }, IsChecked = !Data.Hidden.Contains(kind) };
            option.Click += (_, _) =>
            {
                if (!Data.Hidden.Remove(kind)) Data.Hidden.Add(kind);
                Session.Save();
            };
            Options.Children.Add(option);
        }
        if (!Group.IsKeyboardFocusWithin) Group.Text = Data.Group;
        SaveGroup.IsEnabled = Data.League != "";
        Scope.Text = $"League rewards apply to {ScopeText()}. " + (Data.League == ""
            ? "Choose a league in Settings before sharing." : "Use the same group name to share them on this PC.");
        if (Review.IsExpanded) ShowReview();
    }

    private void ShowReview()
    {
        ReviewList.Children.Clear();
        foreach (var step in Steps)
            foreach (var task in step.Tasks.Where(t => t.Kind != ObjectiveKind.Required))
                ReviewList.Children.Add(TaskBox(task, !Run.Finished, $"{step.Location.Name}   ·   "));
    }

    private void BindTiming()
    {
        RunButton.Click += (_, _) => ToggleTime();
        PauseHideout.Click += (_, _) => { Run.HideoutPause = PauseHideout.IsChecked == true; Session.Save(); };
        Arm.Click += (_, _) => { Run.Mode = ClockMode.Armed; Session.Save(); };
        New.Click += (_, _) => Ask("Archive this attempt and start at the beginning? Your guide and league rewards will stay.", "New run", () =>
        {
            Session.NewRun(Run.Guide, 0);
            SelectPage(RouteTab);
        });
        ApplyTime.Click += (_, _) => Try(() =>
        {
            if (!int.TryParse(Seconds.Text, out int seconds)) { Feedback.Text = "Enter whole seconds, for example 15 or -30."; return; }
            Run.Correct(seconds * 1000L);
            Seconds.Clear();
            Session.Save();
        });
        Csv.Click += (_, _) => Try(() =>
        {
            var save = new Microsoft.Win32.SaveFileDialog { Filter = "CSV file|*.csv", FileName = "Campaign splits.csv" };
            if (save.ShowDialog(Window.GetWindow(this)) != true) return;
            var runs = Data.History.AsEnumerable();
            if (Run.Started != null || Run.Finished) runs = runs.Prepend(Run.Summary(Data.Name, Session.Now));
            File.WriteAllText(save.FileName, RunSummary.Csv(runs));
            Feedback.Text = "Saved campaign history.";
        });
    }

    private void ToggleTime()
    {
        if (Run.Mode is ClockMode.Running or ClockMode.Armed) Run.Pause(Session.Now);
        else Run.Start(Session.Now);
        Session.Save();
    }

    private static string Time(long ms) => $"{ms/3600000:00}:{ms/60000%60:00}:{ms/1000%60:00}";
    private void UpdateTime()
    {
        if (_session == null) return;
        Elapsed.Text = SplitClock.Text = Time(Run.Time(Session.Now));
        TimerButton.Content = RunButton.Content = Run.Mode switch
        {
            ClockMode.Idle => "Start timer", ClockMode.Running => "Pause", ClockMode.Finished => "Finished",
            ClockMode.Armed => "Disarm", _ => "Resume"
        };
        Show(TimerButton, !Run.Finished);
        Show(RunButton, !Run.Finished);
        TimerState.Text = Run.Mode switch
        {
            ClockMode.Idle => "Optional timer", ClockMode.Away => "Paused in game", ClockMode.Armed => "Waiting for entry",
            ClockMode.Running => $"Act {Run.TimedAct}   ·   {Time(Run.Time(Session.Now) - Run.ActStart)}",
            ClockMode.Finished => "Run complete", _ => "Paused"
        };
        if (Session.StorageError != "") Feedback.Text = Session.StorageError;
    }

    private void ShowTiming()
    {
        Show(Arm, Run.Mode == ClockMode.Idle && Run.Position == 0);
        Arm.IsEnabled = Session.Connected;
        PauseHideout.IsChecked = Run.HideoutPause;
        PauseHideout.IsEnabled = Run.Started == null && !Run.Finished;
        Show(Correction, Run.Mode == ClockMode.Paused);
        ClockHelp.Text = Run.Mode == ClockMode.Idle
            ? $"Start now or connect Client.txt to start on entry to {Steps[0].Location.Name}. Hiding the overlay keeps time running."
            : Run.Mode == ClockMode.Armed ? $"Waiting for {Steps[0].Location.Name}." :
            $"{(Run.Started == null ? "Untimed" : $"Started in Act {Run.FirstAct}")}   ·   {Run.Skipped} skipped   ·   {(Run.Corrected ? "Adjusted time" : "Active time")}   ·   Pause to correct seconds.";
        ActTable.Children.Clear();
        var comparable = Data.History.Where(r => r.Finished && r.Revision == Run.Revision && r.HideoutPause == Run.HideoutPause
            && r.FirstAct == Run.FirstAct && r.Skipped == 0 && !r.Corrected).ToList();
        ActTable.Children.Add(Label("Act splits", "GoldBrush", 18));
        foreach (var act in Steps.Select(s => s.Act).Distinct())
        {
            var value = Run.Splits.Find(s => s.Act == act);
            var best = comparable.SelectMany(r => r.Splits).Where(s => s.Act == act).MinBy(s => s.Milliseconds);
            var row = new DockPanel { Margin = new Thickness(0,7,0,0) };
            row.Children.Add(Label($"Act {act}       ", "TextBrush", 15));
            row.Children.Add(Label(value == null ? "No split" : Time(value.Milliseconds), value == null ? "MutedBrush" : "SuccessBrush", 15));
            if (best != null) row.Children.Add(Label($"        Best   {Time(best.Milliseconds)}"));
            ActTable.Children.Add(row);
        }
        History.Children.Clear();
        if (Data.History.Count == 0) History.Children.Add(Label("New run archives this attempt. Comparable finished runs supply your best act times."));
        foreach (var run in Data.History)
        {
            History.Children.Add(Label($"{run.Ended.LocalDateTime:g}   ·   {run.Guide}   ·   {(run.Finished ? "Finished" : "Archived")}   ·   {(run.Started == null ? "Untimed" : Time(run.Milliseconds))}", "TextBrush", 15));
            History.Children.Add(Label($"Started in Act {Math.Max(1, run.FirstAct)}   ·   {run.Skipped} skipped{(run.Corrected ? "   ·   Adjusted" : "")}   " +
                string.Join("   ", run.Splits.Select(s => $"Act {s.Act}   {Time(s.Milliseconds)}"))));
        }
    }
}
