using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranOriginalBossTests
{
    private const string Bank = "ve3_map_20_battle_01";
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        CheckSlot("ve3", 23, 0, Bank, Bank + "_monster_data_00", 1, 206, 16, 38, 40, 59, 61);
        CheckSlot("vf2", 9, 0, "vf2_map_09_battle_01", "vf2_map_09_battle_01_monster_data_00", 2, 209, 128, 35, 41, 10, 22);
        CheckSlot("vs1", 6, 2, "vs1_map_06_battle_01", "vs1_map_02_battle_01_monster_data_00", 2, 214, 128, 16, 22, 34, 36);
        CheckSlot("vs1", 2, 0, "vs1_map_02_battle_01", "vs1_map_02_battle_01_monster_data_00", 2, 214, 0, 24, 28, 23, 25);
    }

    private static void CheckSlot(string asset, byte map, int index, string bankId, string firstActor, int count,
        byte flag, byte mask, byte left, byte right, byte top, byte bottom)
    {
        var game = OldSrcBase.game_work;
        var village = OldSrcBase.global_work.village_c;
        var party = game.party_data;
        var previous = (party.map_no, party.field_village_flag, village.vil.name, village.player.map_x, village.player.map_y);
        var bank = game.battle_data;
        var work = BattleBase.battle_work;
        var banks = village.mapVillage.opd_ext_patch;
        byte flags = game.tmpEventFlagS[flag];
        try
        {
            var run = new ToranCampaign(travel: SealTravel.Free) { OpenWorld = true };
            (party.map_no, party.field_village_flag, village.vil.name, village.player.map_x, village.player.map_y) = (map, 0, asset, left, top);
            game.tmpEventFlagS[flag] = 4;
            var original = new BATTLE_FIELD { id = bankId, monster_data = Enumerable.Range(0, count).Select(i => new MONSTER_DATA { id = i == 0 ? firstActor : "secondary" }).ToList() };
            village.mapVillage.opd_ext_patch = [new() { id = "other-bank" }];
            game.battle_data = new() { ground = original };
            BattleBase.battle_work = new() { player_kazu = 1, monster_kazu = 1, pm_kazu = 2, pm_data = [new(), new() { hp = 1 }, new() { hp = 0 }] };
            var trigger = new EVENT_WK { eventForm = new(mask == 0 ? [11, left, right, 12, top, bottom, 6] : [8, flag, mask, 11, left, right, 12, top, bottom, 6]), eventCom = new([71, 0, 253]) };
            Event_c Driver() => new() { eventNo = index, eventWK = trigger, eventComTMP = new(trigger.eventCom.ToArray()) };
            void Dispatch(byte[] expected)
            {
                var driver = Driver();
                run.Boss.InspectCommand(run, driver);
                Check(driver.eventComTMP.SequenceEqual(expected), "Unexpected original boss command.");
            }
            void Gate(byte expected)
            {
                byte allowed = 1;
                run.Boss.CheckOriginalRetry();
                run.Boss.CheckOriginalGate(run, Driver(), ref allowed);
                Check(allowed == expected, "Unexpected original boss gate state.");
            }
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "An unrelated battle granted boss victory.");
            Gate(0);
            Dispatch([253]); // Wrong bank.
            village.mapVillage.opd_ext_patch = [original];
            Gate(1);
            Dispatch([71, 0, 253]);
            Gate(0);
            Dispatch([253]);
            original.id = "other-bank";
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "A wrong-bank reward granted boss victory.");
            original.id = bankId;
            BattleBase.battle_work.pm_data[2].hp = 1;
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "A surviving enemy granted victory.");
            run.Boss.OnBattleEnd();
            Gate(0);
            village.player.map_y = checked((byte)(bottom + 1));
            Gate(1);
            village.player.map_y = top;
            Dispatch([71, 0, 253]);
            BattleBase.battle_work.pm_data[2].hp = 0;
            BattleBase.battle_work.pm_data[1].hp = 0;
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "A party wipe granted victory.");
            run.Boss.OnRecoveredWipe();
            BattleBase.battle_work.pm_data[1].hp = 1;
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "A stale reward after recovered wipe granted victory.");
            Gate(0);
            village.player.map_y = checked((byte)(bottom + 1));
            Gate(1);
            village.player.map_y = top;
            Dispatch([71, 0, 253]);
            BattleBase.battle_work.flg_table = [false, false, true];
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == 4 && !run.Boss.SonyaDefeated, "A retreat granted boss victory.");
            BattleBase.battle_work.flg_table[2] = false;
            run.Boss.OnExperience(run);
            Check(game.tmpEventFlagS[flag] == (4 | mask) && run.Boss.SonyaDefeated == (mask == 0) && run.SealMask == 0 && !run.BossDefeated, "Victory changed unrelated progression.");
            run.Boss.OnBattleEnd();
            bool sonya = run.Boss.SonyaDefeated;
            run = new ToranCampaign(travel: SealTravel.Free) { OpenWorld = true }; // Reopened snapshot.
            run.Boss.SonyaDefeated = sonya;
            Gate(0);
            Dispatch([253]);
            run = new ToranCampaign(travel: SealTravel.Legacy) { OpenWorld = true };
            var untouched = Driver();
            run.Boss.InspectCommand(run, untouched);
            Check(untouched.eventComTMP.SequenceEqual(trigger.eventCom), "Legacy mode handled a modern boss command.");
        }
        finally
        {
            (party.map_no, party.field_village_flag, village.vil.name, village.player.map_x, village.player.map_y) = previous;
            game.tmpEventFlagS[flag] = flags;
            game.battle_data = bank;
            BattleBase.battle_work = work;
            village.mapVillage.opd_ext_patch = banks;
        }
        Console.WriteLine($"{bankId}: bank validation, duplicate suppression, defeat/retry, victory marker and snapshot reload passed.");
    }

    internal static void ReplayOther(string asset, int map, EVENT_VL original, int index, int left, int top, byte flag, byte mask, params int[] untouched)
    {
        var old = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c;
        var previous = (village.vil.name, village.vil.eventData, village.fm_party_data.map_no);
        try
        {
            ToranCampaign.Current = new(travel: SealTravel.Free) { OpenWorld = true };
            var stockCode = original.eventDat[index].eventCom.ToArray();
            var stockFlag = original.eventDat[index].flag1;
            var repaired = ToranPassageTests.Visit(asset, map, original);
            var approach = repaired.eventDat[index];
            Check(approach.flag1 == 0 && (mask == 0 || approach.eventForm.Take(3).SequenceEqual(new byte[] { 8, flag, mask })) &&
                approach.eventCom.SequenceEqual(new byte[] { 71, 0, 253 }) && ToranPassageTests.At(approach, left, top, 0), "Original boss room not recognized.");
            foreach (int i in untouched)
                Check(repaired.eventDat[i].eventForm.SequenceEqual(original.eventDat[i].eventForm) && repaired.eventDat[i].eventCom.SequenceEqual(original.eventDat[i].eventCom), "Ordinary boss room event changed.");
            if ((asset, map) == ("vs1", 6)) Check(!ToranPassageTests.At(repaired.eventDat[0], 19, 40, 0) && repaired.eventDat[0].eventCom.SequenceEqual(new byte[] { 253 }), "Venus story arrival was left active.");
            if ((asset, map) == ("vs1", 2))
            {
                foreach (int i in new[] { 1, 8, 9, 10 })
                    Check(repaired.eventDat[i].eventCom.SequenceEqual(new byte[] { 253 }), "A Sonya story continuation remained active.");
                ToranCampaign.Current.Boss.SonyaDefeated = true;
                var finished = ToranPassageTests.Visit(asset, map, original);
                Check(!ToranPassageTests.At(finished.eventDat[index], left, top, 0), "A loaded Sonya completion rearmed the fight.");
                ToranCampaign.Current.Boss.SonyaDefeated = false;
            }
            Check(original.eventDat[index].eventCom.SequenceEqual(stockCode) && original.eventDat[index].flag1 == stockFlag, "Original source was changed.");
            ToranCampaign.Current = new(travel: SealTravel.Legacy) { OpenWorld = true };
            Check(ToranPassageTests.Visit(asset, map, original).eventDat[index].eventCom.SequenceEqual(original.eventDat[index].eventCom), "Legacy boss room changed.");
        }
        finally
        {
            ToranCampaign.Current = old;
            (village.vil.name, village.vil.eventData, village.fm_party_data.map_no) = previous;
        }
        Console.WriteLine($"{asset}/{map}: original boss room, neighbor events and legacy replay passed.");
    }

    internal static void Replay(EVENT_VL original)
    {
        var old = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c;
        var previous = (village.vil.name, village.vil.eventData, village.fm_party_data.map_no);
        try
        {
            ToranCampaign.Current = new(travel: SealTravel.Progressive) { OpenWorld = true };
            var repaired = ToranPassageTests.Visit("ve3", 23, original);
            Check(repaired.eventDat[0].eventCom.SequenceEqual(new byte[] { 71, 0, 253 }), "Original Neclord room was not recognized.");
            var approach = repaired.eventDat[0];
            var exit = repaired.eventDat[16];
            Check(ToranPassageTests.At(approach, 39, 61, 0) && !ToranPassageTests.At(approach, 39, 62, 2) && ToranPassageTests.At(exit, 39, 62, 2), "Neclord threshold overlaps the exit.");
            foreach (int i in new[] { 1, 12, 13 })
                Check(!ToranPassageTests.At(repaired.eventDat[i], 39, 60, 0) && repaired.eventDat[i].eventCom.SequenceEqual(new byte[] { 253 }), "Wedding scene remained active.");
            foreach (int i in new[] { 15, 16 })
                Check(repaired.eventDat[i].eventCom.SequenceEqual(original.eventDat[i].eventCom) && repaired.eventDat[i].eventForm.SequenceEqual(original.eventDat[i].eventForm), "Chest or exit changed.");
            Check(original.eventDat[0].flag1 == 3 && original.eventDat[0].eventCom.Count == 307, "Original room was mutated.");
            ToranCampaign.Current = new(travel: SealTravel.Legacy) { OpenWorld = true };
            Check(ToranPassageTests.Visit("ve3", 23, original).eventDat[0].eventCom.SequenceEqual(original.eventDat[0].eventCom), "Legacy room changed.");
            var altered = new EVENT_VL();
            altered.CopyFrom(original);
            var code = altered.eventDat[0].eventCom.ToArray();
            code[0] = 253;
            altered.eventDat[0].eventCom = new(code);
            ToranCampaign.Current = new(travel: SealTravel.Free) { OpenWorld = true };
            Check(ToranPassageTests.Visit("ve3", 23, altered).eventDat[0].eventCom.SequenceEqual(code), "Unknown native scene was overwritten.");
        }
        finally
        {
            ToranCampaign.Current = old;
            (village.vil.name, village.vil.eventData, village.fm_party_data.map_no) = previous;
        }
        Console.WriteLine("Neclord: exact original room, exit and chest preservation, legacy and unknown-room replay passed.");
    }
}
