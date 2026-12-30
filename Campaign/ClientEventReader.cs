using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Poe2BuildSync.Campaign;

internal abstract record ClientEvent;
internal sealed record AreaGenerated(string Area, int Level, string Seed) : ClientEvent;
internal sealed record LevelChanged(string Character, int Level) : ClientEvent;
internal sealed record SessionEnded : ClientEvent;
internal sealed record LogCursor(string File, long Offset, bool Discard = false);

internal sealed partial class ClientEventReader : IDisposable
{
    // Match the system envelope and the entire message. Chat and quoted messages
    // have a channel / speaker before their content and cannot drive the guide.
    [GeneratedRegex(@"^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d(?:\.\d+)?(?: [0-9a-fA-F]+)* \[(?:INFO|DEBUG) Client \d+\] (?<body>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Envelope();
    [GeneratedRegex("^Generating level (\\d{1,3}) area \"([\\w-]{1,128})\" with seed (\\d+)\\.?$")]
    private static partial Regex Generation();
    [GeneratedRegex(@"^(?:: )?([\p{L}\p{M}_'-]{1,40}) \([\p{L} '’-]{1,48}\) has reached level (\d{1,3})[!.]?$")]
    private static partial Regex Level();

    internal static ClientEvent? Parse(string text)
    {
        if (text.Length > 1024) return null;
        var body = Envelope().Match(text.TrimStart('\uFEFF')).Groups["body"].Value;
        var area = Generation().Match(body);
        if (area.Success)
        {
            var id = area.Groups[2].Value.ToLowerInvariant();
            if (id is "c_g2_9_2_" or "c_g3_16_") id = id[2..^1];
            if (CampaignGuide.Areas.TryGetValue(id, out var zone)) id = zone.Id;
            return new AreaGenerated(id, int.Parse(area.Groups[1].Value), area.Groups[3].Value);
        }
        var level = Level().Match(body);
        if (level.Success && int.Parse(level.Groups[2].Value) is > 0 and <= 100 and var n)
            return new LevelChanged(level.Groups[1].Value, n);
        if (body is "Disconnected from instance server." or "Abnormal disconnect: An unexpected disconnection occurred."
            || Regex.IsMatch(body, @"^(?:Successfully )?[Cc]onnected to [\w.-]+\.login\.[\w.-]+(?::\d+)?\.?$")
            || body.StartsWith("*****", StringComparison.Ordinal)) return new SessionEnded();
        return null;
    }

    private readonly FileSystemWatcher? _watch;
    private readonly string _path;
    private volatile bool _dirty = true;
    private long _nextPoll;
    internal ClientEventReader(string path)
    {
        _path = Path.GetFullPath(path);
        if (!Path.GetFileName(_path).Equals("Client.txt", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose the game’s logs\\Client.txt file.");
        try
        {
            _watch = new FileSystemWatcher(Path.GetDirectoryName(_path)!, Path.GetFileName(_path));
            _watch.Changed += Changed;
            _watch.Created += Changed;
            _watch.Renamed += Changed;
            _watch.Error += (_, _) => _dirty = true;
            _watch.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _watch?.Dispose();
            _watch = null; // periodic reconciliation still works
        }
    }
    private void Changed(object sender, FileSystemEventArgs e) => _dirty = true;
    public void Dispose() => _watch?.Dispose();
    private FileStream Open() => new(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        internal uint Attributes, CreatedLow, CreatedHigh, ReadLow, ReadHigh, WriteLow, WriteHigh,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfo file);

    private static string Identity(FileStream stream)
    {
        if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info)) throw new IOException("Cannot identify the client log.");
        return $"{info.Volume}-{info.IndexHigh}-{info.IndexLow}-{info.CreatedHigh}-{info.CreatedLow}";
    }

    // Only future lines are live. Never replay a previous character or charge offline time.
    internal LogCursor Start()
    {
        using var stream = Open();
        return Tail(stream, Identity(stream));
    }
    private static LogCursor Tail(FileStream stream, string file)
    {
        long end = stream.Length;
        if (end == 0) return new(file, 0);
        stream.Position = end - 1;
        return new(file, end, stream.ReadByte() != '\n');
    }

    internal (LogCursor Cursor, List<ClientEvent> Events, bool Reset) Read(LogCursor cursor)
    {
        // A campaign tick can beat the filesystem notification. Check the length
        // against the consumed bytes and retain periodic checks for replacements.
        if (!_dirty && Environment.TickCount64 < _nextPoll &&
            new System.IO.FileInfo(_path).Length == cursor.Offset)
            return (cursor, [], false);
        _dirty = false;
        _nextPoll = Environment.TickCount64 + 2000;
        using var stream = Open();
        var file = Identity(stream);
        long length = stream.Length;
        if (cursor.File != file || length < cursor.Offset) return (Tail(stream, file), [], true);
        stream.Position = cursor.Offset;
        var data = new byte[Math.Min(65536, length - cursor.Offset)];
        int read = stream.ReadAtLeast(data, data.Length, false);
        var events = new List<ClientEvent>();
        int start = 0;
        bool discard = cursor.Discard;
        for (int i = 0; i < read; i++)
        {
            if (data[i] != '\n') continue;
            if (!discard && i - start <= 2048 &&
                Parse(Encoding.UTF8.GetString(data, start, i - start).TrimEnd('\r')) is { } message)
                events.Add(message);
            discard = false;
            start = i + 1;
        }
        if (read - start > 2048) { start = read; discard = true; }
        if (read == 65536) _dirty = true;
        return (new(file, cursor.Offset + start, discard), events, false);
    }
}
