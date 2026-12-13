using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static partial class Program
{
    private static void CheckSharedExperience()
    {
        var previousRuntime = AvatarRuntime.Current;
        var previousDiscovery = ToranCampaign.Current;
        var previousBattle = BattleBase.battle_work;
        var previousExit = BattleBase.exit_work;
        var previousCredit = BattleBase.monster_yattuke_flg;
        var previousGame = OldSrcBase.game_work;
        const string seed = "130";
        const string field = "a_data_battle_00";

        static AvatarRuntime Load(int multiplier, SealTravel travel = SealTravel.Progressive, bool revised = true,
            OpenWorldRecruitmentMode mode = OpenWorldRecruitmentMode.Roster, bool near = false, bool native = false)
        {
            ToranCampaign.Current = new() { Seals = new(seed, false, travel) };
            return AvatarRuntime.Current = new()
            {
                CampaignSeed = seed,
                CampaignRules = new(OpenWorldOptions.DefaultFeatures, mode, multiplier, 1, true,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                    sevenSealsV7: revised, sevenSealsV8: near, nearVanilla: near, sevenSealsV9: native)
            };
        }

        // Native result slots and actor IDs start at one. Kill credit starts at zero.
        // Leave distinct values in every award slot to catch stale native XP or writes past the party.
        static BattleWork Result(int[] levels, byte[] enemies, byte[] codes, int mask = 63, string bank = field)
        {
            int n = levels.Length;
            var work = BattleBase.battle_work = new()
            {
                player_kazu = n,
                monster_kazu = codes.Length,
                p_battle_data = new(n + 1),
                pm_data = new(n + codes.Length + 1),
                b_chara = new(n + codes.Length + 1),
                flg_table = new(3),
                monster_data_table = enemies.Select((level, i) => new MONSTER_DATA
                { level = level, id = $"{bank}_monster_data_{i:00}" }).ToArray()
            };
            for (int i = 1; i <= n; i++)
            {
                work.p_battle_data[i] = new() { player_data = new() { player_base = new() { level = levels[i - 1] } } };
                work.pm_data[i] = new() { hp = 100 };
            }
            BattleBase.monster_yattuke_flg = new(codes.Length);
            for (int i = 0; i < codes.Length; i++)
            {
                work.b_chara[n + i + 1] = new() { chara_id = codes[i] };
                work.pm_data[n + i + 1] = new() { dead_flg = 1 };
                BattleBase.monster_yattuke_flg[i] = (mask & (1 << i)) != 0;
            }
            BattleBase.exit_work = new() { exp = Enumerable.Range(7000, 8).ToArray(), monster_okane = 1234 };
            return work;
        }

        static void AssertAwards(string scenario, params int[] expected)
        {
            S1CampaignExperience.Postfix();
            var actual = BattleBase.exit_work!.exp!.ToArray();
            var all = Enumerable.Range(7000, 8).ToArray();
            expected.CopyTo(all, 1);
            Check(actual.SequenceEqual(all) && BattleBase.exit_work.monster_okane == 1234,
                $"{scenario}: expected [{string.Join(",", all)}], got [{string.Join(",", actual)}].");
        }

        // Seed 130, Tir/Krin/Meese, then swap Krin for Fu Su Lu and keep that lineup.
        // Gregminster row 2 comprises six copies of actor 2, originally level 4.
        static void ReserveSwap(int multiplier, bool near = false)
        {
            int[] xp = [10000, 10000, 1000, 1000];
            int[] shares = new int[3];
            for (int fight = 0; fight < 3; fight++)
            {
                var runtime = Load(multiplier, near: near);
                int[] slots = [0, fight == 0 ? 1 : 3, 2];
                int[] levels = slots.Select(i => xp[i] / 1000).ToArray();
                int median = ToranEncounterPlan.MedianPartyLevel(levels.ToList(), levels[0]);
                byte enemy = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, seed,
                    field + "_monster_data_01", 4, [17, 30, 50, 6, 29, 0, 35], 0,
                    runtime.CampaignRules.EnemyDifficulty, median, false, 0).Level;
                Result(levels, [5, enemy], [2, 2, 2, 2, 2, 2]);
                S1CampaignExperience.Postfix();
                int share = shares[fight] = BattleBase.exit_work!.exp![1];
                Check(share >= 82 * multiplier && share <= 286 * multiplier, "Seed 130 XP escaped the six-enemy range.");
                AssertAwards("Seed 130 equal awards on repeat", share, share, share);
                Result([levels[0], levels[0], levels[0]], [5, enemy], [2, 2, 2, 2, 2, 2]);
                AssertAwards("Same opponents without a low-level reserve", share, share, share);
                foreach (int i in slots) xp[i] += share;
                Check(xp[0] - xp[2] == 9000 && xp[3] <= xp[2] && runtime.CampaignRules.MatchRecruitLevelsToTir,
                    "Seed 130 caught a reserve up or changed recruit matching.");
            }
            Check(xp[0] < 12000 && xp[1] < 11000, "Seed 130 inflated Tir or awarded a reserve on the bench.");
            Check(shares.SequenceEqual(new[] { 250, 142, 142 }.Select(n => n * multiplier)),
                "Regional tuning changed the adaptive seed 130 XP replay.");
            Console.WriteLine($"Seed 130 {multiplier}× row 2 awards [{string.Join(", ", shares)}], Tir ends at level {xp[0] / 1000} + {xp[0] % 1000} XP.");
        }

        static void NativeAwards()
        {
            // Mimic calc_exp writing unequal awards, including previously applied
            // Fortune, level differences and dead slots. The postfix must not
            // recompute the native formula or depend on the credited kill mask.
            int[] native = [124, 3100, 0, 1, 740, 91];
            foreach (int multiplier in new[] { 1, 2, 3, 4 })
                for (int count = 1; count <= 6; count++)
                {
                    Load(multiplier, near: count % 2 == 0, native: true);
                    var work = Result(new[] { 16, 1, 7, 19, 2, 8 }[..count], [14], [1, 1, 1]);
                    if (count > 1) work.p_battle_data[2].player_data.player_base.monsyo_data.monsyo_id = 22;
                    if (count > 2) work.pm_data[3].hp = 0;
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        for (int i = 0; i < count; i++) BattleBase.exit_work!.exp![i + 1] = native[i];
                        AssertAwards("Native XP including Fortune and KO", native[..count].Select(x => x * multiplier).ToArray());
                    }
                }
            foreach (string bank in new[] { ToranEncounterPlan.Guardian(seed, 4).Bank, "vac_map_28_battle_01", "vzv_map_00_battle_00" })
            {
                Load(1, SealTravel.Free, mode: OpenWorldRecruitmentMode.Nuzlocke, native: true);
                Result([1, 10], [55], [1], bank: bank);
                AssertAwards("Native guardian or scripted XP", 7001, 7002);
                BattleBase.exit_work!.exp![1] = BattleBase.exit_work.exp[2] = 0;
                AssertAwards("No bonus for a zero result", 0, 0);
            }
            Load(1, near: true);
            Result([1], [3], [1]);
            AssertAwards("Saved v8 opening retains six shares", 77);
            Console.WriteLine("v9 native XP passed: 1–6 entrants, mixed levels, KO, Fortune, 1–4×, scripted and guardian results.");
        }

        static void GraduatedAwards()
        {
            // Exercise the pre-battle snapshot without waiting for an identity shuffle.
            static void Start(int[] levels, int multiplier = 1, bool cap = true,
                SevenSealsDifficulty profile = SevenSealsDifficulty.Original)
            {
                ToranDiscoveryBattles.Release();
                var runtime = Load(multiplier);
                runtime.CampaignRules = new(OpenWorldFeatures.None, OpenWorldRecruitmentMode.Roster, multiplier, 1, true,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                    sevenSealsV10: true, difficulty: profile, graduatedExperience: cap);
                runtime.ActiveSlots = Enumerable.Range(0, levels.Length).ToArray();
                var game = OldSrcBase.game_work = new();
                game.player_base = levels.Select((level, i) => new PLAYER_BASE { chara_no = 8 + i, level = level, hp = 100 }).ToArray();
                for (int i = 0; i < levels.Length; i++) game.party_data.chara_code[i] = (byte)(8 + i);
                game.battle_data.battle_ground = new()
                {
                    id = field,
                    monster_party = new[] { Party("training", profile == SevenSealsDifficulty.Custom ? 0 : 100, [1, 0, 0, 0, 0, 0]) },
                    monster_data = new[] { Actor("training", 4, 20, 50) }
                };
                Check(ToranDiscoveryBattles.Ready(), "Unshuffled XP fixture attempted to load a donor.");
            }

            foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
            {
                Start([1, 1, 1], profile: profile);
                Result([1, 1, 1], [4], [1, 1, 1, 1, 1, 1]);
                for (int i = 1; i <= 3; i++) BattleBase.exit_work!.exp![i] = 3200;
                AssertAwards($"{profile} one limit across six enemies", 1750, 1750, 1750);
            }
            foreach (var (level, gap, expected) in new[]
            {
                (1, 1, 1250), (1, 2, 1500), (10, 3, 1750), (10, 4, 2000), (20, 79, 2000),
                (21, 1, 1750), (23, 8, 3500), (29, 4, 6500), (30, 4, 7001), (10, 0, 7001), (10, -1, 7001)
            })
            {
                Start([level]);
                Result([level], [(byte)(level + gap)], [1]);
                AssertAwards($"Median {level}, enemy gap {gap}", expected);
            }

            // The pre-battle median is floor((10 + 13) / 2) = 11. A KO must not
            // lower that reference. Only actor 2 is credited at level 15.
            Start([8, 10, 13, 29], 2);
            var work = Result([8, 10, 13, 29], [12, 15], [1, 2], mask: 2);
            work.p_battle_data[1].player_data.player_base.monsyo_data.monsyo_id = 22;
            work.pm_data[3].hp = 0;
            OldSrcBase.game_work.player_base[2].hp = 0;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                BattleBase.exit_work!.exp = new[] { 7000, 12000, 2800, 0, 5, 7005, 7006, 7007 };
                AssertAwards("Catch-up, Fortune, KO, minimum and multiplier", 20000, 5600, 0, 10);
            }
            Start([10, 10, 10, 10, 10, 10], 3);
            Result([10, 10, 10, 10, 10, 10], [99, 12, 11], [2, 1, 3, 0], mask: 0b1101);
            AssertAwards("Highest credited actor only", 4500, 4500, 4500, 4500, 4500, 4500);
            Result([10], [99], [1], mask: 0);
            AssertAwards("No credited enemies", 21003);
            Result([10], [99], [1, 2]);
            AssertAwards("Invalid metadata retains native award", 21003);
            ToranDiscoveryBattles.Release();
            Result([10], [99], [1]);
            AssertAwards("Released encounter cannot supply a stale median", 21003);
            Start([1], profile: SevenSealsDifficulty.Custom);
            Result([1], [99], [1]);
            AssertAwards("Scripted encounter without variation still captures a median", 2000);
            OldSrcBase.game_work.battle_data = new();
            Result([1], [99], [1]);
            AssertAwards("Replacement owner cannot reuse a previous median", 7001);
            Start([1], 4, cap: false);
            Result([1], [99], [1]);
            AssertAwards("Opt-out preserves native awards and multiplier", 28004);
            ToranDiscoveryBattles.Release();
            Console.WriteLine("v10 graduated XP passed: three profiles, cap, taper, median snapshot, credit, KO, Fortune, catch-up and opt-out.");
        }

        try
        {
            GraduatedAwards();
            NativeAwards();
            Load(1);
            for (int count = 1; count <= 6; count++)
            {
                Result(Enumerable.Repeat(10, count).ToArray(), [10], [1]);
                AssertAwards($"Equal-level victory with {count} entrants", Enumerable.Repeat(73, count).ToArray());
            }
            Result([1], [99], [1]);
            AssertAwards("Solo upper clamp", 81);
            Result([99, 1], [1], [1]);
            AssertAwards("Low-level reserve cannot boost a veteran", 47, 47);

            Load(3, mode: OpenWorldRecruitmentMode.Nuzlocke);
            var work = Result([10, 2, 1, 9], [9, 12, 99], [2, 3, 2, 0, 1, 1], mask: 0b011101);
            work.pm_data[1].dead_flg = 1;
            work.pm_data[4].hp = 0;
            foreach (int slot in new[] { 1, 3, 4 }) work.p_battle_data[slot].player_data.player_base.monsyo_data.monsyo_id = 22;
            // Two 12s and one 9 against the fallen level 10. (240 + 222 + 222 + 186) / 6 = 145.
            AssertAwards("Credit mask, fallen veteran, zero HP and Fortune", 0, 435, 870, 0);
            AssertAwards("Repeat result must not compound Fortune or settings", 0, 435, 870, 0);
            Load(3, mode: OpenWorldRecruitmentMode.Nuzlocke);
            AssertAwards("Restored campaign with identical battle state", 0, 435, 870, 0);
            work.pm_data[2].hp = work.pm_data[3].hp = 0;
            AssertAwards("Wipe", 0, 0, 0, 0);
            work.pm_data[2].hp = 100;
            work.flg_table![2] = true;
            AssertAwards("Suppressed native rewards", 0, 0, 0, 0);
            Result([1, 10], [10], [1], mask: 0);
            AssertAwards("No credited enemies", 0, 0);

            Load(4, SealTravel.Free);
            string guardian = ToranEncounterPlan.Guardian(seed, 4).Bank;
            int code = ToranEncounterPlan.BossActorCode(guardian);
            Result([42, 3], Enumerable.Repeat((byte)42, code).ToArray(), [(byte)code], bank: guardian);
            AssertAwards("Free Travel guardian", 292, 292);
            Load(2);
            Result([60, 54, 29], [60], [1], bank: "vac_map_28_battle_01");
            AssertAwards("Scripted Ain Gide victory", 146, 146, 146);
            // Hydra can skip the result screen. Exercise only the path that calls calc_exp.
            Result([70, 62, 1], [75], [1, 1, 1], bank: "vzv_map_00_battle_00");
            AssertAwards("Golden Hydra with native result", 326, 326, 326);
            ReserveSwap(1);
            ReserveSwap(2);
            ReserveSwap(1, near: true);
            ReserveSwap(2, near: true);

            Result([1, 10], [10], [1, 2]);
            AssertAwards("Invalid actor must not produce partial shared XP", 14002, 14004);
            Load(2, revised: false);
            Result([1, 10], [10], [1]);
            AssertAwards("Earlier Seven Seals save retains native awards", 14002, 14004);
            Load(1, SealTravel.Legacy);
            AssertAwards("Legacy save", 14002, 14004);
            Load(1);
            ToranCampaign.Current!.Liberation = new();
            AssertAwards("Liberation", 14002, 14004);
            ToranCampaign.Current = null;
            AssertAwards("No Seven Seals campaign", 14002, 14004);
            Load(4).IsAdmitted = false;
            AssertAwards("Inactive runtime", 14002, 14004);
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            OldSrcBase.game_work = previousGame;
            AvatarRuntime.Current = previousRuntime;
            ToranCampaign.Current = previousDiscovery;
            BattleBase.battle_work = previousBattle;
            BattleBase.exit_work = previousExit;
            BattleBase.monster_yattuke_flg = previousCredit;
        }
        Console.WriteLine("Shared XP passed for 1–6 entrants, Fortune, masks, KOs, wipe, repeated results, guardians, scripted wins and seed 130.");
    }
}
