extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class SealTravelGates
{
    internal static ToranCampaign? Current => ToranCampaign.Current is { Seals.Travel: SealTravel.Progressive } run &&
        run.Runtime.IsActive && !run.HasAirship ? run : null;

    internal static string? Reason(ToranCampaign run, string? key)
    {
        if (key == null) return null;
        string? missing = SealJourney.Blocked(key, run.HasTravelKey(SealJourney.Pass), run.HasBoat, run.HasAirship);
        return SealJourney.Refusal(missing);
    }

}

// Refuse the request before the native pier can change vehicle state. Keep
// the western forest open so the Boat License is always obtainable on foot.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoverySealPassage
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(int __0, int __1, ref byte __result)
    {
        if (__result == 0 || __1 != 0 || SealTravelGates.Current is not { } run ||
            GSD1.OldSrcBase.global_work?.village_c is not { fm_party_data: { } party, vil: { } asset }) return;
        var needed = (asset.name, (int)party.map_no, __0) switch
        {
            ("va6", 0, 0) or ("va6", 2, 0 or 1 or 2) => SealJourney.Pass,
            ("vb2", 0, 8) or ("vd2", 0, 16 or 17) or ("vd3", 0, 7) or ("vg1", 0, 43)
                or ("vs2", 0, 17) => SealJourney.Boat,
            ("vb4", 0, 21 or 22 or 23) => run.Seals.WideTravelPlacement ? SealJourney.Pass : SealJourney.Boat,
            ("vd7", 0, 1) or ("vf1", 0, 11) => SealJourney.Flight,
            _ => null
        };
        if (SealTravelGates.Reason(run, needed) is not { } reason) return;
        __result = 0;
        run.NotifyAtPassage(reason);
    }
}

// Decode the destination, including scripted transfers and overlapping village charts.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMap))]
internal static class ToranDiscoverySealTransfer
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GSD1.Event_c __instance, ref int __result)
    {
        if (SealTravelGates.Current is not { } run || GSD1.OldSrcBase.global_work?.village_c?.fm_party_data is not { } party ||
            __instance.eventComTMP is not { } code) return true;
        int i = __instance.eventComTMPindex;
        if ((uint)i >= (uint)code.Count) return true;
        int left = code.Count - i;
        bool wide = run.Seals.WideTravelPlacement;
        string asset = GSD1.OldSrcBase.global_work.village_c.vil?.name ?? "";
        string? key = code[i] switch
        {
            0xfa when left >= 6 => SealJourney.Required(code[i + 1], code[i + 2], code[i + 3], wide),
            0xfb when left >= 4 => SealJourney.FieldTransferRequired(asset, party.map_no, code[i + 1], code[i + 2], code[i + 3], wide),
            0xfc when left >= 5 => SealJourney.Required(party.area_no, code[i + 1], code[i + 2], wide),
            0xfd when left >= 5 => SealJourney.Boat,
            < 0xfa when left >= 3 => SealJourney.Required(party.area_no, party.vil_no, code[i], wide),
            _ => null
        };
        if (SealTravelGates.Reason(run, key) is not { } reason) return true;
        __instance.eventComTMP = new(new byte[] { 253 });
        __instance.eventComTMPindex = 0;
        __result = 0;
        run.NotifyAtPassage(reason);
        return false;
    }
}

// Stop before stepping on locked map triggers, so a refused transfer
// cannot strand the player on a pier or in an automatic transfer loop.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.field_atari_chk2))]
internal static class ToranDiscoverySealFoot
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GSD1.Fmain_c __instance, int __0, ref int __result)
    {
        if ((uint)__0 > 7 || SealTravelGates.Current is not { } run ||
            ToranDiscoveryFlightTickPatch.Scanning?.Pointer != __instance.Pointer ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party) return true;
        int x = __instance.map_offsetX + GSD1.Fmain_c.xhos8[__0];
        int y = __instance.map_offsetY + GSD1.Fmain_c.yhos8[__0];
        if (ToranLiberationEntrances.Site(__instance, party.area_no, x, y) is not { } site ||
            SealTravelGates.Reason(run, SealJourney.Required(party.area_no, site.Village, site.Map, run.Seals.WideTravelPlacement)) is not { } reason) return true;
        run.NotifyAtPassage(reason);
        __result = 0;
        return false;
    }
}

// A second chart can see the same landmark. Filter the actual entrance
// instead of closing the entire border, which would also block return trips.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.VillageEnterCheck))]
internal static class ToranDiscoverySealEntrance
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(ref bool __result)
    {
        if (!__result || SealTravelGates.Current is not { } run || ToranDiscoveryFlightTickPatch.Scanning is not { } field ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party || party.area_no is 0 or 11) return;
        if (ToranLiberationEntrances.Site(field, party.area_no, field.map_offsetX, field.map_offsetY) is not { } site ||
            SealTravelGates.Reason(run, SealJourney.Required(party.area_no, site.Village, site.Map, run.Seals.WideTravelPlacement)) is not { } reason) return;
        __result = false;
        run.NotifyAtPassage(reason);
    }
}
