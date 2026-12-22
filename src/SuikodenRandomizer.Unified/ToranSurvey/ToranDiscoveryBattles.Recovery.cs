extern alias GSD1;

using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

// A passive between rounds, never an extra turn or an animation callback.
// Keep each charge on the managed encounter, not a seed, species, or save.
internal sealed class EliteRecovery
{
    private static readonly ConditionalWeakTable<object, EliteRecovery> Battles = new();
    private readonly (IntPtr Actor, int Code, int Maximum)[] _healthy = new (IntPtr, int, int)[6];
    private IntPtr _work;
    private int _spent;

    internal static int Claim(object encounter, IntPtr work, int slot, IntPtr actor, int code, int hp, int maximum)
    {
        if (work == IntPtr.Zero || actor == IntPtr.Zero || (uint)slot >= 6 || hp <= 0 || hp > maximum) return 0;
        var state = Battles.GetValue(encounter, static _ => new());
        if (state._work == IntPtr.Zero) state._work = work;
        int bit = 1 << slot;
        if (state._work != work || (state._spent & bit) != 0) return 0;
        // Require a prior healthy round on this exact actor. Never heal an
        // actor arriving wounded or replacing another member of a formation.
        // HD difficulty and external HP settings can change max HP between
        // asset load and combat. Use the effective maximum at the first full
        // round, and never carry it across a transformation or a slot reuse.
        var participant = (actor, code, maximum);
        if (state._healthy[slot].Actor == IntPtr.Zero && hp == maximum) state._healthy[slot] = participant;
        if (state._healthy[slot] != participant || hp > maximum / 2) return 0;
        state._spent |= bit;
        return hp + Math.Max(1, maximum / 10);
    }
}

internal static partial class ToranDiscoveryBattles
{
    internal static void RecoverElites()
    {
        if (_current?.Rules.LegacyEliteRecovery != true) return;
        if (_current is not { Ground: { } active, Tiers.Count: > 0, Stars: 0, Patrol: null, Training: false } state) return;
        try
        {
            var game = GSD1.OldSrcBase.game_work;
            if (game?.battle_data is not { } owner || owner.battle_ground?.Pointer != active.Pointer ||
                !state.Owns(AvatarRuntime.Current, owner, game.war_no, GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero) ||
                state.Campaign.Discovery?.Liberation is not null || ToranEncounterPlan.IsTraining(state.Source.id, state.Row) ||
                ToranEncounterPlan.IsStatBoss(state.Source.id) || ToranEncounterPlan.PalaceGuardBank(state.Source.id) ||
                state.Source.monster_party[state.Row] is not { party_flg: 100 } original || !OrdinaryCallbacks(original) ||
                active.monster_party[state.Row] is not { party_flg: 100 } row || !OrdinaryCallbacks(row) ||
                GSD1.BattleBase.battle_work is not { battle_phase_no: 3, player_kazu: >= 1 and <= 6, monster_kazu: >= 1 and <= 6 } work ||
                work.monster_kazu != row.monster_kazu || work.pm_kazu != work.player_kazu + work.monster_kazu ||
                work.flg_table is not { Count: > 2 } flags || flags[1] || flags[2] ||
                work.pm_data is not { } actors || actors.Count <= work.pm_kazu ||
                work.b_chara is not { } views || views.Count <= work.pm_kazu ||
                GSD1.BattleBase.monster_yattuke_flg is not { } credit || credit.Count < work.monster_kazu) return;
            bool alive = false;
            for (int i = 1; i <= work.player_kazu; i++)
                alive |= actors[i] is { dead_flg: 0, hp: > 0 };
            if (!alive) return;
            // battle_main_initialize cleared pending damage. S1 actors are
            // one-based, and each native kill bit is zero-based.
            for (int slot = 0; slot < work.monster_kazu; slot++)
            {
                int index = work.player_kazu + 1 + slot;
                if (credit[slot] || views[index] is not { chara_id: > 0 } view ||
                    TierFor(view.chara_id) != ToranEncounterPlan.Tier.Elite ||
                    actors[index] is not { dead_flg: 0, finished_flg: 0, status: 0, damage: 0 } actor ||
                    active.monster_data[view.chara_id - 1] is not { hp: > 0 }) continue;
                int hp = EliteRecovery.Claim(state, work.Pointer, slot, actor.Pointer, view.chara_id, actor.hp, actor.max_hp);
                if (hp == 0) continue;
                actor.hp = checked((ushort)hp);
                state.Campaign.Trace($"Elite recovery: {state.Source.id}[{state.Row}] enemy {slot + 1} to {hp} HP.");
            }
        }
        catch (Exception e) { state.Campaign.Trace("Skipped elite recovery: " + e.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_main_initialize))]
internal static class S1EliteRecovery
{
    [HarmonyPostfix]
    internal static void Postfix(int __result)
    {
        if (__result != -1) return;
        ToranDiscoveryBattles.RecoverElites();
        ToranDiscoveryBattles.VariantRound();
    }
}
