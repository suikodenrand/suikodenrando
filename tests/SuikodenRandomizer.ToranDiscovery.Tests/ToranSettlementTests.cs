using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Scenes;

internal static class ToranSettlementTests
{
    internal static void Replay(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previous = ToranCampaign.Current;
        try
        {
            for (int visit = 0; visit < 2; visit++)
            {
                ToranCampaign.Current = new() { OpenWorld = true };
                CheckVillageOfThePast(rooms);
                CheckKoboldVillage(rooms);
            }
            CheckRecruitRooms(rooms);
        }
        finally { ToranCampaign.Current = previous; }
        Console.WriteLine("Village of the Past round trips, Kobold residents and services, and seeded recruitment rooms passed.");
    }

    private static void CheckVillageOfThePast(Dictionary<(string, int), EVENT_VL> rooms)
    {
        if (!rooms.TryGetValue(("ve2", 22), out var cave)) return;
        var caveRoom = ToranPassageTests.Visit("ve2", 22, cave).eventDat;
        var sword = caveRoom[4];
        Check(ToranPassageTests.At(sword, 23, 38, 0, decide: true) && !ToranPassageTests.At(sword, 23, 38, 0) &&
            !ToranPassageTests.At(sword, 23, 38, 2, decide: true) && !ToranPassageTests.At(sword, 23, 48, 0, decide: true) &&
            sword.eventCom is [3, 250, 8, 0, 0, 23, 35, 253] && DisabledPlacement(sword),
            "The Qlon portal must require interacting with the sword.");
        Check(!ToranPassageTests.At(caveRoom[0], 23, 48, 0, temporaryFlags: _ => 2) &&
            ToranPassageTests.At(caveRoom[5], 75, 6, 0) && caveRoom[5].eventCom is [3, 21, 23, 16, 253, ..] &&
            ToranPassageTests.At(caveRoom[6], 23, 34, 0) && caveRoom[6].eventCom is [3, 23, 19, 45, 253, ..],
            "The former stair portal still fires or a native cave path was lost.");
        foreach (int setup in new[] { 7, 8, 9 })
            Check(StartupAllowed("ve2", 22, setup, cave) == 0, "A saved story flag can replace the sword scenery.");
        var village = ToranPassageTests.Visit("vi1", 0, rooms[("vi1", 0)]).eventDat;
        var departure = village[0];
        Check(departure.eventCom is [3, 250, 4, 1, 22, 23, 51, 253] &&
            ToranPassageTests.At(departure, 23, 32, 0) && !ToranPassageTests.At(departure, 23, 35, 0) &&
            !ToranPassageTests.At(departure, 23, 32, 2) && !ToranPassageTests.At(sword, 23, 51, 0, decide: true),
            "The portal exit must land beyond the stairs and outside the sword interaction.");
        foreach (var (eventIndex, map, x, y, inY, outX, outIndex, nativeY) in new[]
        {
            (23, 1, 12, 49, 27, 12, 0, 28), (25, 2, 37, 56, 27, 37, 2, 28), (27, 3, 46, 29, 40, 46, 10, 41)
        })
        {
            var door = village[eventIndex];
            Check(ToranPassageTests.At(door, x, y, 0) && !ToranPassageTests.At(door, x, y, 2) &&
                door.eventCom is [3, var to, 19, var landing, 253] && (to, landing) == (map, inY),
                "A house door did not use its reachable approach.");
            var inside = ToranPassageTests.Visit("vi1", map, rooms[("vi1", map)]).eventDat;
            Check(ToranPassageTests.At(inside[outIndex], 19, nativeY, 2) &&
                inside[outIndex].eventCom is [3, 0, var backX, var backY, 253] && (backX, backY) == (outX, y + 1),
                "A house exit did not land outside its door.");
        }
        foreach (int resident in new[] { 12, 13, 14 })
        {
            var stock = rooms[("vi1", 0)].eventDat[resident];
            Check(village[resident].eventPut[0] == 6 && village[resident].eventForm == stock.eventForm &&
                village[resident].eventCom == stock.eventCom, "A resident's native dialogue or placement was lost.");
        }
        Check(StartupAllowed("vi1", 0, 18, rooms[("vi1", 0)]) == 0 &&
            StartupAllowed("vi1", 0, 19, rooms[("vi1", 0)]) == 0 &&
            StartupAllowed("vi1", 0, 20, rooms[("vi1", 0)]) == 0 &&
            StartupAllowed("vi1", 3, 9, rooms[("vi1", 3)]) == 0, "An old profile can still start the village cutscene.");
        Check(cave.eventDat[0].image == 35 && cave.eventDat[0].eventForm[0] == 7,
            "The shared Qlon source was changed.");
        CheckPastChests(rooms);
    }

    private static void CheckPastChests(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var run = ToranCampaign.Current!;
        foreach (var (map, index, oldX, oldY, x, y, flag, mask) in new[]
        {
            (0, 21, 8, 66, 18, 57, 187, 2), (2, 1, 27, 9, 27, 19, 186, 128), (3, 8, 25, 24, 25, 24, 187, 1)
        })
        {
            var stock = rooms[("vi1", map)];
            var original = stock.eventDat[index];
            var room = ToranPassageTests.Visit("vi1", map, stock);
            var chest = room.eventDat[index];
            Check(chest is { flag1: 32, image: 0 } && (chest.x, chest.y) == (x, y) &&
                chest.eventPut == original.eventPut && chest.eventForm == original.eventForm &&
                chest.eventCom == original.eventCom && chest.eventPut is [8, var bank, var bit, 6, 0, ..] &&
                (bank, bit) == (flag, mask) && room.eventDat.Count(row => row is { flag1: 32 }) == 1,
                "A Village of the Past chest lost its location, reward, or original collection bit.");
            Check((original.x, original.y) == (oldX, oldY), "The shared chest event was moved.");
            run.OpenWorld = false;
            var story = ToranPassageTests.Visit("vi1", map, stock).eventDat[index];
            run.OpenWorld = true;
            Check((story.x, story.y) == (oldX, oldY), "A Seven Seals chest move leaked into another mode.");
        }
    }

    private static void CheckKoboldVillage(Dictionary<(string, int), EVENT_VL> rooms)
    {
        if (!rooms.TryGetValue(("vb6", 6), out var stock)) return;
        var street = ToranPassageTests.Visit("vb6", 6, stock).eventDat;
        for (int i = 0; i <= 4; i++)
            Check(street[i].eventCom == stock.eventDat[i].eventCom && street[i].eventForm == stock.eventDat[i].eventForm,
                "Kobold Village lost its field, forest or house routes.");
        for (int i = 33; i <= 35; i++)
            Check(street[i].image == stock.eventDat[i].image && street[i].eventPut[0] == 6 &&
                street[i].eventForm == stock.eventDat[i].eventForm && street[i].eventCom == stock.eventDat[i].eventCom &&
                stock.eventDat[i].eventPut[0] == 7, "A permanent street NPC lost their native conversation.");
        Check(StartupAllowed("vb6", 6, 6, stock) == 1 && StartupAllowed("vb6", 6, 8, stock) == 0 &&
            StartupAllowed("vb6", 6, 28, stock) == 0, "Kobold startup skipped scenery or staged the story party.");

        var house = ToranPassageTests.Visit("vb6", 11, rooms[("vb6", 11)]).eventDat;
        var inn = ToranPassageTests.Visit("vb6", 12, rooms[("vb6", 12)]).eventDat;
        var shop = ToranPassageTests.Visit("vb6", 13, rooms[("vb6", 13)]).eventDat;
        Check(house[1].eventPut is [17, 80, 6, ..] && house[1].eventForm is [14, 14, 20, 255, 0, 5, ..],
            "Gon's plot gate remained or his native party and membership checks changed.");
        Check(inn[1].eventPut[0] == 6 && inn[2].eventForm[0] == 5 &&
            inn[2].eventCom == rooms[("vb6", 12)].eventDat[2].eventCom, "The innkeeper or inn service is gated.");
        Check(shop[1].eventPut[0] == 6 && shop[2].eventForm[0] == 5 &&
            shop[2].eventCom == rooms[("vb6", 13)].eventDat[2].eventCom, "The item shop lost its service.");
        Check(inn[3] is { image: 65, x: 27, y: 9 } && inn[3].eventPut is [17, 65, 6, ..] &&
            inn[5].eventPut is [17, 51, 6, ..], "The inn recruits are hidden or outside their new positions.");
        foreach (var scene in RecruitmentSceneRegistry.Entries.Where(entry => entry.AssetName == "vb6" &&
            entry.EventTableIndex is 11 or 12))
        {
            var room = scene.EventTableIndex == 11 ? house : inn;
            var commands = room[scene.EventIndex].eventCom;
            if (scene.Key == "vb6:12:3")
            {
                Check(commands.Count == scene.Commands.Count &&
                    commands.Take(126).SequenceEqual(scene.Commands.Take(126)) &&
                    commands.Skip(126).Take(8).All(op => op == 0x54) &&
                    commands.Skip(134).SequenceEqual(scene.Commands.Skip(134)),
                    "Fu Su Lu must keep the original offer and grant and disappear without the old walk.");
            }
            else
                Check(commands.SequenceEqual(scene.Commands), "Changed native recruit grants or dialogue.");
        }
    }

    private static void CheckRecruitRooms(Dictionary<(string, int), EVENT_VL> rooms)
    {
        int checkedSites = 0;
        for (int i = 0; i < 80; i++)
        {
            string seed = "seven-seals-settlement-" + i;
            var run = ToranCampaign.Current = new(seed, sealProgress: i % 2 == 0 ? 0 : 7) { OpenWorld = true };
            run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld(seed, i % 4 is 0 or 1);
            foreach (var site in run.RecruitSites.Where(site => site.Village is "vf2" or "vf3" or "vc2" ||
                site.Village == "vb6" && site.Map >= 6))
            {
                if (!rooms.TryGetValue((site.Village, site.Map), out var stock)) continue;
                var room = ToranPassageTests.Visit(site.Village, site.Map, stock).eventDat;
                bool available = !site.Late || run.SealCount == 7;
                Check((room.Count > site.Event) == available, "A recruit appeared before its intended seal or was missing.");
                if (!available) continue;
                var actor = room[site.Event];
                Check((actor.image, actor.x, actor.y) == (site.Role, site.X, site.Y), "A seeded recruit moved or changed canonical role.");
                var driver = new Event_c
                {
                    eventNo = site.Event,
                    eventWK = actor,
                    eventComTMP = actor.eventCom,
                    eventComTMPindex = ToranDiscoveryAutomaticRecruits.Question - 1
                };
                short portrait = -1;
                ToranRecruitPortrait.Postfix(driver, site.Role, 0, ref portrait);
                Check(actor.eventCom[4] == site.Role && portrait == site.Role &&
                    actor.eventCom[ToranDiscoveryAutomaticRecruits.GrantOperand] == site.Role &&
                    run.Runtime.MapDisplayId(portrait) == run.Runtime.Profile.GetDonor(actor.image),
                    "The portrait, name, sprite and membership no longer resolve from the same role.");
                checkedSites++;
            }
        }
        Check(checkedSites >= 180, "The seed replay missed the settlement and mountain recruits.");
    }

    private static byte StartupAllowed(string village, int map, int index, EVENT_VL original)
    {
        ToranPassageTests.Visit(village, map, original);
        byte result = 1;
        ToranDiscoveryRoomStartup.Postfix(new Event_c { eventWK = original.eventDat[index] }, index, 1, ref result);
        return result;
    }

    private static bool DisabledPlacement(EVENT_WK entry) => entry.flag1 == 0 && entry.eventPut.Count == 0;

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
