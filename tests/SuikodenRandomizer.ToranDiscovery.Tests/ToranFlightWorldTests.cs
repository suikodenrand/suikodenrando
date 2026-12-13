using System;
using System.Collections.Generic;
using SuikodenRandomizer.AvatarPlugin;
using static SuikodenRandomizer.AvatarPlugin.ToranFlightWorld;

internal static class ToranFlightWorldTests
{
    internal static void Run(Dictionary<int, (int X, int Y)> origins, (int X, int Y)[] directions)
    {
        CheckMotion(directions);
        var coverage = new byte[Width, Height];
        int sites = 0;
        foreach (var (area, origin) in origins)
        {
            for (int y = 0; y < 103; y++)
                for (int x = 0; x < 130; x++)
                {
                    if (!TryWorld(area, x, y, out int wx, out int wy) ||
                        (wx, wy) != (origin.X + x + 165, origin.Y + y + 96))
                        throw new InvalidOperationException($"Wrong world position at {area}:{x},{y}.");
                    coverage[wx, wy]++;
                }

            foreach (var site in ToranAirshipBerths.Projected(area))
            {
                if (site.Berth.Area != area) continue;
                CheckSite(site.Berth, site.Name);
                sites++;
            }
        }
        CheckSite(ToranAirshipBerths.Gregminster, "Starting ship");
        if (sites != 43 || !TryWorld(11, 58, 41, out int sx, out int sy) || (sx, sy) != (309, 75)
            || !TryLanding(sx, sy, out var start) || start != ToranAirshipBerths.Gregminster
            || TryWorld(8, 0, 0, out _, out _) || TryWorld(2, -1, 10, out _, out _)
            || TryWorld(0, 130, 50, out _, out _) || TryWorld(5, 0, 103, out _, out _))
            throw new InvalidOperationException("Missing historical clearing, wrong capital spawn or invalid field projection.");

        int mapped = 0, overlaps = 0, clearings = 0;
        var canReach = new HashSet<byte>();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                foreach (var direction in directions)
                {
                    int nx = Wrap(x + direction.X, Width), ny = Wrap(y + direction.Y, Height);
                    if ((uint)nx >= Width || (uint)ny >= Height || Delta(x, y, nx, ny) != direction ||
                        Delta(nx, ny, x, y) != (-direction.X, -direction.Y))
                        throw new InvalidOperationException($"Discontinuous flight or reversal at world tile {x},{y}.");
                }
                bool native = TryRegion(x, y, out var region);
                bool open = TryLanding(x, y, out var spot);
                if (native != (coverage[x, y] > 0) || (!native && open))
                    throw new InvalidOperationException($"Wrong ocean/land coverage at {x},{y}.");
                if (!native) continue;
                mapped++;
                if (coverage[x, y] > 1) overlaps++;
                CheckCoordinates(region, x, y);
                if (!TryRegion(x - Width, y + Height, out var wrapped) || wrapped != region ||
                    TryLanding(x + 2 * Width, y - 3 * Height, out var repeat) != open || repeat != spot)
                    throw new InvalidOperationException($"Terrain changed after a circuit at {x},{y}.");
                if (!open) continue;
                CheckCoordinates(spot, x, y);
                if (!ToranLandingTerrain.IsOpenSurfaceAt(region.Area, region.X, region.Y) ||
                    !ToranLandingTerrain.IsOpenAt(spot.Area, spot.X, spot.Y))
                    throw new InvalidOperationException($"Unsafe landing at {x},{y} in field {spot.Area}.");
                canReach.Add(spot.Area);
                clearings++;
            }
        if (mapped != 87639 || overlaps != 37379 || clearings < 30000 || canReach.Count != origins.Count)
            throw new InvalidOperationException($"Incomplete atlas: {mapped} native tiles, {overlaps} overlaps, {clearings} clearings, {canReach.Count} reachable regions.");

        // These 18 native entrance tiles are marked walkable on other charts.
        foreach (var (x, y) in new (int, int)[]
        {
            (104, -36), (-3, 129), (-3, 130), (-2, 129), (4, 70), (5, 70),
            (-37, 124), (-36, 124), (40, -28), (41, -28), (99, 101), (99, 102),
            (100, 101), (100, 102), (102, 17), (8, 184), (8, 185), (9, 184)
        })
            if (TryLanding(x + 165, y + 96, out _))
                throw new InvalidOperationException($"A town entrance accepted a landing through another chart at {x},{y}.");

        if (Wrap(-Width, Width) != 0 || Wrap(Height * 3 + 2, Height) != 2 ||
            Delta(0, 0, 206, 164) != (-204, -163) || Delta(0, 0, 205, 163) != (205, 163) ||
            Delta(205, 163, 0, 0) != (-205, -163))
            throw new InvalidOperationException("Long-range world marker took the wrong path across a seam.");
        Console.WriteLine($"Wrapped world: {Width}x{Height} tiles in eight directions, {sites} named sites, {overlaps} overlaps and {clearings} landings passed.");
    }

    private static void CheckMotion((int X, int Y)[] directions)
    {
        // Sample the real camera interpolation on both sides of each seam.
        // Its unwrapped coordinates may briefly be negative or equal to the
        // map size, but the ship must always take the short path.
        foreach (bool fast in new[] { false, true })
            for (int heading = 0; heading < directions.Length; heading++)
            {
                var (dx, dy) = directions[heading];
                int x = dx > 0 ? Width - 1 : 0, y = dy > 0 ? Height - 1 : 0;
                var ship = new ToranWorldMotion(x - Width, y + Height, 255);
                if ((ship.X, ship.Y, ship.Heading) != (x, y, 2))
                    throw new InvalidOperationException("Invalid saved heading or noncanonical starting tile.");
                double duration = Math.Sqrt(dx * dx + dy * dy) / (fast ? 18 : 12);
                ship.Advance(heading, 1, fast);
                ship.Advance((heading + 1) % 8, 1 + duration / 2, fast);
                int endX = Wrap(x + dx, Width), endY = Wrap(y + dy, Height);
                if ((ship.X, ship.Y, ship.Heading) != (endX, endY, heading))
                    throw new InvalidOperationException("A changed stick direction interrupted a half-finished step.");
                for (int i = 0; i <= 16; i++)
                {
                    double now = 1 + duration * (i / 16.0);
                    var (cx, cy) = ship.Position(now);
                    if (ship.Moving(now) != (i < 16) ||
                        Math.Abs(cx - (endX - dx * (1 - i / 16.0))) > 0.0001 ||
                        Math.Abs(cy - (endY - dy * (1 - i / 16.0))) > 0.0001)
                        throw new InvalidOperationException($"Heading {heading} snapped on a wrap at frame {i}.");
                }
                ship.Advance(-1, 1 + duration, fast);
                if (ship.Moving(2) || ship.Position(62) != (endX, endY))
                    throw new InvalidOperationException("A stationary world position drifted after input release.");
            }

        var held = new ToranWorldMotion(0, 0, 1);
        held.Advance(1, 10, false);
        held.Advance(1, 10.1, false);
        if (Math.Abs(held.Position(10.1).X - 1.2) > .0001)
            throw new InvalidOperationException("Small field-tick delays introduced a stop between steps.");
        held.Advance(1, 90, false);
        if (held.Position(90) != (2, 0) || held.Position(91) != (3, 0))
            throw new InvalidOperationException("Resuming after a long pause skipped movement.");
    }

    private static void CheckCoordinates(ToranAirshipBerth tile, int x, int y)
    {
        if (!TryWorld(tile.Area, tile.X, tile.Y, out int wx, out int wy) || (wx, wy) != (x, y))
            throw new InvalidOperationException($"Landing or scenery shifted off {x},{y} to {tile}.");
    }

    private static void CheckSite(ToranAirshipBerth site, string name)
    {
        if (!TryWorld(site.Area, site.X, site.Y, out int x, out int y) ||
            !TryRegion(x, y, out var region) || region != site)
            throw new InvalidOperationException($"The regional approach to {name} is missing.");
        if (ToranLandingTerrain.IsOpenAt(site.Area, site.X, site.Y))
        {
            if (!TryLanding(x, y, out var exact) || exact != site)
                throw new InvalidOperationException($"The native parking tile for {name} moved.");
            return;
        }
        // Old saves predate the HD tree, slope and building exclusions.
        if (TryLanding(x, y, out _)) throw new InvalidOperationException($"Landing inside the scenery at {name}.");
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                if (TryLanding(x + dx, y + dy, out var approach) && approach.Area == site.Area) return;
        throw new InvalidOperationException($"No safe landing close to {name} in field {site.Area}.");
    }
}
