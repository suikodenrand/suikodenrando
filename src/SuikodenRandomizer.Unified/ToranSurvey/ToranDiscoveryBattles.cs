extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityObject = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    private sealed class Encounter(AvatarRuntime campaign, GSD1.BATTLE_DATA owner, GSD1.VIL_BATTLE_SO source,
        int row, ToranEncounterPlan.Encounter? donor, bool stats)
    {
        internal readonly AvatarRuntime Campaign = campaign;
        internal readonly string Seed = campaign.CampaignSeed;
        internal readonly GSD1.BATTLE_DATA Owner = owner;
        internal readonly GSD1.VIL_BATTLE_SO Source = source;
        internal readonly int Row = row;
        internal readonly ToranEncounterPlan.Encounter? Donor = donor;
        internal readonly bool Stats = stats;
        internal Dictionary<IntPtr, int>? Colors;
        internal bool Modern;
        internal byte[]? Patrol;
        internal bool StoryBoss;
        internal bool OpenNeclord;
        internal int Stars;
        internal int Seals;
        internal EncounterDifficulty? Difficulty;
        internal int? PartyLevel;
        internal int? ExperienceLevel;
        internal bool Training;
        internal readonly OpenWorldOptions Rules = campaign.CampaignRules;
        internal readonly OpenWorldDropPlan? Drops = campaign.CampaignRules.ShuffleEnemyDrops || campaign.CampaignRules.ShuffleDropRarity || campaign.Discovery?.Seals.ReusableTalisman == true
            ? new OpenWorldDropPlan(campaign.CampaignSeed, campaign.Discovery?.Seals.ReusableTalisman == true) : null;
        internal readonly double Started = Time.realtimeSinceStartupAsDouble;
        internal readonly IntPtr Chapter = GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero;
        internal readonly List<UnityObject> Copies = new();
        internal AsyncOperationHandle<GSD1.VIL_BATTLE_SO>? Load;
        internal GSD1.VIL_BATTLE_SO? Ground;

        internal bool Owns(AvatarRuntime? campaign, GSD1.BATTLE_DATA? owner, int requestedRow, IntPtr chapter) =>
            ReferenceEquals(Campaign, campaign) && campaign is not null && Seed == campaign.CampaignSeed && ReferenceEquals(Rules, campaign.CampaignRules) && Owner.Pointer == owner?.Pointer &&
            (Chapter == IntPtr.Zero || Chapter == chapter) && ((uint)requestedRow < Source.monster_party.Count ? requestedRow : 0) == Row;

        internal T Copy<T>(T sourceAsset) where T : UnityObject
        {
            var asset = UnityObject.Instantiate(sourceAsset.Cast<UnityObject>());
            Copies.Add(asset);
            asset.name = sourceAsset.name;
            return asset.Cast<T>();
        }
    }

    private static Encounter? _current;

    static partial void IdentifyWorld(AvatarRuntime campaign, GSD1.BATTLE_DATA owner, ref bool modern, ref int stars);

    internal static void LeaveChapter(GSD1.BattleChapter chapter)
    {
        if (_current is { } state && (state.Chapter == IntPtr.Zero || state.Chapter == chapter.Pointer)) Release();
    }

    internal static GSD1.VIL_BATTLE_SO? OriginalGround(GSD1.BATTLE_DATA owner) =>
        _current is { Ground: { } edited } state && state.Owner.Pointer == owner.Pointer &&
            owner.battle_ground?.Pointer == edited.Pointer ? state.Source : owner.battle_ground;

    // Use the same living roster that entered this fight, even after KOs or a delayed donor load.
    internal static int? ExperiencePartyLevel(AvatarRuntime campaign) =>
        _current is { Ground: not null } state && ReferenceEquals(state.Campaign, campaign) &&
        ReferenceEquals(state.Rules, campaign.CampaignRules) && state.Seed == campaign.CampaignSeed &&
        state.Owner.Pointer == GSD1.OldSrcBase.game_work?.battle_data?.Pointer ? state.ExperienceLevel : null;

    internal static void Release()
    {
        var state = _current;
        if (state is null) return;
        _current = null;
        try
        {
            if (state.Ground is { } edited && state.Owner.battle_ground?.Pointer == edited.Pointer)
                state.Owner.battle_ground = state.Source;
        }
        finally
        {
            foreach (var asset in state.Copies) UnityObject.Destroy(asset);
            if (state.Load is { } lease && lease.IsValid()) Addressables.Release<GSD1.VIL_BATTLE_SO>(lease);
        }
    }

    // BattleBase.battle allocates the battle work, converts battle_ground, resolves all
    // monster action delegates and selects GAME_WORK.war_no before advancing the game step.
    // Keep that step in place while the donor loads, before native work is allocated.
    internal static bool Ready()
    {
        var campaign = AvatarRuntime.Current is { IsAdmitted: true } runtime ? runtime : null;
        if (campaign is null && _current is null) return true;
        var game = GSD1.OldSrcBase.game_work;
        var owner = game?.battle_data;
        var source = owner?.battle_ground;
        if (_current is { } old)
        {
            var chapter = GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero;
            bool owned = old.Owns(campaign, owner, game?.war_no ?? 0, chapter);
            if (owned && old.Ground is { } applied && applied.Pointer == source?.Pointer) return true;
            if (!owned || old.Source.Pointer != source?.Pointer)
            {
                Release();
                source = owner?.battle_ground;
            }
        }
        if (campaign is null || owner is null || source is null || source.monster_party is not { Count: > 0 } formations)
            return true;
        if (_current is null)
        {
            // Match the game's fallback to formation zero for a missing or out-of-range index.
            int row = (uint)game!.war_no < formations.Count ? game.war_no : 0;
            var original = formations[row];
            if (original is null || original.monster_kazu is < 1 or > 6) return true;
            bool regular = original.party_flg == 100;
            var options = campaign.CampaignRules;
            bool modern = false;
            int stars = 0;
            IdentifyWorld(campaign, owner, ref modern, ref stars);
            bool story = campaign.Discovery is null && !modern;
            bool guard = modern && options.SevenSealsV7 && campaign.Discovery?.Liberation is null && stars == 0 &&
                row == 0 && ToranEncounterPlan.PalaceGuardBank(source.id) && PalaceFormation(source, original);
            var difficulty = modern || story ? ((regular || guard) && stars == 0 ? options.EnemyDifficulty : options.BossDifficulty) : null;
            bool training = modern && difficulty is not null && regular && stars == 0 && ToranEncounterPlan.IsTraining(source.id, row);
            bool ordinaryCallbacks = (modern || options.ShuffleEnemies || story && difficulty is not null) && OrdinaryCallbacks(original);
            bool color = modern && regular && stars == 0 && !ToranEncounterPlan.IsStatBoss(source.id) &&
                ordinaryCallbacks;
            bool stats = stars != 0 || ToranEncounterPlan.VaryStats(options, regular || guard, source.id);
            byte[]? patrol = null;
            if (guard && options.ShuffleEnemies && game.tmpEventFlagS is { Count: > 27 } flags)
                patrol = ToranEncounterPlan.PalacePatrol(campaign.CampaignSeed, source.id, (flags[26] >> 4) | (flags[27] << 4));
            if (story && difficulty is not null && !ordinaryCallbacks) stats = false;
            ToranEncounterPlan.Encounter? donor = null;
            if (regular && !training && options.ShuffleEnemies && ordinaryCallbacks && source.monster_data is { Count: > 0 } actors)
                donor = ToranEncounterPlan.Regular(campaign.CampaignSeed, source.id, actors[0].id, original.id, Layout(original).Shape);
            else if (!regular && !guard && stars == 0)
                donor = ToranEncounterPlan.SelectBoss(options, campaign.CampaignSeed, source.id, modern);
            // Castle Neclord's opening callback normally removes his defensive trait after
            // Viktor's scripted attack. Without the native Viktor actor it returns early,
            // leaving the trait on. Give only the restored Seven Seals encounter its
            // original post-opening trait, independently of stats/drop options.
            bool openNeclord = modern && stars == 0 && campaign.Discovery is { Liberation: null, Boss.NeclordPending: true } run &&
                ToranOpenParty.Enabled(run) && source.id == "ve3_map_20_battle_01" && row == 0 &&
                original.data?.function_index is { Count: 7 } callbacks && callbacks[0] == 684 &&
                source.monster_data is { Count: 1 } definitions && definitions[0] is { id: "ve3_map_20_battle_01_monster_data_00", seishitsu_flg: 0xc004 };
            bool snapshot = modern && options.SevenSealsV10 && options.GraduatedExperience;
            bool scaleBoss = modern && options.ScalesEndgameBosses && stats && stars == 0 && !regular && !guard;
            bool unchanged = !color && !stats && donor is null && patrol is null && !options.ShuffleEnemyDrops &&
                !options.ShuffleDropRarity && campaign.Discovery?.Seals.ReusableTalisman != true && !openNeclord;
            if (unchanged && !snapshot) return true;
            bool adaptive = stats && !training && difficulty?.Adaptive == true && (!options.UsesProfileStats || stars != 0);
            int? median = null;
            if (snapshot || adaptive || scaleBoss)
            {
                try { median = PartyLevel(campaign); }
                catch (InvalidOperationException e) when (!adaptive)
                {
                    // Scripted battles may lack a resident layout. Keep their lineup and native XP.
                    campaign.Trace("No party level snapshot: " + e.Message);
                }
            }
            _current = new(campaign, owner, source, row, donor, stats)
            {
                Modern = modern,
                Patrol = patrol,
                StoryBoss = story && !regular,
                Stars = stars,
                Seals = options.SevenSealsV8 && stars != 0 && campaign.Discovery is { } journey
                    ? LiberationSealPlan.Count(journey.SealMask) : 0,
                Colors = color ? new() : null,
                OpenNeclord = openNeclord,
                Difficulty = difficulty,
                Training = training,
                PartyLevel = adaptive ? median ?? 1 : scaleBoss ? median : null,
                ExperienceLevel = snapshot ? median : null
            };
            if (unchanged)
            {
                _current.Ground = source;
                return true;
            }
            if (donor is { } choice)
                _current.Load = Addressables.LoadAssetAsync<GSD1.VIL_BATTLE_SO>(
                    (Il2CppSystem.String)("gsd1-classic-battle-" + choice.Bank));
        }
        var state = _current;
        var bank = state.Source;
        int selected = state.Row;
        if (state.Load is { } load)
        {
            if (!load.IsDone && Time.realtimeSinceStartupAsDouble - state.Started < 10) return false;
            if (load.IsDone && load.Status == AsyncOperationStatus.Succeeded && load.Result is { } loaded &&
                state.Donor is { } donor && loaded.id == donor.Bank)
            {
                bank = loaded;
                selected = donor.Row;
            }
            else
            {
                campaign.Trace("Battle assets unavailable for " + state.Donor?.Bank + "; using the original formation.");
                if (!state.Stats && state.Drops is null && state.Colors is null && state.ExperienceLevel is null) { Release(); return true; }
            }
        }
        Apply(state, bank, selected);
        return true;
    }

    private static int? PartyLevel(AvatarRuntime campaign)
    {
        var game = GSD1.OldSrcBase.game_work;
        if (game?.player_base is not { } records || game.party_data?.chara_code is not { } codes) return null;
        var active = campaign.ActiveResidentSlots().Select(slot => (int)codes[slot]).ToHashSet();
        var living = new List<int>(active.Count);
        int tir = 0;
        for (int index = 0; index < records.Count; index++)
        {
            var fighter = records[index];
            if (fighter is null || fighter.level is < 1 or > 99) continue;
            if (fighter.chara_no == CombatCatalog.TirId) tir = fighter.level;
            if (fighter.hp > 0 && active.Remove(fighter.chara_no)) living.Add(fighter.level);
        }
        return living.Count == 0 && tir == 0 ? null : ToranEncounterPlan.MedianPartyLevel(living, tir);
    }

    internal static Color Tint(Color current, int rgb) =>
        new(current.r * (rgb >> 16) / 255f, current.g * ((rgb >> 8) & 255) / 255f,
            current.b * (rgb & 255) / 255f, current.a);

    internal static void DrawEnemyColors()
    {
        if (_current is not { Ground: { } ground, Colors: { Count: > 0 } colors } state ||
            !ReferenceEquals(state.Campaign, AvatarRuntime.Current) || !state.Campaign.IsAdmitted) return;
        try
        {
            if (GSD1.OldSrcBase.game_work?.battle_data is not { } owner || owner.Pointer != state.Owner.Pointer ||
                owner.battle_ground?.Pointer != ground.Pointer || GSD1.BattleBase.battle_work?.b_chara is not { } actors) return;
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i]?.anime_sp is not { opd_data: { } art, opd_sprite: { } view } sprite ||
                    !colors.TryGetValue(art.Pointer, out int rgb)) continue;
                // The native animation supplies the untinted color, including fades and flashes, on every draw.
                view.SetColor(Tint(sprite.color, rgb));
            }
        }
        catch (Exception e)
        {
            state.Colors = null;
            state.Campaign.Trace("Enemy tint unavailable: " + e.Message);
        }
    }

    internal static bool CompatibleBossBank(GSD1.VIL_BATTLE_SO bank, int row)
    {
        if (row != 0 || !ToranEncounterPlan.IsCompatibleBoss(bank.id, expanded: true) ||
            bank.monster_party is not { Count: > 0 } rows || rows[row] is not { monster_kazu: 1, party_flg: -1073741824 } party ||
            !OrdinaryCallbacks(party) || party.monster_code is not { Count: 6 } positions ||
            bank.monster_data is not { Count: > 0 } definitions) return false;
        int code = ToranEncounterPlan.BossActorCode(bank.id);
        return positions[0] == code && positions.ToArray().Skip(1).All(x => x == 0) &&
            code <= definitions.Count && definitions[code - 1]?.id == ToranEncounterPlan.BossActorId(bank.id);
    }

    private static bool PalaceFormation(GSD1.VIL_BATTLE_SO bank, GSD1.MONSTER_PARTY_DATA_SO party)
    {
        if (party.party_flg != int.MinValue || !OrdinaryCallbacks(party) || bank.monster_party.Count != 1 ||
            bank.monster_data is not { Count: 5 } actors || party.monster_code is not { Count: 6 } codes) return false;
        for (int i = 0; i < 3; i++)
            if (actors[i]?.id != "vad_map_00_battle_00_monster_data_0" + i) return false;
        return bank.id == "vad_map_01_battle_01"
            ? party.monster_kazu == 4 && codes.ToArray().AsSpan().SequenceEqual((ReadOnlySpan<byte>)[2, 2, 2, 0, 1, 0])
            : party.monster_kazu == 5 && codes.ToArray().AsSpan().SequenceEqual((ReadOnlySpan<byte>)[2, 1, 2, 1, 0, 1]);
    }

    private static bool OrdinaryCallbacks(GSD1.MONSTER_PARTY_DATA_SO party)
    {
        if (party.data?.function_index is not { Count: 7 } callbacks) return false;
        for (int i = 0; i < callbacks.Count; i++)
            if (callbacks[i] != 0) return false;
        return true;
    }

    private static ToranEncounterPlan.Lineup Layout(GSD1.MONSTER_PARTY_DATA_SO party)
    {
        if (party.monster_code is not { Count: 6 } positions) throw new InvalidOperationException("Invalid enemy positions.");
        var codes = new byte[6];
        for (int i = 0; i < codes.Length; i++) codes[i] = positions[i];
        return ToranEncounterPlan.Layout(codes);
    }

    private static void Apply(Encounter state, GSD1.VIL_BATTLE_SO bank, int row)
    {
        var original = state.Source.monster_party[state.Row];
        var lineup = bank.monster_party[row];
        var localLayout = Layout(original);
        var donorLayout = state.Patrol is { } patrol ? ToranEncounterPlan.Layout(patrol) : Layout(lineup);
        bool replaceLineup = bank.Pointer != state.Source.Pointer || state.Patrol is not null;
        // In the expanded pool, match the exact solo formation, not merely a
        // bank name or the first monster definition. Never transplant a callback.
        if (state.Modern && state.Rules.ExpandedBossPool && original.party_flg != 100 && bank.Pointer != state.Source.Pointer &&
            (!CompatibleBossBank(state.Source, state.Row) || !CompatibleBossBank(bank, row)))
            throw new InvalidOperationException("Expanded boss formation metadata did not match.");
        if (lineup.monster_kazu != original.monster_kazu || lineup.party_flg != original.party_flg ||
            localLayout.Shape != donorLayout.Shape)
            throw new InvalidOperationException("Incompatible encounter shape or battle flags.");
        var originals = state.Source.monster_data;
        var incoming = bank.monster_data;
        if (state.Colors is { } colors && OrdinaryCallbacks(lineup) && !ToranEncounterPlan.IsStatBoss(bank.id))
        {
            foreach (int code in donorLayout.Members)
            {
                if (code <= incoming.Count && incoming[code - 1] is { opd_data: { } art } monster &&
                    !string.IsNullOrEmpty(monster.id))
                {
                    int rgb = ToranEncounterPlan.EnemyColor(state.Seed, monster.id);
                    if (rgb != 0xffffff) colors.TryAdd(art.Pointer, rgb);
                }
            }
        }
        if (!replaceLineup && !state.Stats && state.Drops is null && !state.OpenNeclord)
        {
            state.Ground = state.Source;
            return;
        }
        var definitions = new Il2CppReferenceArray<GSD1.MONSTER_DATA_SO>(incoming.Count);
        var storyDifficulty = state.Stats && !state.Modern && OrdinaryCallbacks(lineup) ? state.Difficulty : null;
        for (int i = 0; i < incoming.Count; i++)
        {
            var source = incoming[i];
            if (source is null) throw new InvalidOperationException("Missing native monster definition.");
            var basis = source;
            int slot = ToranEncounterPlan.SourceSlot(localLayout, donorLayout, i);
            if (replaceLineup && slot >= 0)
            {
                // The encounter slot owns its level, HP and loot. The incoming
                // monster supplies its AI and, from v9, its own attack stats.
                basis = originals[slot];
            }
            bool varyStory = storyDifficulty is not null && slot >= 0;
            bool varyLegacy = state.Stats && state.Difficulty is null && !state.Modern;
            if (source.Pointer == basis.Pointer && !varyStory && !varyLegacy && !(state.Stats && state.Modern) &&
                state.Drops is null && !state.OpenNeclord) { definitions[i] = source; continue; }
            var copy = state.Copy(source);
            if (state.OpenNeclord) copy.seishitsu_flg = 0x4004; // Same write as native vic_party_func02, without requiring its story cast.
            var roll = varyLegacy ? ToranEncounterPlan.StatRoll(state.Seed, basis.id) : null;
            copy.level = basis.level;
            copy.mochi_kin = basis.mochi_kin;
            copy.item = basis.item;
            if (state.Drops is { } drops && basis.item is { Count: 6 } nativeItems)
            {
                var pairs = nativeItems.ToArray();
                drops.Apply(basis.id, pairs, state.Rules.ShuffleEnemyDrops, state.Rules.ShuffleDropRarity);
                copy.item = new Il2CppStructArray<byte>(pairs);
            }
            copy.hp = roll is null ? basis.hp : ToranEncounterPlan.Stat(basis.hp, roll[0]);
            var values = basis.noryoku;
            var attributes = new Il2CppStructArray<ushort>(values.Count);
            for (int stat = 0; stat < values.Count; stat++)
                attributes[stat] = roll is null ? values[stat] : ToranEncounterPlan.Stat(values[stat], roll[stat + 1]);
            if (state.Modern && state.Stats)
            {
                ushort[] native = [basis.hp, .. values.ToArray()];
                var varied = ToranEncounterPlan.CampaignStrength(state.Rules, state.Seed, basis.id, basis.level, native,
                    state.Stars, state.Difficulty, state.PartyLevel, state.Training, state.Seals);
                copy.level = varied.Level;
                copy.hp = varied.Stats[0];
                for (int stat = 0; stat < values.Count; stat++) attributes[stat] = varied.Stats[stat + 1];
            }
            else if (varyStory && storyDifficulty is not null)
            {
                var seedRoll = ToranEncounterPlan.StoryRoll(state.Seed, basis.id, secondGame: false);
                var range = storyDifficulty.StatsFor(state.PartyLevel);
                copy.level = ToranEncounterPlan.StoryLevel(storyDifficulty, state.PartyLevel, basis.level, state.StoryBoss, seedRoll[0]);
                copy.hp = ToranEncounterPlan.StoryStat(basis.hp, range, seedRoll[1], hp: true);
                for (int stat = 0; stat < values.Count; stat++)
                    attributes[stat] = ToranEncounterPlan.StoryStat(values[stat], range, seedRoll[stat + 2]);
            }
            if (state.Modern && state.Rules.SevenSealsV9 && source.Pointer != basis.Pointer)
            {
                // Apply after stat rolls, including when only the lineup is shuffled.
                // Always take these values from the incoming actor, never its local slot.
                var originalStats = source.noryoku;
                for (int index = 0; index < attributes.Count; index++)
                    if (ToranEncounterPlan.IsAttackAttribute(index)) attributes[index] = originalStats[index];
            }
            copy.noryoku = attributes;
            definitions[i] = copy;
        }
        var ground = state.Copy(state.Source);
        ground.monster_data = definitions;
        if (replaceLineup)
        {
            var replacement = state.Copy(lineup);
            if (state.Patrol is { } codes) replacement.monster_code = new Il2CppStructArray<byte>(codes);
            replacement.item_no = original.item_no;
            // Native code retains the source formation index. Keep it valid even when
            // the donor's original bank held a different number of formations.
            var formations = new Il2CppReferenceArray<GSD1.MONSTER_PARTY_DATA_SO>(state.Source.monster_party.Count);
            for (int i = 0; i < formations.Count; i++) formations[i] = replacement;
            ground.monster_party = formations;
        }
        // Publish only after every definition, resource and index is ready.
        state.Ground = ground;
        state.Owner.battle_ground = ground;
        bool variedStats = state.Stats && (state.Modern || state.Difficulty is null || storyDifficulty is not null);
        state.Campaign.Trace($"Encounter {state.Source.id}[{state.Row}] -> {bank.id}[{row}], varied stats={variedStats}.");
        if (state.Patrol is { } positions)
            state.Campaign.Trace($"Palace patrol {string.Join(",", positions)}. Levels {string.Join(",", donorLayout.Members.Select(code => definitions[code - 1].level))}.");
        if (variedStats && state.PartyLevel is int partyLevel && state.Difficulty is { } difficulty)
        {
            var levels = difficulty.LevelsFor(partyLevel);
            var stats = difficulty.StatsFor(partyLevel);
            state.Campaign.Trace($"Adaptive encounter at party level {partyLevel}, limits Lv. {levels.Minimum}–{levels.Maximum}, stats {stats.Minimum}–{stats.Maximum}%.");
        }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle))]
internal static class S1EncounterPatch
{
    [HarmonyPrefix]
    private static bool Prefix(ref int __result)
    {
        try
        {
            if (ToranDiscoveryBattles.Ready()) return true;
            __result = -1;
            return false;
        }
        catch (Exception error)
        {
            ToranDiscoveryBattles.Release();
            AvatarRuntime.Current?.Trace("Encounter kept original: " + error.Message);
            return true;
        }
    }
}

[HarmonyPatch(typeof(GSD1.BattleChapter), nameof(GSD1.BattleChapter.OnDestroy))]
internal static class S1EncounterExitPatch
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.BattleChapter __instance) => ToranDiscoveryBattles.LeaveChapter(__instance);
}
