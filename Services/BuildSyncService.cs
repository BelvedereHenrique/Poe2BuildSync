using System.Text.Json.Nodes;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

public sealed class BuildSyncService(MobalyticsDownloader downloader)
{
    public async Task SyncAsync(BuildRegistration build, string buildPlannerDirectory,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildPlannerDirectory))
            throw new InvalidOperationException("Set the BuildPlanner directory first.");

        Directory.CreateDirectory(buildPlannerDirectory);

        var tempFolder = Path.Combine(Path.GetTempPath(), "Poe2BuildSync", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);

        try
        {
            var downloadFolder = Path.Combine(tempFolder, "download");
            var download = await downloader.DownloadAsync(build.Url, downloadFolder, cancellationToken);
            var buildFiles = download.Files;
            await ReplaceFilesAsync(build, buildPlannerDirectory, buildFiles.Select(f => f.Path), cancellationToken);

            build.Variants = buildFiles.Select(file => file.Variant).ToArray();
            build.DocumentId = download.DocumentId;
            build.RemoteStamp = download.VersionStamp;
            build.UpdateAvailable = false;
            build.Status = "Success";
            build.LastSyncedUtc = DateTimeOffset.UtcNow.ToString("O");
            build.LastError = null;
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    public static void DeleteBuildFiles(BuildRegistration build, string buildPlannerDirectory)
    {
        foreach (var path in ManagedFiles(build, buildPlannerDirectory))
            File.Delete(path);
    }

    private static IEnumerable<string> ManagedFiles(BuildRegistration build, string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) yield break;
        foreach (var name in build.RootFiles)
        {
            if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !string.Equals(Path.GetExtension(name), ".build", StringComparison.OrdinalIgnoreCase)) continue;
            var path = Path.Combine(directory, name);
            if (File.Exists(path)) yield return path;
        }
    }

    // PoE2 reads root-level .build files. Stage beside them so moves stay on one volume.
    internal static async Task ReplaceFilesAsync(BuildRegistration build, string directory,
        IEnumerable<string> sources, CancellationToken token)
    {
        var prefix = MakeSafeName(build.Name);
        var stage = Directory.CreateDirectory(Path.Combine(directory, $".waymark-{Guid.NewGuid():N}"));
        var pending = new List<(string Source, string Name)>();
        var backups = new List<(string Backup, string Original)>();
        var installed = new List<string>();
        bool keepBackups = false;
        try
        {
            foreach (var source in sources)
            {
                var file = Path.Combine(stage.FullName, $"new-{pending.Count}");
                await WriteWithDisplayPrefixAsync(source, file, build.Name.Trim(), token);
                pending.Add((file, $"{prefix} - {Path.GetFileNameWithoutExtension(source)}.build"));
            }
            if (pending.Count == 0)
                throw new InvalidDataException("The download contained no .build files.");

            token.ThrowIfCancellationRequested();
            foreach (var original in ManagedFiles(build, directory))
            {
                var backup = Path.Combine(stage.FullName, $"old-{backups.Count}");
                File.Move(original, backup);
                backups.Add((backup, original));
            }
            foreach (var (source, name) in pending)
            {
                var destination = GetUniquePath(directory, name);
                File.Move(source, destination);
                installed.Add(destination);
            }
            build.RootFiles = installed.Select(path => Path.GetFileName(path)).ToList();
        }
        catch
        {
            keepBackups = true;
            foreach (var path in installed) File.Delete(path);
            foreach (var (backup, original) in backups) File.Move(backup, original);
            keepBackups = false;
            throw;
        }
        finally
        {
            if (!keepBackups)
            {
                try { stage.Delete(recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>
    /// PoE2 lists builds by the "name" field inside the .build JSON (not the filename),
    /// so the registered build name is prefixed there to make it visible in-game.
    /// </summary>
    private static async Task WriteWithDisplayPrefixAsync(string source, string destination, string prefix,
        CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(source, cancellationToken);
        try
        {
            if (JsonNode.Parse(text) is JsonObject json)
            {
                var name = json["name"]?.GetValue<string>();
                json["name"] = string.IsNullOrWhiteSpace(name) ? prefix : $"{prefix} - {name}";
                text = json.ToJsonString();
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            // Not a JSON object; copy unchanged.
        }
        await File.WriteAllTextAsync(destination, text, cancellationToken);
    }

    private static string GetUniquePath(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        if (!File.Exists(path)) return path;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var i = 2;
        do { path = Path.Combine(directory, $"{stem} ({i++}){ext}"); }
        while (File.Exists(path));
        return path;
    }

    public static string MakeSafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim('.');
        if (string.IsNullOrWhiteSpace(safe)) throw new InvalidOperationException("Build name is not a valid folder name.");
        return safe;
    }
}
