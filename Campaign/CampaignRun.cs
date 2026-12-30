using System.Globalization;
using System.Text;

namespace Poe2BuildSync.Campaign;

internal enum ClockMode { Idle, Armed, Running, Paused, Away, Finished }
internal sealed record ActSplit(int Act, long Milliseconds, DateTimeOffset Ended);
internal sealed record RunSummary(string Character, string Guide, string Revision, bool HideoutPause,
    DateTimeOffset? Started, DateTimeOffset Ended, int FirstAct, long Milliseconds, List<ActSplit> Splits,
    bool Finished, bool Corrected, int Skipped)
{
    internal static string Csv(IEnumerable<RunSummary> runs)
    {
        static string Field(string value)
        {
            if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value = "'" + value;
            return "\"" + value.Replace("\"","\"\"") + "\"";
        }
        var result = new StringBuilder("Character,Guide,Revision,Rules,StartUTC,EndUTC,FirstAct,Finished,Corrected,Skipped,ActiveMs,Act1Ms,Act2Ms,Act3Ms,Act4Ms,Act5Ms,Act6Ms\r\n");
        foreach (var r in runs)
        {
            result.Append(FormattableString.Invariant(
                $"{Field(r.Character)},{Field(r.Guide)},{Field(r.Revision)},v1-{(r.HideoutPause ? "pause-hideout" : "include-hideout")},{r.Started?.UtcDateTime:O},{r.Ended.UtcDateTime:O},{r.FirstAct},{r.Finished},{r.Corrected},{r.Skipped},{r.Milliseconds}"));
            for (int act = 1; act <= 6; act++)
                result.Append(',').Append(r.Splits.Find(s => s.Act == act)?.Milliseconds.ToString(CultureInfo.InvariantCulture));
            result.Append("\r\n");
        }
        return result.ToString();
    }
}

internal sealed record Recovery(int From, int To, Dictionary<string,string> Previous, string Reason, LogCursor? Evidence);

internal sealed class CampaignRun
{
    public CampaignGuide Guide { get; set; } = CampaignGuide.Default;
    public int Position { get; set; }
    public Dictionary<string, string> Progress { get; set; } = [];
    public HashSet<string> Checked { get; set; } = [];
    public Recovery? UndoPoint { get; set; }
    public ClockMode Mode { get; set; }
    public bool HideoutPause { get; set; }
    public bool Corrected { get; set; }
    public DateTimeOffset? Started { get; set; }
    public DateTimeOffset? Ended { get; set; }
    public long Accumulated { get; set; }
    public long ActStart { get; set; }
    public int FirstAct { get; set; }
    public int TimedAct { get; set; }
    public List<ActSplit> Splits { get; set; } = [];
    private long _since;

    internal RouteStep Current => Guide.Steps[Position];
    internal RouteStep? Next => Guide.Steps.ElementAtOrDefault(Position + 1);
    internal bool Finished => Mode == ClockMode.Finished;
    internal bool Ready => Current.Tasks.All(t => t.Kind != ObjectiveKind.Required || Checked.Contains(t.Id));
    internal string Revision => Guide.Id + "-" + Guide.Revision;
    internal int Skipped => Progress.Count(p => p.Value is "Skipped" or "Sync");
    internal long Time(long now) => Accumulated + (Mode == ClockMode.Running ? Math.Max(0, now - _since) : 0);

    internal void Checkpoint(long now)
    {
        Accumulated = Time(now);
        _since = now;
    }

    internal void Start(long now)
    {
        if (Finished || Mode == ClockMode.Running) return;
        if (Started is null)
        {
            Started = DateTimeOffset.UtcNow;
            FirstAct = TimedAct = Current.Act;
        }
        _since = now;
        Mode = ClockMode.Running;
    }

    internal void Pause(long now, bool away = false)
    {
        if (Mode == ClockMode.Armed && !away) { Mode = ClockMode.Idle; return; }
        if (Mode == ClockMode.Running || Mode == ClockMode.Away && !away)
        {
            Checkpoint(now);
            Mode = away ? ClockMode.Away : ClockMode.Paused;
        }
    }

    internal void Correct(long delta)
    {
        if (Mode != ClockMode.Paused || Accumulated + delta < ActStart || Math.Abs(delta) > 86400000)
            throw new InvalidOperationException("Pause first. Adjust up to one day without changing closed splits.");
        Accumulated += delta;
        Corrected = true;
    }

    private void CloseAct(long now)
    {
        Checkpoint(now);
        Splits.Add(new(TimedAct, Accumulated - ActStart, DateTimeOffset.UtcNow));
        ActStart = Accumulated;
    }

    internal bool Advance(long now, bool skip = false, bool automatic = false)
    {
        if (Finished || !skip && !Ready) return false;
        if (Mode == ClockMode.Armed && !automatic) Mode = ClockMode.Idle;
        if (Next is not { } next)
        {
            if (automatic || skip) return false;
            if (Started != null && TimedAct == Current.Act) CloseAct(now);
            Ended = DateTimeOffset.UtcNow;
            Mode = ClockMode.Finished;
        }
        else if (Started != null && next.Act > TimedAct)
        {
            if (automatic && next.Act > TimedAct + 1) return false;
            CloseAct(now);
            TimedAct = next.Act;
        }
        Progress[Current.Id] = skip ? "Skipped" : automatic ? "Entered" : "Confirmed";
        if (!Finished) Position++;
        UndoPoint = null;
        return true;
    }

    internal IEnumerable<int> Find(string area) => Enumerable.Range(0, Guide.Steps.Count)
        .Where(i => Guide.Steps[i].Area.Equals(area, StringComparison.OrdinalIgnoreCase))
        .OrderBy(i => Guide.Steps[i].Act != Current.Act)
        .ThenBy(i => i < Position).ThenBy(i => Math.Abs(i - Position));

    internal void Recover(int target, string reason, LogCursor? cursor, long now)
    {
        if (Finished || target == Position || target < 0 || target >= Guide.Steps.Count) return;
        UndoPoint = new(Position, target, new(Progress), reason, cursor);
        for (int i = Position; i < target; i++) Progress.TryAdd(Guide.Steps[i].Id, "Sync");
        Position = target;
        if (Started != null && Current.Act > TimedAct)
        {
            // A jump is not evidence of an act finish. Leave missing splits blank.
            Checkpoint(now);
            TimedAct = Current.Act;
            ActStart = Accumulated;
        }
    }

    internal void Undo()
    {
        if (UndoPoint is not { } recovery || Finished) return;
        Position = recovery.From;
        Progress = recovery.Previous;
        UndoPoint = null;
    }

    internal RunSummary Summary(string name, long now) => new(name, Guide.Name, Revision, HideoutPause,
        Started, Ended ?? DateTimeOffset.UtcNow, FirstAct, Time(now), [..Splits], Finished, Corrected, Skipped);
}
