using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarsOfDestiny.Dialogue;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Recording;
using Meeting = SuikodenRandomizer.AvatarPlugin.ToranDiscoveryAutomaticRecruits;
using Site = SuikodenRandomizer.AvatarPlugin.ToranWorldSites.RecruitSite;

internal static class ToranAutomaticRecruitTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void CheckPlans()
    {
        // Both rolls formerly selected (24,93), in the Dwarves' Village south
        // transfer. The same role, keeper and room must survive the correction.
        var dwarfRecruit = ToranWorldSites.PlanRecruits("field-recruit-317").Single(s => s.Role == 14);
        var dwarfKeeper = ToranWorldSites.PlanKeepers("field-recruit-202").Single(s => s.Id == 5);
        Check(dwarfRecruit is { Village: "vc2", Map: 0, X: 24, Y: 87 } &&
            dwarfKeeper is { Village: "vc2", Map: 0, X: 24, Y: 87 },
            "The Dwarves' Village recruit and keeper must retain their rolls on safe ground.");

        const string seekSeed = "open-world-seven-seals-play-hi-chat";
        var seekProfile = AvatarShuffleProfile.CreateOpenWorld(seekSeed, true);
        var hix = ToranWorldSites.PlanRecruits(seekSeed)
            .Single(site => seekProfile.GetDonor(site.Role) == 63);
        Check(hix is { Village: "vf2", Map: 1, Event: 6, X: 11, Y: 13 },
            $"Hix must use the west clearing in the same Seek Valley room. Actual site: {hix}.");

        var positions = new Dictionary<int, HashSet<(string, int, int, int)>>();
        var kouan = new HashSet<(int, int)>();
        var directions = CombatCatalog.NormalCombatIds.ToDictionary(id => id, _ => new HashSet<byte>());
        var rooms = new HashSet<(string, int)>();
        var lateVillages = new HashSet<string>();
        var native = new[] { "va6", "vb1", "vb2", "vb3", "vb4", "vb8", "vc2", "vd1", "vd2", "vd3", "ve1", "ve4", "vf3", "vg1", "vg2", "vg3" };
        var towns = new[] { "va2", "va3", "va5", "vc4", "vd4" };
        for (int n = 0; n < 512; n++)
        {
            string seed = "field-recruit-" + n;
            var sites = ToranWorldSites.PlanRecruits(seed);
            Check(sites.SequenceEqual(ToranWorldSites.PlanRecruits(seed)) &&
                sites.Select(s => s.Role).Order().SequenceEqual(CombatCatalog.NormalCombatIds.Order()),
                "A seed changed on replay or omitted a fighter.");
            var profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
            Check(sites.Select(s => profile.GetDonor(s.Role)).Order().SequenceEqual(CombatCatalog.NormalCombatIds.Order()),
                "The seed is missing a shuffled combatant.");
            Check(sites.Select(s => (s.Village, s.Map)).Distinct().Count() == sites.Length &&
                sites.Count(s => !s.Late) == 51 &&
                sites.All(s => s.Village is not ("va1" or "vaa" or "vac" or "vad") && s.Event == s.RoomSize &&
                    s.Facing < 4 && s.MessageId > 0 && (!s.Late || !Meeting.IsRelocated(s.Role))),
                "Shared room, existing actor slot, invalid dialogue, capital meeting or late story role.");
            Check(sites.GroupBy(s => ToranWorldSites.Area(s.Village)).All(group => group.Count() <= 3) &&
                native.All(v => sites.Count(s => s.Village == v) <= 1) &&
                towns.All(v => sites.Count(s => s.Village == v) <= 2) &&
                sites.Count(s => s.Village == "vb6" && s.Map is 0 or >= 6) <= 1 &&
                sites.Count(s => s.Village == "ve2" && s.Map <= 1) <= 1,
                "Recruitment exceeded a village or dungeon limit.");
            Check(sites.Any(s => s.Village == "vc1" && !s.Late) && sites.Any(s => s.Village == "vc3" && !s.Late) &&
                sites.Any(s => s.Village == "va7" && !s.Late), "Trails, dungeons or mountains lost their early meetings.");
            foreach (var s in sites)
            {
                Check(s.MessageId == NativeLookup(s).Request, $"Wrong recruitment lookup for {s.Village}/{s.Map}.");
                directions[s.Role].Add(s.Facing);
                if (s.Late) lateVillages.Add(s.Village);
                rooms.Add((s.Village, s.Map));
                if (s is { Village: "vb3", Map: 0 })
                {
                    // The southern fence starts at row 68 but collision only
                    // starts at row 74. Keep the two-cell footprint above it.
                    Check(s.Y + 1 < 68, $"Kouan meeting on the south fence or gate at {s.X}, {s.Y}.");
                    kouan.Add((s.X, s.Y));
                }
                if (!positions.TryGetValue(s.Role, out var visited)) positions.Add(s.Role, visited = new());
                visited.Add((s.Village, s.Map, s.X, s.Y));
            }
        }
        Check(native.All(lateVillages.Contains), "A single-slot village can never receive a seven-seal meeting.");
        Check(kouan.Count >= 3 && rooms.Count >= 250 && directions.Values.All(facing => facing.Count == 4),
            "The seed sweep missed the streets, varied rooms or a cardinal direction.");
        Check(positions.Values.All(visited => visited.Count >= 40 && visited.Select(p => p.Item1).Distinct().Count() >= 8),
            "A role is stuck in a fixed village or tile.");
        foreach (var character in CaptureCatalog.Characters.Where(character => CombatCatalog.IsNormalCombat(character.Id) &&
            character.Id is not (20 or 67) && character.Requirement.Contains("automatically", StringComparison.OrdinalIgnoreCase)))
            Check(ToranDiscoveryAutomaticRecruits.IsRelocated(character.Id), "No field meeting for automatic recruit " + character.Name);
    }

    private static Site Synthetic(ToranCampaign run, int role)
    {
        int index = Array.FindIndex(run.RecruitSites, site => site.Role == role);
        return run.RecruitSites[index] = run.RecruitSites[index] with { Village = "test" + role, Map = 0, Event = 2, RoomSize = 2 };
    }

    private static Event_c Talk(Site site, EVENT_WK actor) =>
        new() { eventNo = site.Event, eventWK = actor, eventComTMP = actor.eventCom };

    // SetEventMsg2 requests the village base + sce_msg[0].ids[0]. The English
    // text table aliases these requests inside GetSystemText, after entry.
    // Supply the actual native arguments independently of the placement table.
    private static (int Request, int Other) NativeLookup(Site site) => site.Village switch
    {
        "va2" => (1003000074, 1002000350),
        "va7" => (1008000001, 1002000350),
        "va8" => (1009000002, 1006000023),
        "vb1" => (1027000047, 1007000045),
        "vd3" => (1079000062, 1031003119),
        "vd7" => (1083000003, 1030000001),
        "ve6" => (1107000001, 1104000001),
        "vg2" => (1153000002, 1007000121),
        "vs2" => (1453000001, 1452000001),
        _ => (site.MessageId, site.MessageId + 1)
    };

    private static void CheckDialogue(Event_c driver, Site site, string? offer = null,
        string answers = "Recruit.\u2220Not now.", string joined = "has joined your group!")
    {
        var lookup = NativeLookup(site);
        var commands = driver.eventComTMP;
        Check(commands.Take(11).SequenceEqual(new byte[] { 11, 128, 18, 0, (byte)site.Role, 28, 0, 0, 0, 2, 12 }) &&
            commands.Skip(20).Take(10).SequenceEqual(new byte[] { 5, 0, 2, 1, 24, 47, 130, 252, 69, (byte)site.Role }),
            "A field meeting lost its native speaker, choice or membership command.");
        int decline = commands.ToArray().AsSpan(28).IndexOf((byte)252) + 28;
        Check(decline == Meeting.AcceptedEnd + 1 && commands[decline + 1] == 253 &&
            commands.Skip(Meeting.GrantOperand + 1).Take(22).SequenceEqual(new byte[]
                { 10, 5, 65, 150, 0, 0, 10, 10, 12, 2, 18, 0, (byte)site.Role, 28, 0, 0, 0, 2, 1, 0, 70, 253 }),
            "Decline must skip the grant, recruitment fanfare and native joining window.");
        foreach (var cursor in new[] { Meeting.Question, Meeting.Answers, Meeting.Joined })
        {
            Check(commands[cursor - 1] == 28, "Dialogue replacement no longer points at a native STORYMSG.");
            driver.eventComTMPindex = cursor - 1;
            short portraitRole = -1;
            ToranRecruitPortrait.Postfix(driver, site.Role, cursor == Meeting.Answers ? 1 : 0, ref portraitRole);
            Check(portraitRole == (cursor == Meeting.Answers ? -1 : site.Role),
                "A marked offer or join lost its portrait, or the recruit took over Tir's response.");
            portraitRole = 150;
            ToranRecruitPortrait.Postfix(driver, site.Role, 0, ref portraitRole);
            Check(portraitRole == 150, "A valid native face lookup was replaced.");
            portraitRole = -1;
            driver.eventNo++;
            ToranRecruitPortrait.Postfix(driver, site.Role, 0, ref portraitRole);
            Check(portraitRole == -1, "Another event received the generated recruit's portrait.");
            driver.eventNo--;
            driver.eventComTMPindex = cursor;
            ToranRecruitPortrait.Postfix(driver, site.Role, 0, ref portraitRole);
            Check(portraitRole == -1, "A portrait override ran past the end of EVENTNAME.");
            ToranRecruitInvitation.Prefix(driver, out var previous);
            string message = "original", other = "unchanged";
            try
            {
                ToranDiscoveryFountainText.Postfix("message", lookup.Request, ref message);
                ToranDiscoveryFountainText.Postfix("message", lookup.Other, ref other);
                Check(other == "unchanged" && cursor switch
                {
                    Meeting.Answers => message == answers,
                    Meeting.Joined => message == joined,
                    _ => offer == null ? message != "original" && !string.IsNullOrWhiteSpace(message) : message == offer
                }, $"Recruitment lookup failed at {site.Village}/{site.Map}, cursor {cursor}, requested {lookup.Request}, expected by plugin {site.MessageId}.");
            }
            finally { ToranRecruitInvitation.Finalizer(previous); }
            ToranDiscoveryFountainText.Postfix("message", lookup.Request, ref other);
            Check(other == "unchanged", "A field invitation leaked into another conversation.");
            driver.eventComTMPindex += 3;
            driver.backLogMessageId = (uint)lookup.Request;
            Check(!ToranDiscoveryDialogueHistory.Prefix(driver), "A borrowed recruit line entered story history.");
            driver.eventNo++;
            Check(ToranDiscoveryDialogueHistory.Prefix(driver), "Another event lost its original history.");
            driver.eventNo--;
            driver.backLogMessageId = (uint)lookup.Other;
            Check(ToranDiscoveryDialogueHistory.Prefix(driver), "A different message ID was removed from history.");
        }
        Check(!ToranOpenParty.Recruited.Contains(site.Role), "Seeing the invitation recruited a fighter.");
    }

    private static void CheckEditedDialogue(Event_c driver, Site site, int displayedId)
    {
        var directory = Directory.CreateTempSubdirectory("field-dialogue-");
        string path = Path.Combine(directory.FullName, OpenWorldDialogue.FileName);
        string loader = Path.Combine(directory.FullName, "BepInEx");
        try
        {
            OpenWorldDialogue.Save(path, new Dictionary<string, string>
            {
                [$"recruit.{displayedId}"] = "Where's Black?\nI need a lift.",
                [$"joined.{displayedId}"] = "wants a window seat!",
                ["choice.recruit"] = "Hop on!",
                ["choice.decline"] = "Next flight."
            });
            ToranDialogueText.LoadProfile(loader, _ => { });
            CheckDialogue(driver, site, "Where's Black?\u2220I need a lift.", "Hop on!\u2220Next flight.", "wants a window seat!");
            string key = $"recruit.{displayedId}";
            string story = string.Join("\n\n", Enumerable.Range(1, 260).Select(i =>
                $"Stop {i}. They said to travel light, so I packed my dragon."));
            OpenWorldDialogue.Save(path, new Dictionary<string, string> { [key] = story });
            ToranDialogueText.LoadProfile(loader, _ => { });
            CheckLongInvitation(site, key, story);
        }
        finally
        {
            File.Delete(path);
            ToranDialogueText.LoadProfile(loader, _ => { });
            directory.Delete();
        }
    }

    private static void CheckLongInvitation(Site site, string key, string story)
    {
        var stock = new EVENT_VL { eventDat = Enumerable.Range(0, site.RoomSize).Select(_ => new EVENT_WK()).ToList() };
        var room = ToranPassageTests.Visit(site.Village, site.Map, stock);
        var driver = Talk(site, room.eventDat[site.Event]);
        var code = driver.eventComTMP;
        int offset = Meeting.Offset(driver);
        Check(offset > 255 && code.Skip(offset).SequenceEqual(Meeting.Invitation(site.Role)),
            "Long invitations changed the original choice or join sequence.");

        string Message(int cursor)
        {
            driver.eventComTMPindex = cursor;
            ToranRecruitInvitation.Prefix(driver, out var before);
            string line = "original";
            try { ToranDiscoveryFountainText.Postfix("message", NativeLookup(site).Request, ref line); }
            finally { ToranRecruitInvitation.Finalizer(before); }
            driver.backLogMessageId = (uint)NativeLookup(site).Request;
            Check(!ToranDiscoveryDialogueHistory.Prefix(driver), "A continuation entered story history.");
            return line;
        }

        var received = new List<string>();
        for (int start = 0; start <= offset; start += Meeting.SectionStride)
        {
            Check(code.Skip(start).Take(11).SequenceEqual(Meeting.Invitation(site.Role).Take(11)) &&
                (start == offset || code[start + 11] == 70), "A continuation lost its speaker or window wait.");
            string part = Message(start + Meeting.Question);
            Check(part.Length is > 0 and <= 400 && part != "original" && !ToranOpenParty.Recruited.Contains(site.Role),
                "A continuation exceeded the native message buffer, fell through or recruited early.");
            received.Add(part);
        }
        Check(string.Join("\u2228", received) == OpenWorldDialogue.NativeMessage(key, story) &&
            Message(offset + Meeting.Answers) == "Recruit.\u2220Not now.", "A page was lost or the choices moved.");
        int end = Meeting.EndCursor(driver);
        Check(code[end + 1] == 252 && code[end + 2] == 253 && !ToranOpenParty.Recruited.Contains(site.Role),
            "A decline could fall into the grant.");
        driver = Talk(site, room.eventDat[site.Event]);
        Check(Message(Meeting.Question) == received[0], "Returning after decline did not start on the first page.");
        driver.eventComTMPindex = offset + Meeting.GrantOperand;
        Check(ToranDiscoveryRecruit.Prefix(driver, out var failed) && failed?.Meeting == driver, "Shifted grant lost its identity.");
        ToranDiscoveryRecruit.Postfix(failed);
        Check(driver.eventComTMPindex == end, "A failed grant could play the join sound.");
        driver.eventComTMPindex = offset + Meeting.GrantOperand;
        Check(ToranDiscoveryRecruit.Prefix(driver, out var accepted), "Could not retry the offer.");
        var flags = OldSrcBase.game_work.member_flag;
        flags[site.Role] = 9;
        driver.eventComTMPindex++;
        ToranDiscoveryRecruit.Postfix(accepted);
        Check(driver.eventComTMPindex == offset + Meeting.GrantOperand + 1 &&
            Message(offset + Meeting.Joined) == "has joined your group!" && code.Count(b => b == 150) == 1,
            "Join confirmation or fanfare changed after multiple pages.");
        driver.eventComTMPindex = 0;
        ToranRecruitRepeat.Prefix(driver);
        Check(driver.eventComTMPindex == end, "A second conversation repeated the grant.");
        ToranOpenParty.Recruited.Remove(site.Role);
        flags[site.Role] = 0;
        Console.WriteLine($"Replayed {received.Count} native recruitment windows with decline, retry and a single successful join.");
    }

    private static void CheckTigerwolf()
    {
        const string seed = "stars-of-destiny-108";
        var run = ToranCampaign.Current = new ToranCampaign(seed) { OpenWorld = true };
        run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
        var site = run.RecruitSites.Single(s => s.Role == 35);
        Check(site is { Village: "va8", Map: 0, Event: 6, X: 28, Y: 4 } && run.Runtime.MapDisplayId(35) == 21,
            "The Tigerwolf replay no longer places Humphrey in Viktor's slot.");
        var stock = new EVENT_VL { eventDat = [new(), new(), new(), new(), new(), new()] };
        var room = ToranPassageTests.Visit(site.Village, site.Map, stock);
        var driver = Talk(site, room.eventDat[site.Event]);
        CheckDialogue(driver, site, "...\u2220Room for one more?");
        CheckEditedDialogue(driver, site, 21);
        Console.WriteLine("Mt. Tigerwolf used Humphrey's default and edited dialogue, choices and join message in Viktor's slot.");
    }

    internal static void Run()
    {
        CheckPlans();
        var previousGame = OldSrcBase.game_work;
        var previousCampaign = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c;
        var previousParty = village.fm_party_data;
        try
        {
            var game = OldSrcBase.game_work = new GAME_WORK();
            village.fm_party_data = game.party_data;
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Lost.Clear();
            CheckTigerwolf();
            var run = ToranCampaign.Current = new ToranCampaign { OpenWorld = true };
            game.party_data.area_no = 2;
            bool canEnter = false;
            Check(!ToranDiscoveryCastleEntrancePatch.Prefix(2, ref canEnter) && canEnter,
                "An existing story flag could redirect the Elf Village to its burnt variant.");
            run.OpenWorld = false;
            canEnter = false;
            Check(ToranDiscoveryCastleEntrancePatch.Prefix(2, ref canEnter) && !canEnter,
                "The regular game's Elf Village entrance was changed.");
            run.OpenWorld = true;
            var site = Synthetic(run, 19);
            var stock = new EVENT_VL { eventDat = [new(), new()] };
            var placed = ToranPassageTests.Visit(site.Village, site.Map, stock);
            Check(placed.mapEventMax == 3 && placed.eventDat.Count == 3 && stock.eventDat.Count == 2,
                "Placement changed the original room or failed to increment the working count.");
            Meeting.Place(run, site.Village, site.Map, placed, stock);
            Check(placed.mapEventMax == 3 && placed.eventDat.Count == 3, "A second preparation duplicated an actor.");
            var actor = placed.eventDat[site.Event];
            Check(actor.image == 19 && actor.eventPut.SequenceEqual(new byte[] { 6, 255, site.Facing, 6 }) && actor.eventForm[0] == 5 &&
                game.member_flag[19] == 0, "Futch's meeting changed membership before interaction.");
            var driver = Talk(site, actor);
            CheckEditedDialogue(driver, site, 19);
            CheckDialogue(driver, site);
            driver.eventComTMPindex = Meeting.GrantOperand;
            Check(ToranDiscoveryRecruit.Prefix(driver, out var grant) && grant?.Meeting == driver,
                "The field meeting did not invoke the native membership command.");
            ToranDiscoveryRecruit.Postfix(grant);
            Check(!ToranOpenParty.Recruited.Contains(19) && driver.eventComTMPindex == Meeting.AcceptedEnd,
                "An unsuccessful grant played the recruitment confirmation.");
            driver.eventComTMPindex = Meeting.GrantOperand;
            Check(ToranDiscoveryRecruit.Prefix(driver, out grant), "A failed grant could not be retried.");
            driver.eventComTMPindex++;
            game.member_flag[19] = 9;
            ToranDiscoveryRecruit.Postfix(grant);
            Check(ToranOpenParty.Recruited.Contains(19) && run.Dialogue.Count == 0 && driver.eventComTMPindex == Meeting.GrantOperand + 1,
                "A successful grant skipped its confirmation or queued a duplicate message.");
            driver.eventComTMPindex = 0;
            ToranRecruitRepeat.Prefix(driver);
            Check(driver.eventComTMPindex == Meeting.AcceptedEnd && driver.eventComTMP[Meeting.AcceptedEnd] == 253, "Repeat offer before leaving the room.");
            driver.eventComTMPindex = Meeting.GrantOperand;
            Check(!ToranDiscoveryRecruit.Prefix(driver, out _) && driver.eventComTMPindex == Meeting.AcceptedEnd,
                "A repeated meeting could grant the same fighter twice.");
            Check(ToranPassageTests.Visit(site.Village, site.Map, stock).eventDat.Count == site.RoomSize,
                "A recruited fighter remained available as a fresh meeting.");

            var story = new Event_c { eventComTMP = new([0x45, 36, 0xfd]), eventComTMPindex = 1 };
            Check(!ToranDiscoveryRecruit.Prefix(story, out _) && story.eventComTMPindex == 2 && game.member_flag[36] == 0,
                "A native story scene could automatically recruit Valeria.");
            var toggle = new Event_c { eventComTMP = new([0x45, 0xff, 36, 0xfd]), eventComTMPindex = 1 };
            Check(!ToranDiscoveryRecruit.Prefix(toggle, out _) && toggle.eventComTMPindex == 3,
                "A native story lifecycle toggle could change a field recruit's membership.");
            run.OpenWorld = false;
            story.eventComTMPindex = 1;
            Check(ToranDiscoveryRecruit.Prefix(story, out _) && story.eventComTMPindex == 1,
                "Story-mode membership was changed.");
            run.OpenWorld = true;
            ToranOpenParty.Lost.Add(19);
            Check(ToranPassageTests.Visit(site.Village, site.Map, stock).eventDat.Count == site.RoomSize,
                "A permanently lost fighter returned at their field meeting.");

            game.member_flag[36] = 9;
            ToranOpenParty.Recruited.Add(36);
            var elf = Synthetic(run, 36);
            Check(ToranPassageTests.Visit(elf.Village, elf.Map, stock).eventDat.Count == elf.RoomSize &&
                ToranOpenParty.Recruited.Contains(36), "An existing native recruit was duplicated or lost from the roster.");
            ToranOpenParty.Recruited.Remove(36);
            Check(ToranPassageTests.Visit(elf.Village, elf.Map, stock).eventDat[elf.Event].eventPut[0] == 6 &&
                !ToranOpenParty.Recruited.Contains(36), "A native flag silently recruited a fighter before their meeting.");

            var alternate = run.RecruitSites.First(s => s.Late);
            Check(!ToranDiscoveryAutomaticRecruits.Available(run, alternate), "Bypassed a local quest before seven seals.");
            var complete = new ToranCampaign(sealProgress: 127) { OpenWorld = true };
            Check(ToranDiscoveryAutomaticRecruits.Available(complete, alternate), "A missed quest has no alternate invitation.");
            ToranOpenParty.Lost.Add(alternate.Role);
            Check(!ToranDiscoveryAutomaticRecruits.Available(complete, alternate), "A fallen fighter returned at seven seals.");
        }
        finally
        {
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Lost.Clear();
            village.fm_party_data = previousParty;
            OldSrcBase.game_work = previousGame;
            ToranCampaign.Current = previousCampaign;
        }
    }

    private static void CheckSmithMeetings(Dictionary<(string, int), EVENT_VL> rooms)
    {
        ToranCampaign Start(string seed, int mask)
        {
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Lost.Clear();
            var game = OldSrcBase.game_work = new GAME_WORK();
            OldSrcBase.global_work.village_c.fm_party_data = game.party_data;
            var run = ToranCampaign.Current = new ToranCampaign(seed, mask, SealTravel.Free, true, true) { OpenWorld = true, AwaitingStart = false };
            var profile = run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
            ToranDiscoveryWorld.SetStartingParty(run, game, profile.GetOpenWorldStartingRoles());
            return run;
        }

        foreach (int mask in new[] { 0, 4, 63, 127 })
        {
            var run = Start("200794a39a", mask);
            var site = run.RecruitSites.Single(s => s.Role == 71);
            var garan = ToranPassageTests.Visit("vb4", 0, rooms[("vb4", 0)]);
            Check(run.Runtime.Profile!.GetDonor(71) == 70 && site.Late && run.Runtime.Error is null &&
                garan.eventDat.Any(a => a.image == 71 && a.x == 4 && a.y == 36) == (mask == 127),
                $"Maas's Garan invitation disagrees with the spoiler at mask {mask}.");
        }
        foreach (var (seed, town, map, x, y, smith) in new[] { ("644804", "ve1", 4, 33, 11, 39), ("79435", "vb4", 0, 19, 34, 12) })
        {
            var run = Start(seed, 0);
            var profile = run.Runtime.Profile!;
            var game = OldSrcBase.game_work;
            var site = run.RecruitSites.Single(s => profile.GetDonor(s.Role) == 69);
            var visit = ToranPassageTests.Visit(town, map, rooms[(town, map)]);
            var actor = visit.eventDat[site.Event];
            Check(!site.Late && actor.x == x && actor.y == y && actor.image == site.Role && profile.GetDonor(72) == smith &&
                game.party_data.chara_code.Skip(1).Take(2).Select(r => profile.GetDonor(r)).Order().SequenceEqual(new[] { 5, 70 }),
                $"The early three-smith route changed for {seed}.");
            var driver = Talk(site, actor);
            driver.eventComTMPindex = Meeting.GrantOperand;
            Check(ToranDiscoveryRecruit.Prefix(driver, out var grant) && grant?.Meeting == driver, "Missing Meese grant.");
            game.member_flag[site.Role] = 9;
            ToranDiscoveryRecruit.Postfix(grant);
            var shop = ToranPassageTests.Visit("ve1", 4, rooms[("ve1", 4)]).eventDat;
            var gate = shop[0].eventForm;
            Check(new[] { 4, 6, 8 }.Select(i => profile.GetDonor(gate[i])).SequenceEqual(new[] { 70, 69, 5 }) &&
                new[] { 4, 6, 8 }.All(i => game.member_flag[gate[i]] == 9) &&
                shop[2].eventCom.SequenceEqual(rooms[("ve1", 4)].eventDat[2].eventCom),
                $"The original smith is not available with the recruited trio on {seed}.");
            // Simulate the native recruitment result, then return through the normal room loader.
            game.member_flag[72] = 9;
            shop = ToranPassageTests.Visit("ve1", 4, rooms[("ve1", 4)]).eventDat;
            Check(run.Runtime.Error is null && shop[2].x == 30 && shop[2].y == 28 &&
                shop[2].eventCom is [11, 1, 4, 0, 4, 2, 12, 67, 3, 3, 253, 253], $"Missing replacement smith on {seed}.");
        }
        Console.WriteLine("Recruitment checks passed for Garan timing and both early smith routes in the original rooms.");
    }

    internal static void CheckOriginalRooms(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previousGame = OldSrcBase.game_work;
        var previousCampaign = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c;
        var previousParty = village.fm_party_data;
        try
        {
            CheckSmithMeetings(rooms);
            var game = OldSrcBase.game_work = new GAME_WORK();
            village.fm_party_data = game.party_data;
            var run = ToranCampaign.Current = new ToranCampaign(sealProgress: 127) { OpenWorld = true };
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Lost.Clear();
            ToranIslandTests.CheckRoutes(run, rooms);
            for (int seed = 0; seed < 8; seed++)
            {
                run = ToranCampaign.Current = new ToranCampaign("replay-" + seed, 127)
                {
                    OpenWorld = true,
                    Options = new(matchRecruitLevelsToTir: seed % 2 == 0)
                };
                ToranOpenParty.Recruited.Clear();
                ToranOpenParty.Growth.Clear();
                foreach (var site in run.RecruitSites)
                {
                    Check(rooms.TryGetValue((site.Village, site.Map), out var stock) && stock.eventDat.Count == site.RoomSize &&
                        site.Event == site.RoomSize, "The original game room changed for role " + site.Role);
                    var placed = ToranPassageTests.Visit(site.Village, site.Map, stock!);
                    Check(placed.mapEventMax == site.RoomSize + 1 && placed.eventDat.Count == placed.mapEventMax &&
                        stock!.eventDat.Count == site.RoomSize, "New event was not confined to the working copy.");
                    var actor = placed.eventDat[site.Event];
                    Check(run.Runtime.Error is null && actor.image == site.Role && actor.eventPut.SequenceEqual(new byte[] { 6, 255, site.Facing, 6 }) && actor.eventForm[0] == 5 &&
                        actor.x == site.X && actor.y == site.Y &&
                        actor.eventCom.SequenceEqual(ToranDiscoveryAutomaticRecruits.Invitation(site.Role)),
                        $"The original game room {site.Village}/{site.Map} did not place role {site.Role}.");
                    var driver = Talk(site, actor);
                    CheckDialogue(driver, site);
                    driver.eventComTMPindex = Meeting.GrantOperand;
                    Check(ToranDiscoveryRecruit.Prefix(driver, out var grant) && grant?.Meeting == driver,
                        "Unrecognized grant at " + site);
                    game.member_flag[site.Role] = 9;
                    ToranDiscoveryRecruit.Postfix(grant);
                }
                Check(ToranOpenParty.Recruited.SetEquals(CombatCatalog.NormalCombatIds), "A fighter is unobtainable.");
                Check(seed % 2 == 0 ? ToranOpenParty.Growth.SequenceEqual(run.RecruitSites.Select(site => site.Role))
                    : ToranOpenParty.Growth.Count == 0, "A field invitation ignored the recruit level setting.");
            }
            Console.WriteLine("All 75 fighters accepted a field invitation across eight replays with level matching on and off.");
            var fort = ToranPassageTests.Visit("vf3", 2, rooms[("vf3", 2)]);
            var cell = ToranPassageTests.Visit("vc4", 0, rooms[("vc4", 0)]);
            var villageStreet = ToranPassageTests.Visit("vc4", 1, rooms[("vc4", 1)]);
            var prison = ToranPassageTests.Visit("vc4", 11, rooms[("vc4", 11)]);
            Check(new[] { 1, 2, 3, 4, 5, 6, 12, 13, 14 }.All(i => fort.eventDat[i].eventForm[0] == 7 && fort.eventDat[i].eventForm[2] == 0) &&
                cell.eventDat[5].eventForm[0] == 7 &&
                Enumerable.Range(9, 4).All(i => villageStreet.eventDat[i].eventForm[0] == 7 && villageStreet.eventDat[i].eventForm[2] == 0) &&
                prison.eventDat.Skip(1).Take(6).All(actor => actor.eventForm[0] == 7 && actor.eventForm[2] == 0),
                "Joshua's scene or the Elf Village prison scene can still start.");
        }
        finally
        {
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Lost.Clear();
            village.fm_party_data = previousParty;
            OldSrcBase.game_work = previousGame;
            ToranCampaign.Current = previousCampaign;
        }
    }
}
