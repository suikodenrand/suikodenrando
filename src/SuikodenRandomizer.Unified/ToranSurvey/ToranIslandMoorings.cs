namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranIslandMoorings
{
    // Each row starts at Left and uses one bit per field tile.
    private readonly record struct TileMask(int Area, int Left, int Top, uint[] Rows)
    {
        internal bool Contains(int area, int x, int y)
        {
            int column = x - Left;
            int row = y - Top;
            return area == Area && (uint)column < 32 && (uint)row < Rows.Length &&
                (Rows[row] & (1u << column)) != 0;
        }
    }

    private readonly record struct Mooring(TileMask Water, TileMask[] Land);

    // Check each shore on the chart that owns it. Overlapping charts share
    // world coordinates but can differ in their walkable land and coastline.
    internal static bool TryBoard(ToranAirshipBerth parked, int sailingArea, int boatX, int boatY,
        out int hullX, out int hullY)
    {
        hullX = hullY = 0;
        foreach (var mooring in Moorings)
        {
            if (!mooring.Water.Contains(sailingArea, boatX, boatY)) continue;
            foreach (var land in mooring.Land)
            {
                if (!land.Contains(parked.Area, parked.X, parked.Y)) continue;
                if (!ToranLandingTerrain.IsOpenAt(parked.Area, parked.X, parked.Y) && !ToranAirshipBerths.IsBerth(parked))
                    return false;
                return ToranFlightRoutes.TryProject(parked.Area, parked.X, parked.Y, sailingArea, out hullX, out hullY);
            }
        }
        return false;
    }
}
