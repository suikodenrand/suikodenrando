using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

// The regional maps cover Lake Toran coordinates [-145,224] x [-76,210].
// Leave twenty tiles of ocean on all four sides before repeating the map.
internal static class ToranFlightWorld
{
    internal const int Width = 410, Height = 327;
    internal const int OffsetX = 165, OffsetY = 96;

    // A continuous flight can be over open ocean with no regional equivalent.
    // Keep that flight on its saved map until ParkAirship clears the position.
    internal static bool UseContinuousMap(AirshipMap preference, (int X, int Y)? position) =>
        preference == AirshipMap.Continuous || position.HasValue;

    internal static int Wrap(int value, int size)
    {
        int remainder = value % size;
        return remainder < 0 ? remainder + size : remainder;
    }

    private static int Shortest(int from, int to, int size)
    {
        int d = Wrap(to, size) - Wrap(from, size);
        return d > size / 2 ? d - size : d < -size / 2 ? d + size : d;
    }

    internal static (int X, int Y) Delta(int fromX, int fromY, int toX, int toY) =>
        (Shortest(fromX, toX, Width), Shortest(fromY, toY, Height));

    internal static bool TryWorld(int area, int x, int y, out int wx, out int wy)
    {
        if (!ToranFlightRoutes.TryProjectWorld(area, x, y, 9, out wx, out wy)) return false;
        wx += OffsetX;
        wy += OffsetY;
        return true;
    }

    // The renderer and landing check must always see the same region, even
    // after reversing direction, reloading a save or crossing both seams.
    private static class Atlas
    {
        internal static readonly ToranAirshipBerth[] Owners = BuildOwners();
        internal static readonly HashSet<int> Entrances = BuildEntrances();
    }

    private static ToranAirshipBerth[] BuildOwners()
    {
        var owners = new ToranAirshipBerth[Width * Height];
        Array.Fill(owners, new ToranAirshipBerth(byte.MaxValue, 0, 0));
        var scores = new sbyte[owners.Length];
        Array.Fill(scores, sbyte.MinValue);
        foreach (var chart in ToranFlightRoutes.Regions)
        {
            int origin = (chart.Y + OffsetY) * Width + chart.X + OffsetX;
            for (int y = 0; y <= ToranFlightRoutes.MaxY; y++)
                for (int x = 0; x <= ToranFlightRoutes.MaxX; x++)
                {
                    int index = origin + y * Width + x;
                    int score = ToranFlightScenery.ApproachScore(chart, x, y, 0, 0);
                    if (score <= scores[index]) continue;
                    owners[index] = new(chart.Area, (ushort)x, (ushort)y);
                    scores[index] = (sbyte)score;
                }

            // Preserve the approaches and clearing on the landmark's native
            // chart. A point on another chart can be behind a gate or a river.
            foreach (var site in ToranAirshipBerths.Projected(chart.Area))
            {
                if (site.Berth.Area != chart.Area) continue;
                for (int y = Math.Max(0, site.Y - 6); y <= Math.Min(ToranFlightRoutes.MaxY, site.Y + 6); y++)
                    for (int x = Math.Max(0, site.X - 6); x <= Math.Min(ToranFlightRoutes.MaxX, site.X + 6); x++)
                    {
                        int index = origin + y * Width + x;
                        int score = 50 - 5 * Math.Max(Math.Abs(x - site.X), Math.Abs(y - site.Y));
                        if (score <= scores[index]) continue;
                        owners[index] = new(chart.Area, (ushort)x, (ushort)y);
                        scores[index] = (sbyte)score;
                    }
            }
        }
        return owners;
    }

    private static HashSet<int> BuildEntrances()
    {
        // Union of native 2x2 MAPINFO footprints in lake coordinates, from
        // verify_landing_terrain.py ENTRANCES. The per-region collision masks
        // omit the other regions' entrances, including 18 apparent clearings.
        var cells = new HashSet<int>();
        foreach (var (x, y) in new (int, int)[]
        {
            (103, -55), (104, -37), (114, -16), (131, 39), (141, 9), (144, -24),
            (167, -57), (175, -20), (199, -21), (212, 0),
            (66, 101), (94, 72), (109, 99), (115, 72), (131, 41), (131, 51), (131, 122), (149, 141),
            (158, 163), (181, 184), (192, 155), (206, 155), (217, 130), (218, 143),
            (-55, 72), (-37, 118), (-35, 97), (-8, 89), (-3, 129), (4, 69), (37, 95), (38, 119), (57, 101),
            (-84, 137), (-65, 176), (-46, 139), (-37, 123),
            (-136, 77), (-84, 54), (-65, 58),
            (39, -54), (40, -28), (40, -27), (42, 9), (-3, 31), (4, 56),
            (30, 56), (39, 95), (42, 10), (44, 32), (99, 101), (102, 17), (115, 73),
            (8, 184), (8, 186), (39, 119)
        })
        {
            int index = (y + OffsetY) * Width + x + OffsetX;
            cells.Add(index);
            cells.Add(index + 1);
            cells.Add(index + Width);
            cells.Add(index + Width + 1);
        }
        return cells;
    }

    internal static bool TryRegion(int wx, int wy, out ToranAirshipBerth region)
    {
        region = Atlas.Owners[Wrap(wy, Height) * Width + Wrap(wx, Width)];
        return region.Area != byte.MaxValue;
    }

    internal static bool TryLanding(int wx, int wy, out ToranAirshipBerth berth)
    {
        berth = default;
        if (!TryRegion(wx, wy, out var visible) ||
            !ToranLandingTerrain.IsOpenSurfaceAt(visible.Area, visible.X, visible.Y) ||
            Atlas.Entrances.Contains(Wrap(wy, Height) * Width + Wrap(wx, Width))) return false;

        if (ToranLandingTerrain.IsOpenAt(visible.Area, visible.X, visible.Y))
        {
            berth = visible;
            return true;
        }

        // Some open shore on the boat maps only supports walking on the
        // neighbouring field. A fallback must still be exactly the same tile.
        int best = int.MinValue;
        foreach (var chart in ToranFlightRoutes.Regions)
        {
            if (!ToranFlightRoutes.TryProject(visible.Area, visible.X, visible.Y, chart.Area, out int x, out int y) ||
                !ToranLandingTerrain.IsOpenAt(chart.Area, x, y)) continue;
            int score = ToranFlightScenery.ApproachScore(chart, x, y, 0, 0);
            if (score <= best) continue;
            best = score;
            berth = new(chart.Area, (ushort)x, (ushort)y);
        }
        return best != int.MinValue;
    }
}
