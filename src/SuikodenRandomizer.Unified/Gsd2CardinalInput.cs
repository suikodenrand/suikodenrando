namespace SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2CardinalInput
{
    internal static uint Filter(uint pad, ref uint previous)
    {
        const uint horizontal = 0xA000, vertical = 0x5000;
        uint x = pad & horizontal, y = pad & vertical;
        // Cancel conflicting buttons on each axis, then keep a held axis until
        // released. A simultaneous diagonal starts horizontally.
        if (x == horizontal) x = 0;
        if (y == vertical) y = 0;
        previous = (previous & y) != 0 || x == 0 ? y : x;
        return (pad & ~(horizontal | vertical)) | previous;
    }
}
