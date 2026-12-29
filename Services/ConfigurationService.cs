using System.Text.Json;
using Poe2BuildSync.Models;

namespace Poe2BuildSync.Services;

public sealed class ConfigurationService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SemaphoreSlim _settingsWriteLock = new(1, 1);
    private readonly string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Poe2BuildSync");

    private string SettingsPath => Path.Combine(_directory, "settings.json");
    private string BuildsPath => Path.Combine(_directory, "builds.json");
    private bool _unreadable;

    public async Task<AppSettings> LoadSettingsAsync()
    {
        Directory.CreateDirectory(_directory);
        if (File.Exists(SettingsPath))
        {
            try
            {
                return JsonSerializer.Deserialize<AppSettings>(await File.ReadAllTextAsync(SettingsPath)) ?? throw new JsonException();
            }
            catch { _unreadable = true; }
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return new AppSettings
        {
            BuildPlannerDirectory = Path.Combine(documents, "My Games", "Path of Exile 2", "BuildPlanner")
        };
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await _settingsWriteLock.WaitAsync();
        try
        {
            Directory.CreateDirectory(_directory);
            if (_unreadable)
                throw new IOException("Original settings could not be read. They have been preserved.");
            var backup = SettingsPath + ".before-guidance";
            if (File.Exists(SettingsPath) && !File.Exists(backup)) File.Copy(SettingsPath, backup);
            var temp = SettingsPath + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temp, SettingsPath, overwrite: true);
        }
        finally
        {
            _settingsWriteLock.Release();
        }
    }

    public async Task<List<BuildRegistration>> LoadBuildsAsync()
    {
        Directory.CreateDirectory(_directory);
        if (!File.Exists(BuildsPath)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<BuildRegistration>>(await File.ReadAllTextAsync(BuildsPath)) ?? [];
        }
        catch { return []; }
    }

    public async Task SaveBuildsAsync(IEnumerable<BuildRegistration> builds)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(BuildsPath, JsonSerializer.Serialize(builds, JsonOptions));
    }
}
