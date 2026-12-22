using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poe2BuildSync.Crafting;

// A complete restriction set relative to the embedded baseline. Never executable code.
internal sealed record RuleDelta(int Schema, int MinimumEngine, int Revision, string Patch, string[] Leagues,
    string SourceRevision, string Evidence, DateOnly Reviewed, string Note,
    Dictionary<string,int> MinimumLevels, string[] Disabled)
{
    internal void Validate(BootCatalog catalog)
    {
        if (Schema != 1 || MinimumEngine != 1 || Revision < 1 || Patch != BootActions.Version ||
            Leagues is not ["*"] || Reviewed == default || Reviewed > DateOnly.FromDateTime(DateTime.UtcNow) ||
            string.IsNullOrWhiteSpace(SourceRevision) || !Uri.TryCreate(Evidence,UriKind.Absolute,out var uri) ||
            uri.Scheme != "https" || string.IsNullOrWhiteSpace(Note) || Note.Length > 500 ||
            MinimumLevels == null || Disabled == null || MinimumLevels.Count + Disabled.Length == 0 ||
            Disabled.Distinct().Count()!=Disabled.Length || Disabled.Any(n=>!BootActions.All.Any(m=>m.Materials.Contains(n))))
            throw new InvalidDataException("Incompatible rule manifest or unknown currency.");
        foreach (var (id,level) in MinimumLevels)
            if (!catalog.Mods.TryGetValue(id,out var mod) || !mod.Natural || level < mod.Level || level > 100)
                throw new InvalidDataException($"Invalid restriction for {id}.");
        foreach (var family in catalog.Mods.Values.Where(a=>a.Natural).GroupBy(a=>a.Family))
        {
            var levels = family.OrderBy(a=>a.Level).Select(a=>MinimumLevels.GetValueOrDefault(a.Id,a.Level)).ToArray();
            if (!levels.SequenceEqual(levels.Distinct().Order()))
                throw new InvalidDataException("Rule would change tier identity. Update the engine first.");
        }
    }
}

internal static class SignedRules
{
    internal const int Limit = 256 * 1024;
    private static readonly JsonSerializerOptions Strict = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };
    internal static BootCatalog Verify(byte[] bytes)
    {
        if (bytes.Length is 0 or > Limit) throw new InvalidDataException("Invalid bundle size.");
        using var resource = typeof(BootCatalog).Assembly.GetManifestResourceStream("Poe2BuildSync.Crafting.RulesPublic.txt");
        using var reader = new StreamReader(resource!);
        using var key = CngKey.Import(Convert.FromBase64String(reader.ReadToEnd().Trim()),CngKeyBlobFormat.EccPublicBlob);
        using var verifier = new ECDsaCng(key);
        return Verify(bytes,verifier);
    }

    private sealed record Envelope(byte[] Payload, string Hash, byte[] Signature);
    internal static BootCatalog Verify(byte[] bytes, ECDsa verifier)
    {
        var file = JsonSerializer.Deserialize<Envelope>(bytes,Strict);
        if (file?.Payload == null || file.Signature == null || file.Hash == null || file.Hash.Length != 64 ||
            !Convert.ToHexString(SHA256.HashData(file.Payload)).Equals(file.Hash,StringComparison.OrdinalIgnoreCase) ||
            !verifier.VerifyData(file.Payload,file.Signature,HashAlgorithmName.SHA256))
            throw new InvalidDataException("Invalid rule signature or content hash.");
        var changes = JsonSerializer.Deserialize<RuleDelta>(file.Payload,Strict) ??
            throw new InvalidDataException("Missing rule manifest.");
        var catalog = new BootCatalog(changes);
        foreach (var id in changes.MinimumLevels.Keys)
        {
            var mod = catalog.Mods[id];
            if (catalog.Evaluate(new(catalog.Version,null,mod.Level-1,[id])).Status == PoolStatus.Eligible ||
                catalog.Evaluate(new(catalog.Version,null,100,[id])).Status != PoolStatus.Eligible)
                throw new InvalidDataException("Failed affix eligibility fixture.");
        }
        return catalog;
    }
}

internal sealed partial class ProjectStore
{
    private readonly Func<byte[],BootCatalog> verifyBundle = SignedRules.Verify;
    internal ProjectStore(string path, ECDsa trustedPublisher) : this(path)
    {
        verifyBundle = data => SignedRules.Verify(data,trustedPublisher);
    }
    internal BootCatalog LoadRules()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT active FROM RuleState WHERE id=1";
        var active = Convert.ToInt32(cmd.ExecuteScalar());
        if (active == 0) return new();
        cmd.CommandText = "SELECT bundle FROM RuleHistory WHERE revision=$active";
        cmd.Parameters.AddWithValue("$active",active);
        if (cmd.ExecuteScalar() is not byte[] data) throw new InvalidDataException("Missing rule bundle.");
        var catalog = verifyBundle(data);
        if (catalog.Changes?.Revision != active) throw new InvalidDataException("Rule revision mismatch.");
        return catalog;
    }

    internal int ActiveRevision()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT active FROM RuleState WHERE id=1";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    internal BootCatalog SwitchRules(byte[]? bundle, int expected)
    {
        var candidate = bundle == null ? null : verifyBundle(bundle);
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT previous FROM RuleState WHERE active=$expected";
        cmd.Parameters.AddWithValue("$expected",expected);
        if (cmd.ExecuteScalar() is not long previous) throw new InvalidDataException("Rules changed. Reopen crafting.");
        if (candidate == null)
        {
            if (previous == expected) throw new InvalidDataException("No previous rule bundle.");
            cmd.CommandText = "SELECT bundle FROM RuleHistory WHERE revision=$previous";
            cmd.Parameters.AddWithValue("$previous",previous);
            candidate = previous == 0 ? new BootCatalog() :
                verifyBundle(cmd.ExecuteScalar() as byte[] ?? throw new InvalidDataException("Missing previous rules."));
            if ((candidate.Changes?.Revision ?? 0) != previous) throw new InvalidDataException("Rollback revision mismatch.");
        }
        else
        {
            cmd.CommandText = "SELECT coalesce(max(revision),0) FROM RuleHistory";
            if (candidate.Changes!.Revision <= Convert.ToInt64(cmd.ExecuteScalar()))
                throw new InvalidDataException("Already installed or superseded. Use rollback for the previous rules.");
            cmd.CommandText = "INSERT INTO RuleHistory VALUES($revision,$bundle)";
            cmd.Parameters.AddWithValue("$revision",candidate.Changes.Revision);
            cmd.Parameters.AddWithValue("$bundle",bundle!);
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "UPDATE RuleState SET previous=active,active=$new WHERE id=1";
        cmd.Parameters.AddWithValue("$new",candidate.Changes?.Revision ?? 0);
        cmd.ExecuteNonQuery();
        tx.Commit();
        return candidate;
    }
}
