extern alias GSD1;

using System;
using HarmonyLib;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    // Only accumulate time while the exact same action is being retried.
    // A pause, chapter exit or new battle must not spend another turn's delay.
    private readonly record struct WipeDelay(IntPtr Work, IntPtr Actor, IntPtr Party, int Round, int Slot,
        double Start, double Last);

    internal static void ObserveEnemyTurn(bool retry)
    {
        if (_current is not { Modern: false, Training: false, Patrol: null, Stars: 0, Ground: { } ground } state) return;
        var pending = state.PendingWipe;
        state.PendingWipe = null;
        try
        {
            if (!retry || GSD1.BattleBase.battle_work is not
                {
                    battle_phase_no: 4, phase_func_flg: 0, monster_func: null,
                    player_kazu: >= 1 and <= 6, monster_kazu: >= 1 and <= 6, nokori_monster: > 0, chara_timer: <= 0
                } work ||
                work.pm_kazu != work.player_kazu + work.monster_kazu ||
                work.Pointer == IntPtr.Zero ||
                work.flg_table is not { Count: >= 8 } flags ||
                work.pm_data is not { } actors || actors.Count <= work.pm_kazu ||
                work.b_chara is not { } views || views.Count <= work.pm_kazu) return;

            int slot = work.battle_chara_no;
            if (slot <= work.player_kazu || slot > work.pm_kazu || work.next_chara_no != slot ||
                actors[slot] is not { hp: > 0, dead_flg: 0, finished_flg: 0, status: 0 } enemy ||
                enemy.c_mokuhyo < 0 || enemy.c_mokuhyo > work.player_kazu) return;

            // An unfinished turn alone can mean a failed roll or an action in progress.
            // Every native player slot must agree on KO. Never count reserves.
            for (int i = 1; i <= work.player_kazu; i++)
                if (actors[i] is not { hp: 0, dead_flg: 1, max_hp: > 0 }) return;
            for (int i = 0; i < 8; i++)
                if (flags[i]) return;
            for (int i = 1; i <= work.pm_kazu; i++)
                if (actors[i] is not { func: null } || views[i] is not { action_func: null, action_ukeire_flg: 0 }) return;

            var game = GSD1.OldSrcBase.game_work;
            if (AvatarRuntime.Current is not { IsAdmitted: true, Discovery: null } run ||
                game?.battle_data is not { } owner || owner.battle_ground?.Pointer != ground.Pointer ||
                !state.Owns(run, owner, game.war_no, GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero) ||
                state.Source.monster_party[state.Row] is not { party_flg: 100 } original || !OrdinaryCallbacks(original) ||
                ground.monster_party[state.Row] is not { party_flg: 100 } row || !OrdinaryCallbacks(row) ||
                row.monster_kazu != work.monster_kazu) return;

            double now = Time.realtimeSinceStartupAsDouble;
            var next = new WipeDelay(work.Pointer, enemy.Pointer, actors.Pointer, work.battle_kaisuu, slot, now, now);
            if (pending is not { } old || old.Work != next.Work || old.Actor != next.Actor || old.Party != next.Party ||
                old.Round != next.Round || old.Slot != slot || now < old.Last || now - old.Last > 0.5)
            {
                state.PendingWipe = next;
                return;
            }
            if (now - old.Start < 2.0)
            {
                state.PendingWipe = old with { Last = now };
                return;
            }

            // On the next no-target retry battle_turn02 checks finished_flg.
            // Its normal pass branch schedules the next step and native defeat
            // processing. Never force a chapter, game-over flag or victory.
            enemy.finished_flg = 1;
            run.Trace($"S1 defeat recovery: {state.Source.id}[{state.Row}], turn {work.battle_kaisuu}, enemy {slot} had no living target.");
        }
        catch (Exception ex) { state.Campaign.Trace("Skipped S1 defeat recovery: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_turn02))]
internal static class S1DefeatRetry
{
    [HarmonyPostfix]
    internal static void Postfix(int __result, bool __runOriginal) =>
        ToranDiscoveryBattles.ObserveEnemyTurn(__runOriginal && __result == -1);
}
