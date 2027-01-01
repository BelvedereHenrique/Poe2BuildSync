using Poe2BuildSync.Campaign;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Poe2BuildSync.Tests;

public class CampaignTests : IDisposable
{
    internal static void CheckControls(System.Windows.Controls.Grid shell, string path, Action pump, Action<string> shot)
    {
        using var session = new CampaignSession(Guid.NewGuid(), "Test league", Path.Combine(path, "campaign"));
        var view = new CampaignView { Margin = new System.Windows.Thickness(16) };
        var tour = new Spotlight();
        shell.Children.Insert(0, view);
        shell.Children.Add(tour);
        void Click(System.Windows.Controls.Primitives.ButtonBase control)
        {
            Assert.True(control.IsVisible && control.IsEnabled, control.Content?.ToString());
            control.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            pump();
        }
        try
        {
            view.Open(session, "Monk", "F1");
            pump();
            shot("campaign");
            view.StartTour(tour, true);
            pump();
            Assert.True(tour.Active && session.Touring);
            GuidanceTests.FinishTour(tour, pump, 6);
            Assert.False(session.Touring);
            Click(view.Next);
            Click(view.Back);
            Assert.Equal(1, session.Run.Position);
            Click(view.Next);
            Click(view.Next);
            Click(view.Sync);
            view.SyncArea.SelectedItem = CampaignGuide.Areas["g1_town"];
            pump();
            Assert.True(view.Candidates.Children.Count > 1);
            Click((System.Windows.Controls.Button)view.Candidates.Children[0]);
            Click(view.Confirm);
            Assert.True(session.Run.Position > 2);
            Click(view.Undo);
            Assert.Equal(2, session.Run.Position);
            session.Assign("WaymarkTest", true);
            var log = Path.Combine(path, "Client.txt");
            File.WriteAllText(log, "");
            session.Connect(log);
            Click(view.Sync);
            view.SyncArea.SelectedItem = CampaignGuide.Areas["g1_town"];
            pump();
            Click((System.Windows.Controls.Button)view.Candidates.Children[0]);
            session.Observe(new AreaGenerated("g1_4", 4, "11"));
            Click(view.Confirm);
            Assert.Equal(2, session.Run.Position);
            Assert.Contains("area changed", view.Feedback.Text);
            Click(view.Next);
            session.Disconnect(true);
            Click(view.TrackingTab);
            view.Level.Text = "2";
            Click(view.SetLevel);
            Assert.Equal(2, session.Data.Level);
            Click(view.Repeat);
            Assert.Contains(ObjectiveKind.Loot, session.Data.Hidden);
            shot("campaign-tracking");
            view.StartTour(tour, true);
            pump();
            GuidanceTests.FinishTour(tour, pump, 4);
            Assert.False(session.Touring);
            Click(view.GuideTab);
            Assert.NotNull(session.Data.Draft);
            view.StartTour(tour, true);
            pump();
            for (int i = 0; i < 4; i++) { tour.Advance(); pump(); }
            Assert.False(tour.Active);
            Click(view.Add);
            view.EditTitle.Text = "Test the draft";
            Click(view.AddTask);
            Assert.Equal("Test the draft", session.Data.Draft!.Steps[3].Title);
            Assert.NotEqual("Test the draft", session.Run.Guide.Steps[3].Title);
            shot("campaign-editor");
            Click(view.Activate);
            Click(view.Confirm);
            Assert.Equal(2, session.Run.Position);
            Assert.Single(session.Data.History);
            Click(view.TimerButton);
            Click(view.SplitsTab);
            Click(view.RunButton);
            Assert.Equal(ClockMode.Paused, session.Run.Mode);
            shot("campaign-splits");
            view.Open(session, "Monk", "F1", true);
            view.Width = 378;
            view.Height = 402;
            pump();
            shot("campaign-compact");
            Assert.True(view.Next.IsVisible);
            Assert.True(view.CompactXp.IsVisible);
            view.StartTour(tour, true);
            pump();
            Assert.True(tour.Active);
            for (int i = 0; i < 4; i++) { tour.Advance(); pump(); }
            Assert.False(tour.Active);
        }
        finally
        {
            tour.Stop();
            view.End();
            shell.Children.Remove(view);
            shell.Children.Remove(tour);
        }
    }

    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private readonly Guid _profile = Guid.NewGuid();
    private const string Prefix = "2026/12/30 13:15:00 1557664 cff94598 [INFO Client 6132] ";
    private string Log => Path.Combine(_directory, "Client.txt");
    private long _time;
    private CampaignSession Open(string league = "Test") => new(_profile, league, _directory, () => _time);
    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void TimerArmsOnFirstAreaAndWillNotOverrideManualPause()
    {
        using var session = Open();
        File.WriteAllText(Log, "");
        session.Assign("Test", true);
        session.Connect(Log);
        session.Run.Mode = ClockMode.Armed;
        session.Run.HideoutPause = true;
        session.Observe(new AreaGenerated("g1_1", 1, "1"));
        Assert.Equal(ClockMode.Running, session.Run.Mode);
        _time = 3000;
        session.Observe(new AreaGenerated("hideout", 60, "2"));
        Assert.Equal(ClockMode.Away, session.Run.Mode);
        _time = 6000;
        session.Observe(new AreaGenerated("g1_1", 1, "3"));
        Assert.Equal(ClockMode.Running, session.Run.Mode);
        session.Run.Pause(_time);
        session.Observe(new AreaGenerated("hideout", 60, "4"));
        session.Observe(new AreaGenerated("g1_1", 1, "5"));
        Assert.Equal(ClockMode.Paused, session.Run.Mode);
        Assert.Equal(3000, session.Run.Time(_time));
        session.Pulse();
        session.Run.Start(_time);
        _time += 40000;
        session.Pulse();
        Assert.Equal(ClockMode.Paused, session.Run.Mode);
        Assert.Equal(3000, session.Run.Time(_time));
        session.Run.Correct(1000);
        Assert.Equal(4000, session.Run.Time(_time));
    }

    [Fact]
    public void ManualStepsAndLevelConflictsNeedConfirmation()
    {
        using var session = Open();
        File.WriteAllText(Log, "");
        session.Assign("Test", true);
        session.Connect(Log);
        var guide = CampaignGuide.Default.Draft();
        guide.Steps[0].Manual = true;
        session.NewRun(guide, 0);
        session.SetLevel(32);
        session.Observe(new LevelChanged("Test", 4));
        Assert.Equal(32, session.Data.Level);
        Assert.Equal(4, session.SuggestedLevel);
        session.SetLevel(4);
        Assert.Null(session.SuggestedLevel);
        session.Observe(new AreaGenerated("g1_town", 1, "1"));
        Assert.Equal(0, session.Run.Position);
        Assert.True(session.Run.Advance(0));
        session.Observe(new AreaGenerated("g1_town", 1, "2"));
        Assert.Equal(1, session.Run.Position);
    }

    [Fact]
    public void RouteIsLinearAndOnlyGuideDataIsPortable()
    {
        var guide = CampaignGuide.Default;
        Assert.Equal(122, guide.Steps.Count);
        Assert.Equal(6, guide.Steps.Select(s => s.Act).Distinct().Count());
        var draft = CampaignGuide.Import(new MemoryStream(guide.Export()));
        Assert.NotEqual(guide.Id, draft.Id);
        Assert.Equal(guide.Steps[30].Id, draft.Steps[30].Id);
        Assert.DoesNotContain("LogPath", Encoding.UTF8.GetString(draft.Export()));
        draft.Steps[0].Hint = "<script>bad</script>";
        Assert.Throws<InvalidDataException>(() => draft.Export());
        draft.Steps[0].Hint = "A hint about g1_2";
        draft.Steps.Add(draft.Steps[0]);
        Assert.Throws<InvalidDataException>(() => draft.Export());
        Assert.Throws<JsonException>(() => CampaignGuide.Import(new MemoryStream("""{"Format":1,"NextIds":["loop"]}"""u8.ToArray())));
        Assert.Throws<InvalidDataException>(() => CampaignGuide.Import(new MemoryStream(new byte[1048577])));
        Assert.DoesNotContain("hint", guide.Steps[0].Hint);
    }

    [Fact]
    public void NewLinesOnlyAndNoReplayAcrossTruncateRotateOrCharacterChange()
    {
        using var session = Open();
        session.Assign("Flöw", true);
        void Append(string body) => File.AppendAllText(Log, Prefix + body + "\r\n");
        const string town = "Generating level 1 area \"G1_town\" with seed 099";
        const string clear = "Generating level 2 area \"G1_2\" with seed 012";
        Append(town);
        session.Connect(Log);
        Append("@From Player: " + town);
        Append(": Alice: " + town);
        Append(clear);
        Append(clear);
        session.Pulse();
        Assert.Equal(0, session.Run.Position);
        Append(town);
        Append(town);
        session.Pulse();
        Assert.Equal(1, session.Run.Position);
        session.Touring = true;
        Append(clear);
        session.Pulse();
        session.Touring = false;
        session.Pulse();
        Assert.Equal(1, session.Run.Position);
        Append(": Other (Witch) has reached level 53");
        Append(clear);
        session.Pulse();
        Assert.Equal(1, session.Run.Position);
        Assert.Equal(0, session.Data.Level);
        Append(": Flöw (Monk) has reached level 16");
        Append(clear);
        session.Pulse();
        Assert.Equal(16, session.Data.Level);
        Assert.Equal(2, session.Run.Position);
        File.WriteAllText(Log, "");
        session.Pulse();
        Assert.Equal("Confirm character", session.Feed);
        session.Connect(Log);
        File.Move(Log, Log + ".old");
        Append("Generating level 4 area \"g1_4\" with seed 012");
        session.Pulse();
        Assert.Equal("Confirm character", session.Feed);
        Assert.Equal(2, session.Run.Position);
        Assert.DoesNotContain("Alice", File.ReadAllText(Path.Combine(_directory, "campaign.json")));
    }

    [Fact]
    public void OffsetCountsBytesAndKeepsIncompleteUtf8()
    {
        File.WriteAllText(Log, "");
        using var reader = new ClientEventReader(Log);
        var cursor = reader.Start();
        byte[] text = Encoding.UTF8.GetBytes(Prefix + ": Åsh (Monk) has reached level 8!\r\n");
        int cut = Array.IndexOf(text, (byte)0xc3) + 1;
        File.WriteAllBytes(Log, text[..cut]);
        Assert.Equal(cursor, reader.Read(cursor).Cursor);
        using (var stream = File.Open(Log, FileMode.Append, FileAccess.Write)) stream.Write(text[cut..]);
        var read = reader.Read(cursor);
        Assert.Equal(new LevelChanged("Åsh", 8), Assert.Single(read.Events));
        Assert.Empty(reader.Read(read.Cursor).Events);
        Assert.Equal(text.Length, read.Cursor.Offset);
    }

    [Fact]
    public void AutoNeverClaimsParallelTasksAndRecoveryKeepsTime()
    {
        var run = new CampaignRun();
        run.Start(0);
        run.Recover(run.Guide.Steps.FindIndex(s => s.Area == "g6_1"), "Sync", null, 90000);
        Assert.False(run.Advance(100000, automatic: true));
        Assert.Empty(run.Checked);
        Assert.Empty(run.Splits);
        Assert.True(run.Skipped > 0);
        run.Undo();
        Assert.Equal(0, run.Position);
        Assert.Equal(0, run.Skipped);
        Assert.Equal(106000, run.Time(106000));
        Assert.Equal(1, run.Find("g1_town").First());
        Assert.Empty(run.Find("town"));
        var run2 = new CampaignRun();
        run2.Recover(run2.Guide.Steps.FindIndex(s => s.Area == "g6_1"), "Sync", null, 0);
        foreach (var task in run2.Current.Tasks.AsEnumerable().Reverse()) run2.Checked.Add(task.Id);
        Assert.True(run2.Advance(0));
    }

    [Fact]
    public void TimeAndSplitsAreMonotonicFinalAndExportedWithBlanks()
    {
        var run = new CampaignRun();
        run.Start(0);
        run.Pause(90000);
        run.Pause(110000, true);
        Assert.Equal(ClockMode.Paused, run.Mode);
        run.Start(120000);
        while (run.Current.Act == 1) Assert.True(run.Advance(135000));
        Assert.Equal(105000, Assert.Single(run.Splits).Milliseconds);
        run.Recover(0, "Back", null, 136000);
        run.Undo();
        Assert.Single(run.Splits);
        run.Recover(run.Guide.Steps.Count - 1, "Jump", null, 150000);
        Assert.True(run.Advance(151000));
        Assert.False(run.Advance(155000));
        Assert.Equal(121000, run.Time(157000));
        string csv = RunSummary.Csv([run.Summary("=bad,\"name", 160000)]);
        Assert.Contains("\"'=bad,\"\"name\"", csv);
        Assert.EndsWith(",105000,,,,,1000\r\n", csv);
    }

    [Fact]
    public void CharacterIsolationLeagueClaimsAndRecoveryFromCheckpoint()
    {
        using (var first = Open())
        {
            first.Assign("First", true);
            first.Data.Group = "One";
            var obj = first.Run.Guide.Steps.SelectMany(s => s.Tasks).First(o => o.Kind == ObjectiveKind.League);
            first.Toggle(obj);
            first.Run.Advance(0);
            first.Assign("Second", false);
            Assert.False(first.Done(obj));
            first.Data.Group = "One";
            Assert.True(first.Done(obj));
            first.Toggle(obj);
            first.Assign("First", false);
            Assert.False(first.Done(obj));
            first.Toggle(obj);
            first.Assign("Renamed", true);
            Assert.Equal(1, first.Run.Position);
            first.Run.Start(0);
            _time = 10000;
            first.Save();
            using var restored = Open();
            Assert.Equal(ClockMode.Paused, restored.Run.Mode);
            Assert.Equal(10000, restored.Run.Time(300000));
            Assert.Equal("Renamed", restored.Data.Name);
        }
        using var other = Open("Second league");
        other.Data.Group = "One";
        Assert.False(other.Done(other.Run.Guide.Steps.SelectMany(s => s.Tasks).First(o => o.Kind == ObjectiveKind.League)));
    }

    [Theory]
    [InlineData(32, 32, 100)]
    [InlineData(32, 37, 100)]
    [InlineData(32, 31, 96.6)]
    [InlineData(32, 38, 96.6)]
    [InlineData(16, 20, 100)]
    [InlineData(15, 19, 93.9)]
    public void ReferenceEfficiency(int level, int area, double result)
    {
        Assert.Equal(result, Math.Round(CampaignExperience.Estimate(level, area)!.Value.Percent, 1));
        Assert.Null(CampaignExperience.Estimate(0, area));
        Assert.Null(CampaignExperience.Estimate(level, null));
    }
}
