extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityObject = UnityEngine.Object;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2StoryEncounters
{
    private sealed class Battle(Gsd2Runtime run, GSD2.BattleChapter chapter, GSD2.SYS_WORK system, GSD2.BATTLE_DATA original,
        int row, bool usedRandomRow, bool stats, Gsd2EncounterPlan.Formation? donor, EncounterDifficulty? difficulty, int? partyLevel)
    {
        internal readonly Gsd2Runtime Run = run;
        internal readonly string Seed = run.CampaignSeed;
        internal readonly OpenWorldOptions Rules = run.CampaignRules;
        internal readonly GSD2.BattleChapter Chapter = chapter;
        internal readonly GSD2.SYS_WORK System = system;
        internal readonly GSD2.BATTLE_DATA Original = original;
        internal readonly int Row = row;
        internal readonly bool UsedRandomRow = usedRandomRow;
        internal readonly bool Stats = stats;
        internal readonly Gsd2EncounterPlan.Formation? Donor = donor;
        internal readonly EncounterDifficulty? Difficulty = difficulty;
        internal readonly int? PartyLevel = partyLevel;
        internal readonly double Started = Time.realtimeSinceStartupAsDouble;
        internal readonly List<UnityObject> Copies = new();
        internal AsyncOperationHandle<GSD2.BATTLE_DATA>? Load;
        internal GSD2.BATTLE_DATA? Applied;
        internal bool Prepared;

        internal T Copy<T>(T originalAsset) where T : UnityObject
        {
            var copy = UnityObject.Instantiate(originalAsset.Cast<UnityObject>());
            Copies.Add(copy);
            copy.name = originalAsset.name;
            return copy.Cast<T>();
        }
    }

    private static Battle? _battle;

    internal static void Release(GSD2.BattleChapter? chapter = null)
    {
        var state = _battle;
        if (state is null || chapter is not null && state.Chapter.Pointer != chapter.Pointer) return;
        _battle = null;
        try
        {
            if (state.Applied is { } applied && state.System.battle_data?.Pointer == applied.Pointer)
                state.System.battle_data = state.Original;
        }
        finally
        {
            foreach (var copy in state.Copies) UnityObject.Destroy(copy);
            if (state.Load is { } handle && handle.IsValid()) Addressables.Release<GSD2.BATTLE_DATA>(handle);
        }
    }

    internal static bool Ready(GSD2.BattleChapter chapter)
    {
        var run = Gsd2Runtime.Current;
        if (run is not { IsAdmitted: true }) { Release(); return true; }
        var system = GSD2.OldSrcBase.game_work?.sys_work;
        var bank = system?.battle_data;
        if (_battle is { } active && (!ReferenceEquals(active.Run, run) || active.Seed != run.CampaignSeed ||
            !ReferenceEquals(active.Rules, run.CampaignRules) || active.Chapter.Pointer != chapter.Pointer ||
            active.System.Pointer != system?.Pointer || (active.Applied ?? active.Original).Pointer != bank?.Pointer))
        {
            Release();
            bank = system?.battle_data;
        }
        if (system is null || bank is null) return true;
        if (_battle is null)
        {
            var rules = run.CampaignRules;
            bool regular = Gsd2EncounterPlan.IsRegularBank(bank.id);
            var difficulty = regular ? rules.EnemyDifficulty : rules.BossDifficulty;
            bool shuffle = regular ? rules.ShuffleEnemies : rules.ShuffleBosses && Gsd2EncounterPlan.IsShuffleBoss(bank.id);
            bool stats = regular ? rules.ShuffleEnemyStats : rules.ShuffleBossStats &&
                (difficulty is null ? Gsd2EncounterPlan.IsStatBoss(bank.id) : Gsd2EncounterPlan.StoryBossCallbacks(bank.id).Start != 0);
            if (!shuffle && !stats) return true;
            if (bank.monster_party is not { Count: > 0 and <= 255 } rows || system.yobi is not { Count: > 0 } request) return true;
            // BattleDataSetup selects a one-based formation from yobi[0], or rolls
            // get_rand_maxlimit(count - 1) when it is zero. Draw that same roll once
            // so its formation assets can load before BattleChapter.Start selects a scene.
            int row = request[0] == 0 ? GSD2.OldSrcBase.get_rand_maxlimit(rows.Count - 1) : Math.Min(request[0], rows.Count) - 1;
            if ((uint)row >= rows.Count) return true;
            var source = rows[row];
            Gsd2EncounterPlan.Formation? donor = null;
            if (regular && !IsRegularFormation(source)) stats = shuffle = false;
            if (regular && stats && difficulty is not null && !Gsd2EncounterPlan.MatchesRegularRow(bank.id, row, Layout(source).Shape)) stats = false;
            if (!regular && difficulty is not null && !IsStoryBossFormation(bank.id, source)) stats = false;
            if (shuffle && regular && bank.monster_data is { Count: > 1 } actors && actors[1] is { } first)
                donor = Gsd2EncounterPlan.Regular(run.CampaignSeed, bank.id, first.id, row, Layout(source).Shape);
            else if (shuffle && !regular) donor = Gsd2EncounterPlan.Boss(run.CampaignSeed, bank.id);
            _battle = new(run, chapter, system, bank, row, request[0] == 0, stats, donor,
                difficulty, stats && difficulty?.Adaptive == true ? PartyLevel() : null);
            if (donor is { } choice)
                _battle.Load = Addressables.LoadAssetAsync<GSD2.BATTLE_DATA>((Il2CppSystem.String)("gsd2-classic-battle-battle-" + choice.Bank));
        }
        var state = _battle;
        if (state.Prepared) return true;
        int selected = state.Row;
        if (state.Load is { } load)
        {
            if (!load.IsDone && Time.realtimeSinceStartupAsDouble - state.Started < 10) return false;
            if (load.IsDone && load.Status == AsyncOperationStatus.Succeeded && load.Result is { } loaded &&
                state.Donor is { } donor && donor.Bank == loaded.id)
            {
                bank = loaded;
                selected = donor.Row;
            }
            else run.Trace("Encounter assets unavailable for " + state.Donor?.Bank + ". Keeping the original formation.");
        }
        if (state.Stats || bank.Pointer != state.Original.Pointer) Apply(state, bank, selected);
        state.Prepared = true;
        return true;
    }

    // Only force a previously random row for the duration of this native call.
    internal static GSD2.SYS_WORK? SupplyRow()
    {
        if (_battle is not { Prepared: true, UsedRandomRow: true } state || state.System.yobi[0] != 0 ||
            (state.Applied ?? state.Original).Pointer != state.System.battle_data?.Pointer) return null;
        state.System.yobi[0] = checked((byte)(state.Row + 1));
        return state.System;
    }

    private static bool IsRegularFormation(GSD2.MONSTER_PARTY_DATA? party) =>
        party is { party_flg: 0, monster_kazu: >= 1 and <= 6 } && party.data is
        {
            phase_start_func_index: 0, phase_end_func_index: 0, battle_end_func_index: 0, command_func_index: 0, battle_main_func_index: 0,
            be_data.command_num: 0
        };

    private static bool IsStoryBossFormation(string bank, GSD2.MONSTER_PARTY_DATA? formation)
    {
        var (start, end, main) = Gsd2EncounterPlan.StoryBossCallbacks(bank);
        return start != 0 && formation is { party_flg: 0x10000000, monster_kazu: 1 } &&
            formation.data is { phase_start_func_index: 0, phase_end_func_index: 0, command_func_index: 0, be_data.command_num: 0 } data &&
            data.battle_start_func_index == start && data.battle_end_func_index == end && data.battle_main_func_index == main;
    }

    private static int? PartyLevel()
    {
        var game = GSD2.OldSrcBase.game_work;
        if (game?.chara_data?.c_varia_dat is not { } fighters) return null;
        var living = new List<int>(6);
        var seen = new HashSet<int>();
        if (game.party_data?.party_cha_no is { } roles)
        {
            for (int slot = 0; slot < Math.Min(6, roles.Count); slot++)
            {
                int role = roles[slot];
                if (role > 0 && role < fighters.Count && seen.Add(role) &&
                    fighters[role] is { now_hp: > 0, level: >= 1 and <= 99 } fighter)
                    living.Add(fighter.level);
            }
        }
        int hero = Gsd2CharacterCatalog.ProtagonistId;
        int fallback = hero < fighters.Count && fighters[hero] is { level: >= 1 and <= 99 } riou ? riou.level : 1;
        return ToranEncounterPlan.MedianPartyLevel(living, fallback);
    }

    private static ToranEncounterPlan.Lineup Layout(GSD2.MONSTER_PARTY_DATA party) =>
        ToranEncounterPlan.Layout(party.monster_code.ToArray().Select(code => checked((byte)code)).ToArray());

    private static void Apply(Battle state, GSD2.BATTLE_DATA bank, int row)
    {
        var original = state.Original.monster_party[state.Row];
        var incoming = bank.monster_party[row];
        var local = Layout(original);
        var donor = Layout(incoming);
        bool changed = bank.Pointer != state.Original.Pointer;
        bool regular = Gsd2EncounterPlan.IsRegularBank(state.Original.id);
        if (changed && (original.party_flg != incoming.party_flg || original.monster_kazu != incoming.monster_kazu ||
            local.Shape != donor.Shape || regular && !IsRegularFormation(incoming)))
            throw new InvalidOperationException("Incompatible formation, flags or battle scripts.");
        var assets = bank.monster_data;
        var definitions = new Il2CppReferenceArray<GSD2.MONSTER_DATA>(assets.Count);
        var difficulty = state.Difficulty;
        bool expanded = state.Stats && difficulty is not null && (regular || IsStoryBossFormation(bank.id, incoming));
        bool legacy = state.Stats && difficulty is null;
        for (int i = 0; i < assets.Count; i++)
        {
            var actor = assets[i];
            if (actor is null) continue; // S2 uses direct one-based indices, including a null at zero.
            var basis = actor;
            int slot = Array.IndexOf(donor.Members, (byte)i);
            if (changed && slot >= 0)
                basis = state.Original.monster_data[local.Members[slot]] ?? throw new InvalidOperationException("Missing original combatant.");
            bool vary = expanded && slot >= 0;
            if (!vary && !legacy && basis.Pointer == actor.Pointer) { definitions[i] = actor; continue; }
            var copy = state.Copy(actor);
            byte[]? roll = legacy ? Gsd2EncounterPlan.Stats(state.Seed, basis.id) : null;
            copy.level = basis.level;
            copy.mochi_kin = basis.mochi_kin;
            copy.item_data = basis.item_data;
            copy.item_prob = basis.item_prob;
            copy.hp = roll is null ? basis.hp : ToranEncounterPlan.Stat(basis.hp, roll[0]);
            var values = basis.para.ToArray();
            if (roll is not null)
                for (int stat = 0; stat < values.Length; stat++) values[stat] = ToranEncounterPlan.Stat(values[stat], roll[stat + 1]);
            if (vary && difficulty is not null)
            {
                var seedRoll = ToranEncounterPlan.StoryRoll(state.Seed, basis.id, secondGame: true);
                var range = difficulty.StatsFor(state.PartyLevel);
                copy.level = ToranEncounterPlan.StoryLevel(difficulty, state.PartyLevel, basis.level, !regular, seedRoll[0]);
                copy.hp = ToranEncounterPlan.StoryStat(basis.hp, range, seedRoll[1], hp: true);
                for (int stat = 0; stat < values.Length; stat++)
                    values[stat] = ToranEncounterPlan.StoryStat(values[stat], range, seedRoll[stat + 2]);
            }
            copy.para = new Il2CppStructArray<ushort>(values);
            definitions[i] = copy;
        }
        var replacement = state.Copy(bank);
        replacement.monster_data = definitions;
        if (changed)
        {
            var party = state.Copy(incoming);
            party.item_no = original.item_no;
            // The engine retains the original row index for post-battle processing.
            var rows = new Il2CppReferenceArray<GSD2.MONSTER_PARTY_DATA>(state.Original.monster_party.Count);
            for (int i = 0; i < rows.Count; i++) rows[i] = party;
            replacement.monster_party = rows;
            replacement.monster_party_num = (uint)rows.Count;
            if (regular)
            {
                replacement.battle_field_data = state.Original.battle_field_data;
                replacement.is_battle_field_data = state.Original.is_battle_field_data;
            }
        }
        state.Applied = replacement;
        state.System.battle_data = replacement;
        state.Run.Trace($"Encounter {state.Original.id}[{state.Row}] -> {bank.id}[{row}], varied stats={legacy || expanded}.");
    }
}

[HarmonyPatch(typeof(GSD2.BattleChapter._Start_d__12), nameof(GSD2.BattleChapter._Start_d__12.MoveNext))]
internal static class Gsd2StoryEncounterStart
{
    [HarmonyPrefix]
    private static bool Prefix(GSD2.BattleChapter._Start_d__12 __instance, ref bool __result)
    {
        if (__instance.__1__state != 0) return true;
        try
        {
            if (Gsd2StoryEncounters.Ready(__instance.__4__this)) return true;
            __instance.__2__current = null;
            __result = true;
            return false;
        }
        catch (Exception error)
        {
            Gsd2StoryEncounters.Release();
            Gsd2Runtime.Current?.Trace("Encounter kept its original formation: " + error.Message);
            return true;
        }
    }
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleDataSetup))]
internal static class Gsd2StoryEncounterSelection
{
    [HarmonyPrefix]
    private static void Prefix(out GSD2.SYS_WORK? __state) => __state = Gsd2StoryEncounters.SupplyRow();

    [HarmonyFinalizer]
    private static void Finalizer(GSD2.SYS_WORK? __state)
    {
        if (__state is not null) __state.yobi[0] = 0;
    }
}

[HarmonyPatch(typeof(GSD2.BattleChapter), nameof(GSD2.BattleChapter.OnDestroy))]
internal static class Gsd2StoryEncounterExit
{
    [HarmonyPostfix]
    private static void Postfix(GSD2.BattleChapter __instance) => Gsd2StoryEncounters.Release(__instance);
}
