using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    private static void CheckDefeatRetry()
    {
        var saved = (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work, BattleBase.battle_work,
            Time.realtimeSinceStartupAsDouble, Addressables.Count, Addressables.LastHandle, Addressables.LastKey);
        var handles = Addressables.Handles.ToArray();
        try
        {
            ToranDiscoveryBattles.Release();
            ToranCampaign.Current = null;
            var game = OldSrcBase.game_work = new() { war_no = 2 };
            var run = AvatarRuntime.Current = new()
            {
                CampaignSeed = "179",
                CampaignRules = Profile(SevenSealsDifficulty.Original, CampaignExtras.MixedFormations,
                    features: OpenWorldFeatures.Enemies | OpenWorldFeatures.EnemyStats).Options
            };
            const string source = "a_data_battle_00", donor = "vh1_map_01_battle_00";
            var original = Party(source + "_monster_party_02", 100, [1, 1, 1, 1, 1, 1]);
            game.battle_data.battle_ground = new()
            {
                id = source,
                monster_party = new[] { original, original, original },
                monster_data = new[] { Actor(source + "_monster_data_00", 7, 30, 12) }
            };
            Check(!ToranDiscoveryBattles.Ready() && Addressables.LastKey == "gsd1-classic-battle-" + donor,
                "Seed 179 no longer selects the reported bank.");
            var request = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
            var pack = Party(donor + "_monster_party_02", 100, [2, 2, 2, 2, 1, 2]);
            request.Result = new()
            {
                id = donor,
                monster_party = new[] { Party("wrong", 100, [1, 0, 0, 0, 0, 0]), Party("wrong", 100, [1, 0, 0, 0, 0, 0]), pack },
                monster_data = new[] { Actor("dog", 7, 17, 10), Actor("pack", 7, 26, 12) }
            };
            request.IsDone = true;
            request.Status = AsyncOperationStatus.Succeeded;
            Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.monster_party[2].id == pack.id,
                "Encounter did not publish the reported six-enemy formation.");

            var w = BattleBase.battle_work = new()
            {
                battle_phase_no = 4,
                battle_kaisuu = 2,
                battle_chara_no = 8,
                next_chara_no = 8,
                player_kazu = 3,
                monster_kazu = 6,
                pm_kazu = 9,
                nokori_monster = 4,
                flg_table = new(8),
                b_chara = Enumerable.Range(0, 10).Select(_ => new ActorView()).ToArray(),
                pm_data = Enumerable.Range(0, 10).Select(_ => new PM_DATA()).ToArray()
            };
            int[] hp = [0, 0, 0, 0, 26, 0, 0, 2, 17, 26];
            for (int i = 1; i <= 9; ++i)
            {
                w.pm_data[i] = new()
                {
                    hp = hp[i],
                    max_hp = 80,
                    dead_flg = (byte)(hp[i] == 0 ? 1 : 0),
                    finished_flg = (byte)(i == 8 ? 0 : 1),
                    kougeki_position = 3
                };
            }
            var enemy = w.pm_data[8];
            // Mirror battle_turn02's zero-result branch at 0x180ffec48.
            // The native scheduler advances only when finished_flg is set.
            bool Retry(bool hook = true, int? answer = null, bool ran = true)
            {
                Time.realtimeSinceStartupAsDouble += 0.125;
                int result = answer ?? (BattleBase.battle_work == w ? BattleBase.battle_turn02(2) : -1);
                if (hook) S1DefeatRetry.Postfix(result, ran);
                return enemy.finished_flg == 1;
            }
            void Wait(int count)
            {
                for (int i = 0; i < count; ++i) Check(!Retry() && enemy.finished_flg == 0, "Premature defeat.");
            }
            for (int i = 0; i < 240; i++) Check(!Retry(false), "Baseline advanced.");
            Console.WriteLine("S1 seed 179 unpatched retry stayed blocked for 240 callbacks. Turn 2, enemy 8, all three KO.");
            Wait(16);
            Check(Retry(), "No native pass after two seconds.");
            Check(w.pm_data.ToArray().Skip(1).All(x => x.finished_flg == 1) &&
                w.pm_data.ToArray().Skip(1).Take(3).All(x => x.dead_flg == 1 && x.hp == 0) &&
                w.pm_data.ToArray().Select(x => x.hp).SequenceEqual(hp) && w.nokori_monster == 4 &&
                w.flg_table.ToArray().All(x => !x), "Changed health, exit flags or victory state.");
            Check(BattleBase.battle_turn02(2) == -1 && w.flg_table![0], "Retry did not enter the native pass branch.");
            w.flg_table![0] = false;
            enemy.finished_flg = 0;
            void Block(Action start, Action end)
            {
                Wait(15);
                start();
                Wait(32);
                end();
                Wait(16);
                Check(Retry(), "Retry did not start afresh.");
                enemy.finished_flg = 0;
            }
            Block(() => w.pm_data[1].hp = 1, () => w.pm_data[1].hp = 0);
            Block(() => w.pm_data[3].dead_flg = 0, () => w.pm_data[3].dead_flg = 1);
            Block(() => w.pm_data[2].func = new(), () => w.pm_data[2].func = null);
            Block(() => w.b_chara[7].action_func = new(), () => w.b_chara[7].action_func = null);
            Block(() => w.flg_table[2] = true, () => w.flg_table[2] = false);
            Block(() => w.phase_func_flg = 1, () => w.phase_func_flg = 0);
            Block(() => w.chara_timer = 1, () => w.chara_timer = 0);
            Block(() => enemy.c_mokuhyo = 9, () => enemy.c_mokuhyo = 0);
            Block(() => original.party_flg = 0, () => original.party_flg = 100);
            Block(() => original.data.function_index[1] = 99, () => original.data.function_index[1] = 0);
            Block(() => run.IsAdmitted = false, () => run.IsAdmitted = true);
            Block(() => run.CampaignSeed = "180", () => run.CampaignSeed = "179");
            Block(() => BattleBase.battle_work = new(), () => BattleBase.battle_work = w);
            Block(() => w.nokori_monster = 0, () => w.nokori_monster = 4);
            Wait(16);
            Time.realtimeSinceStartupAsDouble += 12;
            Wait(16);
            w.battle_kaisuu++;
            Wait(16);
            Check(!Retry(answer: 1) && enemy.finished_flg == 0, "Changed a successful attack.");
            Wait(16);
            Check(!Retry(ran: false), "Changed a suppressed attack.");
            Wait(16);
            w.pm_data[3].hp = 1;
            w.pm_data[3].dead_flg = 0;
            for (int i = 0; i < 32; i++) Check(!Retry(answer: -1), "Failed targeting roll with a survivor.");
            w.pm_data[3].hp = 0;
            w.pm_data[3].dead_flg = 1;
            Wait(16);
            ToranDiscoveryBattles.Release();
            Wait(32);

            // Re-enter through the encounter planner. A new battle may reuse
            // the same row and actor objects without inheriting the old timer.
            Check(!ToranDiscoveryBattles.Ready(), "Expected a new donor load.");
            var reload = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
            reload.Result = request.Result;
            reload.Status = AsyncOperationStatus.Succeeded;
            reload.IsDone = true;
            Check(ToranDiscoveryBattles.Ready(), "Retry encounter failed to load.");
            Wait(16);
            Check(Retry(), "A new encounter could not recover.");
            enemy.finished_flg = 0;
            Block(() => w.next_chara_no = 9, () => w.next_chara_no = 8);
            Block(() => w.b_chara[3].action_ukeire_flg = 1, () => w.b_chara[3].action_ukeire_flg = 0);
            Block(() => w.monster_func = new(), () => w.monster_func = null);
            Block(() => w.battle_phase_no = 3, () => w.battle_phase_no = 4);
            Block(() => w.pm_data[2].max_hp = 0, () => w.pm_data[2].max_hp = 70);
            Block(() => w.pm_kazu = 10, () => w.pm_kazu = 9);
            Block(() => game.war_no = 1, () => game.war_no = 2);

            foreach (int players in Enumerable.Range(1, 6))
                foreach (int fps in new[] { 15, 30, 60, 144, 240 })
                {
                    var trial = BattleBase.battle_work = new BattleWork
                    {
                        battle_phase_no = 4,
                        battle_kaisuu = 2,
                        battle_chara_no = players + 5,
                        next_chara_no = players + 5,
                        player_kazu = players,
                        monster_kazu = 6,
                        pm_kazu = players + 6,
                        nokori_monster = 4,
                        flg_table = new(8),
                        b_chara = Enumerable.Range(0, players + 7).Select(_ => new ActorView()).ToArray(),
                        pm_data = Enumerable.Range(0, players + 7).Select(_ => new PM_DATA()).ToArray()
                    };
                    for (int i = 1; i <= trial.pm_kazu; i++)
                    {
                        int remaining = i <= players ? 0 : hp[i - players + 3];
                        trial.pm_data[i] = new()
                        {
                            hp = remaining,
                            max_hp = 80,
                            dead_flg = (byte)(remaining == 0 ? 1 : 0),
                            finished_flg = (byte)(i == trial.battle_chara_no ? 0 : 1),
                            kougeki_position = 3
                        };
                    }
                    var started = Time.realtimeSinceStartupAsDouble + 1;
                    for (int frame = 0; frame <= 2 * fps; frame++)
                    {
                        Time.realtimeSinceStartupAsDouble = started + (double)frame / fps;
                        int result = BattleBase.battle_turn02(2);
                        S1DefeatRetry.Postfix(result, true);
                        Check(result == -1 && trial.pm_data[trial.battle_chara_no].finished_flg == (frame == 2 * fps ? 1 : 0),
                            $"Wrong pass at {frame}/{fps}, party size {players}.");
                    }
                    Check(BattleBase.battle_turn02(2) == -1 && trial.flg_table![0], "Native pass branch missed.");
                    Check(trial.pm_data.ToArray().Skip(1).All(a => a.finished_flg == 1) &&
                            trial.pm_data.ToArray().Skip(1).Take(players).All(a => a.dead_flg == 1 && a.hp == 0),
                            "Native turn and defeat predicates were not met.");
                }
            Console.WriteLine("S1 wipe timing passed 30 party size and update rate pairs (1–6 players, 15/30/60/144/240 Hz).");
            Console.WriteLine("S1 defeat recovery passed at 2s. Seed 179 exact bank and row, KO, survivor, revive, action, script, ownership, pause and unload controls.");
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work, BattleBase.battle_work,
                Time.realtimeSinceStartupAsDouble, Addressables.Count, Addressables.LastHandle, Addressables.LastKey) = saved;
            Addressables.Handles.Clear();
            foreach (var pair in handles) Addressables.Handles.Add(pair.Key, pair.Value);
        }
    }
}
