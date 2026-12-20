extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Share.Battle;
using UnityEngine;
using Battle = GSD1::BattleBase;
using Manager = GSD1::UIBattleManager;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch]
internal static class S1BattleStoryReset
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.Method(typeof(Battle), nameof(Battle.initialize_battle)),
        AccessTools.Method(typeof(Battle), nameof(Battle.battle_end_free))
    };

    [HarmonyPrefix]
    private static void Prefix() => S1BattleStoryRune.Reset();
}

[HarmonyPatch(typeof(Battle), nameof(Battle.make_command_data))]
internal static class S1BattleStoryCommands
{
    [HarmonyPostfix]
    private static void Postfix(int __0)
    {
        try { S1BattleStoryRune.Prepare(__0); }
        catch (Exception error)
        {
            UnifiedPlugin.HostLog.LogWarning("S1 story rune availability check failed. " + error.Message);
        }
    }
}

[HarmonyPatch(typeof(Battle), nameof(Battle.command01))]
internal static class S1BattleStoryMenu
{
    [HarmonyPrefix]
    private static bool Prefix(ref int __result)
    {
        try
        {
            if (!S1BattleStoryRune.HasChoice || Battle.window_work is not { window_step: 2 } || !Manager.IsInstantiated ||
                !Manager.Instance.IsChoosableWindowUI(WindowType.Command) ||
                GSD1.OldSrcBase.sys_work is not { } pad ||
                S1BattleStoryRune.Menu(Time.frameCount, pad.PadTrig, pad.PadRTrig)) return true;
        }
        catch (Exception error)
        {
            UnifiedPlugin.HostLog.LogWarning("S1 story rune selection unavailable. " + error.Message);
            try { S1BattleStoryRune.Abort(); }
            catch (Exception restore) { UnifiedPlugin.HostLog.LogWarning(restore.Message); }
        }
        __result = -1;
        return false;
    }
}

[HarmonyPatch]
internal static class S1BattleStoryMagic
{
    // command_magic calls make_magic_window inside this scope. The
    // Seven Seals level preview sees the selected rune while still
    // reading the unmodified Soul Eater progression table.
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.Method(typeof(Battle), nameof(Battle.command_magic)),
        AccessTools.Method(typeof(Battle), nameof(Battle.command_magic01)),
        AccessTools.Method(typeof(Battle), nameof(Battle.command_magic02)),
        AccessTools.Method(typeof(Battle), nameof(Battle.player_magic_sub)),
        AccessTools.Method(typeof(Battle), nameof(Battle.battle_turn_magic_load)),
        AccessTools.Method(typeof(Battle), nameof(Battle.calc_magic_damage))
    };

    [HarmonyPrefix]
    private static void Prefix(MethodBase __originalMethod, int __0, out GSD1.PLAYER_MONSYO? __state)
        => __state = S1BattleStoryRune.Project(__originalMethod.Name, __0);

    [HarmonyFinalizer]
    private static void Finalizer(GSD1.PLAYER_MONSYO? __state) => S1BattleStoryRune.Restore(__state);
}

internal static partial class S1BattleStoryRune
{
    private static void Sound(int effect) => GSD1.P_sound_c.Qsd_call(effect, false);

    private static string RuneName(int id)
    {
        var row = GSD1.G_monsyo_c_data.monsyo_data_table[id];
        string? name = row == null ? null : GSD1.G1_string_id_h.G1_SID_MSG(row.name);
        return string.IsNullOrWhiteSpace(name) || name.StartsWith("?", StringComparison.Ordinal)
            ? OrbInventory.RuneName(1, id) : name;
    }

    private static void OpenPicker()
    {
        // This is the same two-list native API that make_command_window
        // uses. The native window handles fonts, scaling and disabled rows.
        var labels = new Il2CppSystem.Collections.Generic.List<string>();
        var enabled = new Il2CppSystem.Collections.Generic.List<bool>();
        labels.Add(RuneName(1));
        labels.Add(RuneName(_ordinary));
        enabled.Add(_storyEnabled);
        enabled.Add(_normalEnabled);
        Manager.Instance.UpdateCommandCursorUI(labels, enabled);
        MoveCursor();
        Sound(0x503);
    }

    private static void MoveCursor() => Manager.Instance.SetCursorUI(WindowType.Command, _cursor);

    private static void RefreshWindow(int slot)
    {
        var window = Battle.window_work;
        var flags = window.command_flg;
        int cursor = window.window_index;
        if (cursor is < 0 or > 4 || flags[cursor] == 0)
        {
            for (int row = 0; row < 5; row++)
            {
                if (flags[row] == 0) continue;
                window.window_index = row;
                break;
            }
        }
        Battle.make_command_window(slot);
        Manager.Instance.SetCursorUI(WindowType.Command, window.window_index);
        Manager.Instance.SetTipsTextFightCommand(window.window_index);
    }
}
