using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightRoutes
{
    internal const int MaxX = 129, MaxY = 102;

    // The installed terrain charts overlap. Offsets align the shared shorelines,
    // rivers and mountain outlines in their 160 x 120 SRN tile arrays. Village
    // entrances often use different ends of a trail and are not alignment points.
    // Coordinates below are in field tiles relative to the Lake Toran chart.
    internal readonly record struct Chart(byte Area, int X, int Y);
    internal static ReadOnlySpan<Chart> Regions => Charts;
    private static readonly Chart[] Charts =
    {
        new(0, 86, -62),   // Gregminster
        new(1, 50, 40),    // Seika and Kaku
        new(2, 95, 106),   // Great Forest and the dwarves
        new(3, -69, 48),   // Teien and Scarleticia
        new(4, -103, 108), // Warriors' Village and Qlon
        new(5, -145, 16),  // Dragon Knights
        new(6, -23, -76),  // Kirov and Kalekka
        new(7, -77, -34),  // Moravia
        new(9, 0, 0),      // Lake Toran
        new(10, -38, 105)  // Rikon river and Liukan's Hermitage
    };

    private static bool TryFind(int area, out Chart chart)
    {
        // Late-story Z has the same field coordinates as Gregminster. Accept
        // saves on either version without selecting story scenery on a crossing.
        if (area == 11) area = 0;
        foreach (var entry in Charts)
        {
            if (entry.Area != area) continue;
            chart = entry;
            return true;
        }
        chart = default;
        return false;
    }

    internal static bool TryProject(int sourceArea, int x, int y, int targetArea, out int targetX, out int targetY)
    {
        targetX = targetY = 0;
        if (!TryProjectWorld(sourceArea, x, y, targetArea, out int localX, out int localY)) return false;
        if ((uint)localX > MaxX || (uint)localY > MaxY) return false;
        targetX = localX;
        targetY = localY;
        return true;
    }

    // World coordinates can project outside the bounds of the target chart.
    internal static bool TryProjectWorld(int sourceArea, int x, int y, int targetArea, out int localX, out int localY)
    {
        localX = localY = 0;
        if ((uint)x > MaxX || (uint)y > MaxY || !TryFind(sourceArea, out var source) || !TryFind(targetArea, out var target))
            return false;
        localX = x + source.X - target.X;
        localY = y + source.Y - target.Y;
        return true;
    }

    // Native field input order is N, E, S, W, SW, SE, NW, NE.
    internal static (int X, int Y) Delta(int direction) => direction switch
    {
        0 => (0, -1),
        1 => (1, 0),
        2 => (0, 1),
        3 => (-1, 0),
        4 => (-1, 1),
        5 => (1, 1),
        6 => (-1, -1),
        7 => (1, -1),
        _ => (0, 0)
    };

    internal static bool TryCross(int area, int x, int y, int direction, out (byte Area, ushort X, ushort Y) arrival)
    {
        arrival = default;
        if ((uint)direction > 7 || (uint)x > MaxX || (uint)y > MaxY) return false;
        var (dx, dy) = Delta(direction);
        int nextX = x + dx, nextY = y + dy;
        if ((uint)nextX <= MaxX && (uint)nextY <= MaxY) return false;

        if (!TryFind(area, out var source)) return false;
        int worldX = source.X + nextX, worldY = source.Y + nextY;
        int best = int.MinValue;
        foreach (var chart in Charts)
        {
            int localX = worldX - chart.X, localY = worldY - chart.Y;
            if ((uint)localX > MaxX || (uint)localY > MaxY) continue;
            int score = ToranFlightScenery.ApproachScore(chart, localX, localY, dx, dy);
            if (score <= best) continue;
            best = score;
            arrival = (chart.Area, (ushort)localX, (ushort)localY);
        }
        if (best == int.MinValue) return false;
        // At a three-way junction choose the detailed destination directly.
        // Otherwise the next idle tick could replace a just-loaded map.
        if (ToranFlightScenery.TryOverlap(arrival.Area, arrival.X, arrival.Y, out var detailed))
            arrival = detailed;
        return true;
    }
}
