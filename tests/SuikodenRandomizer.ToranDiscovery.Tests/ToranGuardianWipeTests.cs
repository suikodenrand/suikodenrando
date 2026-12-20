using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ToranDiscoveryChest
    {
        internal static bool BytesMatch(Il2CppStructArray<byte>? actual, IReadOnlyList<byte> expected) =>
            actual?.SequenceEqual(expected) == true;
    }

    internal static class ToranDiscoveryBattles
    {
        internal static BATTLE_FIELD? OriginalGround(BATTLE_DATA data) => data.ground;
    }
}

internal static class ToranGuardianWipeTests
{
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var room = new EVENT_VL();
        foreach (var (test, mask, size, first) in new (byte, byte, int, byte)[] { (8, 64, 60, 16), (8, 128, 134, 9), (7, 128, 57, 10) })
        {
            var command = new byte[size];
            command[0] = first;
            if (size == 60) command[53] = 71;
            room.eventDat.Add(new() { eventForm = new([test, 12, mask, 6, 6, 6, 6, 6]), eventCom = new(command) });
        }
        CheckChamber(room);
        ToranClayDollTests.Run(room);
    }

    internal static void CheckDeepDoor(EVENT_VL passage, EVENT_VL chamber)
    {
        static int SavedFlags(int index) => index == 12 ? 0xEB : 0;

        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        var party = OldSrcBase.game_work.party_data;
        var origin = (party.area_no, party.vil_no, party.map_no, party.x, party.y);
        try
        {
            foreach (byte area in new byte[] { 1, 9 })
            {
                (party.area_no, party.vil_no) = (area, 4);
                var door = ToranPassageTests.Visit("vb5", 19, passage).eventDat[1];
                Check(ToranPassageTests.At(door, 52, 45, 2) && !ToranPassageTests.At(door, 52, 44, 2),
                    "The original deep door cannot be approached from the ruins.");
                var transfer = Driver(door, 1);
                run.Boss.InspectCommand(run, transfer);
                Check(transfer.eventComTMP.SequenceEqual(new byte[] { 3, 250, 1, 48, 1, 25, 42, 253 }),
                    "The real deep door did not select the guardian chamber.");
                transfer.eventComTMPindex = 1;
                int result = 0;
                Check(ToranDiscoveryCastleTransferPatch.Prefix(transfer, ref result) && transfer.eventComTMPindex == 1,
                    "The HQ redirect intercepted the guardian chamber transfer.");

                (party.area_no, party.vil_no, party.x, party.y) = (1, 48, 25, 42);
                var working = ToranPassageTests.Visit("vb5g", 1, chamber);
                var setup = Driver(chamber.eventDat[3], 3);
                Check(ToranPassageTests.At(chamber.eventDat[3], 25, 42, 0, temporaryFlags: SavedFlags),
                    "The saved flags no longer reproduce the native actor setup.");
                byte eligible = 1;
                ToranDiscoveryRoomStartup.Postfix(setup, 3, 1, ref eligible);
                Check(eligible == 0, "The native five-actor staging script still runs before the guardian fight.");
                int arrival = Enumerable.Range(0, 3).Single(i =>
                    ToranPassageTests.At(working.eventDat[i], 25, 42, 0, temporaryFlags: SavedFlags));
                var scene = Driver(working.eventDat[arrival], arrival);
                run.Boss.InspectCommand(run, scene);
                Check(arrival == 2 && run.Runtime.Error is null && scene.eventComTMP.SequenceEqual(new byte[] { 71, 0, 253 }),
                    "The chamber arrival did not issue the guardian battle command.");
            }
            var stockSetup = Driver(chamber.eventDat[3], 3);
            byte untouched = 1;
            ToranDiscoveryRoomStartup.Postfix(stockSetup, 4, 1, ref untouched);
            ToranDiscoveryRoomStartup.Postfix(stockSetup, 3, 0, ref untouched);
            Check(untouched == 1, "The guardian startup fix affected a different event or the movement scan.");
            run.OpenWorld = false;
            ToranDiscoveryRoomStartup.Postfix(stockSetup, 3, 1, ref untouched);
            Check(untouched == 1, "The original story party no longer stages in the guardian chamber.");
            Console.WriteLine("Both Toran ruins aliases dispatch the native deep door to the guardian battle.");
        }
        finally
        {
            ToranCampaign.Current = previous;
            (party.area_no, party.vil_no, party.map_no, party.x, party.y) = origin;
        }
    }

    internal static void CheckChamber(EVENT_VL source)
    {
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        var origin = (party.area_no, party.vil_no, party.map_no, party.x, party.y);
        var oldBattle = game.battle_data;
        var oldWork = BattleBase.battle_work;
        try
        {
            game.battle_data = new() { ground = new() { monster_data = [new() { id = "vb5g_map_01_battle_01_monster_data_00" }] } };
            var work = BattleBase.battle_work = new()
            {
                monster_kazu = 1,
                player_kazu = 1,
                pm_kazu = 2,
                pm_data = [new(), new() { hp = 1 }, new() { hp = 0 }]
            };
            for (int storyVariant = 0; storyVariant < 3; storyVariant++)
            {
                var run = new ToranCampaign();
                (party.area_no, party.vil_no, party.map_no, party.x, party.y) = (1, 48, 1, 25, 42);
                var room = new EVENT_VL();
                room.CopyFrom(source);
                var scene = Driver(room.eventDat[storyVariant], storyVariant);
                run.Boss.InspectCommand(run, scene);
                Check(scene.eventComTMP.SequenceEqual(new byte[] { 71, 0, 253 }), "The guardian challenge did not start.");
                run.Boss.OnBattleEnd();
                run.Boss.OnRecoveredWipe();
                run.Boss.OnExperience(run);
                Check(!run.BossDefeated, "A recovered guardian wipe was credited as a victory.");
                var queued = Driver(room.eventDat[storyVariant], storyVariant);
                run.Boss.InspectCommand(run, queued);
                Check(queued.eventComTMP.SequenceEqual(new byte[] { 253 }), "A queued story event moved Tir after recovery.");

                var stale = Driver(room.eventDat[storyVariant], storyVariant);
                for (int i = 0; i < room.eventDat.Count; i++)
                    run.Boss.PrepareRecoveryExit(Driver(room.eventDat[i], i));
                run.Boss.InspectCommand(run, stale);
                Check(stale.eventComTMP.SequenceEqual(new byte[] { 253 }), "A stale command buffer ran after the room event changed.");
                foreach (var entry in room.eventDat.Take(3))
                    Check(!ToranPassageTests.At(entry, 25, 42, 2), "The recovery tile immediately triggered another scene.");
                var exit = room.eventDat[0];
                var exitDriver = Driver(exit, 0);
                run.Boss.InspectCommand(run, exitDriver);
                Check(ToranPassageTests.At(exit, 25, 45, 2) && !ToranPassageTests.At(exit, 25, 45, 0)
                    && exitDriver.eventComTMP.SequenceEqual(new byte[] { 3, 250, 1, 4, 19, 52, 43, 253 }), "Missing deliberate south exit.");
                Check(room.eventDat.Skip(1).Take(2).All(e => !ToranPassageTests.At(e, 25, 45, 2)), "A stock scene overlapped the south exit.");
                Check(source.eventDat[0].eventCom.Count == 60, "Rewriting the room mutated the source asset.");

                (party.vil_no, party.map_no) = (4, 19);
                var door = Driver(new() { eventCom = new([86, 1, 3, 252, 6, 4, 10, 11, 253, 253, 253, 253, 253]) }, 1);
                run.Boss.InspectCommand(run, door);
                Check(door.eventComTMP.SequenceEqual(new byte[] { 3, 250, 1, 48, 1, 25, 42, 253 }), "Cannot re-enter the chamber.");
                (party.vil_no, party.map_no) = (48, 1);
                var retry = Driver(source.eventDat[storyVariant], storyVariant);
                run.Boss.PrepareRecoveryExit(retry);
                run.Boss.InspectCommand(run, retry);
                Check(retry.eventComTMP.SequenceEqual(new byte[] { 71, 0, 253 }), "Re-entering did not rearm the guardian.");
                work.pm_data[2].hp = 30;
                run.Boss.OnExperience(run);
                Check(!run.BossDefeated, "Living guardian was credited as defeated.");
                work.pm_data[2].hp = 0;
                run.Boss.OnExperience(run);
                run.Boss.OnBattleEnd();
                Check(run.BossDefeated, "A genuine retry victory failed to complete the guardian.");
            }
            var saved = new SaveDataManager.SaveData { party_data = new() { area_no = 9, vil_no = 48, map_no = 1, player_kazu = 1 } };
            var restored = new ToranCampaign { Options = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke) };
            restored.Boss.RestoreChamber(restored, saved);
            var afterLoad = new EVENT_VL();
            afterLoad.CopyFrom(source);
            var loadedScene = Driver(afterLoad.eventDat[0], 0);
            restored.Boss.InspectCommand(restored, loadedScene);
            Check(loadedScene.eventComTMP.SequenceEqual(new byte[] { 253 }), "Reloading a solo Nuzlocke chamber save forced an immediate battle.");
            restored.Boss.PrepareRecoveryExit(loadedScene);
            Check(ToranPassageTests.At(loadedScene.eventWK, 25, 45, 2), "Reloading removed the chamber exit.");
            saved.party_data.player_kazu = 3;
            restored.Boss.RestoreChamber(restored, saved);
            loadedScene = Driver(source.eventDat[0], 0);
            restored.Boss.InspectCommand(restored, loadedScene);
            Check(loadedScene.eventComTMP.SequenceEqual(new byte[] { 71, 0, 253 }), "A normal full-party chamber save silently skipped the guardian.");
        }
        finally
        {
            (party.area_no, party.vil_no, party.map_no, party.x, party.y) = origin;
            game.battle_data = oldBattle;
            BattleBase.battle_work = oldWork;
        }
    }

    private static Event_c Driver(EVENT_WK entry, int index) => new() { eventWK = entry, eventNo = index, eventComTMP = entry.eventCom };
}
