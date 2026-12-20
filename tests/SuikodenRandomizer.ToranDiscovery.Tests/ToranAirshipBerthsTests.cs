using System;
using System.Collections.Generic;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipBerthsTests
{
    internal static void Run()
    {
        ToranAirshipRecoveryTests.Run();
        // The same landmark has different field coordinates on the lake chart.
        var yard = new ToranLandingSite(ToranAirshipBerths.Shipyard, "Teien shipyard", 37, 100);
        if (!ToranAirshipBerths.Projected(9).Contains(yard) || ToranAirshipBerths.IsBerth(new(9, 37, 100)))
            throw new InvalidOperationException("The Teien landmark lost its native parking chart.");

        for (int area = 0; area <= 11; area++)
        {
            var points = new HashSet<(int, int)>();
            foreach (var site in ToranAirshipBerths.Projected(area))
            {
                if (!points.Add((site.X, site.Y)) || !ToranAirshipBerths.IsBerth(site.Berth))
                    throw new InvalidOperationException($"Duplicate or unknown landmark on chart {area}.");
                if (!ToranFlightRoutes.TryProject(site.Berth.Area, site.Berth.X, site.Berth.Y, area, out int x, out int y)
                    || (x, y) != (site.X, site.Y))
                    throw new InvalidOperationException($"Landmark {site.Name} projects to the wrong chart tile.");
            }
            if ((points.Count > 0) != (area != 8))
                throw new InvalidOperationException($"Unexpected landmark coverage for area {area}.");
        }
        if (!ToranAirshipBerths.Projected(11).SequenceEqual(ToranAirshipBerths.Projected(0)) ||
            !ToranAirshipBerths.Projected(-1).IsEmpty || !ToranAirshipBerths.Projected(12).IsEmpty)
            throw new InvalidOperationException("Landmarks selected a different capital chart or an unknown chart.");

        var pirate = new ToranAirshipBerth(9, 27, 54);
        var islandMoorings = new (ToranAirshipBerth Berth, int Area, int BoatX, int BoatY, int HullX, int HullY)[]
        {
            (pirate, 9, 25, 56, 27, 54), // West shore of Pirate's Fortress.
            // Shasarazade on the capital and Kirov charts.
            (new(0, 7, 82), 9, 103, 19, 93, 20),
            (new(11, 7, 82), 9, 103, 19, 93, 20),
            (new(6, 115, 94), 9, 103, 19, 92, 18),
            // The Hermitage on the Warriors' Village chart and its original named berth.
            (new(4, 108, 77), 10, 47, 84, 43, 80),
            (new(10, 48, 77), 10, 47, 84, 48, 77)
        };
        foreach (var (berth, area, boatX, boatY, hullX, hullY) in islandMoorings)
            if (!ToranIslandMoorings.TryBoard(berth, area, boatX, boatY, out int x, out int y) || (x, y) != (hullX, hullY))
                throw new InvalidOperationException($"Boarding at {area},{boatX},{boatY} lost the hull parked at {berth}.");

        var invalidBoatPositions = new[]
        {
            (9, 103, 19), (10, 47, 84), (9, 114, 74), // Shasarazade, Hermitage and Kaku departures.
            (9, 105, 74), (9, 27, 54), (3, 31, 58),  // Open lake, dry hull tile, wrong chart.
            (-1, 31, 58), (9, -1, 58), (9, 31, 103)
        };
        foreach (var (area, x, y) in invalidBoatPositions)
            if (ToranIslandMoorings.TryBoard(pirate, area, x, y, out _, out _))
                throw new InvalidOperationException($"The Pirate's Fortress airship could be boarded from {area},{x},{y}.");
        foreach (var berth in new ToranAirshipBerth[] { ToranAirshipBerths.Shipyard, new(3, 96, 6),
            new(8, 27, 54), new(9, 130, 54), new(9, 27, 103) })
            if (ToranIslandMoorings.TryBoard(berth, 9, 31, 58, out _, out _))
                throw new InvalidOperationException($"The Pirate's Fortress boat exit claimed an unrelated berth at {berth}.");
    }
}
