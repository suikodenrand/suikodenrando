extern alias GSD1;

using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipGround
{
    private static readonly (int X, int Y)[] FootDirections = { (0, 1), (1, 0), (-1, 0), (0, -1) };
    private static readonly HashSet<(int X, int Y)> Entrances = new();
    private static IntPtr _field, _entrances;
    private static int _area = -1;

    private static int Tile(GSD1.Fmain_c field, int x, int y)
    {
        if ((uint)x > ToranFlightRoutes.MaxX || (uint)y > ToranFlightRoutes.MaxY ||
            field.f_work?.field_index is not { } tiles) return -1;
        int index = (y + 9) * 160 + x + 15;
        return index < tiles.Count ? tiles[index] : -1;
    }

    // Native fieldMain tests a two-by-two footprint around each settlement,
    // including story-conditional entrances and boat departures.
    private static bool AtEntrance(GSD1.Fmain_c field, int area, int x, int y)
    {
        var entries = field.f_work.map_info;
        if (entries is null) return true;
        if (field.Pointer != _field || entries.Pointer != _entrances || area != _area)
        {
            Entrances.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry is null) break;
                int zx = entry.villageZX, zy = entry.villageZY;
                if (zx == 0 && zy == 0) continue;
                Entrances.Add((zx - 5, zy - 1));
                Entrances.Add((zx - 4, zy - 1));
                Entrances.Add((zx - 5, zy));
                Entrances.Add((zx - 4, zy));
            }
            _field = field.Pointer;
            _entrances = entries.Pointer;
            _area = area;
        }
        return Entrances.Contains((x, y));
    }

    internal static bool VisibleGround(GSD1.Fmain_c field, int area, int x, int y)
    {
        return ToranLandingTerrain.IsOpenSurfaceAt(area, x, y) &&
            ToranLandingTerrain.IsOpenSurface(area, Tile(field, x, y)) && !AtEntrance(field, area, x, y);
    }

    private static bool OpenHere(GSD1.Fmain_c field, int area, int x, int y)
    {
        if (!ToranLandingTerrain.IsOpenAt(area, x, y) || AtEntrance(field, area, x, y)) return false;
        int tile = Tile(field, x, y);
        return ToranLandingTerrain.IsOpenGround(area, tile) && field.f_work.fdata is { } data &&
            (tile >= data.atari || (area is 0 or 11 && tile is 76 or 161));
    }

    // A road may own a different chart than the shore we landed on. Only
    // board from the party's actual, validated tile. Never center the camera
    // on an obscured (or out-of-bounds) projected hull.
    internal static bool TryRoadBoarding(ToranCampaign? run, GSD1.Fmain_c field, ToranAirshipBerth parked, int area,
        out int x, out int y)
    {
        x = y = 0;
        if (!ToranIslandMoorings.TryRoadApproach(parked, area, out int cx, out int cy, out int mask) ||
            field.field_apx != 0 || field.f_work is not { isLoaded: true } ||
            run is not { Liberation: null, Runtime.IsActive: true } || run.ParkedAirship != parked ||
            !ToranOpenParty.Enabled(run) || ToranDiscoveryAirship.IsFlying(run) ||
            GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 1, party_ido_syudan: 0 } party ||
            party.area_no != area)
            return false;
        int px = field.map_offsetX, py = field.map_offsetY;
        int dx = px - cx + 1, dy = py - cy + 1;
        if ((uint)dx > 2 || (uint)dy > 2 || (mask & (1 << (dy * 3 + dx))) == 0 || !OpenHere(field, area, px, py))
            return false;
        x = px;
        y = py;
        return true;
    }

    internal static bool TryTarget(GSD1.Fmain_c field, int area, int x, int y, out ToranAirshipBerth berth)
    {
        berth = default;
        if (!VisibleGround(field, area, x, y)) return false;
        bool local = OpenHere(field, area, x, y);
        if (local && (area is not (9 or 10) || ToranAirshipBerths.Nearby(area, x, y, 0).HasValue))
        {
            berth = new((byte)area, (ushort)x, (ushort)y);
            return true;
        }
        // An overview may show open shore where only the neighboring field has
        // walking collision and village entrances. Project the same world tile.
        if (TryOtherChart(area, x, y, 0, 7, out berth)) return true;
        if (local)
        {
            berth = new((byte)area, (ushort)x, (ushort)y);
            return true;
        }
        return TryOtherChart(area, x, y, 9, 10, out berth);
    }

    private static bool TryOtherChart(int area, int x, int y, byte first, byte last, out ToranAirshipBerth berth)
    {
        berth = default;
        int bestMargin = -1;
        for (byte chart = first; chart <= last; chart++)
        {
            if (chart == area || (chart == 0 && area == 11) ||
                !ToranFlightRoutes.TryProject(area, x, y, chart, out int lx, out int ly) ||
                !ToranLandingTerrain.IsOpenAt(chart, lx, ly)) continue;
            int margin = Math.Min(Math.Min(lx, ToranFlightRoutes.MaxX - lx), Math.Min(ly, ToranFlightRoutes.MaxY - ly));
            if (margin <= bestMargin) continue;
            bestMargin = margin;
            berth = new(chart, (ushort)lx, (ushort)ly);
        }
        return bestMargin >= 0;
    }

    internal static bool TryFoot(GSD1.Fmain_c field, ToranAirshipBerth berth, out (ushort X, ushort Y) foot)
    {
        foot = (berth.X, berth.Y);
        if (GSD1.OldSrcBase.game_work.party_data.area_no != berth.Area ||
            !OpenHere(field, berth.Area, berth.X, berth.Y)) return false;
        foreach (var (dx, dy) in FootDirections)
        {
            int x = berth.X + dx, y = berth.Y + dy;
            if (!OpenHere(field, berth.Area, x, y)) continue;
            foot = ((ushort)x, (ushort)y);
            break;
        }
        // A one-tile island or narrow shore can still be used. The party
        // disembarks at the validated center and can immediately reboard.
        return true;
    }
}
