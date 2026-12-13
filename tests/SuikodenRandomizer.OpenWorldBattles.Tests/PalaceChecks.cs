using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;

internal static partial class Program
{
    private static void CheckPalacePatrols()
    {
        CheckCampaignCurve();
        const OpenWorldFeatures shuffle = OpenWorldFeatures.Enemies, stats = OpenWorldFeatures.EnemyStats;
        var game = OldSrcBase.game_work = new();
        var run = ToranCampaign.Current = new();
        var runtime = AvatarRuntime.Current = new() { ActiveSlots = [0], CampaignSeed = "11" };
        game.party_data.chara_code[0] = 5;
        game.player_base[0].level = 30;
        game.player_base[0].hp = 200;
        int loads = Addressables.Count;
        var forced = new EncounterDifficulty(false, new(17, 17), new(100, 100), new(0, 0), new(0, 0));
        foreach (bool upper in new[] { false, true })
        {
            byte[] codes = upper ? [2, 1, 2, 1, 0, 1] : [2, 2, 2, 0, 1, 0];
            string bank = upper ? "vad_map_11_battle_01" : "vad_map_01_battle_01";
            var formation = Party(bank + "_monster_party_00", int.MinValue, codes);
            short[] pots = [5000, 4500, 6500, 15000, 20000];
            var troops = pots.Select((p, i) => Actor("vad_map_00_battle_00_monster_data_0" + i,
                (byte)(i < 2 ? 56 : 58), (ushort)(500 + 50 * i), p)).ToArray();
            var original = game.battle_data.battle_ground = new()
            {
                id = bank,
                monster_data = troops,
                monster_party = new[] { formation }
            };
            string Replay(int mask, OpenWorldFeatures features, bool revised, EncounterDifficulty difficulty,
                bool expected, bool permanent, bool nearVanilla = false)
            {
                game.tmpEventFlagS[26] = (byte)((mask << 4) | 9);
                game.tmpEventFlagS[27] = (byte)(mask >> 4);
                var before = game.tmpEventFlagS.ToArray();
                runtime.CampaignRules = new(features, permanent ? OpenWorldRecruitmentMode.Nuzlocke : OpenWorldRecruitmentMode.Roster,
                    2, 1, true, difficulty, EncounterDifficulty.Bosses, EncounterVariety.None, revised,
                    sevenSealsV8: nearVanilla, nearVanilla: nearVanilla);
                Check(ToranDiscoveryBattles.Ready() && Addressables.Count == loads, "Guard borrowed a foreign bank.");
                var active = game.battle_data.battle_ground;
                Check(ToranDiscoveryBattles.Ready() && active == game.battle_data.battle_ground &&
                    ToranDiscoveryBattles.OriginalGround(game.battle_data) == original, "Palace battle ownership changed.");
                var party = active.monster_party[0];
                byte[] positions = party.monster_code.ToArray();
                bool changed = expected && (features & shuffle) != 0;
                Check(positions.SequenceEqual(changed ? ToranEncounterPlan.PalacePatrol(runtime.CampaignSeed, bank, mask) : codes) &&
                    party.monster_kazu == formation.monster_kazu && party.item_no == formation.item_no &&
                    party.party_flg == int.MinValue && party.data == formation.data, "Wrong guard layout, callbacks or flags.");
                int potch = 0;
                foreach (byte code in positions.Where(x => x > 0))
                {
                    var enemy = active.monster_data[code - 1];
                    potch += enemy.mochi_kin;
                    Check(code <= 3 && enemy.ArtAndAi == troops[code - 1].ArtAndAi, "Foreign guard AI.");
                    Check(expected && (features & stats) != 0
                        ? difficulty == forced ? enemy.level == 17 : enemy.level is >= 30 and <= 32 && enemy.hp < 500
                        : enemy.level == 56, "Palace ignored stat or manual controls.");
                }
                Check(potch == (upper ? 24000 : 18500) && game.tmpEventFlagS.ToArray().SequenceEqual(before),
                    "Changed palace rewards or event progress.");
                ToranDiscoveryBattles.Release();
                Check(game.battle_data.battle_ground == original && formation.monster_code.ToArray().SequenceEqual(codes) &&
                    troops[0].level == 56 && troops[1].hp == 550 && !original.Destroyed, "Patrol leaked into the source.");
                return string.Join(",", positions);
            }
            var seen = new HashSet<string>();
            for (int i = upper ? 6 : 0; i < (upper ? 12 : 6); i++)
            {
                int mask = (2 << i) - 1;
                string first = Replay(mask, shuffle | stats, true, EncounterDifficulty.Enemies, true, false);
                seen.Add(first);
                Check(first == Replay(mask, shuffle | stats, true, EncounterDifficulty.Enemies, true, true),
                    "Reload or permanent loss changed a patrol.");
                Check(first == Replay(mask, shuffle | stats, true, EncounterDifficulty.Enemies, true, false, nearVanilla: true),
                    "Changing the regional curve rerolled a patrol.");
            }
            Check(seen.Count > 1, "All six guard triggers rolled the same lineup.");
            Replay(7, stats, true, forced, true, false);
            Replay(7, shuffle, true, forced, true, false);
            Replay(7, shuffle, true, forced, true, false, nearVanilla: true);
            Replay(7, shuffle | stats, false, forced, false, false);
            run.Liberation = new();
            Replay(7, shuffle | stats, true, forced, false, false);
            run.Liberation = null;
            formation.data.function_index[1] = 99;
            Replay(7, shuffle | stats, true, forced, false, false);
        }
        AvatarRuntime.Current = null;
        ToranCampaign.Current = null;
        Console.WriteLine("Twelve palace patrols passed ownership, local AI, rewards, retries, flags and manual controls.");
    }

    private static void CheckCampaignCurve()
    {
        var profiles = new[]
        {
            (EncounterDifficulty.RelaxedEnemies, EncounterDifficulty.RelaxedBosses),
            (EncounterDifficulty.Enemies, EncounterDifficulty.Bosses),
            (EncounterDifficulty.ChallengeEnemies, EncounterDifficulty.ChallengeBosses)
        };
        // Matched inputs from the first field through the final three heads.
        foreach (var (bank, original, median, stars, boss) in new[]
        {
            ("a_data_battle_00", 4, 1, 0, false), ("c_data_battle_00", 20, 10, 0, false),
            ("vb5g_map_01_battle_01", 25, 10, 3, true), ("vac_map_28_battle_01", 60, 22, 0, true),
            ("vad_map_00_battle_00", 56, 23, 0, false), ("vzv_map_00_battle_00", 75, 27, 0, true)
        })
        {
            foreach (bool adaptive in new[] { false, true })
            {
                long lastHp = 0, lastAttack = 0;
                foreach (var (enemy, chief) in profiles)
                {
                    var preset = boss ? chief : enemy;
                    var difficulty = new EncounterDifficulty(adaptive, preset.Level, preset.Stat, preset.AdaptiveLevel, preset.AdaptiveStat);
                    var bounds = difficulty.LevelsFor(median);
                    long hp = 0, attack = 0;
                    for (int i = 0; i < 128; i++)
                    {
                        string seed = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        ToranEncounterPlan.Strength Roll(int party) => ToranEncounterPlan.SevenSealsStrength(seed,
                            bank + "_monster_data_00", original, [500, 325, 70, 130, 60, 0, 40], stars, difficulty, party);
                        var r = Roll(median);
                        var replay = Roll(adaptive ? median : 75);
                        Check(r.Level >= bounds.Minimum && r.Level <= bounds.Maximum && r.Stats[5] == 0 &&
                            r.Level == replay.Level && r.Stats.SequenceEqual(replay.Stats), "Manual bounds or replay changed at " + bank);
                        hp += r.Stats[0];
                        attack += r.Stats[1];
                    }
                    Check(hp > lastHp && attack > lastAttack, "Presets lost separation at " + bank);
                    lastHp = hp;
                    lastAttack = attack;
                }
            }
        }
        Console.WriteLine("Matched 128 seeds across six campaign checkpoints, three profiles and both adaptive settings.");
    }
}
