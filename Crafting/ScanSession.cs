namespace Poe2BuildSync.Crafting;

internal readonly record struct ScanSession(Guid Profile, Guid? Project, long? Revision, bool Profit=false);
internal sealed class ScanGate
{
    private (ScanSession Session, long Expires)? _pending;

    internal void Arm(ScanSession session, long now) => _pending = (session, now + 45000);
    internal void Cancel() => _pending = null;

    internal ScanSession? Take(ScanSession current, Guid profile, long now, bool craftingOpen = false)
    {
        var request = _pending;
        Cancel();
        if (profile != current.Profile) return null;
        // A visible workbench can scan directly. A hidden one needs the one-shot Scan request.
        if (craftingOpen) return current;
        return request is { } scan && scan.Expires > now && current == scan.Session ? current : null;
    }
}
