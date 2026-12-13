using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    internal static void CheckEndgameBosses()
    {
        const string dragon = "vb5g_map_01_battle_01", hydra = "vzv_map_00_battle_00";
        const int bossFlags = unchecked((int)0xc0000000);
        var previousGame = OldSrcBase.game_work;
        var previousRuntime = AvatarRuntime.Current;
        var previousRun = ToranCampaign.Current;
        var game = OldSrcBase.game_work = new();
        var runtime = AvatarRuntime.Current = new() { ActiveSlots = [0, 1, 2, 3] };
        ToranCampaign.Current = new();
        // A fallen veteran and a reserve would both skew the living median upward.
        var middle = new PLAYER_BASE { chara_no = 9, hp = 1 };
        game.party_data.chara_code = new(new byte[] { 5, 8, 9, 10, 11, 0 });
        game.player_base = new PLAYER_BASE[]
        {
            new() { chara_no = 5, level = 99, hp = 0 }, new() { chara_no = 8, level = 30, hp = 1 },
            middle, new() { chara_no = 10, level = 99, hp = 1 }, new() { chara_no = 11, level = 99, hp = 1 }
        };
        static VIL_BATTLE_SO Solo(string bank, MONSTER_DATA_SO actor)
        {
            byte code = (byte)ToranEncounterPlan.BossActorCode(bank);
            return new()
            {
                id = bank,
                monster_data = code == 1 ? new[] { actor } : new[] { Actor("unused", 1, 1, 1), actor },
                monster_party = new[] { Party(bank, bossFlags, [code, 0, 0, 0, 0, 0]) }
            };
        }
        var local = Actor(ToranEncounterPlan.BossActorId(dragon), 30, 3700, 2000);
        var chamber = game.battle_data.battle_ground = Solo(dragon, local);
        string bank = ToranEncounterPlan.ExpandedBoss(runtime.CampaignSeed, dragon).Bank;
        var donor = Actor(ToranEncounterPlan.BossActorId(bank), 55, 800, 5000);
        var incoming = Solo(bank, donor);
        try
        {
            foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
                foreach (bool shuffle in new[] { false, true })
                {
                    runtime.CampaignRules = new(shuffle ? OpenWorldFeatures.Bosses : OpenWorldFeatures.None,
                        OpenWorldRecruitmentMode.Roster, 1, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses,
                        EncounterVariety.ExpandedBosses, difficulty: profile, graduatedExperience: false, sevenSealsV11: true);
                    var attacker = shuffle ? donor : local;
                    foreach (int median in new[] { 60, 61, 85, 99, 60 })
                    {
                        middle.level = median;
                        AsyncOperationHandle<VIL_BATTLE_SO>? handle = null;
                        if (shuffle)
                        {
                            Check(!ToranDiscoveryBattles.Ready() && Addressables.LastKey == "gsd1-classic-battle-" + bank,
                                "Missing or incorrect endgame boss request.");
                            middle.level = 40; // The donor may finish loading after the party changes.
                            handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                            handle.IsDone = true;
                            handle.Status = AsyncOperationStatus.Succeeded;
                            handle.Result = incoming;
                        }
                        Check(ToranDiscoveryBattles.Ready(), "Endgame boss failed to enter combat.");
                        var ground = game.battle_data.battle_ground;
                        var actor = ground.monster_data[ground.monster_party[0].monster_code[0] - 1];
                        Check(actor.level == (median > 60 ? median : local.level) &&
                            actor.ArtAndAi == attacker.ArtAndAi && actor.mochi_kin == local.mochi_kin &&
                            actor.noryoku[0] == attacker.noryoku[0] && actor.noryoku[4] == attacker.noryoku[4] &&
                            (median <= 60 || actor.hp > local.hp && actor.noryoku[1] > local.noryoku[1]),
                            $"Wrong boss at median {median} on {profile}, shuffle {shuffle}.");
                        middle.level = 50;
                        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == ground &&
                            ToranDiscoveryBattles.OriginalGround(game.battle_data) == chamber, "Repeated entry rerolled the boss.");
                        ToranDiscoveryBattles.Release();
                        Check(game.battle_data.battle_ground == chamber && handle?.Released != false &&
                            local.level == 30 && local.hp == 3700 && donor.level == 55 && donor.hp == 800,
                            "Boss scaling leaked into a retry or retained a donor.");
                    }
                }

            var heads = Enumerable.Range(0, 3).Select(i => Actor(hydra + "_monster_data_0" + i, 75, 10000, 0)).ToArray();
            game.battle_data.battle_ground = new()
            {
                id = hydra,
                monster_data = heads,
                monster_party = new[] { Party(hydra, bossFlags, [1, 1, 1, 0, 0, 0]) }
            };
            foreach (bool current in new[] { false, true })
            {
                runtime.CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses,
                    sevenSealsV10: true, sevenSealsV11: current);
                foreach (int median in new[] { 60, 61, 83, 84, 99 })
                {
                    middle.level = median;
                    int expected = current ? Math.Min(99, median + 15) : 75;
                    Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.monster_data.ToArray()
                        .Zip(heads).All(pair => pair.First.level == expected && pair.First.ArtAndAi == pair.Second.ArtAndAi &&
                            (expected == 75 ? pair.First.hp == 10000 : pair.First.hp > 10000)),
                        "Hydra was weakened, reshuffled, left behind or applied to a legacy campaign.");
                    ToranDiscoveryBattles.Release();
                }
            }
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            OldSrcBase.game_work = previousGame;
            AvatarRuntime.Current = previousRuntime;
            ToranCampaign.Current = previousRun;
        }
        Console.WriteLine("Endgame battle replays passed for living medians, delayed boss shuffles, retries, Hydra and legacy saves.");
    }
}
