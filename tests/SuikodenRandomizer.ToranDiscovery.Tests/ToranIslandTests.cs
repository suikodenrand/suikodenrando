using System;
using System.Collections.Generic;
using System.Linq;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranIslandTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static bool Hidden(EVENT_WK actor) => actor.eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 }) &&
        (actor.eventPut.Count == 0 || actor.eventPut.SequenceEqual(new byte[] { 7, 0, 0, 6 }));

    internal static void CheckArrival()
    {
        var previous = (OldSrcBase.global_work.village_c, OldSrcBase.game_work.party_data, ToranCampaign.Current);
        var room = OldSrcBase.global_work.village_c = new Village_c();
        var party = OldSrcBase.game_work.party_data = room.fm_party_data;
        var run = ToranCampaign.Current = new ToranCampaign { OpenWorld = true };
        try
        {
            foreach (var (village, id, x, y, expectedX, expectedY) in new[]
            {
                ("va4", 3, 23, 254, 25, 20), ("va4", 3, 20, 248, 25, 20), ("vaa", 9, 138, 254, 132, 22)
            })
            {
                party.vil_no = (byte)id;
                room.vil.name = village;
                room.InitPlayer(x, y);
                var original = room.player;
                original.SpriteDirection = 5;
                original.map_dx = 4;
                original.map_dy = -9;
                run.OpenWorld = false;
                ToranDiscoveryIslandBounds.Prefix(room);
                Check((original.map_x, original.map_y) == (x, y), "Changed an ordinary story landing.");
                run.OpenWorld = true;
                ToranDiscoveryIslandBounds.Prefix(room);
                Check(ReferenceEquals(original, room.player) && room.player.dir == 5 &&
                    (original.map_x, original.map_y, original.map_dx, original.map_dy) == (expectedX, expectedY, 0, 0),
                    "Black's landing lost the actor, sprite direction or tile position.");
                original.map_dx = 3;
                ToranDiscoveryIslandBounds.Prefix(room);
                Check(original.map_dx == 3 && original.dir == 5, "Recovery interrupted normal movement on the next frame.");
            }
            room.player.map_x = 39;
            room.player.map_y = 92;
            ToranDiscoveryIslandBounds.Prefix(room);
            Check((room.player.map_x, room.player.map_y) == (39, 92), "Moved a normal courtyard arrival.");
            Console.WriteLine("Black's flight preserves the live sprite and direction at both ends, including the reported (23, 254) landing.");
        }
        finally { (OldSrcBase.global_work.village_c, OldSrcBase.game_work.party_data, ToranCampaign.Current) = previous; }
    }

    private static void CheckStartupEvents(ToranCampaign run, EVENT_VL original, params int[] blocked)
    {
        // The startup pass uses the asset itself, before the ordinary working-copy checks.
        var driver = new Event_c();
        for (int i = 0; i < original.eventDat.Count; i++)
        {
            driver.eventWK = original.eventDat[i];
            byte result = 1;
            ToranDiscoveryRoomStartup.Postfix(driver, i, 1, ref result);
            Check(result == (blocked.Contains(i) ? 0 : 1), $"Unexpected startup result at event {i}.");
            result = 1;
            ToranDiscoveryRoomStartup.Postfix(driver, i, 0, ref result);
            Check(result == 1, "Room setup changed a foreground event.");
            run.OpenWorld = false;
            ToranDiscoveryRoomStartup.Postfix(driver, i, 1, ref result);
            Check(result == 1, "Room setup changed a normal story event.");
            run.OpenWorld = true;
        }
    }

    private static void CheckTowerRoles(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previous = ToranCampaign.Current;
        var stock = rooms[("va4", 10)];
        try
        {
            var run = ToranCampaign.Current = new ToranCampaign("5265", 127, SealTravel.Progressive, true) { OpenWorld = true };
            run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("5265", true);
            Check(run.Runtime.MapDisplayId(6) == 40 && run.Runtime.MapDisplayId(1) == 23, "The Kessler and Kasumi test seed changed.");
            var tower = ToranPassageTests.Visit("va4", 10, stock).eventDat;
            CheckStartupEvents(run, stock, 9);
            Check(Hidden(tower[6]) && Hidden(tower[7]) && !Hidden(stock.eventDat[6]) && !Hidden(stock.eventDat[7]),
                "Removing the tower doubles failed or mutated the asset.");
            foreach (int role in new[] { 6, 1 })
            {
                var site = run.RecruitSites.Single(s => s.Role == role);
                var room = ToranPassageTests.Visit(site.Village, site.Map, rooms[(site.Village, site.Map)]);
                Check(room.eventDat[site.Event].image == role && room.eventDat[site.Event].eventForm[0] == 5,
                    "Removing a tower stand-in also removed its field invitation.");
            }

            // The separate, reported Gregminster overlap is a control only.
            run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("stars-of-destiny", true);
            var sonya = ToranPassageTests.Visit("va1", 7, rooms[("va1", 7)]).eventDat[3];
            Check(run.Runtime.MapDisplayId(10) == 45 && sonya is { image: 10, x: 14, y: 16 } &&
                sonya.eventPut[0] == 6 && sonya.eventForm.Take(4).SequenceEqual(new byte[] { 5, 7, 1, 64 }) &&
                sonya.eventCom.SequenceEqual(rooms[("va1", 7)].eventDat[3].eventCom), "Gregminster's Sonya scene changed.");

            run.Liberation = new(LiberationGenerator.Create("island"), "island");
            var liberation = ToranPassageTests.Visit("va4", 10, stock).eventDat;
            CheckStartupEvents(run, stock);
            Check(!Hidden(liberation[6]) && !Hidden(liberation[7]), "The tower cleanup leaked into Liberation.");
            run.Liberation = null;
            var mismatch = new EVENT_VL();
            mismatch.CopyFrom(stock);
            mismatch.eventDat[9].eventCom = new(new byte[] { 48, 49, 253 });
            var different = ToranPassageTests.Visit("va4", 10, mismatch).eventDat;
            CheckStartupEvents(run, mismatch);
            Check(!Hidden(different[6]) && !Hidden(different[7]), "An unrelated tower setup was suppressed.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    // Called inside the automatic recruiting fixture with a fresh game and no collected checks.
    internal static void CheckRoutes(ToranCampaign run, Dictionary<(string, int), EVENT_VL> rooms)
    {
        var party = OldSrcBase.game_work.party_data;
        EVENT_VL Visit(string name, int map) => ToranPassageTests.Visit(name, map, rooms[(name, map)]);
        var street = Visit("va1", 0);
        foreach (int i in new[] { 30, 33, 35 })
        {
            var original = rooms[("va1", 0)].eventDat[i].eventCom;
            Check(original[7] == 50 && street.eventDat[i].eventForm.SequenceEqual(new byte[] { 5, 6 }) &&
                street.eventDat[i].eventCom.SequenceEqual(original.Take(7).Append((byte)253)),
                "A Gregminster guard still moves Tir or has lost the original conversation.");
        }
        var upper = Visit("vd3", 4).eventDat;
        CheckStartupEvents(run, rooms[("vd3", 4)], 8);
        Check(new[] { 0, 1, 2, 6, 7, 8 }.All(i => Hidden(upper[i]) && upper[i].eventCom.SequenceEqual(new byte[] { 253 })) &&
            upper[3].image == 56 && upper[3].eventCom.Count > 1 &&
            new[] { 9, 10 }.All(i => upper[i].eventCom.SequenceEqual(rooms[("vd3", 4)].eventDat[i].eventCom)),
            "Rikon Inn still stages the story party or lost its recruit, interaction or stairs.");
        Check(Hidden(street.eventDat[37]) && Hidden(Visit("va1", 3).eventDat[15]) &&
            Visit("va1", 5).eventDat.Skip(3).All(Hidden), "A displaced recruit is still in the city.");
        foreach (int i in new[] { 27, 28, 29, 32 })
            Check(street.eventDat[i].eventCom.SequenceEqual(rooms[("va1", 0)].eventDat[i].eventCom),
                "A recruit replaced the contact or a local resident.");
        Check(Visit("va1", 17).eventDat[1].eventCom.Skip(2).Take(7).SequenceEqual(new byte[] { 3, 252, 9, 0, 39, 92, 253 }) &&
            Visit("vac", 17).eventDat[1].eventCom.SequenceEqual(new byte[] { 3, 250, 0, 9, 0, 39, 92, 253 }) &&
            Visit("vad", 1).eventDat[1].eventCom.SequenceEqual(new byte[] { 3, 250, 0, 9, 0, 39, 13, 253 }),
            "The early bridge, late bridge or lower hall cannot reach the courtyard.");

        foreach (int status in new[] { 0, 1, 2 })
        {
            if (status == 1) ToranOpenParty.Recruited.Add(19);
            if (status == 2) ToranOpenParty.Lost.Add(19);
            (party.area_no, party.vil_no) = (0, 9);
            var court = Visit("vaa", 0).eventDat;
            CheckStartupEvents(run, rooms[("vaa", 0)], 22, 24);
            Check(court[13].eventPut[0] == 6 && court[13].eventForm[0] == 5 &&
                court[16].eventCom.TakeLast(8).SequenceEqual(new byte[] { 3, 250, 11, 8, 1, 35, 103, 253 }) &&
                court[15].eventCom.SequenceEqual(rooms[("vaa", 0)].eventDat[15].eventCom) &&
                new[] { 10, 11, 12, 14, 21, 22, 23, 24, 25 }.All(i => Hidden(court[i])),
                "Black, the return bridge or the palace door was lost, or a prologue event remains.");
            CheckFlight(court[9], 3, 25, 20);
            CheckPrompt(court[9]);
            run.IslandFieldEntry = true; // Previous field arrival must not leak into a later shuttle.
            var shuttle = new Event_c { eventNo = 9, eventWK = court[9], eventComTMP = court[9].eventCom };
            shuttle.eventComTMPindex = 3;
            int transition = 0;
            Check(ToranDiscoveryCastleTransferPatch.Prefix(shuttle, ref transition) && run.IslandFieldEntry,
                "Opening the flight dialogue changed entry provenance.");
            shuttle.eventComTMPindex = shuttle.eventComTMP.Count - 9;
            Check(ToranDiscoveryCastleTransferPatch.Prefix(shuttle, ref transition) && !run.IslandFieldEntry,
                "Accepting Futch's shuttle failed to set fallback provenance.");
            party.vil_no = 3;
            var landing = Visit("va4", 0).eventDat;
            CheckStartupEvents(run, rooms[("va4", 0)], 7, 8, 11);
            CheckFlight(landing[2], 9, 132, 22);
            var island = OldSrcBase.global_work.village_c;
            island.player.map_x = 20;
            island.player.map_y = 248;
            ToranDiscoveryIslandBounds.Prefix(island);
            Check((island.player.map_x, island.player.map_y) == (25, 20), "A wrapped landing wasn't recovered.");
            island.player.map_x = 19;
            island.player.map_y = 8;
            ToranDiscoveryIslandBounds.Prefix(island);
            Check((island.player.map_x, island.player.map_y) == (19, 8), "An ordinary trail return was moved.");
            Check(landing[0].eventForm[0] == 12 && landing[1].eventPut[0] == 6 &&
                landing[9].eventCom.SequenceEqual(new byte[] { 3, 250, 0, 9, 0, 132, 22, 253 }) &&
                new[] { 3, 7, 8, 11, 12 }.All(i => Hidden(landing[i]) && landing[i].eventCom.SequenceEqual(new byte[] { 253 })),
                "Island arrival is scripted or lacks the trail or fallback exit.");
            var field = new Fmain_c();
            ToranDiscoveryForestEntrance.Postfix(field);
            var fieldLanding = Visit("va4", 0).eventDat;
            Check(run.IslandFieldEntry && fieldLanding[9].eventCom.SequenceEqual(new byte[] { 3, 255, 253 }),
                "Field arrival did not retain the native FF return.");
            CheckFlight(fieldLanding[2], 9, 132, 22);
            Visit("va4", 3);
            Check(Visit("va4", 0).eventDat[9].eventCom.SequenceEqual(new byte[] { 3, 255, 253 }),
                "Returning from the island interior lost field provenance.");
            party.vil_no = 9;
            ToranDiscoveryForestEntrance.Postfix(field);
            Check(!run.IslandFieldEntry, "A different field entry retained stale island provenance.");
        }
        ToranOpenParty.Recruited.Clear();
        ToranOpenParty.Lost.Clear();
        foreach (var (map, index) in new[] { (12, 2), (3, 9) })
        {
            var chest = Visit("va4", map).eventDat[index];
            var original = rooms[("va4", map)].eventDat[index];
            Check(chest.flag1 == 32 && chest.eventCom.SequenceEqual(original.eventCom) && chest.eventForm.SequenceEqual(original.eventForm),
                "A Magician's Island chest lost its collection event.");
        }
        var doll = Visit("va4", 3).eventDat;
        Check(doll[3].eventCom.SequenceEqual(new byte[] { 71, 0, 9, 2, 1, 253 }) && Hidden(doll[4]) &&
            Visit("va4", 11).eventDat.Skip(1).All(Hidden), "The island boss or story-free summit is missing.");

        var tower = Visit("va4", 10).eventDat;
        CheckStartupEvents(run, rooms[("va4", 10)], 9);
        Check(new[] { 6, 7 }.All(i => Hidden(tower[i]) && tower[i].eventCom.SequenceEqual(new byte[] { 253 })),
            "Pahn or Cleo still has placement, collision or conversation at the tower.");
        var offers = run.RecruitSites.Where(s => s.Village == "va4" && s.Map == 10 && ToranDiscoveryAutomaticRecruits.Available(run, s));
        Check(Hidden(tower[8]) && offers.All(s => tower.Count > s.Event &&
            tower[s.Event].image == s.Role && tower[s.Event].eventForm[0] == 5) &&
            tower[0].eventCom[1] == 9 && tower[2].eventCom[1] == 11, "The island tower lost a recruit or an exit.");
        CheckTowerRoles(rooms);
        var forest = Visit("vb6", 1).eventDat;
        Check(Hidden(forest[2]) && forest[1].eventCom[1] == 2 && forest[0].eventCom[3] == 0, "The Great Forest still loops.");
        (party.area_no, party.vil_no) = (1, 4);
        var ferryman = Visit("vb5", 0).eventDat[3];
        var boat = new Event_c { eventNo = 3, eventWK = ferryman, eventComTMP = ferryman.eventCom };
        ToranDiscoveryDock.Begin(boat);
        Check(ferryman.image == 38 && ferryman.eventForm[0] == 5 &&
            boat.eventComTMP.Skip(29).Take(8).SequenceEqual(new byte[] { 3, 250, 1, 1, 0, 19, 61, 253 }),
            "The ruins ferryman was replaced or cannot take the party back to Kaku.");
        var gate = Visit("vb5", 19).eventDat[1];
        var door = new Event_c { eventNo = 1, eventWK = gate, eventComTMP = gate.eventCom };
        byte allowed = 1;
        run.Boss.CheckDoor(run, door, ref allowed);
        run.Boss.InspectCommand(run, door);
        Check(run.Mask == 0 && allowed == 1 && door.eventComTMP.SequenceEqual(new byte[] { 3, 250, 1, 48, 1, 25, 42, 253 }) &&
            run.Runtime.Error == null, "A fresh party could not enter the ruins guardian chamber.");
        run.OpenWorld = false;
        Check(Visit("vaa", 0).eventDat[9].eventCom.SequenceEqual(rooms[("vaa", 0)].eventDat[9].eventCom) &&
            rooms[("vaa", 0)].eventDat[9].eventCom.Count == 104 && rooms[("va4", 0)].eventDat[2].eventCom.Count == 102,
            "The ferry modified stock data or affected other campaigns.");
        run.OpenWorld = true;
        (party.area_no, party.vil_no) = (0, 0);
        Console.WriteLine("Verified the open forest, ruins, Gregminster and repeatable round trips before recruitment, after joining and after loss.");
    }

    private static void CheckFlight(EVENT_WK guide, byte target, byte x, byte y)
    {
        Check(guide.image == 19 && guide.eventPut[0] == 6 && guide.eventForm[0] == 5 &&
            guide.eventCom.TakeLast(13).SequenceEqual(new byte[] { 47, 130, 252, 3, 250, 0, target, 0, x, y, 253, 252, 253 }) &&
            !guide.eventCom.Contains((byte)69), "The guide cannot accept or decline the flight without recruitment.");
    }

    private static void CheckPrompt(EVENT_WK guide)
    {
        var driver = new Event_c { eventNo = 9, eventWK = guide, eventComTMP = guide.eventCom };
        foreach (var (index, id, expected) in new[] { (3, 1011000007, "Magician's Island"), (13, 1011000014, "Stay here.") })
        {
            driver.eventComTMPindex = index;
            ToranDiscoveryFlightMessage.Prefix(driver, out var state);
            string text = "old", other = "unrelated";
            try
            {
                ToranDiscoveryFountainText.Postfix("message", id, ref text);
                ToranDiscoveryFountainText.Postfix("message", id + 1, ref other);
            }
            finally { ToranDiscoveryFlightMessage.Finalizer(state); }
            driver.backLogMessageId = (uint)id;
            Check(!ToranDiscoveryDialogueHistory.Prefix(driver), "The flight prompt entered history as a stock line.");
            driver.backLogMessageId++;
            Check(ToranDiscoveryDialogueHistory.Prefix(driver), "The flight prompt suppressed another message.");
            ToranDiscoveryFountainText.Postfix("message", id, ref other);
            Check(text.Contains(expected) && other == "unrelated", "Flight text is missing or escaped the native prompt.");
        }
    }
}
