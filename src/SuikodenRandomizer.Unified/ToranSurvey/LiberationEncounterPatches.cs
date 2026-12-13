extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryLiberationBattleForm
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(GSD1.Event_c __instance, int __0, int __1, ref byte __result)
    {
        if (ToranCampaign.Current is not { Liberation: not null } run) return;
        try { LiberationEncounters.Form(run, __instance, __0, __1, ref __result); }
        catch (Exception error) { run.Runtime.Fail("Liberation battle form failed: " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryLiberationBattleCommand
{
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is not { Liberation: not null } run) return;
        try { LiberationEncounters.Command(run, __instance); }
        catch (Exception error) { run.Runtime.Fail("Liberation battle request failed: " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle))]
internal static class ToranDiscoveryLiberationBattleBegin
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix() => LiberationEncounters.BindBattle();
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class ToranDiscoveryLiberationBattleReward
{
    [HarmonyPostfix, HarmonyPriority(Priority.First)]
    private static void Postfix() => LiberationEncounters.Result(false);
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class ToranDiscoveryLiberationBattleEnd
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix() => LiberationEncounters.Result(true);
}

[HarmonyPatch(typeof(GSD1.G1_i_main_c), nameof(GSD1.G1_i_main_c.ikki_init00))]
internal static class ToranDiscoveryLiberationDuelBegin
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.G1_i_main_c __instance, GSD1.Event_c __0) => LiberationEncounters.BindDuel(__instance, __0);
}

[HarmonyPatch(typeof(GSD1.G1_i_main_c), nameof(GSD1.G1_i_main_c.ikki_exit))]
internal static class ToranDiscoveryLiberationDuelEnd
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.G1_i_main_c __instance, GSD1.Event_c __0) => LiberationEncounters.EndDuel(__instance, __0);
}
