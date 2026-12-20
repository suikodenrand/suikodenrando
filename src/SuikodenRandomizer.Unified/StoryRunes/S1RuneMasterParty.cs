extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.Unified;

// oujya_monsho_chk asks for 24 after assembling a random encounter.
// Only supplement the native presence test. Keep the game's level comparison,
// existing rune holders, encounter selection and story battles untouched.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.monsho_party_chk))]
internal static class S1RuneMasterParty
{
    [HarmonyPostfix]
    internal static void Postfix(int __0, ref int __result)
    {
        if (__result != 0 || __0 is not (20 or 24)) return;
        try
        {
            if (StoryRuneSlots.Field(1)?.Equipped == __0 && OrbInventory.HasStoryRune(1))
                __result = 1;
        }
        catch (Exception error) { UnifiedPlugin.HostLog.LogWarning("Party rune check skipped. " + error.Message); }
    }
}
