extern alias GSD1;

using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

// The original town exit selects FIELD1/FIELD2 by region, not by transport.
// Keep the native sound queue and bank identities; change only its two field
// music requests in Seven Seals, so Music Manager works without modification.
[HarmonyPatch(typeof(GSD1.P_sound_c), nameof(GSD1.P_sound_c.Qsd_call))]
internal static class ToranDiscoveryFieldMusicPatch
{
    private static readonly ConditionalWeakTable<ToranCampaign, ToranFieldMusic> States = new();

    [ThreadStatic] internal static int VillageExitDepth;

    private static ToranCampaign? Active =>
        ToranCampaign.Current is { Liberation: null, Seals.Guarded: true, Runtime.IsActive: true } run &&
        ToranOpenParty.Enabled(run) ? run : null;

    private static bool Ready(GSD1.Fmain_c field) =>
        field.f_work is { isLoaded: true } && field.field_exit_flg == 0 &&
        field.auto_exe == byte.MaxValue && field.field_win is null;

    private static string Mode(bool flying, byte transport) => flying ? "airship" : transport == 1 ? "boat" : "foot";

    [HarmonyPrefix]
    internal static void Prefix(ref int __0)
    {
        if (!ToranFieldMusic.IsFieldCue(__0) || Active is not { } run ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party ||
            (VillageExitDepth == 0 && party.field_village_flag != 1)) return;

        try
        {
            // In town and during initialization the saved transport is the
            // destination mode. Only a live, ready field overrides it.
            byte transport = party.party_ido_syudan;
            if (VillageExitDepth == 0 && GSD1.OldSrcBase.global_work?.fmain_c is { } field && Ready(field))
                transport = field.field_apx;
            int original = __0;
            bool flying = ToranDiscoveryAirship.IsFlying(run);
            __0 = States.GetValue(run, static _ => new ToranFieldMusic()).ObserveRequest(flying, transport);
            if (__0 != original)
                run.Runtime.Trace($"TORAN FIELD MUSIC region {party.area_no}: native 0x{original:x} -> 0x{__0:x} ({Mode(flying, transport)}).");
        }
        catch (Exception error)
        {
            run.Runtime.Trace("TORAN FIELD MUSIC request retained: " + error.Message);
        }
    }

    // Takeoff, landing and native boat boarding may change the live field
    // transport without making a music request. Run after fieldMain so the
    // actual transition (including our airship prefix) has taken effect.
    internal static void ObserveField(GSD1.Fmain_c field)
    {
        if (Active is not { } run || GSD1.OldSrcBase.game_work?.party_data?.field_village_flag != 1 ||
            !Ready(field)) return;

        try
        {
            var state = States.GetValue(run, static _ => new ToranFieldMusic());
            bool flying = ToranDiscoveryAirship.IsFlying(run);
            if (state.Pending(flying, field.field_apx) is not { } cue) return;
            GSD1.P_sound_c.Qsd_call(cue, false);
            state.ObserveRequest(flying, field.field_apx);
            run.Runtime.Trace($"TORAN FIELD MUSIC 0x{cue:x} ({Mode(flying, field.field_apx)}).");
        }
        catch (Exception error)
        {
            run.Runtime.Trace("TORAN FIELD MUSIC transition failed: " + error.Message);
        }
    }

    internal static void LeaveField()
    {
        if (Active is { } run && States.TryGetValue(run, out var state)) state.Reset();
    }
}

// village_exit issues the native request before the field scene is loaded.
// This scope admits only actual village-exit calls while the party is in town.
[HarmonyPatch(typeof(GSD1.Village_c), "village_exit")]
internal static class ToranDiscoveryVillageExitMusicScope
{
    [HarmonyPrefix]
    private static void Prefix() => ToranDiscoveryFieldMusicPatch.VillageExitDepth++;

    [HarmonyFinalizer]
    private static void Finalizer() => ToranDiscoveryFieldMusicPatch.VillageExitDepth--;
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.fieldMain))]
internal static class ToranDiscoveryFieldMusicTick
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Fmain_c __instance) => ToranDiscoveryFieldMusicPatch.ObserveField(__instance);
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.field_exit))]
internal static class ToranDiscoveryFieldMusicExit
{
    [HarmonyPrefix]
    private static void Prefix() => ToranDiscoveryFieldMusicPatch.LeaveField();
}
