using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan;

internal static partial class VarietyChecks
{
    private static void SetDefeatResult(ushort hp)
    {
        const int count = 3;
        var work = BattleBase.battle_work = new()
        {
            monster_kazu = 1,
            player_kazu = count,
            pm_kazu = count + 1,
            flg_table = new(new bool[3]),
            b_chara = Enumerable.Range(0, count + 2).Select(_ => new ActorView()).ToArray(),
            pm_data = Enumerable.Range(0, count + 2).Select(_ => new PM_DATA()).ToArray()
        };
        work.b_chara[count + 1].chara_id = 1;
        work.pm_data[count] = new() { hp = 1 };
        work.pm_data[count + 1] = new() { hp = hp, dead_flg = 1 };
        BattleBase.monster_yattuke_flg = new(new[] { true });
    }

    private static void CheckBossCopies(AvatarRuntime runtime, Game game)
    {
        const string seed = "9386d4c0c1";
        runtime.CampaignSeed = seed;
        runtime.CampaignRules = new(OpenWorldFeatures.None);
        // Native traits in Clay Doll, Zombie Dragon, Gigantes, Dragon, Gide,
        // Venus Shell and Sonya order. Only the boss Clay Doll lacks 0x4000.
        ushort[] flags = [0x0004, 0x4005, 0x4024, 0x4004, 0x4003, 0x4000, 0x4003];
        foreach (bool story in new[] { false, true })
        {
            ToranCampaign.Current = story ? null : new();
            for (int n = 0; n < Banks.Length; n++)
            {
                var bank = StockBoss(Banks[n]);
                int slot = BossActorCode(bank.id) - 1;
                var native = bank.monster_data[slot];
                native.seishitsu_flg = flags[n];
                var owner = game.battle_data = new() { battle_ground = bank };
                Check(ToranDiscoveryBattles.Ready(), "Boss setup blocked with randomization off.");
                var active = owner.battle_ground.monster_data[slot];
                Check(active.seishitsu_flg == (flags[n] | 0x4000) && native.seishitsu_flg == flags[n] &&
                    active.hp == native.hp && active.noryoku.ToArray().SequenceEqual(native.noryoku.ToArray()) &&
                    active.monster_function_index == native.monster_function_index && active.mochi_kin == native.mochi_kin &&
                    active.item.ToArray().SequenceEqual(native.item.ToArray()), "Native boss immunity changed stats, AI, loot or the original.");
                Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[slot] == active,
                    "Repeated battle setup replaced an already protected actor.");
                ToranDiscoveryBattles.Release();
                Check(owner.battle_ground == bank && native.seishitsu_flg == flags[n] && !native.Destroyed &&
                    (n != 0 || active.Destroyed), "Boss protection leaked across battles.");
            }
        }

        // Queen Ant, her soldiers, Varkas and Sydonia share a definition table.
        const string ant = "va7_map_17_battle_01";
        MONSTER_DATA_SO[] shared = [Actor(ant + "_monster_data_00"), Actor("va7_map_00_battle_00_monster_data_00"),
            Actor(ant + "_monster_data_02"), Actor(ant + "_monster_data_03")];
        foreach (var (bank, party, codes, mask) in new (string, int, byte[], int)[]
        {
            (ant, -1073741824, [2, 2, 2, 1, 0, 0], 1),
            ("va7_map_17_battle_02", 1073741824, [0, 0, 0, 1, 0, 0], 0),
            ("va7_map_24_battle_02", -1073741824, [4, 3, 0, 0, 0, 0], 12)
        })
        {
            var source = new VIL_BATTLE_SO
            {
                id = bank,
                monster_data = shared,
                monster_party = new[] { new MONSTER_PARTY_DATA_SO
                {
                    party_flg = party, monster_kazu = codes.Count(c => c != 0), monster_code = codes
                } }
            };
            var owner = game.battle_data = new() { battle_ground = source };
            Check(ToranDiscoveryBattles.Ready(), "Mt. Seifu boss setup blocked.");
            for (int i = 0; i < shared.Length; i++)
                Check(owner.battle_ground.monster_data[i].seishitsu_flg == ((mask & (1 << i)) == 0 ? 0 : 0x4000) &&
                    shared[i].seishitsu_flg == 0, "Immunity affected an add, inactive actor or scripted scene.");
            ToranDiscoveryBattles.Release();
        }

        foreach (string regular in new[] { "ve2_map_00_battle_00_monster_data_01", "vf2_map_00_battle_00_monster_data_02" })
        {
            var source = StockBoss(Banks[0]);
            source.id = regular.Split("_monster_data_")[0];
            source.monster_data[0].id = regular;
            source.monster_party[0].party_flg = 100;
            var owner = game.battle_data = new() { battle_ground = source };
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[0].seishitsu_flg == 0,
                "Ordinary Clay Doll or Queen Ant gained boss immunity.");
            ToranDiscoveryBattles.Release();
        }
        var island = StockBoss(Banks[0]);
        island.monster_data[0].seishitsu_flg = 4;
        var fallback = game.battle_data = new() { battle_ground = island };
        runtime.IsAdmitted = false;
        Check(ToranDiscoveryBattles.Ready() && fallback.battle_ground == island, "Unmanaged battle changed.");
        runtime.IsAdmitted = true;
        runtime.CampaignRules = new(OpenWorldFeatures.Bosses);
        Check(!ToranDiscoveryBattles.Ready(), "Donor load did not begin.");
        var failed = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
        failed.IsDone = true;
        Check(ToranDiscoveryBattles.Ready() && fallback.battle_ground.monster_data[0].seishitsu_flg == 0x4004 &&
            island.monster_data[0].seishitsu_flg == 4, "Failed donor load left the original Clay Doll exposed.");
        ToranDiscoveryBattles.Release();
    }

    private static void CheckClayDoll()
    {
        var previous = (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work,
            BattleBase.battle_work, BattleBase.monster_yattuke_flg, LiberationEncounters.Victory);
        try
        {
            var runtime = AvatarRuntime.Current = new();
            var game = OldSrcBase.game_work = new();
            CheckBossCopies(runtime, game);
            runtime.CampaignRules = Rules(EncounterVariety.LegacyCombined, OpenWorldFeatures.Bosses);
            foreach (var (seed, bank) in new[] { ("1", Banks[4]), ("23", Banks[1]), ("497", Banks[5]) })
            {
                runtime.CampaignSeed = seed;
                ToranCampaign.Current = new() { Seals = new(seed, false, SealTravel.Progressive, true, true, true) };
                var source = StockBoss(bank);
                var owner = game.battle_data = new() { battle_ground = source };
                Check(ExpandedBoss(seed, bank).Bank == Banks[0] && !ToranDiscoveryBattles.Ready(), "Clay Doll route changed.");
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                var donor = handle.Result = StockBoss(Banks[0]);
                donor.monster_data[0].seishitsu_flg = 4;
                handle.IsDone = true;
                handle.Status = AsyncOperationStatus.Succeeded;
                Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[0].id == BossActorId(Banks[0]) &&
                    owner.battle_ground.monster_data[0].seishitsu_flg == 0x4004 && donor.monster_data[0].seishitsu_flg == 4,
                    "Shuffled Clay Doll did not inherit boss immunity.");
                ToranDiscoveryBattles.Release();
                Check(owner.battle_ground == source && handle.Released, "Donor did not release.");
            }

            // Exercise the real guardian setup with both saved layouts. The fixture
            // supplies the native battle result, never simulates casting a spell.
            foreach (var (seed, stars) in new (string, int)[]
            {
                ("9386d4c0c1", 2), ("9386d4c0c1", 7), ("16", 1),
                ("stars-of-destiny", Enumerable.Range(1, 7).Single(i => Guardian("stars-of-destiny", i, true).Bank == Banks[0])),
                ("23", Enumerable.Range(1, 7).Single(i => Guardian("23", i, true).Bank == Banks[0]))
            })
            {
                bool expanded = seed != "9386d4c0c1";
                runtime.CampaignRules = Rules(expanded ? EncounterVariety.LegacyCombined : EncounterVariety.None);
                runtime.CampaignSeed = seed;
                var run = ToranCampaign.Current = new() { Seals = new(seed, false, expanded ? SealTravel.Progressive : SealTravel.Free, true, true, true) };
                Check(Guardian(seed, stars, expanded).Bank == Banks[0], "Unexpected guardian layout.");
                var (bank, mask, _) = run.Seals.Chests.FirstOrDefault(c => c.Stars == stars);
                int expected = seed == "23" && run.Seals.FortressSeal == 0 ? 0 : 1 << (stars - 1);
                SealGuardians.Update();
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + Banks[0]];
                var stock = handle.Result = StockBoss(Banks[0]);
                stock.monster_data[0].seishitsu_flg = 4;
                handle.IsDone = true;
                handle.Status = AsyncOperationStatus.Succeeded;
                foreach (bool win in new[] { false, true })
                {
                    var driver = new Event_c();
                    if (seed == "16")
                    {
                        if (stars != 1 || !S1TreasureCatalog.TryGetChest(bank, mask, out var chest)) throw new Exception("Seal 1 chest moved.");
                        driver.eventWK.eventPut = new(new byte[] { 8, (byte)bank, mask, 6, 0, 6, 6, 6, 6 });
                        driver.eventComTMP = new(chest.Script.ToArray());
                        SealGuardians.GuardChest(driver);
                    }
                    else if (seed == "23") run.ChallengeFortress(driver);
                    else run.Keeper(stars, driver);
                    var donor = OldSrcBase.global_work.village_c.mapVillage.opd_ext_patch![0];
                    game.battle_data = new() { battle_ground = donor };
                    SealGuardians.Begin();
                    Check(donor.id == Banks[0] && ToranDiscoveryBattles.Ready(), "Guardian did not dispatch Clay Doll.");
                    var active = game.battle_data.battle_ground.monster_data[0];
                    Check(active.seishitsu_flg == 0x4004 && stock.monster_data[0].seishitsu_flg == 4,
                        $"Guardian trait failed for {seed} / {stars}.");
                    SetDefeatResult(win ? (ushort)0 : (ushort)594);
                    LiberationEncounters.Victory = win;
                    SealGuardians.Reward();
                    SealGuardians.Reward();
                    Check(run.Receipts == (win ? 1 : 0) && run.SealMask == (win ? expected : 0) &&
                        run.FortressDefeated == (win && seed == "23") &&
                        (seed != "16" || ((game.tmpEventFlagS[bank] & mask) != 0) == win),
                        "Positive HP credit or duplicate reward changed guardian progress for " + seed);
                    ToranDiscoveryBattles.Release();
                    SealGuardians.End();
                }
            }
            Console.WriteLine("Clay Doll checks passed for boss immunity, ordinary targets, both guardians in seed 9386d4c0c1, shuffled bosses, retries and rewards.");
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            SealGuardians.Close();
            (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work,
                BattleBase.battle_work, BattleBase.monster_yattuke_flg, LiberationEncounters.Victory) = previous;
            Addressables.Handles.Clear(); Addressables.Count = 0;
        }
    }
}
