extern alias GSD1;

using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryAirship
{
    private static bool LocalBerth(GSD1.Fmain_c field, ToranAirshipBerth berth, int area, out int x, out int y)
    {
        if (!ToranFlightRoutes.TryProject(berth.Area, berth.X, berth.Y, area, out x, out y)) return false;
        // Previously saved named clearings keep their original boarding tile.
        // Other charts show the hull only where their artwork also has open land.
        return area == berth.Area || (area is 0 or 11 && berth.Area is 0 or 11) ||
            ToranAirshipGround.VisibleGround(field, area, x, y);
    }

    internal static bool TryBoardingTile(GSD1.Fmain_c field, ToranAirshipBerth berth, int area,
        out int berthX, out int berthY)
    {
        int x = field.map_offsetX, y = field.map_offsetY;
        // A dock can change the live transport before the serialized party mode changes.
        if (field.field_apx == 1)
            return ToranIslandMoorings.TryBoard(berth, area, x, y, out berthX, out berthY);
        berthX = berthY = 0;
        if (field.field_apx != 0) return false;
        if (LocalBerth(field, berth, area, out berthX, out berthY))
            return Math.Abs(x - berthX) <= 1 && Math.Abs(y - berthY) <= 1;
        return ToranAirshipGround.TryRoadBoarding(ToranCampaign.Current, field, berth, area, out berthX, out berthY);
    }
}
