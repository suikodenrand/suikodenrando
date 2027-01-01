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

internal static partial class Gsd2StoryEncounters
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
        internal AsyncOperationHandle<GSD2.OPD_RES2>? EffectLoad;
        internal global::OPD_DATA[]? Effects;
        internal readonly Dictionary<int, (string Actor, string Local)> RewardIds = new();
        internal GSD2.BATTLE_DATA? Applied;
        internal bool Prepared;
        internal bool Variants;
        internal VariantBattle? Abilities;
        internal readonly Dictionary<int, ToranEncounterPlan.Tier> Tiers = new();
        internal readonly Dictionary<IntPtr, int> Colors = new();

        internal T Copy<T>(T originalAsset) where T : UnityObject
        {
            var copy = UnityObject.Instantiate(originalAsset.Cast<UnityObject>());
            Copies.Add(copy);
            copy.name = originalAsset.name;
            return copy.Cast<T>();
        }
    }

    private static Battle? _battle;

    private static Battle? Current => _battle is { Prepared: true } state && Gsd2Runtime.Current is { IsAdmitted: true } run &&
        ReferenceEquals(state.Run, run) && ReferenceEquals(state.Rules, run.CampaignRules) && state.Seed == run.CampaignSeed &&
        state.System.Pointer == GSD2.OldSrcBase.game_work?.sys_work?.Pointer &&
        (state.Applied ?? state.Original).Pointer == state.System.battle_data?.Pointer ? state : null;

    private static bool Regional(Battle state) => state.Run.Profile.Mode == "Shuffle" &&
        Gsd2EncounterPlan.IsRegularBank(state.Original.id) && ToranEncounterPlan.RegionalShuffle(state.Rules);

    internal static bool RegionalRewards => Current is { } state && Regional(state);

    internal static int? ExperiencePartyLevel => Current?.PartyLevel;
    // In v3, rarity follows the same local slot as the item, potch and original
    // battle stats. Earlier rules rolled with the incoming ID and keep that key.
    internal static string RewardKey(int index, GSD2.MONSTER_DATA actor) =>
        _battle is { RewardIds.Count: > 0 } state && state.RewardIds.TryGetValue(index, out var key) &&
        key.Actor == actor.id && Current is not null ? key.Local : actor.id;

    internal static ToranEncounterPlan.Tier TierFor(int code) =>
        Current?.Tiers.GetValueOrDefault(code) ?? ToranEncounterPlan.Tier.Ordinary;

    // BattleDataSetup copies the active definitions. A reward call for a
    // different actor reusing this code must not inherit a tier bonus.
    internal static ToranEncounterPlan.Tier RewardTier(int code, GSD2.MONSTER_DATA actor)
    {
        if (Current is not { } state || !state.Tiers.TryGetValue(code, out var tier))
            return ToranEncounterPlan.Tier.Ordinary;
        var active = (state.Applied ?? state.Original).monster_data;
        return active != null && (uint)code < active.Count && active[code] is { } expected &&
            !string.IsNullOrEmpty(expected.id) && expected.id == actor.id ? tier : ToranEncounterPlan.Tier.Ordinary;
    }

    internal static bool EmptyBossRewardAllowed => Current is { Variants: true } state &&
        Gsd2EncounterPlan.StoryBossCallbacks(state.Original.id, true).Start != 0 &&
        state.Original.monster_party[state.Row] is { item_no: 0, monster_kazu: 1 };

    internal static void Draw(GSD2.BattleManager manager)
    {
        if (_battle is not { Colors.Count: > 0 } || Current is not { } state) return;
        try
        {
            if (manager.battle_work is not { b_chara: { } actors, pm_data: { } combatants } work) return;
            int end = Math.Min(Math.Min(actors.Count, combatants.Count), work.pm_kazu);
            for (int slot = work.player_kazu; slot < end; slot++)
            {
                if (actors[slot] is { chara_id: > 0 } actor && combatants[slot]?.chara_id == actor.chara_id &&
                    state.Tiers.TryGetValue(actor.chara_id, out var tier) &&
                    actor.anime_xyz?.anime_sp is { data: { } art, opdSprite: { } view } sprite &&
                    state.Colors.ContainsKey(art.Pointer))
                    view.SetColor(ToranDiscoveryBattles.Highlight(sprite.color, tier, Time.realtimeSinceStartupAsDouble));
            }
        }
        catch (Exception error)
        {
            state.Colors.Clear();
            state.Run.Trace("Enemy tint unavailable: " + error.Message);
        }
    }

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
            try { foreach (var copy in state.Copies) UnityObject.Destroy(copy); }
            finally { ReleaseAssets(state); }
        }
    }

    private static void ReleaseAssets(Battle state)
    {
        state.Effects = null;
        try
        {
            if (state.EffectLoad is { } effects && effects.IsValid()) Addressables.Release<GSD2.OPD_RES2>(effects);
        }
        finally
        {
            state.EffectLoad = null;
            if (state.Load is { } handle && handle.IsValid()) Addressables.Release<GSD2.BATTLE_DATA>(handle);
            state.Load = null;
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
            bool shuffle = regular ? rules.ShuffleEnemies : rules.ShuffleBosses && Gsd2EncounterPlan.IsShuffleBoss(bank.id, rules.MoreBosses);
            bool supported = regular || Gsd2EncounterPlan.StoryBossCallbacks(bank.id, rules.StoryProfiles).Start != 0;
            bool stats = rules.UsesProfileStats
                ? supported && (!regular && rules.ScalesEndgameBosses || rules.WiderStats || rules.Difficulty != SevenSealsDifficulty.Original)
                : regular ? rules.ShuffleEnemyStats : rules.ShuffleBossStats && (difficulty is null ? Gsd2EncounterPlan.IsStatBoss(bank.id) : supported);
            bool variants = supported && rules.Variants(!regular);
            int? level = rules.GraduatedExperience || stats && (rules.UsesProfileStats ? !regular && rules.ScalesEndgameBosses : difficulty?.Adaptive == true)
                ? PartyLevel() : null;
            if (!shuffle && !stats && !variants)
            {
                if (rules.GraduatedExperience)
                    _battle = new(run, chapter, system, bank, 0, false, false, null, null, level) { Prepared = true };
                return true;
            }
            if (bank.monster_party is not { Count: > 0 and <= 255 } rows || system.yobi is not { Count: > 0 } request) return true;
            // BattleDataSetup selects a one-based formation from yobi[0], or rolls
            // get_rand_maxlimit(count - 1) when it is zero. Draw that same roll once
            // so its formation assets can load before BattleChapter.Start selects a scene.
            int row = request[0] == 0 ? GSD2.OldSrcBase.get_rand_maxlimit(rows.Count - 1) : Math.Min(request[0], rows.Count) - 1;
            if ((uint)row >= rows.Count) return true;
            var source = rows[row];
            Gsd2EncounterPlan.Formation? donor = null;
            if (regular && !IsRegularFormation(source)) variants = stats = shuffle = false;
            if (regular && (stats || variants) && difficulty is not null && !Gsd2EncounterPlan.MatchesRegularRow(bank.id, row, Layout(source).Shape))
                variants = stats = false;
            if (!regular && difficulty is not null && !IsStoryBossFormation(bank.id, source, rules.StoryProfiles)) variants = stats = false;
            if (shuffle && regular && bank.monster_data is { Count: > 1 } actors && actors[1] is { } first)
            {
                var local = Layout(source);
                donor = rules.MixedFormations && ToranEncounterPlan.RegionalShuffle(rules) && run.Profile.Mode == "Shuffle"
                    ? Gsd2EncounterPlan.BalancedRegular(run.CampaignSeed, bank.id, first.id, row, local, code => actors[code].level)
                    : Gsd2EncounterPlan.Regular(run.CampaignSeed, bank.id, first.id, row, local.Shape, rules.MixedFormations);
            }
            else if (shuffle && !regular) donor = Gsd2EncounterPlan.Boss(run.CampaignSeed, bank.id, rules.MoreBosses);
            _battle = new(run, chapter, system, bank, row, request[0] == 0, stats, donor, difficulty, level) { Variants = variants };
            if (donor is { } choice)
            {
                _battle.Load = Addressables.LoadAssetAsync<GSD2.BATTLE_DATA>((Il2CppSystem.String)("gsd2-classic-battle-battle-" + choice.Bank));
                if (!regular && BossPacks.TryGetValue(choice.Bank, out var pack))
                    _battle.EffectLoad = Addressables.LoadAssetAsync<GSD2.OPD_RES2>((Il2CppSystem.String)("gsd2-classic-boss_res-" + pack.Name));
            }
        }
        var state = _battle;
        if (state.Prepared) return true;
        if (state.Donor is { } owner && Gsd2EncounterPlan.IsShuffleBoss(bank.id, true))
            return PrepareBoss(state, owner);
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
        if (state.Stats || state.Variants || bank.Pointer != state.Original.Pointer) Apply(state, bank, selected);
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

    // S2 moves carry their own power as well as the definition's POW/MAG.
    // Unity's object copy can share managed children, so replace the entire list
    // and clone every modified move before publishing the encounter.
    private static void ScaleMoves(GSD2.MONSTER_DATA copy, GSD2.MONSTER_DATA actor, bool boss,
        bool scalePower, bool customBoss, ToranEncounterPlan.EnemyBoost boost)
    {
        if (actor.attack_data is not { Count: 4 } moves) return;
        Il2CppReferenceArray<GSD2.MONSTER_ATTACK_DATA>? result = null;
        for (int i = 0; i < moves.Count; i++)
        {
            var move = moves[i];
            if (move is null || move.attack == 0 || move.attack_prob == 0) continue;
            // For Custom use the damage branch of CalcMonsterDamage. Type 2 includes
            // physical specials such as Bone Dragon's bite. Keep the native action type.
            byte curve = customBoss ? (byte)((move.attack_zokusei & 0x10) != 0 ? 1 : 2) : move.attack_type;
            ushort power = scalePower
                ? ToranEncounterPlan.MovePower(move.attack, actor.level, copy.level, boss, curve, move.attack_zokusei)
                : move.attack;
            power = boost.Move(power, copy.level, move.attack_type, move.attack_zokusei,
                move.kaisu != 0 || (move.attack_seishitsu & 0xe00) != 0);
            if (power == move.attack) continue;
            result ??= new Il2CppReferenceArray<GSD2.MONSTER_ATTACK_DATA>(moves.ToArray());
            result[i] = new GSD2.MONSTER_ATTACK_DATA
            {
                attack = power,
                attack_type = move.attack_type,
                attack_prob = move.attack_prob,
                kaisu = move.kaisu,
                tech = move.tech,
                status = move.status,
                status_prob = move.status_prob,
                attack_zokusei = move.attack_zokusei,
                attack_seishitsu = move.attack_seishitsu,
                attack_func_index = move.attack_func_index,
                attack_disp_func_index = move.attack_disp_func_index
            };
        }
        if (result is not null) copy.attack_data = result;
    }

    private static bool IsRegularFormation(GSD2.MONSTER_PARTY_DATA? party) =>
        party is { party_flg: 0, monster_kazu: >= 1 and <= 6 } && party.data is
        {
            phase_start_func_index: 0, phase_end_func_index: 0, battle_end_func_index: 0, command_func_index: 0, battle_main_func_index: 0,
            be_data.command_num: 0
        };

    private static bool IsStoryBossFormation(string bank, GSD2.MONSTER_PARTY_DATA? formation, bool more)
    {
        var (start, end, main) = Gsd2EncounterPlan.StoryBossCallbacks(bank, more);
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
        bool extendedPair = state.Rules.MoreBosses && changed &&
            (bank.id == Gsd2EncounterPlan.AdditionalBoss || state.Original.id == Gsd2EncounterPlan.AdditionalBoss);
        if (changed && (original.party_flg != incoming.party_flg || original.monster_kazu != incoming.monster_kazu ||
            !ToranEncounterPlan.CompatibleShape(local.Shape, donor.Shape, regular && state.Rules.MixedFormations) || regular && !IsRegularFormation(incoming)))
            throw new InvalidOperationException("Incompatible formation, flags or battle scripts.");
        var assets = bank.monster_data;
        state.Abilities = null;
        bool allow = state.Rules.VariantAbilities && state.Variants;
        int area = allow ? local.Members.Min(id => (int)state.Original.monster_data[id].level) : 0;
        bool regional = state.Run.Profile.Mode == "Shuffle" && ToranEncounterPlan.RegionalShuffle(state.Rules);
        bool scaleSpecies = changed && regional;
        // Custom rolls its own stats, but S2 also stores power on each move.
        // Even a scripted slot that skips stat rolls can receive a higher-level boss.
        bool customBoss = changed && !regular && state.Run.Profile.Mode == "Shuffle" &&
            state.Rules.StoryProfiles && state.Rules.Difficulty == SevenSealsDifficulty.Custom;
        var definitions = new Il2CppReferenceArray<GSD2.MONSTER_DATA>(assets.Count);
        var difficulty = state.Difficulty;
        bool qualified = regular || IsStoryBossFormation(bank.id, incoming, state.Rules.StoryProfiles);
        bool expanded = state.Stats && difficulty is not null && qualified;
        bool legacy = state.Stats && difficulty is null;
        for (int i = 0; i < assets.Count; i++)
        {
            var actor = assets[i];
            if (actor is null) continue; // S2 uses direct one-based indices, including a null at zero.
            var basis = actor;
            int slot = ToranEncounterPlan.SourceSlot(local, donor, i - 1);
            if (changed && slot >= 0)
                basis = state.Original.monster_data[slot + 1] ?? throw new InvalidOperationException("Missing original combatant.");
            bool vary = expanded && slot >= 0;
            var tier = state.Variants && qualified && slot >= 0 && actor.opd_data is not null
                ? ToranEncounterPlan.Variant(state.Seed, true, state.Original.id, state.Row, actor.id)
                : ToranEncounterPlan.Tier.Ordinary;
            if (!vary && !legacy && basis.Pointer == actor.Pointer && tier == ToranEncounterPlan.Tier.Ordinary) { definitions[i] = actor; continue; }
            var copy = state.Copy(actor);
            byte[]? roll = legacy ? Gsd2EncounterPlan.Stats(state.Seed, basis.id) : null;
            copy.level = basis.level;
            copy.mochi_kin = basis.mochi_kin;
            copy.item_data = basis.item_data;
            copy.item_prob = basis.item_prob;
            if (changed && slot >= 0 && state.Rules.StoryProfiles)
                state.RewardIds.Add(i, (actor.id, basis.id));
            copy.hp = roll is null ? basis.hp : ToranEncounterPlan.Stat(basis.hp, roll[0]);
            var values = basis.para.ToArray();
            if (roll is not null)
                for (int stat = 0; stat < values.Length; stat++) values[stat] = ToranEncounterPlan.Stat(values[stat], roll[stat + 1]);
            if (vary && state.Rules.UsesProfileStats)
            {
                var profile = ToranEncounterPlan.SecondProfile(state.Rules, state.Seed, basis.id, basis.level, basis.hp,
                    values, !regular, state.PartyLevel);
                copy.level = profile.Level;
                copy.hp = profile.Stats[0];
                Array.Copy(profile.Stats, 1, values, 0, values.Length);
            }
            else if (vary && difficulty is not null)
            {
                var seedRoll = ToranEncounterPlan.StoryRoll(state.Seed, basis.id, secondGame: true);
                var range = difficulty.StatsFor(state.PartyLevel);
                copy.level = ToranEncounterPlan.StoryLevel(difficulty, state.PartyLevel, basis.level, !regular, seedRoll[0]);
                copy.hp = ToranEncounterPlan.StoryStat(basis.hp, range, seedRoll[1], hp: true);
                for (int stat = 0; stat < values.Length; stat++)
                    values[stat] = ToranEncounterPlan.StoryStat(values[stat], range, seedRoll[stat + 2]);
            }
            bool scaledMoves = customBoss && slot >= 0 && actor.level is >= 1 and <= 99 && copy.level is >= 1 and <= 99;
            if (scaleSpecies && slot >= 0 && actor.para is { Count: 7 } nativeStats && actor.level is >= 1 and <= 99)
            {
                var scaled = ToranEncounterPlan.SpeciesStats(state.Rules, state.Seed, actor.id,
                    actor.level, copy.level, actor.hp, nativeStats.ToArray(), true, !regular, state.PartyLevel);
                copy.hp = scaled[0];
                Array.Copy(scaled, 1, values, 0, values.Length);
                scaledMoves = true;
            }
            else if (state.Rules.UsesProfileStats && actor.Pointer != basis.Pointer)
            {
                values[0] = actor.para[0];
                values[1] = actor.para[1];
            }
            var boost = regional && vary && regular && copy.level is >= 1 and <= 99
                ? ToranEncounterPlan.EnemyBonuses(state.Rules, state.Seed, actor.id, false, second: true) : default;
            if (boost != default) copy.hp = boost.Apply(copy.hp, values, copy.level);
            if (scaledMoves || boost != default) ScaleMoves(copy, actor, !regular, scaledMoves, customBoss, boost);
            if (tier != ToranEncounterPlan.Tier.Ordinary)
            {
                state.Tiers[i] = tier;
                if (allow)
                    (state.Abilities ??= new()).Assign(i, ToranEncounterPlan.AbilityFor(true, tier, state.Seed,
                        true, state.Original.id, state.Row, actor.id, area, !regular, original.monster_kazu > 1, HasNormalAttack(actor)));
                state.Colors[actor.opd_data!.Pointer] = ToranEncounterPlan.VariantColor(tier);
                int limit = ToranEncounterPlan.HpLimit(state.Rules, !regular, state.PartyLevel, true);
                copy.hp = ToranEncounterPlan.VariantStat(copy.hp, tier, true, limit);
                copy.mochi_kin = (ushort)ToranEncounterPlan.VariantPotch(copy.mochi_kin, tier, ushort.MaxValue);
                for (int stat = 2; stat < values.Length; stat++)
                    values[stat] = ToranEncounterPlan.VariantStat(values[stat], tier, false, 999);
            }
            copy.para = new Il2CppStructArray<ushort>(values);
            definitions[i] = copy;
        }
        var replacement = state.Copy(bank);
        replacement.monster_data = definitions;
        if (changed)
        {
            var party = state.Copy(extendedPair ? original : incoming);
            party.item_no = original.item_no;
            if (!regular && !extendedPair) party.data = ControllerWithStoryEnd(incoming.data, original.data);
            // The engine retains the original row index for post-battle processing.
            var rows = new Il2CppReferenceArray<GSD2.MONSTER_PARTY_DATA>(state.Original.monster_party.Count);
            for (int i = 0; i < rows.Count; i++) rows[i] = party;
            replacement.monster_party = rows;
            replacement.monster_party_num = (uint)rows.Count;
            if (regular || extendedPair)
            {
                replacement.battle_field_data = state.Original.battle_field_data;
                replacement.is_battle_field_data = state.Original.is_battle_field_data;
            }
            else
            {
                // BattleLoader has already requested the story's HD scene. BattleChapter.Start
                // waits on this ID and GroundPreInit activates it. Keep the incoming boss's
                // field callbacks and classic assets on a private copy for this battle only.
                var field = state.Copy(bank.battle_field_data);
                field.hd_field_id = state.Original.battle_field_data.hd_field_id;
                replacement.battle_field_data = field;
            }
        }
        state.Applied = replacement;
        state.System.battle_data = replacement;
        state.Run.Trace($"Encounter {state.Original.id}[{state.Row}] -> {bank.id}[{row}], varied stats={legacy || expanded}.");
    }
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleDraw))]
internal static class Gsd2StoryPalette
{
    [HarmonyPostfix]
    private static void Postfix(GSD2.BattleManager __instance) => Gsd2StoryEncounters.Draw(__instance);
}

[HarmonyPatch(typeof(GSD2.BattleChapter._Start_d__12), nameof(GSD2.BattleChapter._Start_d__12.MoveNext))]
internal static class Gsd2StoryEncounterStart
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD2.BattleChapter._Start_d__12 __instance, ref bool __result)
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
    internal static void Postfix(GSD2.BattleChapter __instance) => Gsd2StoryEncounters.Release(__instance);
}
