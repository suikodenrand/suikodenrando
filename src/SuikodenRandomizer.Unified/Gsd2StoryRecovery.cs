extern alias GSD2;

using System;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2StoryEncounters
{
    internal static void RecoverElites(GSD2.BattleManager manager)
    {
        if (_battle?.Rules.LegacyEliteRecovery != true) return;
        if (_battle is not { Variants: true, Tiers.Count: > 0 } state) return;
        try
        {
            if (Current != state || state.Applied is not { } active || !Gsd2EncounterPlan.IsRegularBank(state.Original.id) ||
                !IsRegularFormation(state.Original.monster_party[state.Row]) ||
                active.monster_party[state.Row] is not { } row || !IsRegularFormation(row) ||
                manager.battle_work is not
                {
                    battle_phase_no: 4, action_top: null, action_sp: null,
                    player_kazu: >= 1 and <= 6, monster_kazu: >= 1 and <= 6
                } work ||
                work.monster_party_index != state.Row + 1 || work.monster_party_data?.Pointer != row.Pointer ||
                work.monster_kazu != row.monster_kazu || work.pm_kazu != work.player_kazu + work.monster_kazu ||
                work.flg_table is not { Count: > 2 } flags || flags[1] != default || flags[2] != default ||
                work.pm_data is not { } actors || actors.Count < work.pm_kazu ||
                work.monster_data is not { } definitions) return;
            bool alive = false;
            for (int i = 0; i < work.player_kazu; i++)
                alive |= actors[i] is { dead_flg: 0, hp: > 0 };
            if (!alive) return;
            // S2 computes HP ahead of playback. Only after BattleMakeInitialize
            // clears both action pointers may the two values move together.
            // Actor slots are zero-based but definition codes start at one.
            for (int slot = 0; slot < work.monster_kazu; slot++)
            {
                if (actors[work.player_kazu + slot] is not
                    {
                        chara_id: > 0, dead_flg: 0, finished_flg: 0,
                        status: 0, disp_status: 0, disp_dead_flg: 0, turn_end_dead_flg: false, max_hp: <= (ushort)short.MaxValue
                    } actor ||
                    actor.hp != actor.disp_hp || TierFor(actor.chara_id) != ToranEncounterPlan.Tier.Elite ||
                    actor.chara_id >= definitions.Count || definitions[actor.chara_id] is not { } definition ||
                    definition.hp != actor.max_hp || definition.id != active.monster_data[actor.chara_id]?.id) continue;
                int hp = EliteRecovery.Claim(state, work.Pointer, slot, actor.Pointer, actor.chara_id, actor.hp, actor.max_hp);
                if (hp == 0) continue;
                short previous = actor.disp_hp;
                actor.disp_hp = checked((short)hp);
                try { actor.hp = checked((short)hp); }
                catch { actor.disp_hp = previous; throw; }
                state.Run.Trace($"Elite recovery: {state.Original.id}[{state.Row}] enemy {slot + 1} to {hp} HP.");
            }
        }
        catch (Exception e) { state.Run.Trace("Skipped elite recovery: " + e.Message); }
    }
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleMakeInitialize))]
internal static class S2EliteRecovery
{
    [HarmonyPostfix]
    internal static void Postfix(GSD2.BattleManager __instance, int __result)
    {
        if (__result != -1) return;
        Gsd2StoryEncounters.RecoverElites(__instance);
        Gsd2StoryEncounters.VariantRound(__instance);
    }
}
