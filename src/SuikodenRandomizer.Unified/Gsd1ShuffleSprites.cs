extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Unified;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

// Installed by the existing Suikoden I engine dispatcher. The field and NPC
// factories share Create2DAnimeHuman, so keep the scope even on exceptions.
[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.InitPlayerSprite))]
internal static class Gsd1PlayerSpriteScope
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Village_c __instance, out Gsd1ShuffleMovement.Projection? __state) =>
        __state = Gsd1ShuffleMovement.Begin(__instance);

    [HarmonyFinalizer]
    internal static Exception? Finalizer(Gsd1ShuffleMovement.Projection? __state, Exception? __exception)
    {
        Gsd1ShuffleMovement.End(__state, __exception);
        return __exception;
    }
}

[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.Create2DAnimeHuman),
    new Type[] { typeof(global::OPD_DATA), typeof(int) })]
internal static class Gsd1PlayerSpriteFactory
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Village_c __instance, ref global::OPD_DATA __0) =>
        Gsd1ShuffleMovement.Select(__instance, ref __0);
}

[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.DeletePlayerSprite))]
internal static class Gsd1PlayerSpriteRelease
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Village_c __instance) => Gsd1ShuffleMovement.Release(__instance);
}
