using System;
using System.IO;
using System.Linq;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine;

internal static class ToranAirshipRecoveryTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Airship recovery: " + message);
    }

    internal static void Run()
    {
        var saved = (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work,
            ToranDiscoveryAirship.Flying, GRInputManager.Pause, Application.isFocused);
        try
        {
            OldSrcBase.game_work = new();
            OldSrcBase.global_work = new();
            OldSrcBase.global_work.village_c.fm_party_data = OldSrcBase.game_work.party_data;
            ToranDiscoveryAirship.Flying = GRInputManager.Pause = false;
            Application.isFocused = true;
            Shuttle();
            Roads();
        }
        finally
        {
            ToranAirshipInput.Clear();
            GUI.Drawn.Clear();
            (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work,
                ToranDiscoveryAirship.Flying, GRInputManager.Pause, Application.isFocused) = saved;
        }
    }

    private static void Shuttle()
    {
        var room = new EVENT_VL { eventDat = Enumerable.Range(0, 14).Select(_ => new EVENT_WK()).ToList() };
        room.eventDat[1] = new() { flag1 = 1027, image = 255, x = 20, y = 17 };
        room.eventDat[2] = new() { flag1 = 3, image = 19, x = 25, y = 14 };
        var village = OldSrcBase.global_work.village_c;
        var field = OldSrcBase.global_work.fmain_c;
        var party = OldSrcBase.game_work.party_data;
        void Depart(ToranCampaign run, int result = 3, int cursorOffset = 0)
        {
            ToranCampaign.Current = run;
            party.vil_no = 3;
            village.vil.name = "va4";
            field.map_offsetX = 81;
            field.map_offsetY = 5;
            ToranIslandPassage.Prepare(run, "va4", 0, room);
            var guide = room.eventDat[2];
            var driver = new Event_c
            {
                eventNo = 2,
                eventWK = guide,
                eventComTMP = guide.eventCom,
                eventComTMPindex = guide.eventCom.Count - 9 + cursorOffset
            };
            int transition = 0;
            var before = run.ParkedAirship;
            Check(ToranDiscoveryCastleTransferPatch.Prefix(driver, ref transition), "Replaced the native transfer.");
            ToranDiscoveryCastleTransferPatch.Postfix(result);
            Check(run.ParkedAirship == before, "Moved before a confirmed arrival.");
        }
        void Arrive(int x = 132)
        {
            party.vil_no = 9;
            village.vil.name = "vaa";
            village.InitPlayer(x, 22);
            ToranDiscoveryFountainPatch.Postfix(x, 22);
        }

        var island = new ToranAirshipBerth(0, 82, 8);
        var control = new ToranCampaign("11", travel: SealTravel.Progressive)
        {
            OpenWorld = true,
            AwaitingStart = false,
            Berth = island,
            IslandFieldEntry = true
        };
        Depart(control);
        Arrive();
        Check(control.Berth == island && !control.HasAirship, "Granted a pre-core ship.");
        control.HasAirship = true;
        Depart(control, cursorOffset: -1);
        Arrive();
        Depart(control, result: 1);
        Arrive();
        Depart(control);
        Arrive(39);
        Arrive();
        control.Liberation = new(LiberationGenerator.Create("island"), "island");
        Depart(control);
        Arrive();
        control.Liberation = null;
        control.OpenWorld = false;
        Depart(control);
        Arrive();
        control.OpenWorld = true;
        Check(control.Berth == island && control.IslandFieldEntry && control.Dialogue.Count == 0 &&
            (field.map_offsetX, field.map_offsetY) == (81, 5), "Canceled, unrelated or ineligible return moved the ship.");
        control.Berth = new(9, 27, 54);
        Depart(control);
        Arrive();
        Check(control.Berth == new ToranAirshipBerth(9, 27, 54), "Changed an unrelated island berth.");
        control.Berth = island;
        Depart(control);
        control.Berth = new(5, 10, 63);
        Arrive();
        Check(control.Berth == new ToranAirshipBerth(5, 10, 63), "A stale return moved a different ship.");
        control.Berth = island;
        Depart(control);
        (field.map_offsetX, field.map_offsetY) = (59, 40);
        Arrive();
        Check((field.map_offsetX, field.map_offsetY) == (59, 40) && control.Berth == ToranAirshipBerths.Gregminster,
            "A return from an older save overwrote a valid field offset.");

        var folder = Directory.CreateTempSubdirectory("sod-airship-");
        try
        {
            int id = 0;
            var plan = ToranDiscoveryPlan.Create("11");
            foreach (var travel in new[] { SealTravel.Progressive, SealTravel.Free })
                foreach (var parked in new ToranAirshipBerth[] { island, new(11, 82, 8), new(0, 82, 0) })
                    foreach (bool fromField in new[] { true, false })
                    {
                        var key = "visit-" + ++id;
                        var run = new ToranCampaign("11", travel: travel)
                        {
                            HasAirship = true,
                            OpenWorld = true,
                            AwaitingStart = false,
                            Berth = parked,
                            IslandFieldEntry = fromField
                        };
                        if (!fromField)
                        {
                            plan.Store(folder.FullName, key, "seed", 0, false, berth: parked, travel: travel);
                            run.Berth = plan.Load(folder.FullName, key, "seed")!.Value.Berth!.Value;
                        }
                        Depart(run);
                        Arrive();
                        Arrive();
                        Check(run.ParkedAirship == ToranAirshipBerths.Gregminster && !run.IslandFieldEntry &&
                            run.Dialogue.Count == 1 && run.Dialogue.Peek().Text.Contains("Gregminster") &&
                            (field.map_offsetX, field.map_offsetY, field.field_apx) == (58, 40, 0) &&
                            ToranDiscoveryAirship.TryBoardingTile(field, run.Berth, 0, out int x, out int y) && (x, y) == (58, 41),
                            "Failed to recover at the city gate for " + parked);
                        plan.Store(folder.FullName, key + "-after", "seed", 0, false, berth: run.Berth, travel: travel);
                        Check(plan.Load(folder.FullName, key + "-after", "seed", out _, out _, out _, out _, out var restored, out bool provenance)
                            ?.Berth == run.Berth && restored == travel && !provenance, "Changed berth or provenance after reload.");
                    }
        }
        finally { folder.Delete(true); }
        Console.WriteLine("Airship recovery checks passed for the return with Futch, island aliases, older stranded saves, failed transfers and reboarding at the south gate.");
    }

    private static int Index(int x, int y) => (y + 9) * 160 + x + 15;

    private static void Roads()
    {
        var party = OldSrcBase.game_work.party_data;
        party.field_village_flag = 1;
        var run = ToranCampaign.Current = new ToranCampaign("11", travel: SealTravel.Progressive)
        {
            OpenWorld = true,
            AwaitingStart = false,
            HasAirship = true
        };
        var field = OldSrcBase.global_work.fmain_c = new() { auto_exe = byte.MaxValue };
        bool Board() => ToranDiscoveryAirship.TryBoardingTile(field, run.Berth, party.area_no, out int x, out int y) &&
            (x, y) == (field.map_offsetX, field.map_offsetY);
        // Exercise every source, including berths from earlier saves that
        // cannot be selected by both current flight engines.
        int candidates = 0, approaches = 0, continuous = 0;
        foreach (byte road in new byte[] { 1, 3 })
        {
            party.area_no = road;
            field.f_work.fdata.atari = (ushort)(road == 1 ? 207 : 192);
            field.f_work.field_index = Enumerable.Repeat((ushort)(road == 1 ? 275 : 245), 160 * 120).ToList();
            foreach (byte area in new byte[] { 1, 2, 9 })
                for (ushort y = 0; y <= ToranFlightRoutes.MaxY; y++)
                    for (ushort x = 0; x <= ToranFlightRoutes.MaxX; x++)
                    {
                        var berth = new ToranAirshipBerth(area, x, y);
                        if (!ToranIslandMoorings.TryRoadApproach(berth, road, out int cx, out int cy, out int mask)) continue;
                        candidates++;
                        run.Berth = berth;
                        if (ToranFlightWorld.TryWorld(area, x, y, out int wx, out int wy) &&
                            ToranFlightWorld.TryLanding(wx, wy, out var world) && world == berth) continuous++;
                        for (int bit = 0; bit < 9; bit++)
                        {
                            int rx = cx + bit % 3 - 1, ry = cy + bit / 3 - 1;
                            if ((uint)rx > ToranFlightRoutes.MaxX || (uint)ry > ToranFlightRoutes.MaxY) continue;
                            field.map_offsetX = (ushort)rx;
                            field.map_offsetY = (ushort)ry;
                            bool expected = (mask & (1 << bit)) != 0;
                            Check(Board() == expected && run.Berth == berth, $"Invalid transfer from {berth} at {road} ({rx}, {ry}).");
                            if (expected) approaches++;
                        }
                    }
        }
        Check(candidates == 53 && approaches >= candidates && continuous >= 6, "Lost road crossings.");
        foreach (var (berth, road, x, y, tile) in new (ToranAirshipBerth, byte, ushort, ushort, ushort)[]
        {
            (new(9, 35, 88), 3, 105, 41, 299), (new(9, 16, 61), 3, 85, 14, 270),
            (new(2, 36, 19), 1, 80, 84, 275), (new(2, 37, 19), 1, 83, 85, 280),
            (new(1, 6, 56), 3, 125, 49, 245), (new(1, 8, 54), 3, 126, 47, 295),
            (new(9, 125, 39), 1, 74, 0, 280)
        })
        {
            run.Berth = berth;
            party.area_no = road;
            field = OldSrcBase.global_work.fmain_c = new() { auto_exe = byte.MaxValue, map_offsetX = x, map_offsetY = y };
            field.f_work.fdata.atari = (ushort)(road == 1 ? 207 : 192);
            Check(!Board(), "Used an invalid live tile.");
            field.f_work.field_index[Index(x, y)] = tile;
            Check(Board(), $"Could not board at {road} ({x}, {y}).");
            ToranAirshipInput.SetContext(run, field, true);
            GUI.Drawn.Clear();
            ToranFlightMinimap.Draw(run);
            Check(GUI.Drawn.SequenceEqual(new[] { Texture2D.whiteTexture }), "Missing boarding cue.");
            field.field_apx = 1;
            GUI.Drawn.Clear();
            ToranFlightMinimap.Draw(run);
            Check(!Board() && GUI.Drawn.Count == 0, "Road rescue overrode the boat.");
            field.field_apx = 0;
            run.HasAirship = false;
            Check(!Board(), "Pre-core ship.");
            run.HasAirship = true;
            run.OpenWorld = false;
            Check(!Board(), "Rescued a non-Open World campaign.");
            run.OpenWorld = true;
            run.Liberation = new(LiberationGenerator.Create("road"), "road");
            Check(!Board(), "Changed Liberation boarding.");
            run.Liberation = null;
            field.f_work.map_info = new([new() { villageZX = (ushort)(x + 5), villageZY = (ushort)(y + 1) }]);
            Check(!Board(), "Boarded on a newly active entrance.");
        }
        Console.WriteLine($"Airship landing checks passed for {candidates} chart overlaps with {approaches} reachable approaches ({continuous} continuous landings), redirects and controls.");
    }
}
