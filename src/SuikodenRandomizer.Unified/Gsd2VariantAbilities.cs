extern alias GSD2;

using System;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using Strike = SuikodenRandomizer.AvatarPlugin.VariantBattle.Strike;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2StoryEncounters
{
    internal static string? AbilityName(int code, IntPtr actor, GSD2.MONSTER_DATA monster) =>
        RewardTier(code, monster) == ToranEncounterPlan.Tier.Ordinary ? null : Current?.Abilities?.Name(code, actor);

    private static VariantBattle? Abilities(GSD2.PM_DATA? source = null, GSD2.BattleManager? manager = null)
    {
        if (_battle?.Abilities == null || Current is not { Abilities: { } battle, Applied: { } active } state ||
            (manager ?? GSD2.BattleManager.Instance)?.battle_work is not { pm_data: { } rows, monster_data: { } definitions } work ||
            work.pm_kazu != work.player_kazu + work.monster_kazu || rows.Count < work.pm_kazu ||
            work.monster_party_index != state.Row + 1 || active.monster_party[state.Row] is not { } party ||
            work.monster_party_data?.Pointer != party.Pointer || party.monster_kazu != work.monster_kazu ||
            work.flg_table is not { Count: > 2 } flags || flags[1] != default || flags[2] != default ||
            source != null && ((uint)source.chara_no >= work.pm_kazu || rows[source.chara_no]?.Pointer != source.Pointer) ||
            !battle.Begin(work.Pointer, work.player_kazu, work.pm_kazu, work.battle_kaisuu)) return null;
        bool alive = false;
        for (int i = 0; i < work.pm_kazu; i++)
        {
            var actor = rows[i];
            if (actor == null || actor.max_hp > short.MaxValue) return null;
            int code = actor.chara_id;
            if (i >= work.player_kazu && (code <= 0 || code >= definitions.Count || code >= active.monster_data.Count ||
                definitions[code] is not { } definition || definition.id != active.monster_data[code]?.id)) return null;
            bool dead = actor.dead_flg != 0 || actor.hp <= 0 || actor.turn_end_dead_flg;
            if (i < work.player_kazu && !dead) alive = true;
            int defense = actor.calc_para is { Count: > 2 } stats ? stats[2] : 0;
            if (!battle.Sync(i, actor.Pointer, code, actor.hp, actor.max_hp, defense, actor.disp_hp - 1, dead)) return null;
        }
        return alive ? battle : null;
    }

    private static void Disable(Exception error)
    {
        if (_battle is not { Abilities: not null } state) return;
        state.Abilities = null;
        try { state.Run.Trace("Variant Abilities paused for this fight. " + error.Message); }
        catch (Exception) { /* A diagnostic failure must not interrupt combat. */ }
    }

    private static void Adjust(GSD2.PM_DATA actor, int delta)
    {
        if (actor.dead_flg != 0 || actor.disp_dead_flg != 0 || actor.turn_end_dead_flg || actor.hp <= 0 ||
            actor.disp_hp <= 0 || actor.disp_hp > actor.max_hp) return;
        short previous = actor.disp_hp;
        int hp = actor.hp + delta;
        // Only VariantRound heals, after the action queue clears. S2 may
        // leave enemy disp_hp at its initial value across several rounds.
        // Mid-action costs must preserve the pending playback difference.
        int display = delta > 0 ? hp : previous + delta;
        if (hp < 1 || hp > actor.max_hp || display < 1 || display > actor.max_hp) return;
        actor.disp_hp = checked((short)display);
        try { actor.hp = checked((short)hp); }
        catch { actor.disp_hp = previous; throw; }
    }

    internal static void VariantRound(GSD2.BattleManager manager)
    {
        try
        {
            if (_battle?.Abilities == null || manager.battle_work is not
                { battle_phase_no: 4, action_top: null, action_sp: null } work) return;
            Abilities(manager: manager)?.Boundary((slot, gain) => Adjust(work.pm_data[slot], gain));
        }
        catch (Exception e) { Disable(e); }
    }

    private static void Mark(GSD2.PM_DATA source, int target, Strike type, int amount)
    {
        try { Abilities(source)?.Roll(source.chara_no, target, type, amount); }
        catch (Exception e) { Disable(e); }
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.CalcPlayerDamage))]
    internal static class Physical
    {
        [HarmonyPostfix, HarmonyPriority(Priority.First)]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __result)
            => Mark(__instance, __0, Strike.Physical, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCalcMagicDamage))]
    internal static class Spell
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __1, int __result)
            => Mark(__instance, __1, Strike.Magic, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerClacCombMagicDamage))]
    internal static class Combined
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __1, int __result)
            => Mark(__instance, __1, Strike.Magic, __result);
    }

    private static bool Normal(GSD2.MONSTER_ATTACK_DATA? move) =>
        move != null && ToranEncounterPlan.NormalPhysical(move.attack_type, move.attack_prob, move.attack, move.attack_zokusei);

    private static bool HasNormalAttack(GSD2.MONSTER_DATA actor)
    {
        if (actor.attack_data is not { Count: 4 } moves) return false;
        for (int i = 0; i < moves.Count; i++)
            if (Normal(moves[i])) return true;
        return false;
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.CalcMonsterDamage))]
    internal static class EnemyAttack
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, int __1, int __result)
        {
            try
            {
                if (Abilities(__instance) is not { } battle) return;
                var table = GSD2.BattleManager.Instance?.battle_work?.monster_data;
                bool normal = table != null && __instance.chara_id < table.Count &&
                    table[__instance.chara_id]?.attack_data is { } moves && (uint)__1 < moves.Count && Normal(moves[__1]);
                battle.Roll(__instance.chara_no, __0, normal ? Strike.Physical : Strike.Other, __result);
            }
            catch (Exception e) { Disable(e); }
        }
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerHitCheck))]
    internal static class Accuracy
    {
        [HarmonyPostfix, HarmonyPriority(Priority.First)]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, ref int __result)
        {
            try
            {
                if (__result == 1 && Abilities(__instance)?.Miss(__instance.chara_no, __0, false) == true) __result = 0;
            }
            catch (Exception e) { Disable(e); }
        }
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.MonsterHitCheck))]
    internal static class Charge
    {
        [HarmonyPostfix, HarmonyPriority(Priority.First)]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, GSD2.MONSTER_ATTACK_DATA __1, ref bool __result)
        {
            try
            {
                if (__result && Abilities(__instance)?.Miss(__instance.chara_no, __0, Normal(__1)) == true) __result = false;
            }
            catch (Exception e) { Disable(e); }
        }
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.StatusSet))]
    internal static class Ailment
    {
        [HarmonyPrefix]
        internal static bool Prefix(GSD2.PM_DATA __instance, int __0)
        {
            // Ordinary entries in AllBadStatusClear. Avoid death, story and buff states.
            try { return __0 is not (1 or 4 or 6 or 7 or 8 or 10) || Abilities(__instance)?.Resist(__instance.chara_no) != true; }
            catch (Exception e) { Disable(e); return true; }
        }
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.DamageSetReActionData))]
    internal static class VariantHit
    {
        internal readonly record struct Pending(VariantBattle Battle, VariantBattle.Impact Hit, IntPtr Work, IntPtr Actor, int Before);

        // DamageSetReActionData indexes aisyo by the low nibble. The shorter
        // taisei array describes status resistance, even for element zero.
        private static int Affinity(GSD2.BATTLE_WORK work, int target, GSD2.PM_DATA victim, byte element)
        {
            if ((victim.status & 0x80) != 0) return -1;
            if (target < work.player_kazu || (element & 0x80) != 0) return 0;
            var monster = work.monster_data![victim.chara_id];
            int index = element & 15;
            return (monster.seishitsu_flg & 0x100) == 0 && monster.aisyo is { } values && index < values.Count
                ? values[index] : -1;
        }

        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        internal static void Prefix(GSD2.PM_DATA __instance, int __1, ref short __2, byte __4, out Pending? __state)
        {
            __state = null;
            try
            {
                if (Abilities(__instance) is not { } battle ||
                    GSD2.BattleManager.Instance?.battle_work is not { } work || (uint)__1 >= work.pm_kazu) return;
                var victim = work.pm_data[__1];
                // Prepare consumes the calculation even if the hit is blocked.
                var hit = battle.Prepare(__instance.chara_no, __1, __2, Affinity(work, __1, victim, __4));
                if (hit == default) return;
                __state = new(battle, hit, work.Pointer, victim.Pointer, victim.hp);
                __2 = checked((short)hit.Requested);
            }
            catch (Exception e) { Disable(e); }
        }

        [HarmonyPostfix, HarmonyPriority(Priority.First)]
        internal static void Postfix(int __1, Pending? __state, bool __runOriginal)
        {
            try
            {
                if (!__runOriginal || __state is not { } pre || _battle?.Abilities != pre.Battle ||
                    GSD2.BattleManager.Instance?.battle_work is not { } work || work.Pointer != pre.Work ||
                    work.pm_data[__1] is not { } actor || actor.Pointer != pre.Actor) return;
                pre.Battle.Commit(pre.Hit, pre.Before - actor.hp, (slot, cost) => Adjust(work.pm_data[slot], -cost));
            }
            catch (Exception e) { Disable(e); }
        }
    }
}
