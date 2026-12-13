namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranFieldMusic
{
    internal const int Walking = 0x201, Vehicle = 0x202;
    private int? _requested;

    internal static bool IsFieldCue(int cue) => cue is Walking or Vehicle;

    internal static int Select(bool flying, byte transport) =>
        flying || transport == 1 ? Vehicle : Walking;

    // Record both native requests and our explicit transport changes; do not
    // restart a track on every field tick or when switching between vessels.
    internal int ObserveRequest(bool flying, byte transport)
    {
        int cue = Select(flying, transport);
        _requested = cue;
        return cue;
    }

    internal int? Pending(bool flying, byte transport)
    {
        int cue = Select(flying, transport);
        return _requested == cue ? null : cue;
    }

    internal void Reset() => _requested = null;
}
