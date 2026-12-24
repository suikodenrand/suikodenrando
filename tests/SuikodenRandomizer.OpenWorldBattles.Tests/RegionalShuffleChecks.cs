using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

internal static partial class Program
{
    private static readonly int[] NativeXp =
        [1, 2, 3, 5, 7, 10, 15, 20, 30, 50, 70, 90, 120, 160, 200, 400, 900, 1600, 2600, 3900, 5100, 6000, 6900, 7500, 8000, 8500, 9000, 9300, 9700, 10000];

    private static void CheckRegionalShuffle()
    {
        var dir = Directory.CreateTempSubdirectory("shuffle-179-");
        try
        {
            const string seed = "179";
            var rules = Profile(SevenSealsDifficulty.Original,
                CampaignExtras.MixedFormations | CampaignExtras.WiderStats | CampaignExtras.EnemyVariants | CampaignExtras.BossVariants,
                features: OpenWorldFeatures.Enemies);
            rules.Store(dir.FullName, "existing", "original", seed);
            var path = StoryRandomizerRules.BindingPath(dir.FullName, "existing");
            var bytes = File.ReadAllBytes(path);
            var saved = StoryRandomizerRules.Load(dir.FullName, "existing", "original", seed);
            Check(ToranEncounterPlan.RegionalShuffle(saved.Options) &&
                !ToranEncounterPlan.RegionalShuffle(Profile(SevenSealsDifficulty.Custom).Options) &&
                !ToranEncounterPlan.RegionalShuffle(Profile(SevenSealsDifficulty.Hard, permanent: true).Options), "Profile isolation");
            CheckFirstRegional(saved.Options, true);
            CheckFirstRegional(saved.Options, false);
            CheckSecondRegional();
            Check(File.ReadAllBytes(path).SequenceEqual(bytes), "Existing rules changed.");
        }
        finally { dir.Delete(true); }

        CheckSpeciesScaling();
        CheckFirstShuffleBalance();
        foreach (var tier in new[] { Tier.Ordinary, Tier.Veteran, Tier.Elite })
        {
            int last = int.MaxValue;
            for (int gap = 0; gap <= 24; gap++)
            {
                int raw = NativeXp[ToranEncounterPlan.TableIndex(5, 5 + gap)];
                int adjusted = ToranEncounterPlan.ProtectedContribution(raw, tier == Tier.Elite ? 200 : 160, gap, tier);
                int xp = ToranEncounterPlan.ProtectedAward(Math.Max(5, raw / 4), 4, raw, raw * (int)tier,
                    adjusted, adjusted * (int)tier, int.MaxValue, 2);
                Check(xp <= last && (gap < 10 && tier != Tier.Ordinary || raw == adjusted), "Invalid XP taper.");
                if (gap is >= 2 and <= 5 && tier != Tier.Ordinary)
                    Check(xp == (tier == Tier.Elite ? 75 : 50), "Level 5 variant floor");
                last = xp;
            }
        }
        Check(ToranEncounterPlan.ProtectedAward(60, 4, 240, 240, 320, 400, int.MaxValue, 2) == 105 &&
            ToranEncounterPlan.ProtectedAward(120, 4, 240, 240, 320, 400, int.MaxValue, 2) == 210 &&
            ToranEncounterPlan.ProtectedAward(60, 4, 240, 240, 320, 400, 64, 2) == 84 &&
            ToranEncounterPlan.ProtectedAward(0, 4, 240, 240, 320, 400, 64, 2) == 0, "Mixed XP, Fortune, cap or KO");
        Console.WriteLine("PASS Shuffle saved 179, both encounters, retry, early moves, attack bands, XP taper, Fortune, KO, both games.");
    }

    private static void CheckFirstRegional(OpenWorldOptions rules, bool ivy)
    {
        ToranCampaign.Current = null;
        var game = OldSrcBase.game_work = new();
        AvatarRuntime.Current = new() { CampaignSeed = "179", CampaignRules = rules };
        string area = ivy ? "va8_map_00_battle_00" : "va7_map_01_battle_00";
        string origin = ivy ? area : "va7_map_00_battle_00";
        int row = game.war_no = ivy ? 1 : 4;
        byte code = ivy ? (byte)2 : (byte)4;
        var local = Party(origin + "_monster_party_0" + row, 100, [code, code, 0, 0, 0, 0]);
        var actors = Enumerable.Range(0, code).Select(i => Actor(origin + "_monster_data_0" + i, ivy ? (byte)9 : (byte)5, 120, 25)).ToArray();
        actors[^1].noryoku[0] = ivy ? (ushort)95 : (ushort)47;
        actors[^1].noryoku[4] = ivy ? (ushort)18 : (ushort)10;
        var source = game.battle_data.battle_ground = new()
        {
            id = area,
            monster_data = actors,
            monster_party = Enumerable.Repeat(local, row + 1).ToArray()
        };
        string bank = ivy ? "f_data_battle_00" : "vs1_map_02_battle_00";
        var visitor = Actor(bank + "_monster_data_00", ivy ? (byte)49 : (byte)54, 250, 99);
        visitor.noryoku[0] = ivy ? (ushort)290 : (ushort)360;
        visitor.noryoku[4] = ivy ? (ushort)170 : (ushort)180;
        visitor.monster_function_index = ivy ? 1079 : 1011;
        visitor.action_function_index = ivy ? new(new short[] { 0, 0, 0, 0, 0, 0, 0, 0, 1082, 1083, 0 }) : new(8);
        visitor.action_table = new(ivy ? 11 : 8);
        var incoming = Party("visitor", 100, [1, 1, 0, 0, 0, 0]);
        for (int repeat = 0; repeat < 2; repeat++)
        {
            Check(!ToranDiscoveryBattles.Ready() && Addressables.LastKey == "gsd1-classic-battle-" + bank, "Seed 179 donor " + Addressables.LastKey);
            var load = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
            load.Result = new() { id = bank, monster_data = new[] { visitor }, monster_party = new[] { incoming, incoming } };
            load.IsDone = true;
            load.Status = AsyncOperationStatus.Succeeded;
            Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.Ready(), "Donor not prepared");
            var active = game.battle_data.battle_ground;
            if (ivy)
            {
                var plant = active.monster_data[0];
                var pair = active.monster_party[row];
                Check(plant.id == visitor.id && plant.ArtAndAi == visitor.ArtAndAi &&
                    plant.level == 9 && plant.noryoku[0] == 53 && plant.noryoku[4] == 31 &&
                    plant.monster_function_index == 1079 && plant.action_table.Count == 11 &&
                    plant.action_function_index.ToArray().SequenceEqual(visitor.action_function_index.ToArray()) &&
                    pair.monster_kazu == 2 && pair.monster_code[0] == 1 && pair.monster_code[1] == 1 &&
                    visitor.level == 49 && visitor.noryoku[0] == 290 && visitor.noryoku[4] == 170 &&
                    actors[1].noryoku[0] == 95 && actors[1].noryoku[4] == 18, "Killer Ivy identity, moves or power");
                Console.WriteLine($"Seed 179 Tigerwolf pass {repeat + 1}: two Lv. 9 Killer Ivies, STR 53 MAG 31, controller 1079 and both callbacks retained.");
            }
            else
            {
                var elite = active.monster_data[0];
                Check(ToranDiscoveryBattles.TierFor(1) == Tier.Elite && elite.level == 5 && elite.noryoku[0] == 33 && elite.noryoku[4] == 17 &&
                    visitor.noryoku[0] == 360 && elite.id == visitor.id, "Elite Soldier offense or tier");
                var fight = BattleBase.battle_work = new()
                {
                    player_kazu = 4,
                    monster_kazu = 2,
                    b_chara = Enumerable.Range(0, 7).Select(_ => new ActorView { chara_id = 1 }).ToArray(),
                    p_battle_data = Enumerable.Range(0, 5).Select(_ => new P_BATTLE_DATA()).ToArray(),
                    monster_data_table = new MONSTER_DATA[] { new() { level = 5 } }
                };
                for (int i = 1; i <= 4; i++) fight.p_battle_data[i].player_data.player_base.level = 7;
                BattleBase.g1_exp_table = new(NativeXp);
                BattleBase.monster_yattuke_flg = new(new[] { true, true });
                BattleBase.exit_work = new() { exp = new[] { 77, 60, 60, 60, 60 } };
                S1CampaignExperience.Postfix();
                Check(BattleBase.exit_work.exp!.ToArray().SequenceEqual(new[] { 77, 150, 150, 150, 150 }), "Pair XP");
                BattleBase.monster_yattuke_flg[1] = false;
                fight.p_battle_data[2].player_data.player_base.monsyo_data = new() { monsyo_id = 22 };
                BattleBase.exit_work.exp = new[] { 77, 30, 60, 30, 0 };
                S1CampaignExperience.Postfix();
                Check(BattleBase.exit_work.exp.ToArray().SequenceEqual(new[] { 77, 75, 150, 75, 0 }), "Kill credit, KO or Fortune");
            }
            ToranDiscoveryBattles.Release();
            Check(game.battle_data.battle_ground == source && load.Released, "Source restoration");
        }
    }

    private static void CheckSecondRegional()
    {
        var system = OldSrcBase.game_work.sys_work = new();
        var chapter = new BattleChapter();
        var local = new MONSTER_DATA { id = "va11_00_00", level = 8, para = new(new ushort[] { 40, 20, 12, 10, 21, 19, 11 }) };
        var row = new MONSTER_PARTY_DATA { monster_kazu = 3, monster_code = new(new sbyte[] { 0, 1, 1, 1, 0, 0 }) };
        var source = system.battle_data = new() { id = "va11_00", monster_data = new[] { null!, local }, monster_party = new[] { row, row } };
        var seed = MixedSeed(true, source.id, 1, "visitor", "other");
        Gsd2Runtime.Current = new()
        {
            IsAdmitted = true,
            CampaignSeed = seed,
            CampaignRules = Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants, features: OpenWorldFeatures.Enemies).Options
        };
        var target = Gsd2EncounterPlan.Regular(seed, source.id, local.id, 1, "3")!.Value;
        var visitor = new MONSTER_DATA { id = "visitor", level = 48, hp = 1500, para = new(new ushort[] { 305, 240, 77, 77, 77, 77, 77 }) };
        visitor.attack_data = new MONSTER_ATTACK_DATA[] { new() { attack_type = 1, attack_prob = 100, kaisu = 0, attack = 305, tech = 88 }, new(), new(), new() };
        foreach (int hits in new[] { 0, 3 })
        {
            visitor.attack_data[0].kaisu = (byte)hits;
            system.yobi[0] = 2;
            Check(!Gsd2StoryEncounters.Ready(chapter), "Second donor");
            var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
            handle.Result = new() { id = target.Bank, monster_data = new[] { null!, visitor }, monster_party = Enumerable.Repeat(row, target.Row + 1).ToArray() };
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
            Check(Gsd2StoryEncounters.Ready(chapter), "Second ready");
            var actor = system.battle_data.monster_data[1];
            if (hits == 0)
            {
                Check(actor.id == visitor.id && actor.para[0] == 51 && actor.para[1] == 33 &&
                    actor.attack_data[0].attack == 51 && actor.attack_data[0].tech == 88 &&
                    visitor.attack_data[0].attack == 305, "S2 visitor offense");
                var fight = new BATTLE_WORK
                {
                    player_kazu = 2,
                    c_varia_dat = new C_VARIA_DAT[] { new() { level = 10 }, new() { level = 10 } },
                    dead_monster = 1,
                    dead_monster_data = new MONSTER_DEAD_DATA[] { new() { chara_id = 1 } },
                    monster_data = system.battle_data.monster_data,
                    exit_work = new() { exp = new[] { 120, 0 }, nokori_player_kazu = 1 }
                };
                Gsd2CampaignExperience.Postfix(fight, new() { battle_work = fight, exp_table = new(NativeXp) });
                Check(fight.exit_work.exp![0] == 300 && fight.exit_work.exp[1] == 0, "S2 survivor XP");
            }
            else Check(actor.id == visitor.id && actor.para[0] == 51 && actor.para[1] == 33 &&
                actor.attack_data[0].kaisu == 3 && actor.attack_data[0].attack == 51 &&
                visitor.attack_data[0].attack == 305, "S2 multi-hit visitor identity, repeats or power");
            Gsd2StoryEncounters.Release(chapter);
            Check(system.battle_data == source && handle.Released, "S2 restoration");
        }
    }
}
