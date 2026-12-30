using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

internal static partial class Program
{
    private static void CheckEliteRecovery()
    {
        var saved = (AvatarRuntime.Current, Gsd2Runtime.Current, ToranCampaign.Current, OldSrcBase.game_work,
            BattleBase.battle_work, BattleBase.monster_yattuke_flg);
        int rolls = OldSrcBase.Rolls;
        try
        {
            foreach (int count in new[] { 1, 6 })
            {
                FirstRecovery(count, false);
                FirstRecovery(count, true);
                SecondRecovery(count);
            }
            Check(rolls == OldSrcBase.Rolls, "Elite recovery consumed native RNG.");
            Console.WriteLine("Passive recovery passed in Shuffle for both games and in Seven Seals, including mixed formations, KOs, retries, queue and ownership checks.");
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            Gsd2StoryEncounters.Release();
            (AvatarRuntime.Current, Gsd2Runtime.Current, ToranCampaign.Current, OldSrcBase.game_work,
                BattleBase.battle_work, BattleBase.monster_yattuke_flg) = saved;
        }
    }

    private static void FirstRecovery(int count, bool world)
    {
        const string bank = "c_data_battle_00";
        var game = OldSrcBase.game_work = new();
        var tough = Actor(bank + "_monster_data_00", 20, 1000, 20);
        var plain = Actor(bank + "_monster_data_01", 20, 1000, 20);
        var formation = Party("mixed", 100, [1, 1, 1, 2, 0, 0]);
        var stock = game.battle_data.battle_ground = new()
        {
            id = bank,
            monster_party = new[] { formation, formation, formation },
            monster_data = new[] { tough, plain }
        };
        game.war_no = 2;
        var seed = MixedSeed(false, bank, 2, tough.id, plain.id);
        var runtime = AvatarRuntime.Current = new() { CampaignSeed = seed };
        ToranCampaign.Current = world ? new() { Seals = new(seed, false, SealTravel.Progressive) } : null;
        runtime.CampaignRules = world
            ? new(OpenWorldFeatures.None, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                sevenSealsV12: true, graduatedExperience: false, extras: CampaignExtras.EnemyVariants)
            : Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants).Options;
        for (int retry = 0; retry < 2; retry++)
        {
            Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.TierFor(1) == Tier.Elite &&
                ToranDiscoveryBattles.TierFor(2) == Tier.Ordinary, "S1 recovery lost the selected variants.");
            var active = game.battle_data.battle_ground;
            var work = BattleBase.battle_work = new()
            {
                battle_phase_no = 3,
                player_kazu = count,
                monster_kazu = 4,
                pm_kazu = count + 4,
                flg_table = new(3),
                b_chara = Enumerable.Range(0, count + 5).Select(_ => new ActorView()).ToArray(),
                pm_data = Enumerable.Range(0, count + 5).Select(_ => new PM_DATA()).ToArray()
            };
            BattleBase.monster_yattuke_flg = new(4);
            work.pm_data[count].hp = 1;
            for (int i = 0; i < 4; i++)
            {
                byte code = i == 3 ? (byte)2 : (byte)1;
                int index = count + 1 + i;
                work.b_chara[index].chara_id = code;
                ushort maximum = active.monster_data[code - 1].hp;
                if (retry != 0) maximum = (ushort)(maximum * (count == 1 ? 8 : 12) / 10);
                work.pm_data[index] = new() { hp = maximum, max_hp = maximum };
            }
            var first = work.pm_data[count + 1];
            var other = work.pm_data[count + 2];
            var injured = work.pm_data[count + 3];
            var ordinary = work.pm_data[count + 4];
            injured.hp = 1;
            void Boundary() => S1EliteRecovery.Postfix(-1);
            Boundary();
            int threshold = first.max_hp / 2;
            first.hp = threshold + 1;
            other.hp = ordinary.hp = 10;
            other.dead_flg = 1;
            Boundary();
            Check(first.hp == threshold + 1 && other.hp == 10 && ordinary.hp == 10 && injured.hp == 1, "S1 healed ineligible actors.");
            first.hp = threshold;
            first.max_hp++;
            Boundary();
            first.max_hp--;
            Check(first.hp == threshold, "S1 healing followed a changed maximum.");
            S1EliteRecovery.Postfix(0);
            work.flg_table[2] = true;
            Boundary();
            work.flg_table[2] = false;
            first.damage = 1;
            Boundary();
            first.damage = 0;
            first.status = 1;
            Boundary();
            first.status = 0;
            BattleBase.monster_yattuke_flg[0] = true;
            Boundary();
            BattleBase.monster_yattuke_flg[0] = false;
            work.pm_data[count].hp = 0;
            Boundary();
            work.pm_data[count].hp = 1;
            formation.data.function_index[0] = 7;
            Boundary();
            formation.data.function_index[0] = 0;
            formation.party_flg = -1073741824;
            Boundary();
            formation.party_flg = 100;
            Check(first.hp == threshold, "S1 healed during cleanup, wipe, pending damage, status or a scripted fight.");
            other.dead_flg = 0;
            other.hp = 0;
            Boundary();
            Check(first.hp == threshold + first.max_hp / 10 && other.hp == 0, "S1 failed the threshold or revived a KO.");
            first.hp = other.hp = 1;
            Boundary();
            Check(first.hp == 1 && other.hp == 1 + other.max_hp / 10 && ordinary.hp == 10 && injured.hp == 1 &&
                work.pm_data[count].hp == 1 && active.monster_data[0].hp == 1500, "S1 shared a charge or changed another combatant.");
            ToranDiscoveryBattles.Release();
            Boundary();
            Check(game.battle_data.battle_ground == stock && tough.hp == 1000, "S1 recovery leaked into the next encounter.");
        }
    }

    private static void SecondRecovery(int count)
    {
        const string bank = "va11_00";
        var game = OldSrcBase.game_work = new();
        var chapter = new BattleChapter();
        var tough = new MONSTER_DATA { id = "va11_00_00", hp = 1000 };
        var plain = new MONSTER_DATA { id = "va11_00_01", hp = 1000 };
        var formation = new MONSTER_PARTY_DATA
        {
            monster_kazu = 5,
            monster_code = new(new sbyte[] { 1, 1, 1, 2, 0, 2 }),
            data = { battle_start_func_index = 20 }
        };
        var system = game.sys_work;
        system.yobi[0] = 10;
        var stock = system.battle_data = new()
        {
            id = bank,
            monster_party = Enumerable.Repeat(formation, 10).ToArray(),
            monster_data = new[] { null!, tough, plain }
        };
        var runtime = Gsd2Runtime.Current = new()
        {
            IsAdmitted = true,
            CampaignSeed = MixedSeed(true, bank, 9, tough.id, plain.id),
            CampaignRules = Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants).Options
        };
        for (int retry = 0; retry < 2; retry++)
        {
            Check(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.TierFor(1) == Tier.Elite &&
                Gsd2StoryEncounters.TierFor(2) == Tier.Ordinary, "S2 recovery lost the selected variants.");
            var active = system.battle_data!;
            var work = new BATTLE_WORK
            {
                battle_phase_no = 4,
                player_kazu = count,
                monster_kazu = 5,
                pm_kazu = count + 5,
                monster_party_index = 10,
                monster_party_data = active.monster_party[9],
                // S2 BattleDataSetup scales its own copies before creating actors.
                monster_data = active.monster_data.ToArray().Select(def => def is null ? null! : new MONSTER_DATA
                {
                    id = def.id,
                    hp = retry == 0 ? def.hp : (ushort)(def.hp * (count == 1 ? 8 : 12) / 10)
                }).ToArray(),
                flg_table = new(3),
                pm_data = Enumerable.Range(0, count + 5).Select(_ => new PM_DATA()).ToArray()
            };
            work.pm_data[count - 1].hp = 1;
            var manager = new BattleManager { battle_work = work };
            for (int i = 0; i < 5; i++)
            {
                byte code = i < 3 ? (byte)1 : (byte)2;
                ushort maximum = work.monster_data[code].hp;
                work.pm_data[count + i] = new() { chara_id = code, hp = maximum, max_hp = maximum, disp_hp = (short)maximum };
            }
            var first = work.pm_data[count];
            var other = work.pm_data[count + 1];
            var stale = work.pm_data[count + 2];
            var ordinary = work.pm_data[count + 4];
            void Boundary() => S2EliteRecovery.Postfix(manager, -1);
            Boundary();
            first.hp = first.disp_hp = 100;
            other.hp = other.disp_hp = 0;
            ordinary.hp = ordinary.disp_hp = 10;
            first.max_hp++;
            Boundary();
            first.max_hp--;
            Check(first.hp == 100 && first.disp_hp == 100, "S2 healing followed a changed maximum.");
            work.pm_data[count + 2] = new() { chara_id = 1, hp = 10, disp_hp = 10, max_hp = stale.max_hp };
            work.action_top = new();
            Boundary();
            work.action_top = null;
            work.action_sp = new();
            Boundary();
            work.action_sp = null;
            first.turn_end_dead_flg = true;
            Boundary();
            first.turn_end_dead_flg = false;
            first.disp_dead_flg = 1;
            Boundary();
            first.disp_dead_flg = 0;
            first.disp_hp = 99;
            Boundary();
            first.disp_hp = 100;
            first.disp_status = 1;
            Boundary();
            first.disp_status = 0;
            work.monster_party_index = 9;
            Boundary();
            work.monster_party_index = 10;
            formation.data.phase_end_func_index = 4;
            Boundary();
            formation.data.phase_end_func_index = 0;
            runtime.IsAdmitted = false;
            Boundary();
            runtime.IsAdmitted = true;
            Check(first.hp == 100 && first.disp_hp == 100 && other.hp == 0, "S2 modified an unowned, queued, scripted or dead combatant.");
            Boundary();
            Check(first.hp == 100 + first.max_hp / 10 && first.disp_hp == first.hp &&
                work.pm_data[count + 2].hp == 10 && ordinary.hp == 10, "S2 mismatched display HP, changed an ordinary actor or reused a stale slot.");
            first.hp = first.disp_hp = 20;
            other.hp = other.disp_hp = 10;
            Boundary();
            Check(first.hp == 20 && first.disp_hp == 20 && other.hp == 10 + other.max_hp / 10 && other.hp == other.disp_hp,
                "S2 shared a charge or repeated recovery.");
            Gsd2StoryEncounters.Release(chapter);
            Boundary();
            Check(system.battle_data == stock && tough.hp == 1000, "S2 recovery changed the original definition.");
        }
    }
}
