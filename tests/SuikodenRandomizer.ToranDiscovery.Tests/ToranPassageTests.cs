using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ToranLiberationField { internal static bool OwnsInput => false; }
    internal static class ToranPannu { internal static bool OwnsInput { get; set; } }

    internal sealed partial class ToranCampaign
    {
        internal StarsOfDestiny.Liberation.Session? Liberation { get; set; }
        internal ToranCampaign(string seed = "discovery-test", int sealProgress = 0, SealTravel travel = SealTravel.Legacy, bool fortress = false)
            : this(seed, sealProgress, travel, fortress, false) { }

        internal ToranCampaign(string seed, int sealProgress, SealTravel travel, bool fortress, bool widePlacement)
        {
            Seals = new(seed, false, travel, widePlacement, fortress, widePlacement);
            RecruitSites = ToranWorldSites.PlanRecruits(seed, fortress);
            KeeperSites = ToranWorldSites.PlanKeepers(seed, Seals, RecruitSites);
            LocalSites = ToranWorldSites.PlanLocals(seed, Seals, RecruitSites, KeeperSites);
            _sealProgress = sealProgress;
        }
        internal ToranWorldSites.RecruitSite[] RecruitSites { get; }
        internal ToranWorldSites.Keeper[] KeeperSites { get; }
        internal static ToranCampaign? Current;
        internal bool AwaitingStart = true;
        internal GAME_WORK? SoulOwner { get; private set; }
        internal int SoulSeals { get; private set; }
        internal void SyncSoulEater(GAME_WORK game, bool announce = false)
        {
            SoulOwner = game;
            SoulSeals = LiberationSealPlan.Count(SealMaskFor(game));
        }
        internal bool HasAirship;
        internal ToranAirshipBerth Berth = ToranAirshipBerths.Gregminster;
        internal ToranAirshipBerth? ParkedAirship => HasAirship ? Berth : null;
        internal void ParkAirship(ToranAirshipBerth berth)
        {
            if (!HasAirship || !ToranLandingTerrain.IsOpenAt(berth.Area, berth.X, berth.Y))
                throw new InvalidOperationException("Invalid airship recovery.");
            Berth = berth;
        }
        internal bool BossDefeated;
        internal bool FortressDefeated { get; set; }
        internal void ChallengeFortress(Event_c driver) => driver.eventComTMP = new([71, 0, 253]);
        internal string RuinsGuardian => "guardian";
        internal ToranDiscoveryBoss Boss = new();
        internal void CompleteBoss() => BossDefeated = true;
        internal bool OpenWorld;
        internal bool IslandFieldEntry { get; set; }
        internal SuikodenRandomizer.Core.Discovery.OpenWorldOptions Options = new();
        internal int Mask;
        internal void Credit(int check) => Mask |= 1 << check;
        internal readonly TestRuntime Runtime = new();
        internal void ConfirmStart() => AwaitingStart = false;
        internal ToranWorldSites.Local[] LocalSites { get; }
        internal bool HasTravelKey(string key) => Seals.TravelKeys.TryGetValue(key, out var chest) &&
            (OldSrcBase.game_work.tmpEventFlagS[chest.FlagIndex] & chest.FlagMask) != 0;
    }

    internal sealed class TestRuntime
    {
        internal AvatarShuffleProfile? Profile;
        internal int MapDisplayId(int role) => Profile?.GetDonor(role) ?? role;
        internal SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile? TreasureProfile;
        internal bool TreasureActive => TreasureProfile != null;
        internal string? Error;
        internal bool IsActive = true;
        internal void EnsureProxy(string reason, bool required, bool force) => IsActive = force;
        internal void Fail(string message) => Error = message;
        internal void Trace(string message) { }
    }
}

internal static class ToranPassageTests
{
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    private static void CheckStarterSelections()
    {
        var appeared = new HashSet<int>();
        for (int i = 0; i < 512; i++)
        {
            string seed = "fountain-" + i;
            var fixedSites = AvatarShuffleProfile.CreateOpenWorld(seed, false);
            var shuffledSites = AvatarShuffleProfile.CreateOpenWorld(seed, true);
            var fixedRoles = fixedSites.GetOpenWorldStartingRoles();
            var shuffledRoles = shuffledSites.GetOpenWorldStartingRoles();
            Check(fixedRoles.First != fixedRoles.Second && fixedSites.IsRole(fixedRoles.First) && fixedSites.IsRole(fixedRoles.Second) &&
                (shuffledSites.GetDonor(shuffledRoles.First), shuffledSites.GetDonor(shuffledRoles.Second)) == fixedRoles,
                "The seed produced ineligible, duplicate or setting-dependent starter identities.");
            appeared.Add(fixedRoles.First);
            appeared.Add(fixedRoles.Second);
        }
        Check(appeared.Count == 75, "The starter pool omitted eligible recruits.");
    }

    internal static void Run()
    {
        ToranGasparTests.Run();
        ToranSealTests.CheckKeeperPlans();
        ToranSupportTests.Run();
        ToranSmithTests.Run();
        CheckDwarfChief();
        CheckRoomInteractions();
        ToranKouanTests.CheckDoors();
        ToranGateTests.Run();
        var party = OldSrcBase.game_work.party_data;
        party.player_kazu = 1;
        var field = OldSrcBase.global_work.fmain_c;
        var tiles = field.f_work.field_index;
        var campaign = ToranCampaign.Current = new() { OpenWorld = true };
        CheckStarterSelections();
        OldSrcBase.game_work.tmpEventFlagS[2] = 247;
        ToranDiscoveryWorld.SetStartingParty(campaign, OldSrcBase.game_work, (91, 92));
        Check(OldSrcBase.game_work.tmpEventFlagS[2] == 246, "The island boss is pre-cleared or an unrelated story flag changed.");
        Check(party.player_kazu == 3 && party.chara_code.SequenceEqual(new short[] { 8, 91, 92, -1, -1, -1 }) &&
            party.narabi.SequenceEqual(new sbyte[] { 0, 1, 2, -1, -1, -1 }), "The fountain start did not produce three canonical active slots.");
        Check(ToranOpenParty.Recruited.SetEquals(new[] { 91, 92 }) && OldSrcBase.game_work.member_flag[91] == 9 &&
            OldSrcBase.game_work.member_flag[92] == 9 && campaign.Mask == 0,
            "A starter lost their roster record or was granted a remote location reward.");
        ToranOpenParty.Recruited.Clear();
        ToranDiscoveryWorld.SetStart(party);
        Check((party.area_no, party.vil_no, party.map_no, party.x, party.y) == (0, 0, 0, 101, 59) &&
            party.field_village_flag == 0 && party.party_ido_syudan == 0, "New Game did not select the Gregminster fountain on foot.");
        Check((field.map_offsetX, field.map_offsetY, field.field_apx) == (58, 40, 0), "The city has no on-foot field return beside the airship.");
        ToranDiscoveryFountainPatch.Postfix(101, 59);
        Check(!campaign.AwaitingStart && campaign.Runtime.Error is null, "The first fountain frame did not confirm arrival.");
        ToranDiscoveryFountainPatch.Postfix(18, 68);
        Check(campaign.Runtime.Error is null, "A subsequent village was treated as the fountain start.");
        campaign = ToranCampaign.Current = new();
        ToranDiscoveryFountainPatch.Postfix(101, 108);
        Check(campaign.AwaitingStart && campaign.Runtime.Error is not null, "Misplaced fountain spawn was accepted.");
        campaign = ToranCampaign.Current = new() { AwaitingStart = false };
        field.field_apx = 1;
        field.map_offsetX = 114;
        field.map_offsetY = 74;
        foreach (byte area in new byte[] { 1, 9 })
        {
            party.area_no = area;
            foreach (int condition in new[] { 3, 5, 6, 7, 9, 10, 11, 12 })
            {
                bool enter = false;
                Check(!ToranDiscoveryCastleEntrancePatch.Prefix(condition, ref enter) && enter == (condition == 3),
                    "The castle landmark must enter the original ruins.");
            }
        }
        CheckCastleTransfers();
        foreach (int area in new[] { 9, 10 })
        {
            party.area_no = (byte)area;
            int tile = area == 9 ? 0x12f : 0x132;
            for (int i = -1; i <= 8; i++)
            {
                tiles[83 * 160 + 130] = (ushort)(tile + i);
                bool valid = false;
                bool originalCollision = ToranDiscoveryRapids.Prefix(field, 1, ref valid);
                Check(originalCollision == (i is -1 or 8) && originalCollision != valid, "Wrong boat collision override.");
            }
        }
        field.field_apx = 0;
        bool allowed = false;
        tiles[83 * 160 + 130] = 0x132;
        Check(ToranDiscoveryRapids.Prefix(field, 1, ref allowed) && !allowed, "Walking crossed a water tile.");

        var teien = Room(25);
        teien.eventDat[3].eventPut = new([8, 198, 1, 6, 225, 0, 6, 6, 6, 6, 6]);
        teien.eventDat[16].eventForm = new([7, 198, 1, 8, 231, 32, 11, 86, 88, 12, 38, 41, 4, 1, 6]);
        teien.eventDat[17].eventForm = new([7, 198, 1, 7, 231, 32, 11, 86, 88, 12, 38, 41, 4, 1, 6]);
        teien.eventDat[20].eventForm = new([7, 192, 8, 11, 53, 55, 12, 13, 14, 4, 0, 6]);
        foreach (int i in new[] { 16, 17 }) teien.eventDat[i].eventCom = new(StockBoatMenu(46, 95));
        var landing = Visit("vd2", 0, teien);
        foreach (int i in new[] { 16, 17 })
        {
            Check(BoatAnswer(teien.eventDat[i], true).FlagWrite, "Fixture did not reproduce the original Teien decline.");
            CheckBoatMenu(landing.eventDat[i], 46, 95);
        }
        var kirov = Room(51);
        kirov.eventDat[4].eventForm = new([8, 200, 1, 6]);
        kirov.eventDat[43].eventCom = new(StockBoatMenu(47, 13));
        CheckBoatMenu(Visit("vg1", 0, kirov).eventDat[43], 47, 13);
        Check(Disabled(landing, 3) && Disabled(landing, 4) && landing.eventDat[3].eventPut[0] == 7, "Teien can eject the party on arrival.");
        foreach (int i in new[] { 16, 17, 20 })
            Check(landing.eventDat[i].eventForm.SequenceEqual(teien.eventDat[i].eventForm.Skip(3)), "Lost dock input, hull condition or door geometry.");
        Check(!Disabled(teien, 3) && landing.eventDat[18].eventCom == teien.eventDat[18].eventCom, "Changed the original or the road exit.");
        var garan = Room(30);
        var bridge = Visit("vb4", 0, garan);
        Check(Disabled(bridge, 0) && Disabled(bridge, 8) && Disabled(bridge, 9) && Disabled(bridge, 14), "Garan guard or war scene is still active.");
        foreach (int i in new[] { 10, 11, 12, 13, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29 })
            Check(bridge.eventDat[i].eventForm == garan.eventDat[i].eventForm, "Lost a Garan recruit, exit or bridge movement.");
        ToranCampaign.Current = null;
        Check(!Disabled(Visit("vb4", 0, garan), 8), "Vanilla or Survey inherited Discovery travel.");
    }

    private static bool Disabled(EVENT_VL room, int index) => room.eventDat[index].eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 });

    private static void CheckRoomInteractions(Dictionary<(string, int), EVENT_VL>? rooms = null)
    {
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new();
        try
        {
            foreach (var (village, map, size, index, x, y, arrivalX, arrivalY) in new[]
            {
                ("vd3", 4, 11, 9, 39, 13, 35, 9),
                ("vf1", 2, 4, 1, 24, 26, 21, 10),
                ("vf1", 3, 3, 0, 10, 34, 23, 44)
            })
            {
                var source = rooms is null ? Room(size) : rooms[(village, map)];
                if (rooms is null)
                {
                    source.eventDat[index] = new()
                    {
                        flag1 = 2,
                        x = (ushort)x,
                        y = (ushort)y,
                        eventForm = new([8, 230, 2, 6, 6, 6, 6, 6]),
                        eventCom = new([253, 253, 253, 253, 253])
                    };
                }
                var original = source.eventDat[index];
                run.OpenWorld = true;
                for (int visit = 0; visit < 2; visit++)
                {
                    var copy = Visit(village, map, source);
                    var spot = copy.eventDat[index];
                    for (int facing = 0; facing < 4; facing++)
                        Check(!At(spot, arrivalX, arrivalY, facing) && !At(spot, x, y, facing),
                            $"{village}/{map} event {index} steals movement with no interaction at the landing.");
                    Check(run.Runtime.Error is null && spot.eventForm.SequenceEqual(new byte[] { 8, 230, 2, 5, 6, 6, 6, 6, 6 }) &&
                        spot.eventCom == original.eventCom && (spot.x, spot.y) == (x, y), "Changed the spot or lost its story flag.");
                    if (rooms is null) continue;
                    foreach (int exit in village == "vd3" ? new[] { 10 } : new[] { index + 1, index + 2 })
                        Check(copy.eventDat[exit].eventForm == source.eventDat[exit].eventForm &&
                            copy.eventDat[exit].eventCom == source.eventDat[exit].eventCom, "Lost a room transfer.");
                    if (village == "vd3")
                        Check(At(copy.eventDat[10], 36, 9, 1) && !At(copy.eventDat[9], 36, 9, 1) &&
                            !At(copy.eventDat[10], 35, 9, 3), "Rikon's stair exit is unreachable or immediately returns the player.");
                }
                run.OpenWorld = false;
                var story = Visit(village, map, source).eventDat[index];
                Check(story.eventForm == original.eventForm && At(story, arrivalX, arrivalY, 0),
                    "Original room no longer reproduces the automatic event with flag 230:2 clear.");
                if (rooms is not null) continue;
                run.OpenWorld = true;
                original.eventCom = new([9, 230, 2, 253, 253]);
                Check(Visit(village, map, source).eventDat[index].eventForm == original.eventForm, "Changed a real command.");
            }
            Console.WriteLine("Rikon Inn and both Dragons' Den rooms leave movement free until interaction, including on revisits.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    private static void CheckDwarfChief()
    {
        var house = Room(6);
        house.eventDat[0].eventCom = new([3, 0, 66, 11, 253]);
        for (int i = 1; i <= 5; i++)
            house.eventDat[i] = new() { flag1 = 3, image = 150, eventForm = new([5, 6]) };
        var chief = house.eventDat[1];
        chief.x = 31;
        chief.y = 17;
        chief.eventPut = new([6, 255, 0, 6, 6, 6, 6]);
        chief.eventCom = new([59, 4, 8, 2, 4, 36, 54, 51, 253]);
        house.eventDat[4].eventForm = new([7, 16, 32, 8, 16, 64, 5, 6]);
        house.eventDat[4].eventCom = chief.eventCom;
        house.eventDat[5].eventForm = new([5, 6, 6, 6, 6, 6]);
        house.eventDat[5].eventCom = new([23, 0, 18, 1, 150, 28, 1, 0, 20, 2, 24, 253, 253, 253, 253, 253]);
        CheckDwarfChiefVisits(house);
        house.eventDat[3].image = 151;
        var previous = ToranCampaign.Current;
        ToranCampaign.Current = new() { OpenWorld = true };
        var unknown = Visit("vc2", 9, house);
        ToranCampaign.Current = previous;
        Check(unknown.eventDat[1].eventCom == chief.eventCom && !Disabled(unknown, 4), "Patched an unfamiliar chief's house.");
    }

    private static void CheckDwarfChiefVisits(EVENT_VL house)
    {
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        var original = house.eventDat;
        for (int visit = 0; visit < 2; visit++)
        {
            var room = Visit("vc2", 9, house);
            var chief = room.eventDat[1];
            Check(run.Runtime.Error is null && chief.eventForm.SequenceEqual(original[5].eventForm) &&
                chief.eventCom.SequenceEqual(original[5].eventCom) && Enumerable.Range(2, 4).All(i => Disabled(room, i)),
                "Burning Mirror can still stage the story party before or after the Vault.");
            Check(chief is { image: 150, x: 31, y: 17 } && chief.eventPut == original[1].eventPut &&
                room.eventDat[0].eventForm == original[0].eventForm && room.eventDat[0].eventCom == original[0].eventCom,
                "Lost the Dwarf Chief or the exit from his house.");
        }
        run.OpenWorld = false;
        var story = Visit("vc2", 9, house);
        ToranCampaign.Current = previous;
        foreach (int i in new[] { 1, 4 })
            Check(!Disabled(story, i) && story.eventDat[i].eventCom.ToArray().AsSpan().IndexOf(new byte[] { 59, 4, 8, 2, 4, 36, 54, 51 }) >= 0,
                "Open World changed the original Dwarf Chief story scene.");
    }

    private static void CheckCastleTransfers()
    {
        var party = OldSrcBase.global_work.village_c.fm_party_data;
        foreach (var (area, village, operands, redirected) in new (byte, byte, byte[], bool)[]
        {
            (3, 5, [250, 1, 24, 0, 16, 43], true), // Scarleticia's scripted return.
            (5, 2, [250, 1, 16, 0, 16, 43], true), // The dragon flight.
            (1, 6, [252, 34, 0, 10, 28], true), // Original lake castle story.
            (9, 43, [253, 3, 2, 255, 255], true), // Level-indexed story return with an unfounded HQ.
            (1, 4, [252, 6, 4, 10, 11], false), // The original dungeon.
            (1, 4, [250, 1, 48, 1, 25, 42], false), // The ruins guardian's chamber.
            (3, 2, [252, 16, 0, 16, 43], false), // A village with the same number in another area.
            (1, 24, [252, 25, 0, 10, 28], false), // An existing save may walk out of its old HQ room.
            (1, 17, [252, 22, 1, 2, 23], false), // Native vb5c1/2/1.
            (1, 25, [252, 30, 1, 2, 23], false), // Native vb5b1/2/1.
            (9, 32, [252, 33, 0, 43, 9], false), // Native vb5ag/7/1 in late chart.
            (1, 4, [255], false), // Return to the field.
        })
        {
            party.area_no = area;
            party.vil_no = village;
            var driver = new Event_c { eventComTMPindex = 2, eventComTMP = new([251, 3, .. operands, 253]) };
            int transition = 0;
            Check(ToranDiscoveryCastleTransferPatch.Prefix(driver, ref transition) != redirected, "Wrong castle story destination.");
            if (redirected)
                Check((party.area_no, party.vil_no, party.map_no, party.x, party.y) == (1, 4, 0, 16, 43) &&
                    transition == 3 && driver.eventComTMPindex == 2 + operands.Length, "HQ return did not select the ruins dock.");
            else
                Check((party.area_no, party.vil_no) == (area, village) && transition == 0 && driver.eventComTMPindex == 2, "Unrelated map transfer was modified.");
        }
    }
    private static byte[] StockBoatMenu(byte x, byte y) =>
        [23, 128, 18, 1, 8, 28, 1, 1, 3, 28, 1, 1, 4, 5, 0, 2, 1, 24, 47, 130, 251, 66, 12, 3, 251, 9, x, y, 251, 253, 253, 253, 253, 253];

    private static void CheckBoatMenu(EVENT_WK entry, int x, int y)
    {
        Check(BoatAnswer(entry, false) == (9, x, y, true, false), "Board did not sail from the expected port.");
        Check(BoatAnswer(entry, true) == (-1, 0, 0, false, false), "Declining the boat ran a boarding effect, transfer or flag write.");
    }

    private static (int Area, int X, int Y, bool BoatEffect, bool FlagWrite) BoatAnswer(EVENT_WK entry, bool decline)
    {
        var code = entry.eventCom.ToArray();
        int branch = code.AsSpan().IndexOf(new byte[] { 0x2F, 0x82 });
        Check(branch >= 0, "Missing two-way boat branch.");
        // GoSentakuKekkaS starts option zero at the payload and scans individual
        // bytes from the following byte to locate option one's marker.
        int pc = decline ? Array.IndexOf(code, code[branch + 2], branch + 4) : branch + 3;
        Check(pc >= 0, "Missing boat decline destination.");
        bool effect = false, wrote = false;
        while (pc < code.Length)
        {
            switch (code[pc++])
            {
                case 0xFB: case 0xFC: break; // Branch markers.
                case 0xFD: return (-1, 0, 0, effect, wrote);
                case 0x09: wrote = true; pc += 2; break;
                case 0x42:
                    Check(code[pc++] == 12, "Unexpected boarding effect.");
                    effect = true;
                    break;
                case 0x03:
                    Check(code[pc++] == 0xFB, "Unexpected boat transfer.");
                    return (code[pc], code[pc + 1], code[pc + 2], effect, wrote);
                default: throw new InvalidDataException("Unexpected command after the boat choice.");
            }
        }
        throw new InvalidDataException("Unterminated boat choice.");
    }
    private static EVENT_VL Room(int size) => new() { eventDat = Enumerable.Range(0, size).Select(_ => new EVENT_WK()).ToList() };

    internal static EVENT_VL Visit(string name, int map, EVENT_VL original)
    {
        var village = OldSrcBase.global_work.village_c;
        village.vil.name = name;
        village.fm_party_data.map_no = checked((byte)map);
        village.vil.eventData = Enumerable.Repeat(new EVENT_VL(), map + 1).ToList();
        village.vil.eventData[map] = original;
        var copy = new EVENT_VL();
        copy.CopyFrom(original);
        ToranDiscoveryPassages.Postfix(copy, original);
        return copy;
    }

    // Optional check with the multi-room JSONL export from the installed game.
    internal static void ReplayCorpus(string path, string? patchedEvents = null)
    {
        using var export = patchedEvents is null ? null : File.CreateText(patchedEvents);
        var rooms = new Dictionary<(string, int), EVENT_VL>();
        foreach (string line in File.ReadLines(path))
        {
            using var doc = JsonDocument.Parse(line);
            var e = doc.RootElement;
            var key = (e.GetProperty("assetName").GetString()!, e.GetProperty("mapIndex").GetInt32());
            if (!rooms.TryGetValue(key, out var room)) rooms[key] = room = new();
            Check(room.eventDat.Count == e.GetProperty("eventIndex").GetInt32(), "Out-of-order source record.");
            byte[] Bytes(string name) => e.GetProperty(name).EnumerateArray().Select(n => n.GetByte()).ToArray();
            var entry = new EVENT_WK { eventForm = new(Bytes("eventForm")), eventPut = new(Bytes("eventPut")), eventCom = new(Bytes("eventCom")) };
            entry.flag1 = e.GetProperty("flag1").GetUInt16();
            entry.image = e.GetProperty("image").GetUInt16();
            entry.x = e.GetProperty("x").GetUInt16();
            entry.y = e.GetProperty("y").GetUInt16();
            room.eventDat.Add(entry);
        }
        var campaign = ToranCampaign.Current = new() { AwaitingStart = false };
        ToranSettlementTests.Replay(rooms);
        if (rooms.TryGetValue(("ve1", 4), out var smith)) ToranSmithTests.Run(smith);
        CheckRoomInteractions(rooms);
        ToranKouanTests.Replay(rooms);
        ToranGateTests.Run(rooms);
        ToranSpecialChestTests.Replay(rooms);
        CheckDwarfChiefVisits(rooms[("vc2", 9)]);
        Console.WriteLine("Dwarf Chief uses ordinary dialogue on return visits and preserves both original Burning Mirror scenes in story mode.");
        if (rooms.TryGetValue(("vb5g", 1), out var guardianChamber))
        {
            if (rooms.TryGetValue(("vb5", 19), out var deepRuins))
                ToranGuardianWipeTests.CheckDeepDoor(deepRuins, guardianChamber);
            ToranGuardianWipeTests.CheckChamber(guardianChamber);
        }
        if (rooms.TryGetValue(("vh1", 11), out var stairs) && rooms.TryGetValue(("vh1", 6), out var walkway))
            CheckMoraviaStairReturn(stairs, walkway);
        if (rooms.ContainsKey(("vad", 9))) ToranFinaleTests.CheckRoute(rooms);
        if (rooms.TryGetValue(("ve3", 23), out var neclord)) ToranOriginalBossTests.Replay(neclord);
        if (rooms.TryGetValue(("vf2", 9), out var crystal)) ToranOriginalBossTests.ReplayOther("vf2", 9, crystal, 0, 35, 10, 209, 128, 1, 2, 3, 4, 5);
        if (rooms.TryGetValue(("vs1", 6), out var venus)) ToranOriginalBossTests.ReplayOther("vs1", 6, venus, 2, 16, 34, 214, 128, 1, 3, 4, 5, 6, 7);
        if (rooms.TryGetValue(("vs1", 2), out var sonya)) ToranOriginalBossTests.ReplayOther("vs1", 2, sonya, 0, 24, 23, 214, 0, 2, 3, 4, 5, 6, 7, 11, 12, 13, 14, 15);
        ToranGasparTests.CheckVisits(rooms[("vb2", 6)], rooms[("vb2", 8)], rooms[("vb5b1", 10)]);
        ToranSupportTests.CheckOriginalRecruitmentGates(rooms);
        ToranAutomaticRecruitTests.CheckOriginalRooms(rooms);
        ToranSealTests.CheckContacts(rooms);
        ToranRecruitMeetingTests.CheckOriginalRooms(rooms);
        if (rooms.ContainsKey(("vd2", 2))) ToranTeienRecruitTests.Replay(rooms);
        ToranCastleRecruitChecks.Run(rooms);
        ToranPiratesFortressTests.Replay(rooms[("vb8", 0)], rooms[("vb8", 1)]);
        int changed = 0;
        foreach (var (key, source) in rooms)
        {
            var copy = Visit(key.Item1, key.Item2, source);
            Check(campaign.Runtime.Error is null, key + " " + campaign.Runtime.Error);
            if (export is not null)
                for (int i = 0; i < copy.eventDat.Count; i++)
                {
                    var updated = copy.eventDat[i];
                    if (updated.eventForm == source.eventDat[i].eventForm && updated.eventCom == source.eventDat[i].eventCom) continue;
                    export.WriteLine(JsonSerializer.Serialize(new
                    {
                        assetName = key.Item1,
                        mapIndex = key.Item2,
                        eventIndex = i,
                        eventForm = updated.eventForm.Select(b => (int)b).ToArray(),
                        eventCom = updated.eventCom.Select(b => (int)b).ToArray()
                    }));
                }
            if (copy.eventDat.Where((e, i) => e.eventForm != source.eventDat[i].eventForm).Any()) changed++;
            if (key == ("va1", 0))
            {
                Check(copy.eventDat[0].eventCom.SequenceEqual(new byte[] { 3, 255, 253, 253, 253, 253, 253 }) &&
                    At(copy.eventDat[0], 101, 109, 2), "Gregminster's south gate failed to return the party to the overworld.");
                foreach (int e in new[] { 25, 26, 38, 39, 40, 41, 42, 43, 44, 45, 46 })
                    Check(Disabled(copy, e), "An opening plot event can stop the party at Gregminster.");
                foreach (var (door, x, y) in new[] { (3, 131, 44), (6, 73, 79), (8, 136, 76), (10, 126, 76),
                    (12, 150, 33), (14, 150, 73), (16, 27, 36), (18, 46, 78), (20, 72, 44), (22, 54, 45), (24, 32, 73) })
                    Check(Disabled(copy, door - 1) && At(copy.eventDat[door], x, y, 0) && !At(copy.eventDat[door], x, y, 2),
                        "A Gregminster building is still locked or its entrance lost its native facing.");
                foreach (var (door, x, y) in new[] { (3, 131, 45), (6, 73, 80), (16, 27, 37) })
                    Check(At(copy.eventDat[door], x, y, 0) && !At(copy.eventDat[door], x, y + 1, 0),
                        "A Gregminster house door cannot be reached from the edge of its building sprite.");
                Check(copy.eventDat[27].eventForm == source.eventDat[27].eventForm, "The original fountain NPC lost their native talk trigger.");
            }
            if (key == ("vd2", 0))
            {
                Check(At(source.eventDat[3], 87, 30, 0) && !At(copy.eventDat[3], 87, 30, 0), "Teien dock guard still takes control at the lake entry.");
                foreach (bool secondHull in new[] { false, true })
                {
                    int berth = secondHull ? 17 : 16;
                    int otherBerth = secondHull ? 16 : 17;
                    Check(!At(copy.eventDat[berth], 87, 30, 1, secondHull), "Automatic reboarding on arrival.");
                    Check(At(copy.eventDat[berth], 87, 40, 1, secondHull) && !At(copy.eventDat[otherBerth], 87, 40, 1, secondHull), "Missing or overlapping boarding prompts.");
                    Check(copy.eventDat[berth].eventCom.ToArray().AsSpan().IndexOf(new byte[] { 5, 0, 2, 1 }) >= 0, "Lost the native two-option choice.");
                    CheckBoatMenu(copy.eventDat[berth], 46, 95);
                }
                Check(At(copy.eventDat[18], 1, 40, 3) && copy.eventDat[18].eventCom.ToArray().AsSpan().IndexOf(new byte[] { 3, 251, 3, 111, 51 }) >= 0, "Teien's road exit no longer reaches the western field.");
            }
            if (key == ("vg1", 0)) CheckBoatMenu(copy.eventDat[43], 47, 13);
            if (key == ("va4", 0))
            {
                Check(At(copy.eventDat[0], 23, 4, 0) && At(copy.eventDat[9], 23, 32, 2) && !At(copy.eventDat[9], 23, 23, 2)
                    && !At(copy.eventDat[9], 23, 32, 0) && copy.eventDat[9].eventCom.SequenceEqual(new byte[] { 3, 255, 253 }),
                    "Magician's Island must allow the north trail and a southbound return to the actual field entry.");
                Check(Disabled(copy, 3) && Disabled(copy, 7) && Disabled(copy, 8) && Disabled(copy, 11) && Disabled(copy, 12),
                    "The island dragon flight can still interfere with the field exit.");
            }
            if (key == ("vb2", 0)) CheckBoatMenu(copy.eventDat[8], 119, 75);
            if (key == ("vb4", 0))
            {
                Check(At(source.eventDat[8], 42, 14, 3) && !At(copy.eventDat[8], 42, 14, 3), "Garan soldiers can still turn the party back.");
                foreach (var (index, x, facing, destination) in new[] { (19, 77, 1, new byte[] { 3, 251, 1, 24, 63 }), (22, 1, 3, new byte[] { 3, 251, 3, 129, 54 }) })
                    Check(At(copy.eventDat[index], x, 23, facing) && copy.eventDat[index].eventCom.ToArray().AsSpan().IndexOf(destination) >= 0, "Incorrect Garan field exit.");
                Check(copy.eventDat[10].eventCom == source.eventDat[10].eventCom && copy.eventDat[12].eventCom == source.eventDat[12].eventCom,
                    "Garan recruitment was modified by the passage patch.");
            }
        }
        int expected = 27 + (rooms.ContainsKey(("vb6", 1)) ? 1 : 0) + (rooms.ContainsKey(("va1", 0)) ? 1 : 0) + (rooms.ContainsKey(("va4", 0)) ? 1 : 0)
            + (rooms.ContainsKey(("vd2", 2)) ? 1 : 0);
        Check(changed == expected, $"Expected {expected} Discovery travel rooms, changed {changed}.");
        Console.WriteLine($"Replayed {rooms.Count} original event tables. Discovery changed {changed} of them.");
        ToranCampaign.Current = null;
    }

    private static void CheckMoraviaStairReturn(EVENT_VL stairs, EVENT_VL walkway)
    {
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        try
        {
            var upperFloor = Visit("vh1", 11, stairs).eventDat;
            Check(At(upperFloor[1], 9, 26, 2) && upperFloor[1].eventCom.Take(5)
                .SequenceEqual(new byte[] { 3, 6, 49, 49, 253 }), "Moravia's upper stairs lost their return landing.");

            for (int visit = 0; visit < 2; visit++)
            {
                var room = Visit("vh1", 6, walkway).eventDat;
                var scene = room[6];
                Check(run.Runtime.Error is null && At(scene, 49, 49, 2) && !At(scene, 49, 48, 2) &&
                    !At(scene, 49, 49, 2, temporaryFlags: index => index == 35 ? 1 : 0) &&
                    scene.eventForm == walkway.eventDat[6].eventForm &&
                    scene.eventCom.SequenceEqual(new byte[] { 64, 254, 15, 19, 44, 9, 35, 1, 253 }),
                    "Moravia's stair scene must open the crossing and set its flag without staging story actors.");
                for (int i = 0; i < 8; i++)
                {
                    if (i == 6) continue;
                    Check(room[i].eventForm == walkway.eventDat[i].eventForm && room[i].eventCom == walkway.eventDat[i].eventCom,
                        $"Moravia's neighboring event {i} changed.");
                }
            }
            run.OpenWorld = false;
            Check(Visit("vh1", 6, walkway).eventDat[6].eventCom == walkway.eventDat[6].eventCom,
                "The original Moravia story scene was replaced outside Seven Seals.");
            Console.WriteLine("Moravia stair return opens the crossing without staging actors and retains its re-entry setup.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    // Stock position checks, with Decide released by default.
    internal static bool At(EVENT_WK entry, int x, int y, int facing, bool secondHull = false, byte tirMembership = 1,
        Func<int, int>? temporaryFlags = null, bool decide = false)
    {
        var bytes = entry.eventForm;
        for (int i = 0; i < bytes.Count;)
        {
            switch (bytes[i++])
            {
                case 6: return true;
                case 3: if (!decide) return false; break;
                case 4: if (facing != bytes[i++]) return false; break;
                case 5: return false;
                case 7:
                case 8:
                    bool requireSet = bytes[i - 1] == 7;
                    int flagByte = bytes[i++], mask = bytes[i++];
                    int bits = temporaryFlags?.Invoke(flagByte) ?? (secondHull && flagByte == 231 ? 32 : 0);
                    if (((bits & mask) != 0) != requireSet) return false;
                    break;
                case 11:
                case 12:
                    int position = bytes[i - 1] == 11 ? x : y;
                    int min = bytes[i++], max = bytes[i++];
                    if (position < min || position > max) return false;
                    break;
                case 17 when bytes[i] == 8:
                    i++;
                    if ((tirMembership & 3) != 0) return false;
                    break;
                default: throw new InvalidDataException("Unexpected native passage predicate.");
            }
        }
        throw new InvalidDataException("Unterminated native passage predicate.");
    }
}
