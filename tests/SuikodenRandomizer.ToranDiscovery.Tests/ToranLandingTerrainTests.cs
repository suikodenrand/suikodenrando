using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranLandingTerrainTests
{
    // Native chart coordinates use villageZX-5 / villageZY-1. The landing
    // mask is conservative: buildings, trigger tiles and HD canopy are excluded.
    private static bool Connected(int area, (int X, int Y) start, (int X, int Y) to)
    {
        IEnumerable<(int X, int Y)> Approach((int X, int Y) p) =>
            from x in Enumerable.Range(p.X - 1, 4)
            from y in Enumerable.Range(p.Y - 1, 4)
            where ToranLandingTerrain.IsOpenAt(area, x, y)
            select (x, y);
        var seen = Approach(start).ToHashSet();
        var targets = Approach(to).ToHashSet();
        var pending = new Queue<(int X, int Y)>(seen);
        while (pending.TryDequeue(out var point))
        {
            if (targets.Contains(point)) return true;
            foreach (var next in new[] { (point.X + 1, point.Y), (point.X - 1, point.Y),
                (point.X, point.Y + 1), (point.X, point.Y - 1) })
                if (ToranLandingTerrain.IsOpenAt(area, next.Item1, next.Item2) && seen.Add(next))
                    pending.Enqueue(next);
        }
        return false;
    }

    private static void VerifyWideRoutes()
    {
        // Kaku and the west Forest entrance connect to Kouan and Garan.
        // East Forest native FB exit reaches the west Dwarf Trail entrance.
        // Garan native FB exit reaches Northern Checkpoint; after the license
        // we can also approach Pannu and return to Kaku through these corridors.
        foreach (var (area, from, to) in new[]
        {
            (1, (81, 84), (59, 59)), (1, (81, 84), (65, 32)),
            (1, (19, 62), (65, 32)), (1, (81, 84), (16, 61)),
            (2, (54, 37), (97, 49)), (2, (54, 37), (63, 57)),
            (2, (54, 37), (86, 78)), (3, (124, 53), (73, 21)),
            (3, (124, 53), (106, 47))
        })
            if (!Connected(area, from, to) || !Connected(area, to, from))
                throw new InvalidOperationException($"No bidirectional ground route: {area} {from} {to}");
        // Before Pass, after Pass, after Boat: only the intended corridors
        // and prerequisites open, not docks or remote airship zones.
        foreach (var (area, village, map) in new[] { (1, 2, 20), (1, 5, 4), (2, 0, 7), (3, 5, 0), (3, 6, 0), (1, 1, 0) })
        {
            string? gate = SealJourney.Required(area, village, map, wide: true);
            if (SealJourney.Blocked(gate, false, false, false) != SealJourney.Pass ||
                SealJourney.Blocked(gate, true, false, false) != null)
                throw new InvalidOperationException("Foot corridor requires the license it contains.");
        }
        foreach (var (area, village) in new[] { (1, 4), (2, 5), (3, 1) })
            if (SealJourney.Blocked(SealJourney.Required(area, village, wide: true), true, false, false) != SealJourney.Boat ||
                SealJourney.Blocked(SealJourney.Required(area, village, wide: true), true, true, false) != null)
                throw new InvalidOperationException("Core route is not accessible after the license.");
        Console.WriteLine("Progressive v2: nine bidirectional ground-path fixtures and staged key gate checks passed.");
    }

    internal static void Run()
    {
        VerifyWideRoutes();
        // These four Great Forest positions all use the same native grass tile.
        // The HD artwork puts trees or the Elf Village over the last three.
        if (!ToranLandingTerrain.IsOpenGround(2, 238) || !ToranLandingTerrain.IsOpenAt(2, 54, 48) ||
            ToranLandingTerrain.IsOpenSurfaceAt(2, 72, 22) || ToranLandingTerrain.IsOpenSurfaceAt(2, 122, 26) ||
            ToranLandingTerrain.IsOpenSurfaceAt(2, 65, 61))
            throw new InvalidOperationException("Great Forest landing must distinguish bare grass, canopy, trees and buildings.");

        // Gregminster's foot collision admits two tiles below the usual walkable threshold.
        foreach (int area in new[] { 0, 11 })
        {
            foreach (var (tile, x, y) in new[] { (76, 18, 28), (161, 60, 51) })
            {
                if (!ToranLandingTerrain.IsOpenGround(area, tile) || !ToranLandingTerrain.IsOpenAt(area, x, y))
                    throw new InvalidOperationException($"Gregminster chart {area} rejected walkable tile {tile} at {x},{y}.");
            }
        }
    }
}
