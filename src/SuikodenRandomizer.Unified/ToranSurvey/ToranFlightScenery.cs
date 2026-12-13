using System;

namespace SuikodenRandomizer.AvatarPlugin;

// The edge of a chart is the limit of native movement, not necessarily the
// edge of its detailed artwork. Some settlements exist only on one of several
// meshes covering the very same world tile.
internal static class ToranFlightScenery
{
    private const int InteriorBuffer = 6;
    private const int MissingLandmarkPenalty = 56;

    // Centres of HD symbols in Lake Toran coordinates. Only include landmarks
    // visible from an overlapping sheet that omits the symbol. The mask lists
    // the sheets that actually draw it, including duplicates on boat maps.
    // Source: Scroll/Scaler/symbol in the HD field prefabs.
    private readonly record struct Landmark(int X, int Y, int Charts);
    private static readonly Landmark[] Landmarks =
    {
        new(142, 11, 1 << 0),                  // Lenankamp
        new(132, 52, 1 << 1),                  // Seika
        new(110, 100, 1 << 1),                 // Kouan
        new(150, 142, 1 << 2),                 // Eastern Great Forest
        new(39, 96, 1 << 3 | 1 << 9),         // Teien
        new(38, 120, 1 << 1 | 1 << 3 | 1 << 10), // Rikon
        new(-7, 90, 1 << 3),                   // Antei
        new(-34, 98, 1 << 3),                  // Scarleticia
        new(41, -26, 1 << 6),                  // Kalekka
        new(-36, 121, 1 << 3 | 1 << 4 | 1 << 10), // Lorimar
        new(-45, 140, 1 << 4),                 // Warriors' Village
        new(-83, 139, 1 << 4),                 // Qlon
        new(-83, 55, 1 << 5),                  // Dragon Knights' Fortress
        new(-2, 32, 1 << 7 | 1 << 9),         // Moravia
        new(97, 16, 1 << 0 | 1 << 9),         // Shasarazade
        new(127, -6, 1 << 0),                  // Gregminster region
        new(-54, 73, 1 << 3 | 1 << 5),        // Dragons' Den
        new(-64, 60, 1 << 3 | 1 << 5),
        new(104, 19, 1 << 0 | 1 << 9)         // Shasarazade eastern approach
    };

    private static int Score(int area, int x, int y, int margin)
    {
        // The 28 x 18 tile half-extents weight the wider horizontal view.
        // Cap the interior bonus so a sheet missing a nearby village loses
        // even if the ship is far from that sheet's border.
        int missing = 0;
        foreach (var landmark in Landmarks)
        {
            if ((landmark.Charts & (1 << area)) != 0) continue;
            int distance = Math.Max(2 * Math.Abs(x - landmark.X), 3 * Math.Abs(y - landmark.Y));
            missing = Math.Max(missing, MissingLandmarkPenalty - distance);
        }
        return Math.Min(22, margin) - missing;
    }

    private static int Margin(int x, int y) => Math.Min(Math.Min(x, ToranFlightRoutes.MaxX - x),
        Math.Min(y, ToranFlightRoutes.MaxY - y));

    // At a corner several sheets can contain the first step, but one can
    // end again on the very next step. Prefer good coverage along the course.
    internal static int ApproachScore(ToranFlightRoutes.Chart chart, int x, int y, int dx, int dy)
    {
        x += dx * InteriorBuffer;
        y += dy * InteriorBuffer;
        int margin = Margin(x, y);
        return margin < 0 ? margin - MissingLandmarkPenalty : Score(chart.Area, chart.X + x, chart.Y + y, margin);
    }

    // Strict improvement and a buffer at the destination prevent the two
    // maps taking turns on the same tile or when nudging back and forth.
    internal static bool TryOverlap(int area, int x, int y, out (byte Area, ushort X, ushort Y) target)
    {
        target = default;
        if (!ToranFlightRoutes.TryProjectWorld(area, x, y, 9, out int wx, out int wy)) return false;
        if (area == 11) area = 0;
        int best = Score(area, wx, wy, Margin(x, y)) + 8;
        bool switchChart = false;
        foreach (var chart in ToranFlightRoutes.Regions)
        {
            if (chart.Area == area) continue;
            int lx = wx - chart.X, ly = wy - chart.Y;
            int margin = Margin(lx, ly);
            if (margin < InteriorBuffer) continue;
            int score = Score(chart.Area, wx, wy, margin);
            if (score <= best) continue;
            best = score;
            target = (chart.Area, (ushort)lx, (ushort)ly);
            switchChart = true;
        }
        return switchChart;
    }

    internal static bool LookAhead(int area, int x, int y, int heading, out byte destination)
    {
        destination = 0;
        if ((uint)heading > 7) return false;
        var (dx, dy) = ToranFlightRoutes.Delta(heading);
        for (int step = 0; step <= 32; step++)
        {
            if (TryOverlap(area, x, y, out var next) || ToranFlightRoutes.TryCross(area, x, y, heading, out next))
            {
                destination = next.Area;
                return true;
            }
            x += dx;
            y += dy;
            if ((uint)x > ToranFlightRoutes.MaxX || (uint)y > ToranFlightRoutes.MaxY) break;
        }
        return false;
    }
}
