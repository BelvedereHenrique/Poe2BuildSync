using Poe2BuildSync.Campaign;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Poe2BuildSync.Tests;

public class CampaignTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private readonly Guid _profile = Guid.NewGuid();
    private const string Prefix = "2026/12/30 13:15:00 1557664 cff94598 [INFO Client 6132] ";
    private string Log => Path.Combine(_directory, "Client.txt");
    private long _time;
    private CampaignSession Open(string league = "Test") => new(_profile, league, _directory, () => _time);
    public void Dispose() => Directory.Delete(_directory, true);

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
