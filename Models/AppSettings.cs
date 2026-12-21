namespace Poe2BuildSync.Models;

public sealed class AppSettings
{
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

public sealed record CharacterProfile(Guid Id, string Name)
{
    public Guid? BuildId { get; set; }
    public string? VariantId { get; set; }
}
