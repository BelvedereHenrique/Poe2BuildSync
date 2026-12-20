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
        var safeBuildName = MakeSafeName(build.Name);

        var tempFolder = Path.Combine(Path.GetTempPath(), "Poe2BuildSync", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);

        try
        {
            var downloadFolder = Path.Combine(tempFolder, "download");
            var download = await downloader.DownloadAsync(build.Url, downloadFolder, cancellationToken);
            var buildFiles = download.Files;
            if (buildFiles.Count == 0)
                throw new InvalidDataException("The download completed, but no .build files were found.");

            // PoE2 only reads .build files placed directly in BuildPlanner, so remove the
            // files from the previous sync and write fresh copies there.
            foreach (var oldRoot in build.RootFiles)
            {
                var oldPath = Path.Combine(buildPlannerDirectory, oldRoot);
                if (File.Exists(oldPath)) File.Delete(oldPath);
            }
            build.RootFiles.Clear();

            foreach (var source in buildFiles)
            {
                var originalName = Path.GetFileName(source.Path);
                var rootName = $"{safeBuildName} - {Path.GetFileNameWithoutExtension(originalName)}.build";
                var rootDestination = GetUniquePath(buildPlannerDirectory, rootName);
                await WriteWithDisplayPrefixAsync(source.Path, rootDestination, build.Name.Trim(), cancellationToken);
                build.RootFiles.Add(Path.GetFileName(rootDestination));
            }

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
        foreach (var file in build.RootFiles)
        {
            var path = Path.Combine(buildPlannerDirectory, Path.GetFileName(file));
            if (File.Exists(path)) File.Delete(path);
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
