extern alias GSD1;

using System;
using HarmonyLib;
using Strike = SuikodenRandomizer.AvatarPlugin.VariantBattle.Strike;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    internal static string? AbilityName(int code, IntPtr actor) =>
        TierFor(code) == ToranEncounterPlan.Tier.Ordinary ? null : _current?.Abilities?.Name(code, actor);

    private static bool ValidAbilities(Encounter state, GSD1.BATTLE_WORK work)
    {
        var game = GSD1.OldSrcBase.game_work;
        return state.Ground != null && game?.battle_data is { } owner && owner.battle_ground?.Pointer == state.Ground.Pointer &&
            AvatarRuntime.Current is { IsAdmitted: true } run &&
            state.Owns(run, owner, game.war_no, GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero) &&
            work.pm_kazu == work.player_kazu + work.monster_kazu &&
            state.Ground.monster_party[state.Row] is { } row && row.monster_kazu == work.monster_kazu &&
            OrdinaryCallbacks(row) && work.flg_table is { Count: > 2 } flags && !flags[1] && !flags[2] &&
            work.pm_data is { } actors && actors.Count > work.pm_kazu &&
            work.b_chara is { } views && views.Count > work.pm_kazu;
    }

    private static VariantBattle? Abilities()
    {
        if (_current is not { Abilities: { } battle } state ||
            GSD1.BattleBase.battle_work is not { } work || !ValidAbilities(state, work) ||
            !battle.Begin(work.Pointer, work.player_kazu, work.pm_kazu, work.battle_kaisuu)) return null;
        bool alive = false;
        var kills = GSD1.BattleBase.monster_yattuke_flg;
        for (int i = 1; i <= work.pm_kazu; i++)
        {
            var actor = work.pm_data[i];
            if (actor == null) return null;
            int slot = i - work.player_kazu - 1;
            int code = slot < 0 ? 0 : work.b_chara[i].chara_id;
            bool dead = actor.dead_flg != 0 || actor.hp == 0 || slot >= 0 && kills != null && slot < kills.Count && kills[slot];
            if (slot < 0 && !dead) alive = true;
            int defense = actor.noryoku is { Count: > 7 } stats ? stats[7] : 0;
            if (!battle.Sync(i - 1, actor.Pointer, code, actor.hp - actor.damage, actor.max_hp, defense, actor.hp - 1, dead))
                return null;
        }
        return alive ? battle : null;
    }

    private static void Disable(Exception error)
    {
        if (_current is not { Abilities: not null } state) return;
        state.Abilities = null;
        try { state.Campaign.Trace("Variant Abilities paused for this fight. " + error.Message); }
        catch (Exception) { /* Never fail a native battle over diagnostics. */ }
    }

    internal static void VariantRound()
    {
        try
        {
            if (_current?.Abilities is null || GSD1.BattleBase.battle_work is not { battle_phase_no: 3 } work) return;
            Abilities()?.Boundary((slot, gain) =>
            {
                var actor = work.pm_data[slot + 1];
                if (actor is { hp: > 0, dead_flg: 0, damage: 0 } && actor.hp + gain <= actor.max_hp)
                    actor.hp = checked((ushort)(actor.hp + gain));
            });
        }
        catch (Exception e) { Disable(e); }
    }

    internal static void Mark(int source, int target, Strike strike, int amount)
    {
        try { Abilities()?.Roll(source - 1, target - 1, strike, amount); }
        catch (Exception e) { Disable(e); }
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_attack_damage))]
    internal static class Physical
    {
        [HarmonyPostfix]
        internal static void Postfix(int __0, int __1, int __result) => Mark(__0, __1, Strike.Physical, __result);
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.DamageHantei))]
    internal static class Spell
    {
        [HarmonyPostfix]
        internal static void Postfix(int __2, int __3, int __result) => Mark(__3, __2, Strike.Magic, __result);
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.DamageHantei2))]
    internal static class Combined
    {
        [HarmonyPostfix]
        internal static void Postfix(int __2, int __3, int __result) => Mark(__3, __2, Strike.Magic, __result);
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.check_meichu))]
    internal static class Accuracy
    {
        [HarmonyPostfix]
        internal static void Postfix(int __0, int __1, ref int __result)
        {
            try
            {
                if (__result != 0 && Abilities()?.Miss(__0 - 1, __1 - 1, true) == true) __result = 0;
            }
            catch (Exception e) { Disable(e); }
        }
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.set_status))]
    internal static class Ailment
    {
        [HarmonyPrefix]
        internal static bool Prefix(int __0, int __1, ref int __result)
        {
            try
            {
                if (__1 is < 0 or > 4 || Abilities()?.Resist(__0 - 1) != true) return true;
                __result = -1;
                return false;
            }
            catch (Exception e) { Disable(e); return true; }
        }
    }

    [HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.damage_disp))]
    internal static class VariantHit
    {
        internal readonly record struct Pending(VariantBattle Battle, VariantBattle.Impact Hit, IntPtr Work, IntPtr Actor, int Before);

        [HarmonyPrefix]
        internal static void Prefix(int __0, ref int __1, bool __2, out Pending? __state)
        {
            __state = null;
            try
            {
                if (__2 || __1 < 1 || Abilities() is not { } battle || GSD1.BattleBase.battle_work is not { } work ||
                    __0 < 1 || __0 > work.pm_kazu) return;
                var actor = work.pm_data[__0];
                if ((actor.status & 0x8000) != 0) return;
                var hit = battle.Prepare(-1, __0 - 1, __1);
                if (hit == default || actor.damage + hit.Requested > short.MaxValue) return;
                __state = new(battle, hit, work.Pointer, actor.Pointer, actor.damage);
                __1 = hit.Requested;
            }
            catch (Exception e) { Disable(e); }
        }

        [HarmonyPostfix]
        internal static void Postfix(int __0, Pending? __state, bool __runOriginal)
        {
            try
            {
                if (!__runOriginal || __state is not { } pre || _current?.Abilities != pre.Battle ||
                    GSD1.BattleBase.battle_work is not { } work || work.Pointer != pre.Work ||
                    work.pm_data[__0] is not { } actor || actor.Pointer != pre.Actor) return;
                pre.Battle.Commit(pre.Hit, actor.damage - pre.Before, (slot, cost) =>
                {
                    var payer = work.pm_data[slot + 1];
                    if (payer.dead_flg == 0 && payer.hp > cost && payer.hp - payer.damage > cost)
                        payer.hp = checked((ushort)(payer.hp - cost));
                });
            }
            catch (Exception e) { Disable(e); }
        }
    }
}
