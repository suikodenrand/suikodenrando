using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightRoutesTests
{
    // Translation between sheets, independently recovered by matching horizontal
    // and vertical terrain changes in the original field SRN arrays.
    private static readonly Dictionary<int, (int X, int Y)> Origin = new()
    {
        [9] = (0, 0),
        [1] = (50, 40),
        [3] = (-69, 48),
        [6] = (-23, -76),
        [0] = (86, -62),
        [2] = (95, 106),
        [4] = (-103, 108),
        [5] = (-145, 16),
        [7] = (-77, -34),
        [10] = (-38, 105)
    };
    private static readonly (int X, int Y)[] Deltas = { (0, -1), (1, 0), (0, 1), (-1, 0), (-1, 1), (1, 1), (-1, -1), (1, -1) };

    internal static void Run()
    {
        ToranFlightHandoffTests.Run();
        ToranMapChecks.Run();
        ToranFlightWorldTests.Run(Origin, Deltas);
        CheckScenery();
        var neighbors = Origin.Keys.ToDictionary(a => a, _ => new HashSet<int>());
        foreach (int area in Origin.Keys)
        {
            for (int x = 0; x <= 129; x++)
            {
                VerifyTile(area, x, 0, neighbors[area]);
                VerifyTile(area, x, 102, neighbors[area]);
            }
            for (int y = 1; y < 102; y++)
            {
                VerifyTile(area, 0, y, neighbors[area]);
                VerifyTile(area, 129, y, neighbors[area]);
            }
        }

        foreach (int start in Origin.Keys)
        {
            var reached = new HashSet<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out int area))
            {
                foreach (int destination in neighbors[area])
                    if (reached.Add(destination)) queue.Enqueue(destination);
            }
            Require(reached.SetEquals(Origin.Keys), $"Cannot fly from {start} to every other field.");
        }
        FlyFromShipyard();

        foreach (var (area, x, y) in new[] { (9, 115, 73), (3, 73, 21), (3, 106, 47), (1, 16, 61) })
            for (int dir = 0; dir < Deltas.Length; dir++)
                Require(!ToranFlightRoutes.TryCross(area, x, y, dir, out _), "Crossing a former checkpoint interrupted free flight.");

        Require(ToranFlightRoutes.TryProject(3, 106, 52, 9, out int lakeX, out int lakeY) && (lakeX, lakeY) == (37, 100)
            && ToranFlightRoutes.TryProject(9, lakeX, lakeY, 3, out int homeX, out int homeY) && (homeX, homeY) == (106, 52),
            "Teien's landing clearing moved when approached over Lake Toran.");
        Require(ToranFlightRoutes.TryProject(11, 48, 101, 0, out int aliasX, out int aliasY) && (aliasX, aliasY) == (48, 101),
            "Late Gregminster save could not find its normal landing sites.");
        Require(ToranFlightRoutes.TryCross(0, 50, 102, 2, out var normal) && ToranFlightRoutes.TryCross(11, 50, 102, 2, out var late)
            && normal == late, "Late Gregminster did not rejoin Discovery's ordinary fields.");
        Require(!ToranFlightRoutes.TryProject(4, 1, 1, 0, out _, out _) && !ToranFlightRoutes.TryProject(8, 1, 1, 8, out _, out _)
            && !ToranFlightRoutes.TryProject(9, 131, 1, 9, out _, out _), "Invalid or off-chart projection.");
        Require(ToranFlightRoutes.TryProjectWorld(4, 1, 1, 11, out int distantX, out int distantY)
            && (distantX, distantY) == (-188, 171) && !ToranFlightRoutes.TryProjectWorld(8, 1, 1, 0, out _, out _)
            && !ToranFlightRoutes.TryProjectWorld(9, 130, 1, 9, out _, out _), "Invalid bearing to a clearing outside the local chart.");
        Require(!ToranFlightRoutes.TryCross(-1, 129, 70, 1, out _) && !ToranFlightRoutes.TryCross(8, 129, 70, 1, out _)
            && !ToranFlightRoutes.TryCross(9, 5, 0, -1, out _) && !ToranFlightRoutes.TryCross(9, 129, 5, 8, out _)
            && !ToranFlightRoutes.TryCross(9, -1, 0, 0, out _), "Invalid air passage.");
        Console.WriteLine($"Flight geography: every border tile in all {Origin.Count} native regions checked in eight directions.");
    }

    private static void CheckScenery()
    {
        // Native symbol and entrance coordinates on charts that omit them.
        foreach (var (area, wx, wy, owner) in new[]
        {
            (9, 109, 99, 1), (1, 149, 141, 2), (5, -35, 97, 3), (7, 40, -28, 6),
            (3, -46, 139, 4), (9, 122, 51, 1), (9, 4, 89, 3), (10, -34, 139, 4)
        })
        {
            var (ax, ay) = Origin[area];
            Require(ToranFlightScenery.TryOverlap(area, wx - ax, wy - ay, out var next) && next.Area == owner,
                $"The undetailed chart {area} obscured a settlement near {wx},{wy}.");
        }
        int switches = 0;
        foreach (var (area, origin) in Origin)
        {
            for (int x = 0; x <= 129; x++)
                for (int y = 0; y <= 102; y++)
                {
                    if (!ToranFlightScenery.TryOverlap(area, x, y, out var next)) continue;
                    switches++;
                    var dest = Origin[next.Area];
                    Require((origin.X + x, origin.Y + y) == (dest.X + next.X, dest.Y + next.Y),
                        "A scenery switch consumed a movement step.");
                    Require(!ToranFlightScenery.TryOverlap(next.Area, next.X, next.Y, out _),
                        "An idle ship would repeatedly switch maps.");
                    foreach (var (dx, dy) in Deltas)
                        Require(!ToranFlightScenery.TryOverlap(next.Area, next.X + dx, next.Y + dy, out var reverse) ||
                            reverse.Area != area, "Moving one tile could bounce straight back to the previous chart.");
                }
        }
        Console.WriteLine($"HD overlaps: {switches} same-tile changes checked for position, idle stability and turnarounds.");
    }

    private static void FlyFromShipyard()
    {
        var shipyard = ToranAirshipBerths.Shipyard;
        var seen = new bool[11, 130, 103];
        var queue = new Queue<(int Area, int X, int Y)>();
        queue.Enqueue((shipyard.Area, shipyard.X, shipyard.Y));
        seen[shipyard.Area, shipyard.X, shipyard.Y] = true;
        int visited = 0;
        while (queue.TryDequeue(out var tile))
        {
            visited++;
            for (int dir = 0; dir < 4; dir++)
            {
                int area = tile.Area, x = tile.X + Deltas[dir].X, y = tile.Y + Deltas[dir].Y;
                if (ToranFlightRoutes.TryCross(area, tile.X, tile.Y, dir, out var destination))
                    (area, x, y) = destination;
                if (x is < 0 or > 129 || y is < 0 or > 102 || seen[area, x, y]) continue;
                seen[area, x, y] = true;
                queue.Enqueue((area, x, y));
            }
        }
        Require(visited == Origin.Count * 130 * 103, $"Flight reached only {visited} tiles from the shipyard.");
    }

    private static void VerifyTile(int area, int x, int y, HashSet<int> neighbors)
    {
        var source = Origin[area];
        for (int dir = 0; dir < Deltas.Length; dir++)
        {
            int nx = x + Deltas[dir].X, ny = y + Deltas[dir].Y;
            int wx = source.X + nx, wy = source.Y + ny;
            bool within = nx is >= 0 and <= 129 && ny is >= 0 and <= 102;
            bool covered = Origin.Values.Any(c => wx - c.X is >= 0 and <= 129 && wy - c.Y is >= 0 and <= 102);
            bool crossed = ToranFlightRoutes.TryCross(area, x, y, dir, out var arrival);
            Require(crossed == (!within && covered), $"Unexpected border behavior at field {area}, {x},{y}, direction {dir}.");
            if (!crossed) continue;
            Require(!ToranFlightScenery.TryOverlap(arrival.Area, arrival.X, arrival.Y, out _),
                "An outer border would immediately load a second chart.");
            if (!ToranFlightScenery.TryOverlap(area, x, y, out _))
            {
                var (dx, dy) = Deltas[dir];
                Require(!ToranFlightRoutes.TryCross(arrival.Area, arrival.X, arrival.Y, dir, out _) &&
                    !ToranFlightScenery.TryOverlap(arrival.Area, arrival.X + dx, arrival.Y + dy, out _),
                    $"Continuing from {area} at {x},{y} heading {dir} would load two maps in consecutive steps.");
            }
            var target = Origin[arrival.Area];
            Require(arrival.Area != area && arrival.X <= 129 && arrival.Y <= 102
                && target.X + arrival.X == wx && target.Y + arrival.Y == wy, "Air passage skipped or rotated a tile.");
            neighbors.Add(arrival.Area);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
