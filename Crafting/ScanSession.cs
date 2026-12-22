namespace Poe2BuildSync.Crafting;

internal readonly record struct ScanSession(Guid Profile, Guid? Project, long? Revision);
internal sealed class ScanGate
{
    private (ScanSession Session, long Expires)? _pending;

    internal void Arm(ScanSession session, long now) => _pending = (session, now + 45000);
    internal void Cancel() => _pending = null;

    internal ScanSession? Take(ScanSession current, Guid profile, long now)
    {
        var request = _pending;
        Cancel();
        return request is { } scan && scan.Expires > now && current == scan.Session && profile == current.Profile
            ? current : null;
    }
}
