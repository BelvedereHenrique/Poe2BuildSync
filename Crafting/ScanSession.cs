namespace Poe2BuildSync.Crafting;

internal readonly record struct ScanSession(Guid Profile, string League, Guid? Draft, bool Tablets=false);
internal sealed class ScanGate
{
    private (ScanSession Session, long Expires)? _pending;

    internal void Arm(ScanSession session, long now) => _pending = (session, now + 45000);
    internal void Cancel() => _pending = null;

    internal ScanSession? Take(ScanSession current, Guid profile, long now, bool craftingOpen = false)
    {
        var request = _pending;
        Cancel();
        if (current.Tablets || profile != current.Profile) return null;
        // An open sandbox accepts a direct scan. A hidden one needs a matching one-shot request.
        if (craftingOpen) return current;
        return request is { } scan && scan.Expires > now && current == scan.Session ? current : null;
    }
}
