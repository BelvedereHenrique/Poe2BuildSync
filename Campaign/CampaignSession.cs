using System.IO;
using System.Text.Json;

namespace Poe2BuildSync.Campaign;

internal sealed class CampaignBook
{
    public List<CampaignCharacter> Characters { get; set; } = [];
    public HashSet<string> Claims { get; set; } = [];
}

internal sealed class CampaignCharacter
{
    public required Guid Profile { get; init; }
    public required string League { get; init; }
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public int Level { get; set; }
    public bool ManualLevel { get; set; }
    public string LogPath { get; set; } = "";
    public LogCursor? Cursor { get; set; }
    public CampaignRun Run { get; set; } = new();
    public CampaignGuide? Draft { get; set; }
    public List<RunSummary> History { get; set; } = [];
    public HashSet<ObjectiveKind> Hidden { get; set; } = [];
}

internal sealed class CampaignSession : IDisposable
{
    private readonly string _file;
    private readonly CampaignBook _book;
    private readonly Func<long> _clock;
    private long _lastTick, _lastSave;
    private ClientEventReader? _reader;
    private bool _identified;
    private bool _pending;
    private bool _dirty;
    private long? _draftDue;
    internal long AreaVersion { get; private set; }
    internal CampaignCharacter Data { get; private set; }
    internal CampaignRun Run => Data.Run;
    internal long Now => _clock();
    internal bool Connected => _reader != null;
    internal string Zone { get; private set; } = "";
    internal int? ZoneLevel { get; private set; }
    internal int? SuggestedLevel { get; private set; }
    internal bool Editing, Touring, Previewing;
    internal bool Held => Editing || Touring || Previewing;
    internal string Note { get; private set; } = "";
    internal string StorageError { get; private set; } = "";
    internal string Feed => !Connected ? "Manual" : !_identified ? "Confirm character" :
        Held ? "Tracking on hold" : Zone == "" ? "Waiting for area" : CampaignGuide.AreaName(Zone);
    internal event Action? Changed;
    internal event Action? Tick;

    internal CampaignSession(Guid profile, string league, string directory, Func<long>? clock = null)
    {
        _file = Path.Combine(directory, "campaign.json");
        _clock = clock ?? (() => Environment.TickCount64);
        _lastTick = _lastSave = Now;
        _book = File.Exists(_file)
            ? JsonSerializer.Deserialize<CampaignBook>(File.ReadAllBytes(_file), CampaignGuide.Json)
              ?? throw new InvalidDataException("Cannot read campaign history.")
            : new();
        Data = _book.Characters.FirstOrDefault(c => c.Profile == profile && c.League == league)
            ?? new CampaignCharacter { Profile = profile, League = league };
        if (!_book.Characters.Contains(Data)) _book.Characters.Add(Data);
        foreach (var character in _book.Characters)
        {
            character.Run.Guide.Validate();
            if (character.Run.Position < 0 || character.Run.Position >= character.Run.Guide.Steps.Count)
                throw new InvalidDataException("Invalid route checkpoint.");
        }
        Restore();
    }

    private void Restore()
    {
        Note = Data.LogPath == "" ? "" : "Reconnect Client.txt to follow this character.";
        if (Run.Mode is ClockMode.Running or ClockMode.Away or ClockMode.Armed)
        {
            // A persisted monotonic timestamp has no meaning in this process.
            Run.Mode = Run.Started == null ? ClockMode.Idle : ClockMode.Paused;
            Note = "Paused at the last checkpoint. Check the time before resuming.";
        }
    }

    internal IEnumerable<string> Names => _book.Characters
        .Where(c => c.Profile == Data.Profile && c.League == Data.League).Select(c => c.Name);

    internal void Assign(string name, bool rename)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 40 || name.Any(char.IsControl))
            throw new InvalidOperationException("Enter a character name of 1 to 40 characters.");
        var existing = _book.Characters.Find(c => c.Profile == Data.Profile && c.League == Data.League &&
            c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (rename && existing != null && existing != Data) throw new InvalidOperationException("That character already has a run. Switch instead.");
        Disconnect();
        if (rename || Data.Name.Length == 0 && existing == null) Data.Name = name;
        else
        {
            Data = existing ?? new CampaignCharacter { Profile = Data.Profile, League = Data.League, Name = name };
            _book.Characters.Remove(Data);
            _book.Characters.Insert(0, Data);
        }
        Restore();
        Save();
    }

    internal void NewRun(CampaignGuide guide, int position)
    {
        guide.Validate();
        if (position < 0 || position >= guide.Steps.Count) throw new InvalidOperationException("Select a valid checkpoint.");
        if (Run.Started != null || Run.Position > 0 || Run.Finished || Run.Progress.Count > 0 || Run.Checked.Count > 0)
            Data.History.Insert(0, Run.Summary(Data.Name, Now));
        Data.Run = new CampaignRun { Guide = guide, Position = position, HideoutPause = Run.HideoutPause };
        _pending = false;
        Note = "";
        Save();
    }

    internal string Scope => Data.Group.Length > 0 && Data.League.Length > 0 ? Data.Group : Data.Profile.ToString("N");
    private string Claim(Objective obj) => JsonSerializer.Serialize(new[] { "PC", Data.League,
        Data.Group.Length > 0 && Data.League.Length > 0 ? "group" : "profile", Scope, Run.Guide.Id, obj.Id });
    internal bool Done(Objective obj) => obj.Kind == ObjectiveKind.League ? _book.Claims.Contains(Claim(obj)) : Run.Checked.Contains(obj.Id);
    internal void Toggle(Objective obj)
    {
        var set = obj.Kind == ObjectiveKind.League ? _book.Claims : Run.Checked;
        var key = obj.Kind == ObjectiveKind.League ? Claim(obj) : obj.Id;
        if (!set.Remove(key)) set.Add(key);
        Save();
    }

    internal void Connect(string path)
    {
        if (Data.Name.Length == 0) throw new InvalidOperationException("Set your PoE2 character name before connecting.");
        var reader = new ClientEventReader(path);
        try { Data.Cursor = reader.Start(); }
        catch { reader.Dispose(); throw; }
        _reader?.Dispose();
        _reader = reader;
        Data.LogPath = path;
        ClearArea();
        _identified = true; // explicit confirmation in the connect dialog, current game session only
        Note = "Following new entries only. Change area to begin.";
        Save();
    }

    internal void SetLevel(int level)
    {
        Data.Level = level;
        Data.ManualLevel = level > 0 && level != SuggestedLevel;
        SuggestedLevel = null;
        Note = "";
        Save();
    }

    private void ClearArea()
    {
        AreaVersion++;
        Zone = "";
        ZoneLevel = null;
        SuggestedLevel = null;
        _pending = false;
    }

    internal void Disconnect(bool forget = false)
    {
        _reader?.Dispose();
        _reader = null;
        _identified = false;
        if (forget) { Data.LogPath = ""; Data.Cursor = null; }
        ClearArea();
        Run.Pause(Now);
        Note = "";
    }

    private void LoseContext(string reason)
    {
        Run.Pause(Now, true);
        _identified = false;
        ClearArea();
        Note = reason;
    }

    internal void Observe(ClientEvent message)
    {
        switch (message)
        {
            case SessionEnded:
                LoseContext("Session ended. Reconnect or wait for your character’s level-up.");
                return;
            case LevelChanged level:
                if (!level.Character.Equals(Data.Name, StringComparison.OrdinalIgnoreCase))
                {
                    LoseContext("Another character appeared. Check the character before reconnecting.");
                    return;
                }
                _identified = true;
                if (level.Level < Data.Level || Data.ManualLevel && level.Level > Data.Level + 1)
                {
                    SuggestedLevel = level.Level;
                    Note = "Check the new level in Tracking.";
                }
                else
                {
                    Data.Level = level.Level;
                    Data.ManualLevel = false;
                    SuggestedLevel = null;
                    Note = "";
                }
                return;
            case AreaGenerated area when _identified:
                bool moved = area.Area != Zone;
                if (moved) AreaVersion++;
                Zone = area.Area;
                ZoneLevel = area.Level;
                if (area.Area.Contains("hideout", StringComparison.OrdinalIgnoreCase) && Run.HideoutPause)
                    Run.Pause(Now, true);
                if (!CampaignGuide.Areas.ContainsKey(Zone))
                {
                    Note = "Outside this route. Progress kept.";
                    return;
                }
                if (!moved || Run.Finished) return;
                if (Held)
                {
                    _pending = true;
                    Note = "Area changed while paused. Use Sync to review.";
                    return;
                }
                if (Run.Mode == ClockMode.Away || Run.Mode == ClockMode.Armed && Zone == Run.Guide.Steps[0].Area)
                    Run.Start(Now);
                if (Zone == Run.Current.Area) { Note = ""; return; }
                if (Run.Next?.Area == Zone && !Run.Current.Manual && Run.Advance(Now, automatic: true))
                    Note = "Advanced on area entry.";
                else Note = "Progress kept. Use Next or Sync to review.";
                break;
        }
    }

    internal void Pulse()
    {
        long now = Now;
        bool redraw = false;
        if (now - _lastTick > 15000 && Run.Mode == ClockMode.Running)
        {
            Run.Pause(_lastTick);
            Note = "Long interruption. Check the paused time.";
            redraw = true;
        }
        _lastTick = now;
        if (_pending && !Held) { _pending = false; redraw = true; }
        if (_reader is { Due: true } && Data.Cursor is { } cursor)
        {
            try
            {
                var batch = _reader.Read(cursor);
                Data.Cursor = batch.Cursor;
                if (batch.Reset) LoseContext("Log replaced or shortened. Reconnect and sync your area.");
                foreach (var message in batch.Events) Observe(message);
                redraw |= batch.Reset || batch.Events.Count > 0;
                _dirty |= cursor != batch.Cursor;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_identified)
                {
                    LoseContext("Cannot read Client.txt. Retrying. Check your character before resuming.");
                    redraw = true;
                }
            }
        }
        if (redraw) Save();
        else if (_draftDue <= now || now - _lastSave >= 15000 && (_dirty || Run.Mode == ClockMode.Running)) Save(false);
        Tick?.Invoke();
    }

    internal void DraftChanged() => _draftDue = Now + 400;

    internal void Save(bool redraw = true)
    {
        _draftDue = null;
        Run.Checkpoint(Now);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllBytes(_file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(_book, CampaignGuide.Json));
            File.Move(_file + ".tmp", _file, true);
            StorageError = "";
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StorageError = "Campaign changes are unsaved. Check local disk access.";
            _dirty = true;
        }
        _lastSave = Now;
        if (redraw && !Held) Changed?.Invoke();
    }

    public void Dispose()
    {
        Disconnect();
        Save(false);
    }
}
