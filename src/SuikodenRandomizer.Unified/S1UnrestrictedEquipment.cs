extern alias GSD1;

using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using Command = GSD1.G_cmd_c;
using Shop = GSD1.h_monsyo_c;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch(typeof(GSD1.h_omise_c), nameof(GSD1.h_omise_c.soubi_kanou_check))]
internal static class S1Wearability
{
    // This returns the intersection of wearer and item masks, not a slot ID.
    // The native equipment table still determines where the item can go.
    [HarmonyPostfix]
    internal static void Postfix(GSD1.PLAYER_DATA __0, GSD1.BOUGU_DATA __1, ref int __result)
    {
        if (__result == 0 && __0?.player_base is not null && __1 is { soubi_type: > 0 } &&
            (__1.type & 0xc) == 0) __result = __1.soubi_type;
    }
}

[HarmonyPatch]
internal static class S1ShieldSlots
{
    private const byte Shield = 0x40;

    // Some field rows check the shield bit inline before asking the shop's
    // compatibility routine. Expose it only while the native menu is running.
    [HarmonyTargetMethods]
    internal static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.Method(typeof(Command), nameof(Command.command_soubi00)),
        AccessTools.Method(typeof(Command), nameof(Command.command_soubi01)),
        AccessTools.Method(typeof(Command), nameof(Command.command_soubi02)),
        AccessTools.Method(typeof(Command), nameof(Command.command_soubi03))
    };

    [HarmonyPrefix]
    internal static void Prefix(out List<(GSD1.PLAYER_DATA Player, byte Type)>? __state)
    {
        __state = null;
        if (Command.command_work is not { player_data: { } players, player_kazu: >= 1 and <= 6 } work ||
            work.player_kazu > players.Count) return;
        for (int i = 0; i < work.player_kazu; i++)
        {
            if (players[i] is not { player_base: not null } player || (player.soubi_type & Shield) != 0) continue;
            (__state ??= new()).Add((player, player.soubi_type));
            player.soubi_type |= Shield;
        }
    }

    [HarmonyFinalizer]
    internal static void Restore(List<(GSD1.PLAYER_DATA Player, byte Type)>? __state)
    {
        if (__state is null) return;
        foreach (var (player, original) in __state)
            if (player.soubi_type == (original | Shield)) player.soubi_type = original;
    }
}

[HarmonyPatch(typeof(Shop), nameof(Shop.monsyo_tsukeru03))]
internal static class S1OrbEligibility
{
    // The native confirmation scans the target's eight technique IDs directly.
    // Leave the selected pocket, fee, old rune and commit entirely to the shop.
    [HarmonyPrefix]
    internal static void Prefix(out (GSD1.PLAYER_DATA? Player, Il2CppStructArray<byte>? Original,
        Il2CppStructArray<byte>? Temporary) __state)
    {
        __state = default;
        if (Shop.monsyo_work is not { step: 1, player_data: { } players } work ||
            GSD1.OldSrcBase.sys_work is not { } input || (input.PadTrig & 0x20) == 0 ||
            (uint)work.index >= (uint)work.player_kazu || (uint)work.index >= (uint)players.Count ||
            players[work.index] is not { player_base: { } body, monsyu_type: { Count: >= 8 } types } player ||
            player.chara_id != body.chara_no || body.chara_no == CombatCatalog.TirId ||
            body.monsyo_data?.monsyo_id == ViktorCheckpointData.SoulEaterRune ||
            Shop.monsyo_fuuin_table is not { } table || work.fuuin_no is < 1 or > 30 ||
            work.fuuin_no >= table.Count || table[work.fuuin_no] is not { monsyo_id: >= 2 and <= 31 } entry ||
            entry.item_id <= 0 || Shop.GetMonsyoItemId(entry.monsyo_id) != entry.item_id) return;
        var copy = AvatarNativeData.CloneBytes(types);
        copy[0] = (byte)entry.monsyo_id;
        __state = (player, types, copy);
        player.monsyu_type = copy;
    }

    [HarmonyFinalizer]
    internal static void Restore((GSD1.PLAYER_DATA? Player, Il2CppStructArray<byte>? Original,
        Il2CppStructArray<byte>? Temporary) __state)
    {
        if (__state.Player is { } player && __state.Original != null &&
            player.monsyu_type?.Pointer == __state.Temporary?.Pointer)
            player.monsyu_type = __state.Original;
    }
}
