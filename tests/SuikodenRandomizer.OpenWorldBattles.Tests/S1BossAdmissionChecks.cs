using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan;

internal static partial class VarietyChecks
{
    // Metadata-only fixtures. Keep the original cast used in the existing
    // controller tests. No other animation script needs to be reproduced.
    internal static MONSTER_DATA_SO[] BossDefinitions(string bank, MONSTER_DATA_SO active)
    {
        int index = Array.IndexOf(Banks, bank);
        MONSTER_DATA_SO Setup(int n)
        {
            var actor = n == index ? active : Actor(BossActorId(Banks[n]), 1234);
            (int Controller, short[] Callbacks, int[] Lengths) shape = n switch
            {
                0 => (10, [0, 0, 0, 0, 0, 11, 0, 0, 12], [4, 31, 96, 55, 31, 0, 30, 33, 0]),
                1 => (358, [0, 0, 0, 0, 0, 0, 359, 0, 360], [4, 43, 103, 44, 18, 36, 0, 28, 0]),
                2 => (398, [0, 0, 0, 0, 0, 0, 399, 0], [17, 37, 103, 55, 31, 36, 0, 33]),
                3 => (430, [0, 0, 0, 0, 0, 0, 431, 0, 0], [17, 32, 103, 51, 31, 36, 0, 28, 0]),
                4 => (58, [0, 0, 0, 0, 0, 0, 59, 0], [4, 50, 103, 44, 31, 36, 0, 33]),
                5 => (1003, [0, 0, 0, 0, 0, 1005, 1006, 0, 0], [4, 47, 103, 44, 22, 0, 0, 33, 30]),
                6 => (1004, [0, 0, 0, 0, 0, 0, 1007, 0], [4, 62, 103, 44, 31, 36, 0, 33]),
                _ => throw new ArgumentOutOfRangeException(nameof(n))
            };
            actor.opd_data.name = actor.id + "_00";
            actor.monster_function_index = shape.Controller;
            actor.action_function_index = new(shape.Callbacks);
            actor.action_table = shape.Lengths.Select((length, slot) => new MONSTER_DATA_SO.ActionCommand
            {
                action_cmd = new(slot == 5 && length == CastAnimation.Length ? CastAnimation : new short[length])
            }).ToArray();
            return actor;
        }
        return index >= 5 ? [Setup(5), Setup(6)] : [Setup(index)];
    }

    private static void CheckBossAdmission()
    {
        foreach (string id in Banks)
        {
            var bank = StockBoss(id);
            Check(ToranDiscoveryBattles.CompatibleBossBank(bank, 0), "Valid expanded bank rejected: " + id);
            Check(!ToranDiscoveryBattles.CompatibleBossBank(bank, 1), "A second boss formation qualified.");
            for (int slot = 0; slot < bank.monster_data.Count; slot++)
            {
                void Reject(Action<MONSTER_DATA_SO> change)
                {
                    var bad = StockBoss(id);
                    change(bad.monster_data[slot]);
                    Check(!ToranDiscoveryBattles.CompatibleBossBank(bad, 0), $"Invalid boss {id}, definition {slot} accepted.");
                }
                Reject(a => a.opd_data = null!);
                Reject(a => a.opd_data.name = "another_actor_00");
                Reject(a => a.monster_function_index++);
                Reject(a => a.action_function_index = new(0));
                Reject(a => a.action_table = new(0));
                Reject(a => a.action_table[0] = null!);
                Reject(a => a.action_table[0].action_cmd = null!);
                for (int i = 0; i < bank.monster_data[slot].action_table.Count; i++)
                {
                    Reject(a => a.action_function_index[i]++);
                    Reject(a => a.action_table[i].action_cmd = new(a.action_table[i].action_cmd.Count + 1));
                }
            }
            bank.monster_party[0].data.function_index[3] = 99;
            Check(!ToranDiscoveryBattles.CompatibleBossBank(bank, 0), "A story exit callback qualified.");
        }
        CheckBossFallback();
        CheckGuardianFallback();
    }

    private static void CheckBossFallback()
    {
        var before = (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work);
        var hook = typeof(S1EncounterPatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<BattlePrefix>();
        try
        {
            var runtime = AvatarRuntime.Current = new();
            var game = OldSrcBase.game_work = new();
            const string seed = "S1-1";
            runtime.CampaignSeed = seed;
            foreach (bool seals in new[] { false, true })
            {
                ToranCampaign.Current = seals ? new() : null;
                runtime.CampaignRules = seals
                    ? Rules(EncounterVariety.ExpandedBosses, OpenWorldFeatures.Bosses)
                    : new StoryRandomizerRules(OpenWorldFeatures.Bosses, false, 1, 1, false,
                        EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses,
                        SevenSealsDifficulty.Original, false, CampaignExtras.MoreBosses).Options;
                var original = StockBoss(Banks[5]);
                var owner = game.battle_data = new() { battle_ground = original };
                for (int retry = 0; retry < 2; retry++)
                {
                    int result = 0;
                    Check(!hook(ref result) && result == -1 && Addressables.LastKey == "gsd1-classic-battle-" + Banks[6],
                        "The Venus-to-Sonya seed changed.");
                    var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                    var donor = handle.Result = StockBoss(Banks[6]);
                    if (retry == 0) donor.monster_data[0].opd_data = null!;
                    handle.IsDone = true;
                    handle.Status = AsyncOperationStatus.Succeeded;
                    Check(hook(ref result) && ToranDiscoveryBattles.OriginalGround(owner) == original,
                        "The source lost victory ownership.");
                    Check(retry == 0 ? owner.battle_ground == original && handle.Released :
                        owner.battle_ground.monster_party[0].monster_code[0] == 2 && !handle.Released,
                        "Invalid secondary art failed to fall back or a later valid donor could not retry.");
                    ToranDiscoveryBattles.Release();
                }
            }
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work) = before;
        }
    }
    private delegate bool BattlePrefix(ref int result);

    private static void CheckGuardianFallback()
    {
        const string seed = "GU-2";
        var before = (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work);
        try
        {
            AvatarRuntime.Current = new() { CampaignSeed = seed, CampaignRules = Rules(EncounterVariety.ExpandedBosses) };
            var run = ToranCampaign.Current = new() { Seals = new(seed, false, SealTravel.Progressive) };
            OldSrcBase.game_work = new();
            OldSrcBase.global_work = new();
            var room = OldSrcBase.global_work.village_c.mapVillage;
            var saved = room.opd_ext_patch;
            SealGuardians.Update();
            static AsyncOperationHandle<VIL_BATTLE_SO> Lease(string id) =>
                (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + id];
            foreach (string id in Banks)
            {
                var handle = Lease(id);
                handle.Result = StockBoss(id);
                handle.IsDone = true;
                handle.Status = AsyncOperationStatus.Succeeded;
            }
            string original = Guardian(seed, 1).Bank;
            string selected = Guardian(seed, 1, expanded: true).Bank;
            Check(selected == Banks[6] && original != selected, "Guardian admission seed changed.");
            Lease(selected).Result!.monster_data[1].action_function_index[6] = 0;
            run.Keeper(1, new());
            Check(room.opd_ext_patch![0] == Lease(original).Result, "Invalid guardian failed to fall back to the historical pool.");
            SealGuardians.End();
            Lease(original).Result!.monster_data[0].opd_data = null!;
            run.Keeper(1, new());
            Check(room.opd_ext_patch == saved && run.SealMask == 0, "Invalid fallback dispatched or granted a seal.");
            Lease(selected).Result = StockBoss(selected);
            run.Keeper(1, new());
            Check(room.opd_ext_patch![0] == Lease(selected).Result, "Retry failed to recover the original selected guardian.");
            SealGuardians.End();
            Check(room.opd_ext_patch == saved && run.SealMask == 0, "Guardian cancellation changed the room or seal.");
        }
        finally
        {
            SealGuardians.Close();
            (AvatarRuntime.Current, ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work) = before;
        }
    }

    // The optional private corpus run tests the production predicate against
    // the original definitions independently of the fixture shapes above.
    private static void AuditBossResources(JsonElement records, JsonElement stock, string bank)
    {
        var view = StockBoss(bank);
        var actors = stock.GetProperty("monster_data");
        Check(view.monster_data.Count == actors.GetArrayLength(), "Boss definition count drift: " + bank);
        for (int i = 0; i < view.monster_data.Count; i++)
        {
            var row = records.GetProperty(actors[i].GetString()!);
            var actor = view.monster_data[i];
            actor.id = row.GetProperty("id").GetString()!;
            actor.opd_data.name = row.GetProperty("opd_data").GetString()!;
            actor.monster_function_index = row.GetProperty("monster_function_index").GetInt32();
            actor.action_function_index = new(row.GetProperty("action_function_index").Deserialize<short[]>()!);
            actor.action_table = row.GetProperty("action_table").EnumerateArray().Select(action =>
                new MONSTER_DATA_SO.ActionCommand { action_cmd = new(action.GetProperty("action_cmd").Deserialize<short[]>()!) }).ToArray();
        }
        Check(ToranDiscoveryBattles.CompatibleBossBank(view, 0), "Unsupported original boss resources: " + bank);
    }
}
