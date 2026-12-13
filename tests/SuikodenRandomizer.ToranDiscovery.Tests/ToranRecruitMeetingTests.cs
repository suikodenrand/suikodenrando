using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Scenes;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ToranOpenParty
    {
        internal static readonly HashSet<int> Recruited = new();
        internal static readonly HashSet<int> Lost = new();
        internal static int[] Active = [];
        internal static bool Enabled(ToranCampaign run) => run.OpenWorld;
        internal static int[] ActiveRoles() => Active;
        internal static bool IsLost(int role) => Lost.Contains(role);
        internal static bool IsRecruited(ToranCampaign run, int role) => Recruited.Contains(role);
        internal static bool Register(ToranCampaign run, int role) => !Lost.Contains(role) && Recruited.Add(role);
        internal static readonly List<int> Growth = new();
        internal static void MatchRecruitLevel(ToranCampaign run, int role) => Growth.Add(role);
        internal static void NoteRecruitRoom(ToranCampaign run, int role) { }
        internal static string Name(ToranCampaign run, int role) => role.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

internal static class ToranRecruitMeetingTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        var village = OldSrcBase.global_work.village_c;
        var party = OldSrcBase.game_work.party_data;
        village.fm_party_data = party;
        party.field_village_flag = 0;
        var stock = new EVENT_VL { eventDat = Enumerable.Range(0, 15).Select(_ => new EVENT_WK()).ToList() };
        var villager = stock.eventDat[14];
        villager.flag1 = 3; villager.x = 16; villager.y = 27; villager.image = 125;
        villager.eventPut = new([6, 255, 0, 6]); villager.eventForm = new([5, 6]); villager.eventCom = new([11, 1, 2, 253]);
        var unchanged = ToranPassageTests.Visit("va3", 0, stock).eventDat[14];
        Check(unchanged.image == villager.image && unchanged.eventCom == villager.eventCom &&
            unchanged.eventPut == villager.eventPut && unchanged.eventForm == villager.eventForm, "A stock villager became a recruit.");

        var native = AvatarShuffleProfile.Create("original-meetings");
        var world = AvatarShuffleProfile.CreateOpenWorld("original-meetings", true);
        Check(native.RoleIds.All(id => native.GetDonor(id) == world.GetDonor(id)), "Open World gave original events a different shuffle.");
        foreach (var scene in RecruitmentSceneRegistry.Entries)
        {
            var room = new EVENT_VL { eventDat = Enumerable.Range(0, scene.EventIndex + 1).Select(_ => new EVENT_WK()).ToList() };
            var actor = room.eventDat[scene.EventIndex] = new()
            {
                x = (ushort)scene.X,
                y = (ushort)scene.Y,
                image = (ushort)scene.Image,
                flag1 = (ushort)scene.Flags,
                eventPut = new(scene.Placement.ToArray()),
                eventCom = new(scene.Commands.ToArray()),
                eventForm = new(scene.Conditions.ToArray())
            };
            var copy = new EVENT_VL(); copy.CopyFrom(room);
            ToranDiscoveryRecruit.OpenCastleRequirements(scene.AssetName, scene.EventTableIndex, copy, room);
            var result = copy.eventDat[scene.EventIndex];
            Check(result.eventCom == actor.eventCom && result.x == actor.x && result.y == actor.y && result.image == actor.image,
                "Changed original recruitment at " + scene.Key);
            if (scene.Key == "vf4:1:0")
            {
                Check(result.eventForm[2] == 0, "Mace's success event retained castle level four.");
                foreach (var profile in new[] { world, AvatarShuffleProfile.CreateOpenWorld("another-smith-seed", true),
                    AvatarShuffleProfile.CreateOpenWorld("original-meetings", false) })
                {
                    run.Runtime.Profile = profile;
                    var shuffledRoom = new EVENT_VL(); shuffledRoom.CopyFrom(room);
                    ToranDiscoveryRecruit.OpenCastleRequirements(scene.AssetName, scene.EventTableIndex, shuffledRoom, room);
                    var prepared = shuffledRoom.eventDat[scene.EventIndex];
                    int[] required = [70, 69, 72, 5];
                    int[] roles = [prepared.eventForm[4], prepared.eventForm[6], prepared.eventForm[8], prepared.eventForm[10]];
                    Check(prepared.eventForm[2] == 0 && roles.Select(profile.GetDonor).SequenceEqual(required),
                        "Mace's native operands do not identify the displayed smiths.");
                    bool Eligible(IEnumerable<int> active) => roles.All(active.Contains);
                    Check(Eligible(roles), "All active smiths were rejected.");
                    foreach (int missing in roles)
                        Check(!Eligible(roles.Where(role => role != missing)), "A missing or reserve-only smith qualified.");
                    if (!roles.ToHashSet().SetEquals(required)) Check(!Eligible(required), "Wrong canonical roles qualified.");
                    Check(prepared.eventCom == actor.eventCom && prepared.eventPut == actor.eventPut && actor.eventForm[2] == 4,
                        "Preparing the success condition modified its grant, placement or original event.");
                }
                run.Runtime.Profile = null;
            }
            if (scene.Key == "vb4:0:10") Check(actor.eventForm[2] == 1 && result.eventForm[2] == 0 &&
                result.eventForm.Skip(3).SequenceEqual(actor.eventForm.Skip(3)), "The original Kai event lost its talk or retained the HQ requirement.");
        }

        var kai = RecruitmentSceneRegistry.ByKey("vb4:0:10")!;
        int cursor = kai.MembershipSites.First(s => s.Opcode == 0x45).Offset + 1;
        party.area_no = 1; party.vil_no = 3; party.map_no = 0;
        var driver = new Event_c
        {
            eventNo = kai.EventIndex,
            eventWK = new() { x = (ushort)kai.X, y = (ushort)kai.Y },
            eventComTMP = new(kai.Commands.ToArray()),
            eventComTMPindex = cursor
        };
        var flags = OldSrcBase.game_work.member_flag;
        ToranOpenParty.Growth.Clear();
        flags[kai.SourceId] = 0;
        ToranDiscoveryRecruit.Prefix(driver, out var grant);
        ToranDiscoveryRecruit.Postfix(grant);
        Check(run.Mask == 0 && !ToranOpenParty.Recruited.Contains(kai.SourceId) && ToranOpenParty.Growth.Count == 0, "A failed original grant enlisted a fighter.");
        flags[kai.SourceId] = 9;
        ToranDiscoveryRecruit.Postfix(grant);
        ToranDiscoveryRecruit.Postfix(grant);
        Check(run.Mask == 1 && ToranOpenParty.Recruited.SetEquals([kai.SourceId]), "Original grant did not register exactly one fighter.");

        Check(ToranOpenParty.Growth.SequenceEqual([kai.SourceId]), "Repeated membership changed a recruit's level twice.");
        run.Mask = 0;
        ToranOpenParty.Lost.Add(kai.SourceId);
        ToranDiscoveryRecruit.Register(run, kai.SourceId);
        Check(ToranOpenParty.Growth.Count == 1, "A fallen fighter gained levels.");
        run.Options = new(matchRecruitLevelsToTir: false);
        ToranDiscoveryRecruit.Register(run, 2);
        Check(ToranOpenParty.Recruited.Contains(2) && ToranOpenParty.Growth.Count == 1, "Level-one mode applied catch-up growth.");
        run.Options = new();
        village.player.map_x = (byte)(kai.X + 1); village.player.map_y = (byte)kai.Y;
        party.vil_no = 1;
        ToranDiscoveryRecruit.CheckVisitedSpot();
        Check(run.Mask == 0, "An absent starter gave a location reward in another town.");
        party.vil_no = 3;
        ToranDiscoveryRecruit.CheckVisitedSpot();
        Check(run.Mask == 1 && ToranOpenParty.Lost.Contains(kai.SourceId), "A fallen starter blocked their original location reward.");
        VerifyStoryPartyIsolation(run);
        ToranOpenParty.Recruited.Clear(); ToranOpenParty.Lost.Clear();
        Console.WriteLine("Original recruit events, shuffle, starters, castle prerequisites, native grants and permanent losses passed.");
    }

    internal static void CheckOriginalRooms(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        int actors = 0, nativeScenes = 0, openRequirements = 0;
        try
        {
            foreach (var (location, stock) in rooms)
            {
                var room = ToranPassageTests.Visit(location.Item1, location.Item2, stock);
                Check(run.Runtime.Error == null, location + " " + run.Runtime.Error);
                for (int i = 0; i < stock.eventDat.Count; i++)
                {
                    var before = stock.eventDat[i];
                    var after = room.eventDat[i];
                    if ((before.flag1 & 1) != 0 && before.eventPut.Count > 0) actors++;
                    if (location == ("vf2", 0) && i == 1)
                    {
                        // The dragon's unplaced continuation becomes the south exit.
                        Check(ToranDiscoveryRoomStartup.IsSeekValley(stock) && before.eventPut.Count == 0 &&
                            after is { flag1: 0, image: 0, x: 0, y: 0, eventPut.Count: 0 } &&
                            after.eventForm.SequenceEqual(new byte[] { 11, 13, 28, 12, 22, 23, 4, 2, 6 }) &&
                            after.eventCom is [3, 254, var fieldX, var fieldY, 253] && (fieldX - 5, fieldY - 1) == (9, 63),
                            "Seek Valley must return to the trail beside the airship landing.");
                        continue;
                    }
                    // The village return portal, relocated chests and Fu Su Lu have dedicated assertions.
                    if ((location == ("vi1", 0) && i == 0) ||
                        (location == ("vb6", 12) && i == 3) ||
                        (location == ("vi1", 0) && i == 21) || (location == ("vi1", 2) && i == 1)) continue;
                    Check(before.image == after.image && before.x == after.x && before.y == after.y &&
                        before.flag1 == after.flag1, "Replaced an original actor at " + location + "/" + i);
                }
                int added = run.RecruitSites.Count(s => ToranDiscoveryAutomaticRecruits.Available(run, s) &&
                    s.Village == location.Item1 && s.Map == location.Item2);
                added += run.KeeperSites.Count(s => s.Village == location.Item1 && s.Map == location.Item2);
                Check(room.mapEventMax == room.eventDat.Count && room.eventDat.Count == stock.eventDat.Count + added,
                    "Incorrect event count after placing a new actor at " + location);
                foreach (var def in RecruitmentSceneRegistry.Entries.Where(d => d.AssetName == location.Item1 && d.EventTableIndex == location.Item2))
                {
                    var actor = room.eventDat[def.EventIndex];
                    if (def.Key != "vb6:12:3") // Fu Su Lu's new departure is checked by ToranSettlementTests.
                        Check(actor.eventCom.SequenceEqual(def.Commands), "An original recruitment script changed at " + def.Key);
                    if (!actor.eventForm.SequenceEqual(def.Conditions) || !actor.eventPut.SequenceEqual(def.Placement))
                        openRequirements++;
                    nativeScenes++;
                }
            }
            if (rooms.ContainsKey(("vb4", 0)) && rooms.ContainsKey(("vd3", 3)))
                Check(nativeScenes == RecruitmentSceneRegistry.Entries.Count && openRequirements > 0,
                    "The complete stock event corpus did not exercise the verified native recruits.");
            Console.WriteLine($"Replayed Open World in {rooms.Count} original rooms: {actors} placed actors, {nativeScenes} registered recruit scripts, {openRequirements} adjusted scene conditions.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    private static void VerifyStoryPartyIsolation(ToranCampaign run)
    {
        var village = OldSrcBase.global_work.village_c;
        village.mapVillage.party_member_id = [91, 62, 47];
        OldSrcBase.game_work.party_data.player_kazu = 3;
        foreach (var (bytes, passes) in new (byte[], bool)[]
        {
            ([0x1f, 2], true), ([0x1f, 0xff, 15], false), ([0x1f, 0], false), // Krin is relocated; Kai is lost.
            ([0x20, 1], false), ([0x20, 0xfc, 108], false), ([0x20, 0xfe, 75], false),
            ([0x3c, 2], false), ([0x45, 0], true), ([0x45, 0xff, 75], true), ([0x45, 24], true)
        })
        {
            var e = new Event_c { eventComTMP = new([.. bytes, 0x33, 0xfd]), eventComTMPindex = 1 };
            Check(ToranDiscoveryStoryParty.Prefix(e, (EVENT_COMMAND)bytes[0], out _) == passes &&
                e.eventComTMPindex == (passes ? 1 : bytes.Length), "Unexpected native story command dispatch.");
            run.OpenWorld = false;
            e.eventComTMPindex = 1;
            Check(ToranDiscoveryStoryParty.Prefix(e, (EVENT_COMMAND)bytes[0], out _) && e.eventComTMPindex == 1,
                "The regular story game's party command changed.");
            run.OpenWorld = true;
        }
        OldSrcBase.game_work.party_data.player_kazu = 6;
        var full = new Event_c { eventComTMP = new([0x1f, 1, 0xfd]), eventComTMPindex = 1 };
        Check(!ToranDiscoveryStoryParty.Prefix(full, EVENT_COMMAND.PADD, out var reserve) && full.eventComTMPindex == 2,
            "A full-party native grant overwrote a resident.");
        ToranOpenParty.Growth.Clear();
        ToranDiscoveryStoryParty.Postfix(reserve);
        ToranDiscoveryStoryParty.Postfix(reserve);
        Check(ToranOpenParty.Growth.SequenceEqual([62]), "A reserve must match Tir once at recruitment.");
        Check(ToranOpenParty.Recruited.Contains(62) && OldSrcBase.game_work.party_data.player_kazu == 6,
            "A full-party native grant lost the reserve fighter.");
        var original = run.Options;
        foreach (bool levelOne in new[] { true, false })
        {
            run.Options = new(levelOneStart: levelOne);
            foreach (var (script, skip) in new (byte[], bool)[]
            {
                ([0x4b, 0, 35, 6, 0x33, 0xfd], true),  // Gregminster's six forced levels for Viktor.
                ([0x4b, 1, 8, 2, 0x33, 0xfd], true),   // Relative to Tir.
                ([0x4b, 2, 62, 2, 0x33, 0xfd], true),
                ([0x4b, 3, 255, 0x33, 0xfd], false),  // Original party XP.
                ([0x4b, 4, 255, 0x33, 0xfd], false),
                ([0x4b, 0, 108, 3, 0xfd], false),      // Ted is a story guest.
                ([0x4b, 0, 35], false),                // Incomplete command.
            })
            {
                var e = new Event_c { eventComTMP = new(script), eventComTMPindex = 1 };
                bool replaced = !ToranDiscoveryStoryParty.Prefix(e, EVENT_COMMAND.EVENTLV, out _);
                Check(replaced == (levelOne && skip) && e.eventComTMPindex == (replaced ? 4 : 1),
                    "The level-one story override changed normal XP, story guests or the next instruction.");
            }
        }
        run.Options = original;
    }
}
