namespace Poe2BuildSync.Models;

public sealed class AppSettings
{
    public static IReadOnlyList<int> InterfaceSizes { get; } = [100, 115, 130, 150];
    private int _interfaceSize = 130;
    public int InterfaceSize
    {
        get => _interfaceSize;
        set => _interfaceSize = InterfaceSizes.Contains(value) ? value : 130;
    }
    public bool WelcomeDismissed { get; set; }
    public bool ToursDisabled { get; set; }
    public bool ReduceMotion { get; set; }
    public bool StrongContrast { get; set; }
    public bool CompactControls { get; set; }
    public int OverlayOpacity { get; set; } = 100;
    public int OverlayInset { get; set; }
    public bool FollowGameBounds { get; set; }
    public bool LauncherList { get; set; }
    public bool HoldLauncher { get; set; }
    public bool CompactToolbar { get; set; }
    public string[] LauncherOrder { get; set; } = [];
    public string Accent { get; set; } = "Sanctum";
    [System.Text.Json.Serialization.JsonIgnore]
    public string EffectiveLeague => Profiles.FirstOrDefault(p => p.Id == ActiveProfileId)?.TradeLeague ?? PriceCheckLeagueOverride ?? "";
    public Dictionary<string, string> OverlayShortcuts { get; set; } = new();
    public string PriceCheckLeagueOverride { get; set; } = "";
    public double TabletDelayMin { get; set; } = 3;
    public double TabletDelayMax { get; set; } = 6;
    public Dictionary<string, OverlayPosition> OverlayPositions { get; set; } = new();

    public string BuildPlannerDirectory { get; set; } = "";

    /// <summary>Check Mobalytics every 5 minutes for new versions of the registered builds.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Resync builds as soon as an update is detected, without asking.</summary>
    public bool AutoResync { get; set; }

    public Guid? ActiveBuildId { get; set; }
    public string? ActiveVariantId { get; set; }
    public Guid ActiveProfileId { get; set; }
    public List<CharacterProfile> Profiles { get; set; } = [];
}

public sealed record OverlayPosition(double X, double Y, double Width = 0, double Height = 0);

public sealed record CharacterProfile(Guid Id, string Name)
{
    public string? TradeLeague { get; set; }
    public string? CharacterAlias { get; set; }
    public Guid? BuildId { get; set; }
    public string? VariantId { get; set; }
}
