extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using Battle = GSD1.BattleBase;

namespace SuikodenRandomizer.Unified;

// These native calculations read the fighter's one rune ID directly.
// Show only the passive read by that calculation, only during the call.
// Never expose it to save, field spell, story progression or command menus.
[HarmonyPatch]
internal static class S1PassiveEffects
{
    internal sealed record Projection(GSD1.PLAYER_BASE Hero, GSD1.PLAYER_MONSYO Original);

    private static readonly (string Method, byte Id)[] Effects =
    {
        (nameof(Battle.tsujo_kogeki), 14), (nameof(Battle.player_attack_sub), 14),
        (nameof(Battle.player_attack_sub), 17), (nameof(Battle.check_critical), 15),
        (nameof(Battle.hangeki_check), 16), (nameof(Battle.check_meichu), 18),
        (nameof(Battle.battle_main_initialize), 20), (nameof(Battle.calc_exp), 22),
        (nameof(Battle.get_monster_okane), 23), (nameof(Battle.ac_set_status), 25),
        (nameof(Battle.kabau_check), 26)
    };

    [HarmonyTargetMethods]
    internal static IEnumerable<MethodBase> Targets()
    {
        var names = new HashSet<string>();
        foreach (var effect in Effects)
            if (names.Add(effect.Method))
                yield return AccessTools.Method(typeof(Battle), effect.Method);
    }

    private static Projection? Project(GSD1.PLAYER_BASE? hero, byte id)
    {
        if (hero is not { chara_no: CombatCatalog.TirId, monsyo_data: { monsyo_id: ViktorCheckpointData.SoulEaterRune } story } ||
            !OrbInventory.HasStoryRune(1)) return null;
        var state = new Projection(hero, story);
        hero.monsyo_data = new GSD1.PLAYER_MONSYO { monsyo_id = id };
        return state;
    }

    [HarmonyPrefix]
    internal static void Prefix(MethodBase __originalMethod, out Projection? __state)
    {
        __state = null;
        try
        {
            if (StoryRuneSlots.Field(1) is not { Equipped: >= 14 and <= 26 } slot) return;
            foreach (var effect in Effects)
            {
                if (slot.Equipped != effect.Id || __originalMethod.Name != effect.Method) continue;
                if (Battle.battle_work is not { player_kazu: >= 1 and <= 6, p_battle_data: { } party } work ||
                    party.Count <= work.player_kazu) return;
                for (int i = 1; i <= work.player_kazu; i++)
                    if (party[i]?.player_data?.player_base is { chara_no: CombatCatalog.TirId } hero)
                    {
                        __state = Project(hero, effect.Id);
                        return;
                    }
                return;
            }
        }
        catch (Exception error) { UnifiedPlugin.HostLog.LogWarning("Passive rune unavailable. " + error.Message); }
    }

    [HarmonyFinalizer]
    internal static void Restore(Projection? __state)
    {
        if (__state != null) __state.Hero.monsyo_data = __state.Original;
    }

    // Gale is checked during stat calculation, including the shop preview.
    [HarmonyPatch]
    internal static class Speed
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(Battle), nameof(Battle.calc_noryoku));
            yield return AccessTools.Method(typeof(GSD1.h_omise_c), nameof(GSD1.h_omise_c.calc_noryoku));
        }

        [HarmonyPrefix]
        internal static void Prefix(GSD1.PLAYER_BASE __0, out Projection? __state)
        {
            __state = null;
            try
            {
                if (StoryRuneSlots.Field(1)?.Equipped == 19) __state = Project(__0, 19);
            }
            catch (Exception error) { UnifiedPlugin.HostLog.LogWarning("Gale Rune unavailable. " + error.Message); }
        }

        [HarmonyFinalizer]
        internal static void Finalizer(Projection? __state) => Restore(__state);
    }
}
