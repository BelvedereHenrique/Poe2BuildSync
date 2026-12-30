using Poe2BuildSync.Campaign;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace Poe2BuildSync;

public partial class CampaignView
{
    private CampaignGuide Draft => Data.Draft!;
    private RouteStep Selected => Draft.Steps[_draftStep];

    private void BindEditor()
    {
        EditAct.ItemsSource = Enumerable.Range(1,6).Select(i => $"Act {i}");
        EditArea.ItemsSource = CampaignGuide.Areas.Values.OrderBy(a => a.Name);
        Duplicate.Click += (_, _) => ReplaceDraft(Run.Guide.Draft());
        RestoreDefault.Click += (_, _) => ReviewGuide(CampaignGuide.Default);
        Import.Click += (_, _) => Try(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Campaign guide|*.json" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            using var stream = File.OpenRead(dialog.FileName);
            ReplaceDraft(CampaignGuide.Import(stream));
        });
        Export.Click += (_, _) => Try(() =>
        {
            var json = Draft.Export();
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Campaign guide|*.json", FileName = "Campaign guide.json" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            File.WriteAllBytes(dialog.FileName, json);
            Feedback.Text = "Exported the guide without character data or progress.";
        });
        Activate.Click += (_, _) => Try(() => ReviewGuide(Draft.Validate()));
        Add.Click += (_, _) =>
        {
            var step = new RouteStep(CampaignGuide.Key(), Selected.Act, Selected.Area, "New objective");
            Draft.Steps.Insert(++_draftStep, step);
            SaveDraft(true);
            EditTitle.Focus();
            EditTitle.SelectAll();
        };
        Up.Click += (_, _) => MoveStep(-1);
        Down.Click += (_, _) => MoveStep(1);
        Remove.Click += (_, _) => Ask($"Remove “{Selected.Title}” from this draft?", "Remove", () =>
        {
            Draft.Steps.RemoveAt(_draftStep);
            _draftStep = Math.Min(Draft.Steps.Count - 1, _draftStep);
            SaveDraft(true);
        });
        AddTask.Click += (_, _) =>
        {
            Selected.Tasks.Add(new(CampaignGuide.Key(), ObjectiveKind.Required, "New task"));
            SaveDraft(true);
        };
        DraftName.TextChanged += (_, _) => Edit();
        EditTitle.TextChanged += (_, _) => Edit();
        EditHint.TextChanged += (_, _) => Edit();
        Manual.Click += (_, _) => Edit();
        EditArea.SelectionChanged += (_, _) => Edit(true);
        EditAct.SelectionChanged += (_, _) => Edit(true);
    }

    private void ReplaceDraft(CampaignGuide guide)
    {
        void Replace()
        {
            Data.Draft = guide;
            _draftStep = Math.Max(0, guide.Steps.FindIndex(s => s.Id == Run.Current.Id));
            SaveDraft(true);
        }
        if (Data.Draft == null) Replace();
        else Ask($"Replace your draft with {guide.Name} ({guide.Steps.Count} steps)? The current run stays active.", "Replace draft", Replace);
    }

    private void MoveStep(int delta)
    {
        var step = Selected;
        Draft.Steps.RemoveAt(_draftStep);
        _draftStep += delta;
        Draft.Steps.Insert(_draftStep, step);
        SaveDraft(true);
    }

    private void ReviewGuide(CampaignGuide guide)
    {
        int position = guide.Steps.FindIndex(s => s.Id == Run.Current.Id);
        if (position < 0 || Run.Finished) position = guide == CampaignGuide.Default ? 0 : _draftStep;
        var start = guide.Steps[position];
        Ask($"Activate {guide.Name} with {guide.Steps.Count} steps? Archive this run and start a fresh attempt at Act {start.Act}, {start.Location.Name} · {start.Title}. Timing and task checks restart.", "Activate guide", () =>
        {
            if (guide == Data.Draft) Data.Draft = null;
            Session.NewRun(guide, position);
            SelectPage(RouteTab);
        });
    }

    private void Edit(bool areaChange = false)
    {
        if (_rendering || _session == null || Data.Draft == null || EditArea.SelectedItem is not Area area || EditAct.SelectedIndex < 0) return;
        Draft.Name = DraftName.Text;
        Draft.Steps[_draftStep] = Selected with { Title = EditTitle.Text, Hint = EditHint.Text, Area = area.Id,
            Act = EditAct.SelectedIndex + 1, Manual = Manual.IsChecked == true };
        SaveDraft(areaChange);
    }

    private void SaveDraft(bool rebuild)
    {
        if (rebuild)
        {
            Session.Save(false);
            Refresh();
        }
        else
        {
            Session.DraftChanged();
            PreviewDraft();
            if (DraftSteps.Children.Count > _draftStep)
            {
                DraftSteps.Children.RemoveAt(_draftStep);
                DraftSteps.Children.Insert(_draftStep, DraftStop(_draftStep));
            }
        }
    }

    private Button DraftStop(int index) => Stop(Draft.Steps[index], index + 1, _draftStep == index,
        $"Act {Draft.Steps[index].Act}", () => { _draftStep = index; Refresh(); });

    private void ShowEditor()
    {
        var has = Data.Draft != null;
        Show(DraftPanel, has);
        Export.IsEnabled = has;
        RestoreDefault.IsEnabled = Run.Guide.Id != CampaignGuide.Default.Id;
        if (!has)
        {
            DraftInfo.Text = $"Your active route has {Steps.Count} steps. Copy it to edit objectives and reorder areas, or import a Waymark guide. Changes stay separate until you activate the draft.";
            return;
        }
        _draftStep = Math.Clamp(_draftStep, 0, Draft.Steps.Count - 1);
        DraftInfo.Text = $"Draft   ·   {Draft.Steps.Count} steps   ·   Saved locally as you edit   ·   {Draft.Credit}";
        DraftSteps.Children.Clear();
        for (int i = 0; i < Draft.Steps.Count; i++) DraftSteps.Children.Add(DraftStop(i));
        DraftScroll.ScrollToVerticalOffset(Math.Max(0, (_draftStep - 3) * 55));
        DraftName.Text = Draft.Name;
        EditAct.SelectedIndex = Selected.Act - 1;
        EditArea.SelectedItem = Selected.Location;
        EditTitle.Text = Selected.Title;
        EditHint.Text = Selected.Hint;
        Manual.IsChecked = Selected.Manual;
        Up.IsEnabled = _draftStep > 0;
        Down.IsEnabled = _draftStep < Draft.Steps.Count - 1;
        Remove.IsEnabled = Draft.Steps.Count > 1;
        Add.IsEnabled = Draft.Steps.Count < 400;
        AddTask.IsEnabled = Selected.Tasks.Count < 12;
        TaskEditors.Children.Clear();
        for (int i = 0; i < Selected.Tasks.Count; i++) AddTaskEditor(i);
        PreviewDraft();
    }

    private void PreviewDraft()
    {
        var destination = Draft.Steps.ElementAtOrDefault(_draftStep + 1)?.Location.Name;
        Preview.Text = string.Join("\n", new[] { Selected.Location.Name, Selected.Title, Selected.Hint,
            destination == null ? "End of route" : "Next   ·   " + destination }.Where(t => t != "")
            .Concat(Selected.Tasks.Select(t => $"{t.Kind}   ·   {t.Text}")));
    }

    private void AddTaskEditor(int i)
    {
        var task = Selected.Tasks[i];
        var row = new DockPanel { Margin = new Thickness(0,0,0,6) };
        var remove = new Button { Content = "Remove", Margin = new Thickness(6,0,0,0) };
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);
        var kind = new ComboBox { ItemsSource = Enum.GetValues<ObjectiveKind>(), SelectedItem = task.Kind,
            Width = 120, Margin = new Thickness(0,0,6,0) };
        var text = new TextBox { Text = task.Text, MaxLength = 120, TextWrapping = TextWrapping.Wrap };
        row.Children.Add(kind);
        row.Children.Add(text);
        TaskEditors.Children.Add(row);
        void Change()
        {
            if (_rendering || kind.SelectedItem is not ObjectiveKind value) return;
            Selected.Tasks[i] = task with { Text = text.Text, Kind = value };
            SaveDraft(false);
        }
        text.TextChanged += (_, _) => Change();
        kind.SelectionChanged += (_, _) => Change();
        remove.Click += (_, _) => { Selected.Tasks.RemoveAt(i); SaveDraft(true); };
    }
}
