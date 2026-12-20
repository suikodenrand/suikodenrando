extern alias GSD2;

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2StoryEncounters
{
    // The original field and battle_no belong to the story. Attack effects use
    // GetBossOPD(slot) via battle_no. Hold the incoming pack alongside this
    // one battle's copied actor. Golden Wolf does not use a boss_res pack.
    private sealed record BossPack(string Name, params string[] Slots);
    private static readonly Dictionary<string, BossPack> BossPacks = new()
    {
        ["boss_dor"] = new("dor", "boss_res_dor_00", "boss_res_dor_01"),
        ["boss_gol"] = new("gol", "boss_res_gol_00", "boss_res_gol_01", "boss_res_gol_00", "boss_res_dor_00"),
        ["boss_hap1"] = new("hap", "boss_res_gol_00", "boss_res_dor_00", "boss_res_hap_02"),
        ["boss_rat"] = new("rat", "boss_res_imo1_01", "boss_res_gol_00"),
        ["boss_ryo"] = new("ryo", "boss_res_ryo_00", "boss_ryo_00", "boss_res_ryo_02", "boss_res_ryo_03")
    };

    // Legacy choreography belongs to the incoming field, including the
    // phase-driven boss. The final callback consumes the shared battle result
    // and may set a script flag (dor 187/32, ryo 86/2). Never transplant that
    // side effect or write into a shared native subrecord.
    private static GSD2.MONSTER_PARTY_SUB_DATA ControllerWithStoryEnd(
        GSD2.MONSTER_PARTY_SUB_DATA incoming, GSD2.MONSTER_PARTY_SUB_DATA original) => new()
        {
            monster_position = new(incoming.monster_position.ToArray()),
            battle_start_func_index = incoming.battle_start_func_index,
            phase_start_func_index = incoming.phase_start_func_index,
            phase_end_func_index = incoming.phase_end_func_index,
            battle_end_func_index = original.battle_end_func_index,
            command_func_index = incoming.command_func_index,
            battle_main_func_index = incoming.battle_main_func_index,
            be_data = incoming.be_data
        };

    private static bool PrepareBoss(Battle state, Gsd2EncounterPlan.Formation choice)
    {
        bool wolf = state.Original.id == Gsd2EncounterPlan.AdditionalBoss || choice.Bank == Gsd2EncounterPlan.AdditionalBoss;
        bool KeepOriginal(string reason)
        {
            ReleaseAssets(state);
            // As in old campaigns, independent stat rolls still apply when
            // the complete original bank is valid and the donor is missing.
            if (!wolf && (state.Stats || state.Variants) && state.Row == 0 && BossBank(state.Original))
                Apply(state, state.Original, 0);
            state.Prepared = true;
            state.Run.Trace($"Keeping {state.Original.id} instead of {choice.Bank}: {reason}.");
            return true;
        }

        string partner = state.Original.id == Gsd2EncounterPlan.AdditionalBoss ? choice.Bank : state.Original.id;
        BossPacks.TryGetValue(choice.Bank, out var pack);
        if (wolf && (!state.Rules.MoreBosses || partner is not ("boss_hap1" or "boss_rat")) ||
            !wolf && (pack is null || !BossPacks.ContainsKey(state.Original.id)) ||
            state.Original.id == choice.Bank || state.Row != 0 || choice.Row != 0 ||
            state.Load is not { } actor || !actor.IsValid() ||
            pack is not null && (state.EffectLoad is not { } effects || !effects.IsValid()))
            return KeepOriginal("unsupported boss exchange or missing handle");

        if (actor.IsDone && actor.Status != AsyncOperationStatus.Succeeded ||
            state.EffectLoad is { IsDone: true, Status: not AsyncOperationStatus.Succeeded })
            return KeepOriginal("asset load failed");
        if (!actor.IsDone || state.EffectLoad is { IsDone: false })
        {
            if (Time.realtimeSinceStartupAsDouble - state.Started < 10) return false;
            return KeepOriginal("asset load timed out");
        }

        if (actor.Result is not { } bank || bank.id != choice.Bank ||
            !BossBank(state.Original) || !BossBank(bank))
            return KeepOriginal("unexpected party, controller or animation data");
        if (pack is not null)
        {
            var resource = state.EffectLoad is { } ready ? ready.Result : null;
            if (resource is null || resource.name != pack.Name || resource.opd_tbl is not { } art ||
                art.Count != pack.Slots.Length)
                return KeepOriginal("missing or unexpected boss effect slots");
            var slots = new global::OPD_DATA[pack.Slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                if (art[i] is not { } slot || slot.name != pack.Slots[i])
                    return KeepOriginal($"missing or unexpected boss effect slot {i}");
                slots[i] = slot;
            }
            state.Effects = slots;
        }
        Apply(state, bank, 0);
        state.Prepared = true;
        return true;
    }

    // Validate both ends before touching SYS_WORK. The null first entry and the
    // six-cell ID/code arrays matter to the engine's direct reward lookups.
    private static bool BossBank(GSD2.BATTLE_DATA bank)
    {
        if (!bank.is_battle_field_data || bank.battle_field_data?.name != bank.id || bank.monster_party_num != 1 ||
            bank.monster_party is not { Count: 1 } rows || rows[0] is not { } row ||
            row.data?.monster_position is not { Count: 18 } || row.monster_code is not { Count: 6 } codes ||
            row.monster_id is not { Count: 6 } ids || bank.monster_data is not { Count: 2 } actors ||
            actors[0] is not null || actors[1] is not { opd_data: not null, para.Count: 7 } actor ||
            actor.id != bank.id + "_00" || actor.opd_data.name != actor.id || row.id != actor.id ||
            actor.attack_data is not { Count: 4 } attacks ||
            actor.action_table is not { } actions || actor.action_table_kazu != actions.Count)
            return false;
        if (bank.id == "boss_ryo")
        {
            // Accepted for the original boss shuffle only. Keep the existing
            // exclusions for scaling this phase-driven controller.
            if (row is not { party_flg: 0x10000000, monster_kazu: 1 } || row.data is not
                {
                    battle_start_func_index: 1483, phase_start_func_index: 1484, phase_end_func_index: 1485,
                    battle_end_func_index: 1486, command_func_index: 0, battle_main_func_index: 1487, be_data.command_num: 0
                })
                return false;
        }
        else if (!IsStoryBossFormation(bank.id, row, true)) return false;
        for (int i = 0; i < 6; i++)
            if (codes[i] != (i == 1 ? 1 : 0) || ids[i] != (i == 0 ? 1 : 0)) return false;

        bool Attack(int index, int chance, int logic = 0, int display = 0) =>
            attacks[index] is { } attack && attack.attack_prob == chance &&
            attack.attack_func_index == logic && attack.attack_disp_func_index == display;
        bool Actions(int count, int first = -1, int callback = 0, int second = -1)
        {
            if (actions.Count != count) return false;
            for (int i = 0; i < count; i++)
            {
                int overlay = i == first ? callback : i == second ? callback + 1 : 0;
                if (actions[i] is not { } entry || entry.overlay_func_index != overlay ||
                    (overlay == 0 ? entry.action_num <= 0 || entry.action is null ||
                        entry.action.Count < entry.action_num : entry.action_num != 0)) return false;
            }
            return true;
        }

        return bank.id switch
        {
            "boss_dor" => Attack(0, 30, display: 1265) && Attack(1, 40, display: 1266) &&
                Attack(2, 30, 1267) && Attack(3, 0) && Actions(12),
            "boss_gol" => Attack(0, 40, display: 1272) && Attack(1, 25, 1273) &&
                Attack(2, 35, 1274) && Attack(3, 0) && Actions(11, 10, 1275),
            "boss_ryo" => Attack(0, 50, display: 1488) && Attack(1, 20, display: 1489) &&
                Attack(2, 30, display: 1490) && Attack(3, 0) && Actions(10),
            Gsd2EncounterPlan.AdditionalBoss => Attack(0, 50) && Attack(1, 30, 1285) && Attack(2, 20, 1286) &&
                Attack(3, 0) && Actions(13, 11, 1287),
            "boss_hap1" => Attack(0, 50) && Attack(1, 30, display: 1297) && Attack(2, 15, 1298) &&
                Attack(3, 5, 1299) && Actions(14, 10, 1300, 13),
            "boss_rat" => Attack(0, 55) && Attack(1, 25, display: 1469) && Attack(2, 20, display: 1470) &&
                Attack(3, 0) && Actions(12, 10, 1471, 11),
            _ => false
        };
    }

    internal static global::OPD_DATA? BossEffect(int slot) =>
        _battle is { Effects: { } art, Applied: not null } && (uint)slot < art.Length && Current is not null ? art[slot] : null;

}

[HarmonyPatch(typeof(GSD2.OverlayFunctionBase), nameof(GSD2.OverlayFunctionBase.GetBossOPD))]
internal static class Gsd2StoryBossEffects
{
    [HarmonyPrefix]
    internal static bool Prefix(int __0, ref global::OPD_DATA __result)
    {
        if (Gsd2StoryEncounters.BossEffect(__0) is not { } art) return true;
        __result = art;
        return false;
    }
}
