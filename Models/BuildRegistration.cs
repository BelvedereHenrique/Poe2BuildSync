using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Poe2BuildSync.Models;

public sealed class BuildRegistration : INotifyPropertyChanged
{
    private string _status = "Not synced";
    private string? _lastSyncedUtc;
    private string? _lastError;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";

    public string Status
    {
        get => _status;
        set { if (Set(ref _status, value)) Notify(nameof(StatusDisplay), nameof(DetailText)); }
    }

    public string? LastSyncedUtc
    {
        get => _lastSyncedUtc;
        set { if (Set(ref _lastSyncedUtc, value)) Notify(nameof(DetailText)); }
    }

    public string? LastError
    {
        get => _lastError;
        set { if (Set(ref _lastError, value)) Notify(nameof(DetailText)); }
    }

    /// <summary>Mobalytics document id, cached so update checks are a single small request.</summary>
    public string? DocumentId { get; set; }

    /// <summary>Version stamp of the guide as of the last sync (changes whenever the author edits it).</summary>
    public string? RemoteStamp { get; set; }

    /// <summary>Newest version stamp seen by the update check (not persisted).</summary>
    [JsonIgnore]
    public string? LatestStamp { get; set; }

    private bool _updateAvailable;

    /// <summary>True when Mobalytics has a newer version than the one last synced.</summary>
    [JsonIgnore]
    public bool UpdateAvailable
    {
        get => _updateAvailable;
        set { if (Set(ref _updateAvailable, value)) Notify(nameof(DetailText)); }
    }

    // Only root-level files created by this registration are removed on deletion.
    public List<string> RootFiles { get; set; } = [];

    public IReadOnlyList<BuildVariant> Variants { get; set; } = [];

    [JsonIgnore]
    public string StatusDisplay => Status switch
    {
        "Success" => "Synced",
        "Failed" => "Failed",
        "Syncing" => "Syncing…",
        _ => "Not synced"
    };

    [JsonIgnore]
    public string DetailText
    {
        get
        {
            if (Status == "Syncing") return "Downloading from Mobalytics…";
            if (Status == "Failed" && !string.IsNullOrWhiteSpace(LastError)) return LastError!;
            if (DateTimeOffset.TryParse(LastSyncedUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var when))
                return $"Last synced {when.ToLocalTime():g}" + (UpdateAvailable ? "  ·  update available" : "");
            return "Never synced";
        }
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(name!);
        return true;
    }

    private void Notify(params string[] names)
    {
        foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
