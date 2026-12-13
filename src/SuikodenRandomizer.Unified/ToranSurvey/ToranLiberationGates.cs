extern alias GSD1;

using HarmonyLib;
using StarsOfDestiny.Liberation;
using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

// InCheck is a plot condition shared by unrelated MAPINFO records. Match the actual
// regional entrance footprint, including the lake and river chart variants.
internal static class ToranLiberationEntrances
{
    private static IntPtr _table;
    private static int _area = -1;
    private static readonly Dictionary<(int, int), (int Village, int Map)> Sites = new();

    internal static string? Denied(GSD1.Fmain_c field, Session story, int area, int x, int y)
        => Site(field, area, x, y) is { } site ? ToranLiberationRoutes.Denied(story, area, site.Village, site.Map) : null;

    internal static (int Village, int Map)? Site(GSD1.Fmain_c field, int area, int x, int y)
    {
        if (area is 0 or 11 || field.f_work?.map_info is not { } entries) return null;
        if (_area != area || _table != entries.Pointer)
        {
            Sites.Clear();
            // Higher entries on these charts are story-only variants and HQ layouts.
            for (int i = 0; i < Math.Min(entries.Count, 16); i++)
            {
                if (entries[i] is not { } info) break;
                int left = info.villageZX - 5, top = info.villageZY - 1;
                if (left < 0 || top < 0) continue;
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        Sites.TryAdd((left + dx, top + dy), (i, info.mapEMapNo));
            }
            _table = entries.Pointer;
            _area = area;
        }
        return Sites.TryGetValue((x, y), out var site) ? site : null;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.field_atari_chk2))]
internal static class ToranDiscoveryLiberationFoot
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GSD1.Fmain_c __instance, int __0, ref int __result)
    {
        if ((uint)__0 > 7 || ToranCampaign.Current is not { Liberation: { } story } run ||
            ToranDiscoveryFlightTickPatch.Scanning?.Pointer != __instance.Pointer || ToranDiscoveryAirship.IsFlying(run) ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party) return true;
        int x = __instance.map_offsetX + GSD1.Fmain_c.xhos8[__0];
        int y = __instance.map_offsetY + GSD1.Fmain_c.yhos8[__0];
        if (ToranLiberationEntrances.Denied(__instance, story, party.area_no, x, y) is not { } reason) return true;
        run.Notify(reason);
        __result = 0;
        return false;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.VillageEnterCheck))]
internal static class ToranDiscoveryLiberationEntrance
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(ref bool __result)
    {
        // VillageEnterCheck is static. The enclosing fieldMain scan supplies its field.
        if (!__result || ToranCampaign.Current is not { Liberation: { } story } run ||
            ToranDiscoveryFlightTickPatch.Scanning is not { } field ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party || ToranDiscoveryAirship.IsFlying(run)) return;
        if (ToranLiberationEntrances.Denied(field, story, party.area_no, field.map_offsetX, field.map_offsetY) is not { } reason) return;
        __result = false;
        run.Notify(reason);
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.cell_chk))]
internal static class ToranDiscoveryLiberationRapids
{
    // Seven Seals opens these water tiles unconditionally. Keep its native forced
    // turn-back suppressed, then reject the move until the engine has been fitted.
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(GSD1.Fmain_c __instance, int __0, ref bool __result)
    {
        if (!__result || (uint)__0 > 7 || __instance.field_apx != 1 ||
            ToranCampaign.Current is not { Liberation: { } story } run || ToranDiscoveryAirship.IsFlying(run) ||
            GSD1.OldSrcBase.game_work?.party_data is not { area_no: 9 or 10 } party) return;
        int x = __instance.map_offsetX + GSD1.Fmain_c.xhos8[__0];
        int y = __instance.map_offsetY + GSD1.Fmain_c.yhos8[__0];
        if ((uint)x > 129 || (uint)y > 102 || __instance.f_work?.field_index is not { } tiles) return;
        int index = (y + 9) * 160 + x + 15;
        if (index >= tiles.Count || !ToranDiscoveryRapids.IsRapid(party.area_no, tiles[index]) ||
            ToranLiberationRoutes.Locked(story, "rapids") is not { } reason) return;
        __result = false;
        run.Notify(reason);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMap))]
internal static class ToranDiscoveryLiberationTransfer
{
    // The cursor points past 03. Check before the native decoder (or the HQ redirect)
    // can change the party, area, or room. Unknown and truncated forms stay native.
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GSD1.Event_c __instance, ref int __result)
    {
        if (ToranCampaign.Current is not { Liberation: { } story } run ||
            GSD1.OldSrcBase.global_work?.village_c?.fm_party_data is not { } party ||
            __instance.eventComTMP is not { } code) return true;
        int i = __instance.eventComTMPindex;
        if ((uint)i >= (uint)code.Count) return true;
        int available = code.Count - i;
        string? reason = code[i] switch
        {
            0xfa when available >= 6 => ToranLiberationRoutes.Denied(story, code[i + 1], code[i + 2], code[i + 3]),
            0xfb when available >= 4 => ToranLiberationRoutes.FieldDenied(story, code[i + 1]),
            0xfc when available >= 5 => ToranLiberationRoutes.Denied(story, party.area_no, code[i + 1], code[i + 2]),
            0xfd when available >= 5 => ToranLiberationRoutes.Locked(story, "ferry"),
            < 0xfa when available >= 3 => ToranLiberationRoutes.Denied(story, party.area_no, party.vil_no, code[i]),
            _ => null
        };
        if (reason is null) return true;
        __instance.eventComTMP = new(new byte[] { 253 });
        __instance.eventComTMPindex = 0;
        __result = 0;
        run.NotifyAtPassage(reason);
        return false;
    }
}
