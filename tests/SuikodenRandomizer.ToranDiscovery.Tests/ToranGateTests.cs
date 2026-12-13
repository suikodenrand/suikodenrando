using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using static ToranPassageTests;

internal static class ToranGateTests
{
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    internal static void Run(Dictionary<(string, int), EVENT_VL>? rooms = null)
    {
        var previous = ToranCampaign.Current;
        var game = OldSrcBase.game_work;
        var village = OldSrcBase.global_work.village_c;
        var party = village.fm_party_data;
        var asset = village.vil;
        try
        {
            CheckApproach();
            OldSrcBase.game_work = new GAME_WORK();
            village.fm_party_data = OldSrcBase.game_work.party_data;
            village.vil = new VIL();
            var run = ToranCampaign.Current = new ToranCampaign("seek-24") { OpenWorld = true };
            var lorimar = rooms?[("ve4", 0)] ?? Fixture(28);
            var valley = rooms?[("vf2", 0)] ?? Fixture(9);
            if (rooms is null)
            {
                lorimar.eventDat[25] = new()
                {
                    flag1 = 16,
                    eventForm = new([8, 202, 1, 6, 6, 6, 6, 6]),
                    eventCom = new([48, 64, 254, 0, 42, 11, 15, 1, 49, 253, 253, 253, 253, 253])
                };
                lorimar.eventDat[26] = new()
                {
                    flag1 = 16,
                    eventForm = new([7, 202, 1, 6, 6, 6, 6, 6]),
                    eventCom = new([48, 64, 254, 1, 42, 11, 15, 0, 49, 253, 253, 253, 253, 253])
                };
                valley.eventDat[0] = new() { flag1 = 1027, image = 255, x = 254, y = 254, eventPut = new([7, 220, 1, 6]) };
                valley.eventDat[1] = new()
                {
                    flag1 = 1,
                    image = 255,
                    eventForm = new([7, 209, 16, 8, 209, 4, 11, 15, 23, 12, 14, 22, 6, 6, 6, 6, 6]),
                    eventCom = new([9, 209, 4, 41, 220, 1, 41, 209, 16, 16, 19, 17, 17, 128, 2, 26, 0, 66, 13, 78, 1, 3, 254, 14, 60, 253, 253, 253, 253, 253])
                };
                valley.eventDat[8] = new() { eventForm = new([11, 42, 44, 12, 11, 15, 6]), eventCom = new([3, 1, 2, 9, 253, 253, 253, 253, 253]) };
            }
            Startup(run, "ve4", lorimar, (25, 0), (26, 1));
            if (rooms != null)
            {
                Startup(run, "vd6", rooms[("vd6", 0)], (19, 1));
                Startup(run, "ve2", rooms[("ve2", 0)], (13, 0), (14, 1));
                Startup(run, "vf2", valley, (3, 0), (4, 0), (5, 0), (6, 0));
            }
            Require(run.Seals.Chests.Any(c => c.Bank == 181 && c.Mask == 2 && c.Stars == 5), "Missing Seek Valley seal on seek-24.");
            CheckValley(valley);
            if (rooms != null)
            {
                var path = Visit("vf2", 1, rooms[("vf2", 1)]);
                Require(At(path.eventDat[4], 1, 9, 3) && path.eventDat[4].eventCom.Take(4).SequenceEqual(new byte[] { 3, 0, 41, 13 }),
                    "Seek Valley lost the return route from the chest room.");
            }
            OldSrcBase.game_work.tmpEventFlagS[181] |= 2;
            Require(run.SealMask == 16, "Collecting the Seek Valley chest did not credit the fifth seal.");
            CheckValley(valley);
            run = ToranCampaign.Current = new ToranCampaign("seek-24", run.SealMask) { OpenWorld = true };
            CheckValley(valley);
            Require(run.SealMask == 16 && run.Runtime.Error is null, "Seek Valley restore failed.");
            run.OpenWorld = false;
            Require(Visit("vf2", 0, valley).eventDat[1].eventCom == valley.eventDat[1].eventCom, "Dragon travel changed outside Open World.");
            if (rooms is null)
            {
                run.OpenWorld = true;
                valley.eventDat[1].eventPut = new([6]);
                Require(Visit("vf2", 0, valley).eventDat[1].flag1 == 1, "Replaced a placed Seek Valley actor.");
                valley.eventDat[1].eventPut = new([]);
                valley.eventDat[1].eventCom = new([253]);
                Require(Visit("vf2", 0, valley).eventDat[1].flag1 == 1, "Unrecognized Seek Valley script was changed.");
            }
            Console.WriteLine("Seek Valley landing, gated approach and south return passed, including seal collection and campaign restore.");
        }
        finally
        {
            village.vil = asset;
            village.fm_party_data = party;
            OldSrcBase.game_work = game;
            ToranCampaign.Current = previous;
        }
    }

    private static EVENT_VL Fixture(int count) => new() { eventDat = Enumerable.Range(0, count).Select(_ => new EVENT_WK()).ToList() };

    private static void Startup(ToranCampaign run, string name, EVENT_VL original, params (int Index, byte Expected)[] rules)
    {
        Visit(name, 0, original);
        Require(run.Runtime.Error is null, $"Failed to prepare {name}.");
        foreach (var (index, expected) in rules)
        {
            var driver = new Event_c { eventWK = original.eventDat[index] };
            foreach (byte initial in new byte[] { 0, 1 })
            {
                byte result = initial;
                ToranDiscoveryRoomStartup.Postfix(driver, index, 1, ref result);
                Require(result == expected, $"Wrong original startup result for {name} event {index}.");
                result = initial;
                ToranDiscoveryRoomStartup.Postfix(driver, index, 0, ref result);
                Require(result == initial, $"Changed foreground command in {name}.");
                run.OpenWorld = false;
                ToranDiscoveryRoomStartup.Postfix(driver, index, 1, ref result);
                Require(result == initial, $"Changed normal startup in {name}.");
                run.OpenWorld = true;
            }
            driver.eventWK = new() { flag1 = 16, eventForm = driver.eventWK.eventForm, eventCom = new([253]) };
            byte other = (byte)(1 - expected);
            ToranDiscoveryRoomStartup.Postfix(driver, index, 1, ref other);
            Require(other != expected, $"Changed unfamiliar startup script for {name}.");
        }
    }

    private static void CheckApproach()
    {
        var run = ToranCampaign.Current = new ToranCampaign("seek-24", travel: SealTravel.Progressive) { OpenWorld = true };
        var game = OldSrcBase.game_work = new GAME_WORK();
        var party = game.party_data;
        party.area_no = 5;
        party.field_village_flag = 1;
        var field = new Fmain_c();
        var work = field.f_work;
        work.map_info.Add(new() { villageZX = 85, villageZY = 43 });
        work.map_info.Add(new() { villageZX = 14, villageZY = 62, mapEMapNo = 0, mapFZX = 19, mapFZY = 10 });
        work.fdata.atari = 197;
        // Original field F tiles. Both entrance rows are below the walking
        // threshold. A legal landing disembarks one more square to the south.
        ushort[,] tiles = { { 44, 75 }, { 171, 89 }, { 214, 254 }, { 254, 254 } };
        for (int dy = 0; dy < 4; dy++)
            for (int dx = 0; dx < 2; dx++)
                work.field_index[(61 + dy + 9) * 160 + 9 + dx + 15] = tiles[dy, dx];

        bool Step(ushort x = 10, ushort y = 63, int direction = 0, int input = 0, bool native = false)
        {
            field.map_offsetX = x;
            field.map_offsetY = y;
            ToranDiscoverySeekValley.Postfix(field, direction, input, ref native);
            return native;
        }

        Require(!Step(), "Walked into Seek Valley without unlocking flight.");
        run.HasAirship = true;
        Require(ToranFlightWorld.TryWorld(5, 10, 63, out int wx, out int wy) &&
            ToranFlightWorld.TryLanding(wx, wy, out var landing) &&
            ToranAirshipGround.TryTarget(field, 5, 10, 63, out var berth) && landing == berth &&
            ToranAirshipGround.TryFoot(field, berth, out var foot) && foot == (10, 64),
            "Cannot disembark south of Seek Valley.");
        Require(!ToranFlightWorld.TryLanding(wx, wy - 1, out _) &&
            !ToranAirshipGround.TryTarget(field, 5, 10, 62, out _) &&
            !ToranAirshipGround.TryTarget(field, 5, 9, 62, out _), "Landed on the entrance.");
        Require(Step(9) && Step(10) && Step(10, 63, 6, 6) && Step(9, 63, 7, 7),
            "Northward walk into the valley failed.");
        Require(!Step(8) && !Step(11) && !Step(10, 62) && !Step(10, 64) &&
            !Step(10, 63, 0, 1) && !Step(10, 63, 2, 2) && Step(8, native: true),
            "Seek Valley changed unrelated collision or redirected sideways input.");
        field.field_apx = 1;
        Require(!Step(), "Sailed into Seek Valley.");
        field.field_apx = 0;
        ToranDiscoveryAirship.Flying = true;
        try { Require(!Step(), "Entered Seek Valley in flight."); }
        finally { ToranDiscoveryAirship.Flying = false; }
        party.area_no = 4;
        Require(!Step(), "Opened the same mountain coordinates on another chart.");
        party.area_no = 5;
        run.OpenWorld = false;
        Require(!Step(), "Opened Seek Valley outside Open World.");
        run.OpenWorld = true;
        work.map_info[1].villageZY++;
        Require(!Step(), "Opened a mountain without a matching village trigger.");
    }

    private static void CheckValley(EVENT_VL stock)
    {
        var room = Visit("vf2", 0, stock);
        var exit = room.eventDat[1];
        Require(exit.flag1 == 0 && exit.eventCom.SequenceEqual(new byte[] { 3, 254, 14, 64, 253 }) &&
            At(exit, 19, 22, 2) && At(exit, 28, 23, 2) && !At(exit, 19, 22, 0), "No south-facing field return in Seek Valley.");
        for (int facing = 0; facing < 4; facing++)
            Require(!At(exit, 19, 10, facing) && !At(exit, 41, 13, facing), "Seek Valley auto-exited on arrival.");
        Require(stock.eventDat[1].flag1 == 1 && !At(stock.eventDat[1], 19, 22, 2) &&
            At(room.eventDat[8], 42, 13, 1) && room.eventDat[8].eventCom == stock.eventDat[8].eventCom &&
            room.eventDat[0].eventPut.SequenceEqual(new byte[] { 7, 0, 0, 6 }), "Valley stock data changed, east path lost or dragon still present.");
    }
}
