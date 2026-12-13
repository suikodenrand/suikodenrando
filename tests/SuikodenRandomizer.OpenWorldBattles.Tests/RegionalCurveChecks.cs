using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    private static void CheckRegionalCurve()
    {
        CheckProfiles();
        static OpenWorldOptions Rules(bool revised, bool near = false) =>
            new(OpenWorldOptions.DefaultFeatures, OpenWorldRecruitmentMode.Roster, 2, 1, true,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                sevenSealsV7: true, sevenSealsV8: revised, nearVanilla: near);
        var prior = Rules(false);
        var standard = Rules(true);
        var near = Rules(true, true);
        var fixedBoss = new EncounterDifficulty(false, new(1, 99), new(100, 100), new(0, 0), new(0, 0));
        var pinned = new EncounterDifficulty(true, new(14, 14), new(100, 100), new(-2, 2), new(-4, 9));
        var diverse = new HashSet<(ushort, ushort)>();
        const string field = "a_data_battle_00_monster_data_";
        const string dragon = "vb5g_map_01_battle_01_monster_data_00";
        ushort[] mosquito = [17, 30, 50, 6, 29, 0, 35];
        ushort[] boar = [60, 65, 15, 19, 20, 0, 14];
        ushort[] chief = [3700, 175, 40, 35, 65, 60, 30];
        static bool Same(ToranEncounterPlan.Strength a, ToranEncounterPlan.Strength b) =>
            a.Level == b.Level && a.Stats.SequenceEqual(b.Stats);
        foreach (int number in Enumerable.Range(0, 256).Append(497).Append(3018))
        {
            string seed = number.ToString(CultureInfo.InvariantCulture);
            ToranEncounterPlan.Strength Roll(OpenWorldOptions rules, string suffix, int lv, ushort[] data, bool training = false) =>
                ToranEncounterPlan.CampaignStrength(rules, seed, field + suffix, lv, data, 0, rules.EnemyDifficulty, 1, training, 0);
            var old = Roll(prior, "01", 4, mosquito);
            Check(Same(old, ToranEncounterPlan.SevenSealsStrength(seed, field + "01", 4, mosquito, 0, prior.EnemyDifficulty, 1)),
                "Existing v7 seed changed.");
            ushort[] furball = [18, 31, 5, 5, 16, 9, 12];
            Check(Same(Roll(prior, "00", 5, furball, true), Roll(near, "00", 5, furball, true)),
                "Safe solo training changed.");
            var swarm = Roll(near, "01", 4, mosquito);
            var heavy = Roll(near, "03", 7, boar);
            diverse.Add((swarm.Stats[0], heavy.Stats[1]));
            Check(heavy.Stats[0] > swarm.Stats[0] && heavy.Stats[1] > swarm.Stats[1] &&
                heavy.Stats[4] < swarm.Stats[4] && swarm.Stats[5] == 0 && heavy.Stats[5] == 0,
                "Original field roles or zero traits lost.");
            Check(Roll(standard, "03", 7, boar).Stats[1] > Roll(prior, "03", 7, boar).Stats[1],
                "Standard boar still uses low-level v7 damage.");
            Check(Same(heavy, Roll(near, "03", 7, boar)) && swarm.Level == old.Level, "Retry or XP level changed.");
            ToranEncounterPlan.Strength Guardian(int seals, int median, EncounterDifficulty difficulty) =>
                ToranEncounterPlan.CampaignStrength(near, seed, dragon, 30, chief, 7, difficulty, median, false, seals);
            var first = Guardian(0, 1, fixedBoss);
            var last = Guardian(6, 1, fixedBoss);
            Check(first.Level is >= 5 and <= 9 && last.Level is >= 17 and <= 21 &&
                Same(first, Guardian(0, 70, fixedBoss)), "Static guardians used party level or a seal's number as progress.");
            Check(Guardian(0, 1, pinned).Level == 14 && Guardian(6, 90, pinned).Level == 14 &&
                Guardian(0, 1, pinned).Stats[0] < Guardian(6, 90, pinned).Stats[0], "Guardian milestone ignored manual bounds.");
            Check(Guardian(6, 12, EncounterDifficulty.Bosses).Level is >= 12 and <= 16,
                "Adaptive guardian escaped the selected bounds.");
        }
        Check(diverse.Count >= 8, "Regional tuning flattened seed variance.");
        Console.WriteLine("Regional curve passed 258 matched openings, legacy v7, guardian order, adaptive and static bounds.");
    }

    private static void CheckNativeAttacks()
    {
        const string seed = "fe563cf1fd", field = "a_data_battle_00", moravia = "vh1_map_01_battle_00";
        var game = OldSrcBase.game_work = new() { war_no = 7 };
        var owner = game.battle_data;
        var runtime = AvatarRuntime.Current = new() { CampaignSeed = seed };
        ToranCampaign.Current = new() { Seals = new(seed, false, SealTravel.Progressive) };
        var challenge = EncounterDifficulty.ChallengeEnemies;
        var limits = new EncounterDifficulty(false, challenge.Level, challenge.Stat, challenge.AdaptiveLevel, challenge.AdaptiveStat);
        var local = Enumerable.Range(0, 5).Select(i => Actor(field + "_monster_data_0" + i, 4, 17, 12)).ToArray();
        local[1].noryoku = new(new ushort[] { 30, 50, 6, 29, 0, 35 });
        local[4] = Actor(field + "_monster_data_04", 8, 28, 30);
        local[4].noryoku = new(new ushort[] { 48, 18, 10, 22, 0, 3 });
        var original = owner.battle_ground = new()
        {
            id = field,
            monster_data = local,
            monster_party = Enumerable.Repeat(Party(field + "_monster_party_07", 100, [2, 2, 2, 5, 0, 0]), 8).ToArray()
        };
        var visitors = Enumerable.Range(0, 5).Select(i => Actor(moravia + "_monster_data_0" + i, 52, 400, 800)).ToArray();
        visitors[3].noryoku = new(new ushort[] { 270, 90, 50, 125, 290, 120 });
        visitors[4].noryoku = new(new ushort[] { 340, 120, 120, 110, 190, 60 });
        var donor = new VIL_BATTLE_SO
        {
            id = moravia,
            monster_data = visitors,
            monster_party = Enumerable.Repeat(Party(moravia + "_monster_party_11", 100, [5, 5, 5, 4, 0, 0]), 12).ToArray()
        };
        void Replay(bool shuffle, bool vary, bool native, bool adaptive = false, SevenSealsDifficulty? profile = null)
        {
            var features = (shuffle ? OpenWorldFeatures.Enemies : 0) | (vary ? OpenWorldFeatures.EnemyStats : 0);
            runtime.CampaignRules = new(features, OpenWorldRecruitmentMode.Roster, 1, 4, true,
                adaptive ? challenge : limits, EncounterDifficulty.ChallengeBosses, EncounterVariety.None,
                sevenSealsV8: true, nearVanilla: adaptive, sevenSealsV9: native,
                sevenSealsV10: profile.HasValue, difficulty: profile ?? SevenSealsDifficulty.Custom);
            runtime.ActiveSlots = [0];
            game.party_data.chara_code[0] = (byte)game.player_base[0].chara_no;
            game.player_base[0].level = 10;
            game.player_base[0].hp = 1;
            if (shuffle)
            {
                Check(!ToranDiscoveryBattles.Ready() && Addressables.LastKey.Contains(moravia), "Unexpected seed donor.");
                game.player_base[0].level = 30;
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                handle.Result = donor;
                handle.IsDone = true;
                handle.Status = AsyncOperationStatus.Succeeded;
            }
            Check(ToranDiscoveryBattles.Ready(), "Opening battle did not initialize.");
            var actors = owner.battle_ground.monster_data;
            var soldier = actors[shuffle ? 4 : 1];
            var magus = actors[shuffle ? 3 : 4];
            if (native)
            {
                Check(soldier.noryoku[0] == (shuffle ? 340 : 30) && soldier.noryoku[4] == (shuffle ? 190 : 0) &&
                    magus.noryoku[0] == (shuffle ? 270 : 48) && magus.noryoku[4] == (shuffle ? 290 : 0),
                    "The attacker lost its native STR or MAG.");
            }
            else Check(soldier.noryoku[0] == 26 && magus.noryoku[0] == 33, "Saved v8 attacks changed.");
            Check(soldier.mochi_kin == 12 && magus.mochi_kin == 30, "Native attacks changed Potch.");
            if (profile.HasValue)
            {
                var expected = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, seed, local[1].id,
                    4, [17, 30, 50, 6, 29, 0, 35], 0, runtime.CampaignRules.EnemyDifficulty, null, false, 0);
                Check(soldier.level == 4 && magus.level == 8 && soldier.hp == expected.Stats[0] &&
                    soldier.noryoku[1] == expected.Stats[2] && ToranDiscoveryBattles.ExperiencePartyLevel(runtime) == 10,
                    "The donor changed a local level, profile, or battle-entry XP snapshot.");
            }
            else Check(adaptive || soldier.hp == (vary ? 28 : 17) && soldier.level == (vary ? 2 : 4),
                "Native attacks changed HP or level.");
            ToranDiscoveryBattles.Release();
            Check(ToranDiscoveryBattles.ExperiencePartyLevel(runtime) is null, "XP snapshot survived battle cleanup.");
            Check(owner.battle_ground == original && local[1].noryoku[0] == 30 && visitors[4].noryoku[0] == 340,
                "Battle cleanup changed shared assets.");
        }
        Replay(true, true, false);
        foreach (bool shuffle in new[] { false, true })
        {
            foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
                Replay(shuffle, false, true, profile: profile);
            Replay(shuffle, false, true);
            Replay(shuffle, true, true);
            Replay(shuffle, true, true, adaptive: true);
        }
        foreach (int stars in new[] { 0, 3 })
        {
            var roll = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, seed,
                "vb5g_map_01_battle_01_monster_data_00", 30, [3700, 175, 40, 35, 65, 60, 30],
                stars, EncounterDifficulty.ChallengeBosses, 2, false, 0);
            Check(roll.Stats[1] == 175 && roll.Stats[5] == 60, "Boss or guardian attacks were normalized.");
        }
        AvatarRuntime.Current = null;
        ToranCampaign.Current = null;
        Console.WriteLine("fe563cf1fd row 7 passed: v8 STR 26/33, v9 shuffled 340/270, original lineup 30/48.");
    }
}
