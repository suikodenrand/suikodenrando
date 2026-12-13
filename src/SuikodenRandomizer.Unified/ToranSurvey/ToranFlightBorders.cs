using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranFlightBorders
{
    private const int ApproachDistance = 8;
    private const int MaxX = ToranFlightRoutes.MaxX, MaxY = ToranFlightRoutes.MaxY;
    internal readonly record struct Side(int Direction, int Start, int End, int Destination);
    internal readonly int Area;
    internal readonly Side[] Sides;

    internal ToranFlightBorders(int area)
    {
        Area = area;
        var sides = new List<Side>();
        for (int direction = 0; direction < 4; direction++)
        {
            int length = direction % 2 == 0 ? MaxX + 1 : MaxY + 1;
            int start = 0, previous = -1;
            for (int along = 0; along < length; along++)
            {
                var (x, y) = EdgeTile(direction, along);
                int destination = ToranFlightRoutes.TryCross(area, x, y, direction, out var arrival) ? arrival.Area : -1;
                if (along > 0 && destination != previous)
                {
                    sides.Add(new Side(direction, start, along - 1, previous));
                    start = along;
                }
                previous = destination;
            }
            sides.Add(new Side(direction, start, length - 1, previous));
        }
        Sides = sides.ToArray();
    }

    internal static (int X, int Y) EdgeTile(int direction, int along) => direction switch
    {
        0 => (along, 0),
        1 => (MaxX, along),
        2 => (along, MaxY),
        _ => (0, along)
    };

    internal string? ApproachHint(int x, int y, int heading)
    {
        if ((uint)x > MaxX || (uint)y > MaxY) return null;
        var (dx, dy) = ToranFlightRoutes.Delta(heading);
        int horizontal = dx < 0 ? x : dx > 0 ? MaxX - x : int.MaxValue;
        int vertical = dy < 0 ? y : dy > 0 ? MaxY - y : int.MaxValue;
        int distance = Math.Min(horizontal, vertical);
        if (distance > ApproachDistance)
        {
            // The native actor can retain its previous heading after a blocked
            // input. At the actual rim keep the guidance visible in that case.
            int closest = Math.Min(Math.Min(x, MaxX - x), Math.Min(y, MaxY - y));
            if (closest > 1) return null;
            heading = closest == y ? 0 : closest == MaxX - x ? 1 : closest == MaxY - y ? 2 : 3;
            (dx, dy) = ToranFlightRoutes.Delta(heading);
            horizontal = dx == 0 ? int.MaxValue : closest;
            vertical = dy == 0 ? int.MaxValue : closest;
            distance = closest;
        }
        int edgeX = x + dx * distance, edgeY = y + dy * distance;
        string side = Compass(horizontal == distance ? dx : 0, vertical == distance ? dy : 0);
        if (ToranFlightRoutes.TryCross(Area, edgeX, edgeY, heading, out var next))
            return $"{side} border  ·  {RegionName(next.Area)}";

        // From a world edge, give a bearing to the closest tile where flight can
        // continue. The Great Forest has open and closed sections on the same side.
        int nearest = int.MaxValue;
        string? bearing = null;
        foreach (var span in Sides)
        {
            if (span.Destination < 0) continue;
            int along = Math.Clamp(span.Direction % 2 == 0 ? x : y, span.Start, span.End);
            var (exitX, exitY) = EdgeTile(span.Direction, along);
            int toX = exitX - x, toY = exitY - y;
            int squared = toX * toX + toY * toY;
            if (squared >= nearest) continue;
            nearest = squared;
            // Follow a closed edge sideways until its opening. Recommending a
            // diagonal out of the chart here would still hit the closed edge.
            if (squared == 0) (toX, toY) = ToranFlightRoutes.Delta(span.Direction);
            bearing = Compass(toX, toY);
        }
        return bearing is null ? $"{side} world edge" : $"{side} world edge  ·  Exit {bearing.ToLowerInvariant()}";
    }

    private static string Compass(int dx, int dy)
    {
        int ax = Math.Abs(dx), ay = Math.Abs(dy);
        if (ax > 2 * ay) return dx < 0 ? "West" : "East";
        if (ay > 2 * ax) return dy < 0 ? "North" : "South";
        return (dx, dy) switch { ( < 0, < 0) => "Northwest", ( < 0, _) => "Southwest", (_, < 0) => "Northeast", _ => "Southeast" };
    }

    internal static string RegionName(int area) => area switch
    {
        0 or 11 => "Gregminster",
        1 => "Seika and Kaku",
        2 => "Great Forest",
        3 => "Teien and Scarleticia",
        4 => "Warriors' Village",
        5 => "Dragon Knights",
        6 => "Kirov and Kalekka",
        7 => "Moravia",
        9 => "Lake Toran",
        10 => "Rikon River",
        _ => "Next region"
    };
}
