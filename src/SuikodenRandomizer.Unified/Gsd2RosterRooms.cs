extern alias GSD2;

using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2RosterRooms
{
    private static readonly HashSet<(int Area, int Town, int Room)> SaveRooms = new();

    internal static void NoteSave(GSD2.MACHICON? map)
    {
        if (map != null) SaveRooms.Add((map.ano, map.vno, map.mno));
    }

    // MACHIDAT names come from the shipped assets. Room numbers are original
    // MAPEVDAT.mapno values. 87 inn events select shop service 15 in 30 rooms.
    // In 14 more rooms a type-128 initialization script opens with 1F 00 0D 2C
    // or 1F 01 0D 2D, loading the original save-point overlay.
    internal static bool Allows(GSD2.MACHICON map)
    {
        string? asset = map.mdat?.name;
        if (asset is "wa" or "wb" or "wc" or "wd" or "we" or "wg" or "wh" or "wi" or "wj" or "wk") return true;
        return (map.mno, asset) switch
        {
            (0, "vb04" or "vb06" or "vc21" or "vc22" or "vd17" or "vd19" or "ve10" or "vf03" or "vg08" or
                "vh11" or "vk08" or "vk31" or "vd06" or "ve06" or "vi15" or "vj07") => true,
            (1, "va03" or "vb03" or "vb05" or "vb18" or "vc04" or "vc06" or "vd01" or "ve02" or "vf05" or
                "vg06" or "vg07" or "vg13" or "vh02" or "vh03" or "vi01" or "vi12" or "vj17" or "vf07" or "vi08" or "vj05" or "vk07") => true,
            (2, "vb14" or "vg15") => true,
            (4, "vb08" or "vb17" or "vh04") => true,
            (6, "vc12" or "vc13") => true,
            _ => SaveRooms.Contains((map.ano, map.vno, map.mno))
        };
    }
}

[HarmonyPatch]
internal static class Gsd2StoryPartySavePoint
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(GSD2.EventOverlayClass.ysave), "Entry");
        yield return AccessTools.Method(typeof(GSD2.yado), nameof(GSD2.yado.SYKirokusruOpen));
    }
    [HarmonyPrefix] private static void Prefix() => Gsd2RosterRooms.NoteSave(GSD2.OldSrcBase.sys_work?.mcon);
}
