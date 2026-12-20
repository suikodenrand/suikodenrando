using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranClayDollTests
{
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    private static ToranCampaign ClayDollFight(string seed, string bank, int count = 1)
    {
        var run = ToranCampaign.Current = new(seed, 255, SealTravel.Progressive, true, true) { OpenWorld = true, AwaitingStart = false };
        var game = OldSrcBase.game_work = new();
        game.battle_data = new()
        {
            ground = new() { id = bank, monster_data = [new() { id = bank + "_monster_data_00" }] },
            battle_ground = new() { id = bank, monster_data = [new() { id = "va4_map_03_battle_01_monster_data_00" }] }
        };
        BattleBase.battle_work = new()
        {
            player_kazu = count,
            monster_kazu = 1,
            pm_kazu = count + 1,
            flg_table = [false, false, false],
            b_chara = [.. Enumerable.Range(0, count + 1).Select(_ => new BattleActor()), new() { chara_id = 1 }],
            pm_data = [new(), .. Enumerable.Range(0, count).Select(_ => new PM_DATA { hp = 1 }), new() { dead_flg = 1, hp = 594 }]
        };
        BattleBase.monster_yattuke_flg = [false];
        return run;
    }

    internal static void Run(EVENT_VL chamber)
    {
        var saved = (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work,
            BattleBase.battle_work, BattleBase.monster_yattuke_flg);
        try
        {
            OldSrcBase.global_work = new();
            foreach (int count in new[] { 1, 3, 6 })
                foreach (int hp in new[] { 0, 1, 594 })
                {
                    var run = ClayDollFight("1", "vac_map_28_battle_01", count);
                    var game = OldSrcBase.game_work;
                    var party = game.party_data;
                    (party.area_no, party.vil_no, party.map_no) = (11, 0, 17);
                    game.tmpEventFlagS[25] = 1;
                    BattleBase.battle_work!.pm_data[count + 1].hp = hp;
                    ToranDiscoveryFinale.OnVictory(run);
                    Check(game.tmpEventFlagS[25] == (hp == 0 ? 9 : 1), "Gide lost zero-HP victory or credited an unconfirmed KO.");
                    BattleBase.monster_yattuke_flg![0] = true;
                    ToranDiscoveryFinale.OnVictory(run);
                    Check(game.tmpEventFlagS[25] == (hp == 0 ? 9 : 1), "Kill credit overrode Gide's remaining HP.");
                    BattleBase.battle_work.pm_data[count + 1].hp = 0;
                    ToranDiscoveryFinale.OnVictory(run);
                    (party.vil_no, party.map_no) = (8, 1);
                    byte allowed = 1;
                    ToranDiscoveryFinale.CheckPassage(run, 0, ref allowed);
                    Check(game.tmpEventFlagS[25] == 9 && allowed == 1, "Gide's bridge remained closed.");
                }

            var toran = ClayDollFight("23", "vb5g_map_01_battle_01");
            var partyData = OldSrcBase.game_work.party_data;
            (partyData.area_no, partyData.vil_no, partyData.map_no, partyData.x, partyData.y) = (1, 48, 1, 25, 42);
            var entry = chamber.eventDat[0];
            toran.Boss.InspectCommand(toran, new() { eventWK = entry, eventComTMP = entry.eventCom });
            toran.Boss.OnExperience(toran);
            Check(!toran.BossDefeated, "Toran credited an unconfirmed KO.");
            BattleBase.monster_yattuke_flg![0] = true;
            toran.Boss.OnExperience(toran);
            Check(!toran.BossDefeated, "Kill credit overrode Toran's remaining HP.");
            BattleBase.battle_work!.pm_data[2].hp = 0;
            toran.Boss.OnExperience(toran);
            Check(toran.BossDefeated, "Toran failed to credit the damage victory.");

            var venus = ClayDollFight("497", "vs1_map_06_battle_01");
            var original = OldSrcBase.game_work.battle_data!.ground!;
            original.monster_data = [new() { id = "vs1_map_02_battle_01_monster_data_00" }, new() { id = "vs1_map_02_battle_01_monster_data_01" }];
            var village = OldSrcBase.global_work.village_c;
            village.mapVillage.opd_ext_patch = [original];
            village.vil.name = "vs1";
            (village.player.map_x, village.player.map_y) = (16, 34);
            OldSrcBase.game_work.party_data.map_no = 6;
            var trigger = new EVENT_WK { eventForm = new([8, 214, 128, 11, 16, 22, 12, 34, 36, 6]), eventCom = new([71, 0, 253]) };
            venus.Boss.InspectCommand(venus, new() { eventNo = 2, eventWK = trigger, eventComTMP = trigger.eventCom });
            venus.Boss.OnExperience(venus);
            Check(OldSrcBase.game_work.tmpEventFlagS[214] == 0, "Venus Shell credited an unconfirmed KO.");
            BattleBase.monster_yattuke_flg![0] = true;
            venus.Boss.OnExperience(venus);
            Check(OldSrcBase.game_work.tmpEventFlagS[214] == 0, "Kill credit overrode Venus Shell's remaining HP.");
            BattleBase.battle_work!.pm_data[2].hp = 0;
            venus.Boss.OnExperience(venus);
            Check(OldSrcBase.game_work.tmpEventFlagS[214] == 128 && !venus.Boss.SonyaDefeated,
                "Venus Shell damage victory affected the wrong fortress progression.");
            Console.WriteLine("SOD-018 passed Gide bridge, Toran and Venus Shell damage-only victory flags.");
        }
        finally
        {
            (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work,
                BattleBase.battle_work, BattleBase.monster_yattuke_flg) = saved;
        }
    }
}
