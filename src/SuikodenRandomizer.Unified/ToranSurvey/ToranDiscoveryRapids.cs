extern alias GSD1;

using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.cell_chk))]
internal static class ToranDiscoveryRapids
{
    // cell_chk inlines the whirlpool test and queues the forced turn-back before
    // returning. Admit just these native water tiles before either side effect.
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Fmain_c __instance, int __0, ref bool __result)
    {
        if (__instance.field_apx != 1 || (uint)__0 >= 8 || ToranCampaign.Current is null ||
            GSD1.OldSrcBase.game_work?.party_data is not { area_no: 9 or 10 } party) return true;
        int x = __instance.map_offsetX + GSD1.Fmain_c.xhos8[__0];
        int y = __instance.map_offsetY + GSD1.Fmain_c.yhos8[__0];
        if (x is < 0 or > 129 || y is < 0 or > 102 || __instance.f_work?.field_index is not { } tiles) return true;
        int pos = (y + 9) * 160 + x + 15;
        if (pos >= tiles.Count || !IsRapid(party.area_no, tiles[pos])) return true;
        __result = true;
        return false;
    }

    internal static bool IsRapid(int area, int tile) => area switch
    {
        9 => tile is >= 0x12F and <= 0x136,
        10 => tile is >= 0x132 and <= 0x139,
        _ => false
    };
}
