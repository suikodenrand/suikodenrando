using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    private static void CheckDifficulty()
    {
        CheckR45Rolls();
        var zeroOffset = new EncounterRange(0, 0);
        var adaptive = new EncounterDifficulty(true, new(1, 99), new(75, 225), zeroOffset, new(-3, 7));
        var extremeBoss = new EncounterDifficulty(false, new(99, 99), new(255, 255), zeroOffset, zeroOffset);
        var minimum = new EncounterDifficulty(false, new(1, 1), new(65, 65), zeroOffset, zeroOffset);
        var noOverlap = new EncounterDifficulty(true, new(80, 90), new(120, 140), new(-5, 5), new(-35, -25));
        Check(noOverlap.LevelsFor(1).Minimum == 80 && noOverlap.LevelsFor(1).Maximum == 80 &&
            noOverlap.LevelsFor(99).Minimum == 90 && noOverlap.StatsFor(20).Maximum == 120,
            "Disjoint adaptive bands did not choose the closest legal endpoint.");
        var levelOne = ToranEncounterPlan.WorldStrength("bounds", "a_data_battle_00_monster_data_01", 6, [50, 0, 4, 0, 1, 0, 5], difficulty: minimum);
        var high = ToranEncounterPlan.WorldStrength("bounds", "vzv_map_00_battle_00_monster_data_00", 20,
            [20000, 400, 100, 60, 80, 0, 1], difficulty: extremeBoss);
        Check(levelOne.Level == 1 && levelOne.Stats[1] == 0 && levelOne.Stats[3] == 0 && levelOne.Stats[5] == 0 &&
            high.Level == 99 && high.Stats[0] == 30000 && high.Stats[1] == 999 && high.Stats[5] == 0,
            "Absolute endpoints, native zeroes or stat caps were lost.");

        var game = OldSrcBase.game_work = new();
        var runtime = AvatarRuntime.Current = new()
        {
            ActiveSlots = [0, 1, 3],
            CampaignRules = new(OpenWorldFeatures.Enemies | OpenWorldFeatures.EnemyStats | OpenWorldFeatures.BossStats,
                OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true, adaptive, extremeBoss)
        };
        ToranCampaign.Current = new();
        const int tir = CombatCatalog.TirId;
        game.party_data.chara_code = new(new byte[] { tir, 8, 21, 10, 0, 0 });
        game.player_base = new PLAYER_BASE[]
        {
            new() { chara_no = tir, level = 12, hp = 1 },
            new() { chara_no = 8, level = 81, hp = 0 },
            new() { chara_no = 21, level = 99, hp = 88 },
            new() { chara_no = 10, level = 29, hp = 20 }
        };
        var furball = Actor("a_data_battle_00_monster_data_00", 3, 20, 12);
        var training = Party("a_data_battle_00_monster_party_00", 100, [1, 0, 0, 0, 0, 0]);
        var other = Party("a_data_battle_00_monster_party_01", 100, [1, 1, 1, 0, 0, 0]);
        var original = game.battle_data.battle_ground = new() { id = "a_data_battle_00", monster_data = new[] { furball }, monster_party = new[] { training, other } };
        int loads = Addressables.Count;
        Check(ToranDiscoveryBattles.Ready() && Addressables.Count == loads &&
            game.battle_data.battle_ground!.monster_data[0] is { level: >= 2 and <= 4 } trained &&
            trained.ArtAndAi == furball.ArtAndAi && trained.mochi_kin == furball.mochi_kin,
            "The guaranteed training row shuffled AI, inherited party strength or changed rewards.");
        ToranDiscoveryBattles.Release();

        game.war_no = 1;
        Check(!ToranDiscoveryBattles.Ready(), "The ordinary battle failed to wait for a shuffled donor.");
        var choice = ToranEncounterPlan.Regular(runtime.CampaignSeed, original.id, furball.id, other.id, "3")!.Value;
        var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
        var donor = Actor(choice.Bank + "_monster_data_00", 59, 800, 1111);
        handle.Result = new VIL_BATTLE_SO
        {
            id = choice.Bank,
            monster_data = new[] { donor },
            monster_party =
            Enumerable.Repeat(Party("donor", 100, [1, 1, 1, 0, 0, 0]), choice.Row + 1).ToArray()
        };
        handle.IsDone = true;
        handle.Status = AsyncOperationStatus.Succeeded;
        game.player_base[3].level = 49;
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0] is { level: 20 } rolled &&
            rolled.mochi_kin == furball.mochi_kin && rolled.item.ToArray().SequenceEqual(furball.item.ToArray()),
            "The encounter included a KO or reserve fighter, refreshed pending party strength, or changed rewards.");
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0].level == 20,
            "The active battle level was recalculated.");
        ToranDiscoveryBattles.Release();
        runtime.CampaignRules = new(OpenWorldFeatures.EnemyStats, OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true, adaptive, extremeBoss);
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0].level == 30,
            "The next battle did not pick up the changed party level.");
        ToranDiscoveryBattles.Release();
        runtime.ActiveSlots = [1];
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0].level == 12,
            "A party with no living active members did not fall back to Tir.");
        ToranDiscoveryBattles.Release();
        var standardEnemies = EncounterDifficulty.Enemies;
        var nonAdaptive = new EncounterDifficulty(false, standardEnemies.Level, standardEnemies.Stat,
            standardEnemies.AdaptiveLevel, standardEnemies.AdaptiveStat);
        runtime.CampaignRules = new(OpenWorldFeatures.EnemyStats, OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true,
            nonAdaptive, extremeBoss);
        var expected = ToranEncounterPlan.WorldStrength(runtime.CampaignSeed, furball.id, furball.level,
            [furball.hp, .. furball.noryoku.ToArray()], difficulty: nonAdaptive);
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0].level == expected.Level,
            "Disabled adaptive mode changed the static seed roll.");
        ToranDiscoveryBattles.Release();
        game.battle_data.battle_ground = new()
        {
            id = "vzv_map_00_battle_00",
            monster_data = new[] { Actor("vzv_map_00_battle_00_monster_data_00", 53, 8000, 2050) },
            monster_party = new[] { Party("final", 0, [1, 0, 0, 0, 0, 0]) }
        };
        game.war_no = 0;
        runtime.CampaignRules = new(OpenWorldFeatures.BossStats, OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true, minimum, extremeBoss);
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground!.monster_data[0].level == 99,
            "The final boss failed to use the boss range.");
        ToranDiscoveryBattles.Release();
        Addressables.Count = 0;
        ToranCampaign.Current = null;
        Console.WriteLine("Verified independent encounter bounds, training AI, battle snapshots, mixed parties, reserves, KOs, and rewards.");
    }

    private static void CheckR45Rolls()
    {
        // Levels followed by little-endian stats, calculated independently from the archived r45 source.
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        for (int index = 0; index < 64; index++)
        {
            string seed = index.ToString(CultureInfo.InvariantCulture);
            foreach (var (bank, level, stars) in new[]
            {
                ("a_data_battle_00", 4, 0), ("va7_map_00_battle_00", 15, 0), ("vb5g_map_01_battle_01", 31, 0),
                ("vc6_map_13_battle_01", 44, 1), ("vzv_map_00_battle_00", 62, 0), ("g_data_battle_00", 55, 0)
            })
            {
                var roll = ToranEncounterPlan.WorldStrength(seed, bank + "_monster_data_00", level, [8000, 500, 80, 120, 130, 0, 90], stars);
                writer.Write(roll.Level);
                foreach (ushort stat in roll.Stats) writer.Write(stat);
            }
        }
        Check(Convert.ToHexString(SHA256.HashData(bytes.ToArray())) == "0FB0B302F2ABD960F83A7F5D46952DF1868341F9BF4E0D7760A464870318A448",
            "The legacy algorithm differed from 384 archived r45 strength rolls.");
    }
}
