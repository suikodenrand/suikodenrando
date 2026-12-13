using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipPose
{
    internal const int CruiseHeight = 40;
    internal const double TravelSeconds = 0.8;

    internal static int Height(double elapsedSeconds, int from = 0, int to = CruiseHeight)
    {
        double t = Math.Clamp(elapsedSeconds / TravelSeconds, 0, 1);
        return (int)Math.Round(from + (to - from) * t * t * (3 - 2 * t));
    }

    // set_fanime_xy anchors the native vehicle at its current pattern width in HD.
    internal static (int X, int Y) Parked(int dx, int dy, bool hd, int patternWidth) =>
        (dx + 80 - (hd ? patternWidth / 4 : 0), dy + (hd ? 12 : 24));
}
