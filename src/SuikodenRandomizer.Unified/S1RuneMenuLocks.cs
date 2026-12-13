extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch(typeof(GSD1.h_monsyo_c), nameof(GSD1.h_monsyo_c.make_monsyo_window))]
internal static class S1RuneMenuLocks
{
    internal static GSD1.PLAYER_MONSYO? RemovableRune(int player)
    {
        var roster = GSD1.h_monsyo_c.monsyo_work?.player_data;
        return roster is not null && (uint)player < (uint)roster.Count
            && roster[player]?.player_base?.monsyo_data is { monsyo_id: > ViktorCheckpointData.SoulEaterRune, monsyo_level: > 0 } rune
            && GSD1.h_monsyo_c.GetMonsyoItemId(rune.monsyo_id) > 0 ? rune : null;
    }

    [HarmonyPrefix]
    internal static void Prefix(int __0, out (GSD1.PLAYER_MONSYO? Rune, byte Lock) __state)
    {
        var rune = RemovableRune(__0);
        __state = (rune, rune?.monsyo_level ?? 0);
        if (rune is not null) rune.monsyo_level = 0;
    }

    // The preview returns the native orb index for the removal command. The
    // flag stays on the actual rune until the game commits a removal.
    [HarmonyFinalizer]
    internal static void Restore((GSD1.PLAYER_MONSYO? Rune, byte Lock) __state)
    {
        if (__state.Rune is { } rune) rune.monsyo_level = __state.Lock;
    }
}

[HarmonyPatch(typeof(GSD1.h_monsyo_c), nameof(GSD1.h_monsyo_c.monsyo_hazusu02))]
internal static class S1RuneRemovalLock
{
    [HarmonyPrefix]
    internal static void Prefix(out GSD1.PLAYER_MONSYO? __state) =>
        __state = S1RuneMenuLocks.RemovableRune(GSD1.h_monsyo_c.monsyo_work?.selected_player ?? -1);

    [HarmonyPostfix]
    internal static void ClearAfterRemoval(GSD1.PLAYER_MONSYO? __state)
    {
        // Native removal clears the rune ID and gives back its orb. A cancel or
        // capacity rejection has not removed that rune, so leave the lock intact.
        if (__state is { monsyo_id: 0 }) __state.monsyo_level = 0;
    }
}
