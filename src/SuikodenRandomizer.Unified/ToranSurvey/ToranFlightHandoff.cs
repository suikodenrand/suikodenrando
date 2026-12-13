extern alias GSD1;

using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightHandoff
{
    internal enum Kind { Border, Overlap, Landing, WorldLanding }

    internal static bool TrySwitch(GSD1.Fmain_c field, GSD1.FIELD_DATA data, byte area,
        ushort x, ushort y, byte heading, Kind kind)
    {
        var tiles = data.map_data?.index;
        var entrances = GSD1.VillageManager.GetAreaInfo(area);
        var work = field.f_work;
        var previous = work.bg_manager;
        if (tiles is null || previous is null || previous != GSD1.FieldBGManager.m_instance || work.spd == 0 || work.Fsrn?.bg is not { } front ||
            work.FsrnB?.bg is not { } back || entrances is not { Count: > 0 } || entrances[0] is not { } village)
            return false;

        var party = GSD1.OldSrcBase.game_work.party_data;
        int sourceArea = party.area_no;
        // Only an outer border consumes a step. An overlap swaps scenery at
        // the same world pixel and leaves the next step to native padReaction.
        bool step = kind == Kind.Border;
        bool fromWorld = kind == Kind.WorldLanding;
        var (dx, dy) = step ? ToranFlightRoutes.Delta(heading) : (0, 0);
        if (sourceArea == area || heading > 7 || x > ToranFlightRoutes.MaxX || y > ToranFlightRoutes.MaxY ||
            work.move_counter != 0 || work.mpad_flag == 0) return false;
        if (fromWorld)
        {
            if (!ToranFlightWorld.TryWorld(area, x, y, out int wx, out int wy) ||
                !ToranFlightWorld.TryLanding(wx, wy, out var site) || site != new ToranAirshipBerth(area, x, y)) return false;
        }
        else if (!ToranFlightRoutes.TryProjectWorld(sourceArea, field.map_offsetX, field.map_offsetY, area, out int px, out int py) ||
                 px + dx != x || py + dy != y) return false;
        int shiftX = (x - dx - field.map_offsetX) * 16;
        int shiftY = (y - dy - field.map_offsetY) * 16;
        short nextFrontX = checked((short)(fromWorld ? x * 16 : front.scrollx + shiftX));
        short nextFrontY = checked((short)(fromWorld ? y * 16 : front.scrolly + shiftY));
        short nextBackX = checked((short)(fromWorld ? x * 16 : back.scrollx + shiftX));
        short nextBackY = checked((short)(fromWorld ? y * 16 : back.scrolly + shiftY));

        // Take activates the new manager and publishes the global instance.
        // Save the whole source chart before activation, including both scroll
        // planes and the input latch for a stationary landing or a border step.
        var terrain = (work.fdata, work.field_index, work.map_info);
        var location = (party.area_no, party.vil_no, party.map_no, party.x, party.y, party.party_ido_syudan);
        var camera = (front.scrollx, front.scrolly, back.scrollx, back.scrolly);
        var position = (field.map_offsetX, field.map_offsetY);
        var movement = (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag);
        var restoreAlignment = ToranFlightAlignment.CaptureRollback();
        var background = ToranFlightBackground.Take(area);
        if (background is null) return false;
        try
        {
            work.bg_manager = background;
            work.fdata = data;
            work.field_index = tiles;
            work.map_info = entrances;
            party.area_no = area;
            party.vil_no = 0;
            party.map_no = village.mapEMapNo;
            party.x = village.mapFZX;
            party.y = village.mapFZY;
            party.party_ido_syudan = 0;
            front.scrollx = nextFrontX;
            front.scrolly = nextFrontY;
            back.scrollx = nextBackX;
            back.scrolly = nextBackY;
            field.map_offsetX = x;
            field.map_offsetY = y;
            if (kind != Kind.Overlap)
            {
                work.move_dir = heading;
                work.move_counter = step ? checked((ushort)(16 / work.spd)) : (ushort)0;
                work.mpad_flag = step ? (byte)0 : (byte)1;
                work.moveEnd_flag = 0;
            }
            background.SetLayerActive(0, true);
            if (!fromWorld) ToranFlightAlignment.Enter(field, sourceArea, area);
            field.DispFieldBG();
            if (area == 2) field.ElfVillageHouKaiCheck();
        }
        catch
        {
            try
            {
                GSD1.FieldBGManager.m_instance = previous;
                work.bg_manager = previous;
                (work.fdata, work.field_index, work.map_info) = terrain;
                (party.area_no, party.vil_no, party.map_no, party.x, party.y, party.party_ido_syudan) = location;
                (front.scrollx, front.scrolly, back.scrollx, back.scrolly) = camera;
                (field.map_offsetX, field.map_offsetY) = position;
                (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) = movement;
                restoreAlignment();
            }
            finally { ToranFlightBackground.Retire(background); }
            throw;
        }

        // The source is still visible at its original scroll position until
        // the destination's first complete draw, including area-specific art.
        ToranFlightBackground.Retire(previous);
        return true;
    }
}
