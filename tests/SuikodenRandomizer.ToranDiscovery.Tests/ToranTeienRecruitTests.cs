using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;

internal static class ToranTeienRecruitTests
{
    private const int Gen = 20, Kamandol = 67;
    private const string Seed = "open-world-randomizer-1337";

    private static void Check(bool passed, string description)
    {
        if (!passed) throw new InvalidDataException("Teien: " + description);
    }

    internal static void Replay(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previousRun = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c;
        var previousParty = OldSrcBase.game_work.party_data;
        var previousVillageParty = village.fm_party_data;
        var previousRoles = village.mapVillage.party_member_id;
        var previousActive = ToranOpenParty.Active;
        var previousMembership = new[] { Gen, Kamandol }.Select(role => (Role: role, Bits: OldSrcBase.game_work.member_flag[role],
            Recruited: ToranOpenParty.Recruited.Contains(role), Lost: ToranOpenParty.Lost.Contains(role))).ToArray();
        var originalQuestFlags = OldSrcBase.game_work.tmpEventFlagS[192];
        var stock = rooms[("vd2", 2)].eventDat[0];
        var profile = AvatarShuffleProfile.CreateOpenWorld(Seed, true);
        Check(profile.GetDonor(Gen) == 25 && profile.GetDonor(Kamandol) == 39, "the reported seed lost Kwanda or Juppo.");
        Check((stock.image, stock.x, stock.y, stock.flag1) == (Kamandol, 23, 18, 3), "wrong original workshop resident.");
        Check(stock.eventCom.Skip(12).Take(11).SequenceEqual(new byte[] { 59, 5, 8, 35, 17, 2, 20, 54, 51, 11, 0 }),
            "the original JUNBAN, its five role operands or first MWINOP at 21 changed.");
        int[] firstAfterOrder = [35, 17, 2, 20, 54, 54];
        for (int size = 1; size <= 6; size++)
            Check(stock.eventCom[14 + Math.Min(size, (int)stock.eventCom[13])] == firstAfterOrder[size - 1],
                $"the native party-capped JUNBAN cursor did not reproduce the stock path for {size} fighters.");

        try
        {
            ToranCampaign.Current = null;
            for (int map = 0; map <= 2; map++)
            {
                var source = rooms[("vd2", map)];
                var story = ToranPassageTests.Visit("vd2", map, source);
                Check(story.eventDat.Zip(source.eventDat).All(pair =>
                    pair.First.eventCom == pair.Second.eventCom && pair.First.eventPut == pair.Second.eventPut &&
                    pair.First.eventForm == pair.Second.eventForm), $"ordinary story modified room {map}.");
            }
            var run = ToranCampaign.Current = new(Seed) { OpenWorld = true, AwaitingStart = false };
            foreach (var (area, town) in new (byte, byte)[] { (3, 1), (9, 5) })
            {
                var party = OldSrcBase.game_work.party_data = village.fm_party_data = new() { area_no = area, vil_no = town };
                var street = ToranPassageTests.Visit("vd2", 0, rooms[("vd2", 0)]);
                CheckDoor(street.eventDat[21], 38, 14, 0, 1, 23, 27);
                CheckDoor(street.eventDat[20], 54, 14, 0, 2, 23, 27);
                for (int size = 1; size <= 6; size++)
                {
                    party.player_kazu = (byte)size;
                    ToranOpenParty.Active = new[] { 8, 1, 3, 4, 5, 6 }.Take(size).ToArray();
                    CheckWorkshops(rooms);
                }
            }
            Check(run.Runtime.Error is null, run.Runtime.Error ?? "");
            ToranCampaign.Current = new(Seed) { OpenWorld = false, AwaitingStart = false };
            ResetRoles();
            var legacyParty = OldSrcBase.game_work.party_data;
            legacyParty.player_kazu = 6;
            OldSrcBase.game_work.tmpEventFlagS[192] = 0;
            foreach (var (map, prompt) in new[] { (1, 35), (2, 36) })
            {
                if (map == 2) OldSrcBase.game_work.member_flag[Gen] = 9;
                var legacy = ToranPassageTests.Visit("vd2", map, rooms[("vd2", map)]).eventDat[0].eventCom.ToArray();
                Check(legacy.AsSpan().IndexOf(new byte[] { 11, 128, 28, 0, 0, (byte)prompt, 2, 12, 70, 66, 5, 66, 6 }) >= 0,
                    $"legacy room {map} lost its original full-party notice or party exchange.");
                Check(legacy.AsSpan().IndexOf(new byte[] { 59, 5, 8, 35, 17, 2, 20 }) < 0,
                    "the unsafe formation command survived in a legacy workshop.");
            }
            Console.WriteLine("Verified the original Teien failure cursor and both workshop conversations for parties of one to six from both entrances.");
        }
        finally
        {
            OldSrcBase.game_work.party_data = previousParty;
            village.fm_party_data = previousVillageParty;
            village.mapVillage.party_member_id = previousRoles;
            ToranOpenParty.Active = previousActive;
            ResetRoles();
            foreach (var member in previousMembership)
            {
                OldSrcBase.game_work.member_flag[member.Role] = member.Bits;
                if (member.Recruited) ToranOpenParty.Recruited.Add(member.Role);
                if (member.Lost) ToranOpenParty.Lost.Add(member.Role);
            }
            OldSrcBase.game_work.tmpEventFlagS[192] = originalQuestFlags;
            ToranCampaign.Current = previousRun;
        }
    }

    private static void CheckDoor(EVENT_WK door, int x, int y, int facing, int destination, int exitX, int exitY)
    {
        Check(ToranPassageTests.At(door, x, y, facing) && door.eventCom.Skip(6).Take(5)
            .SequenceEqual(new byte[] { 3, (byte)destination, (byte)exitX, (byte)exitY, 253 }),
            $"lost native door at {x},{y} to room {destination}.");
    }

    private static void CheckWorkshops(Dictionary<(string, int), EVENT_VL> rooms)
    {
        EVENT_WK Enter(int map, int role, int exitIndex, int exitX)
        {
            var source = rooms[("vd2", map)];
            OldSrcBase.global_work.village_c.mapVillage.party_member_id = [role];
            var copy = ToranPassageTests.Visit("vd2", map, source);
            CheckDoor(copy.eventDat[exitIndex], 23, 29, 2, 0, exitX, 17);
            var resident = copy.eventDat[0];
            var original = source.eventDat[0];
            Check((resident.x, resident.y, resident.image, resident.flag1) ==
                (original.x, original.y, original.image, original.flag1), $"replaced workshop actor {role}.");
            Check(resident.eventForm[0] == 5 && resident.eventPut[0] == 6,
                $"workshop actor {role} cannot be placed and spoken to independently of story flags.");
            return resident;
        }

        ResetRoles();
        var party = OldSrcBase.game_work.party_data;
        var startingParty = ToranOpenParty.Active;
        party.party_item_kazu = 0;
        OldSrcBase.game_work.tmpEventFlagS[192] = 0;
        var mechanic = Enter(2, Kamandol, 2, 54);
        Check(Talk(mechanic, Kamandol) == (0, 0), "first encounter before finding Gen tried to join.");
        var carpenter = Enter(1, Gen, 5, 38);
        Check(Talk(carpenter, Gen, false) == (0, 0) && !ToranOpenParty.Recruited.Contains(Gen),
            "declining Gen enlisted him.");
        Check(Talk(carpenter, Gen) == (1, 1), "Gen's second offer didn't complete with one native grant and receipt.");
        Check(Talk(carpenter, Gen) == (0, 0), "same-room Gen repeat tried to join again.");
        mechanic = Enter(2, Kamandol, 2, 54);
        Check(Talk(mechanic, Kamandol) == (1, 1), "Kamandol didn't enroll when Gen was in the roster.");
        Check(Talk(mechanic, Kamandol) == (0, 0), "same-room Kamandol repeat tried to join again.");
        Check(Talk(Enter(2, Kamandol, 2, 54), Kamandol) == (0, 0), "Kamandol joined twice after re-entering.");
        Check(party.party_item.Take(party.party_item_kazu).Count(item => item == 176) == 1 &&
            (OldSrcBase.game_work.tmpEventFlagS[192] & 32) != 0, "the native engine pickup was lost or duplicated.");

        foreach (bool engineInBag in new[] { true, false })
        {
            ResetRoles();
            // Gen is in reserve. Existing saves may have only the item or only the quest bit.
            ToranOpenParty.Active = startingParty;
            party.player_kazu = (byte)startingParty.Length;
            OldSrcBase.game_work.member_flag[Gen] = 9;
            OldSrcBase.game_work.tmpEventFlagS[192] = (byte)(engineInBag ? 0 : 32);
            party.party_item_kazu = (byte)(engineInBag ? 1 : 0);
            party.party_item[0] = 176;
            Check(Talk(Enter(2, Kamandol, 2, 54), Kamandol) == (1, 1) &&
                party.party_item_kazu == (engineInBag ? 1 : 0), "a reserve Gen or an existing Engine broke the grant.");
        }
        ResetRoles();
        ToranOpenParty.Lost.UnionWith([Gen, Kamandol]);
        Check(Talk(Enter(1, Gen, 5, 38), Gen) == (0, 0) && Talk(Enter(2, Kamandol, 2, 54), Kamandol) == (0, 0)
            && !ToranOpenParty.Recruited.Contains(Gen) && !ToranOpenParty.Recruited.Contains(Kamandol), "a lost recruit was restored.");
    }

    private static void ResetRoles()
    {
        foreach (int role in new[] { Gen, Kamandol })
        {
            OldSrcBase.game_work.member_flag[role] = 0;
            ToranOpenParty.Recruited.Remove(role);
            ToranOpenParty.Lost.Remove(role);
        }
    }

    // Execute only the dialogue and recruitment instructions allowed at the workbenches.
    // Decode operands at their native widths, including the literal-byte search used by EVENTSNTGOS.
    private static (int Grants, int Receipts) Talk(EVENT_WK actor, int role, bool accept = true)
    {
        // The native command buffer can be a copy of the actor's program.
        var driver = new Event_c { eventNo = 0, eventWK = actor, eventComTMP = new(actor.eventCom.ToArray()), eventComTMPindex = 0 };
        ToranDiscoveryTeienTalk.Prefix(driver);
        var code = driver.eventComTMP.ToArray();
        var windows = new bool[2];
        var hasText = new bool[2];
        int grants = 0, receipts = 0, messages = 0, pc = 0;
        while (pc < code.Length)
        {
            int start = pc;
            switch (code[pc++])
            {
                case 0: // WINOP, the native join receipt.
                    windows[code[pc]] = true;
                    hasText[code[pc]] = false;
                    pc += 5;
                    break;
                case 11:
                case 23: // MWINOP / SWINOP
                    Check(code[pc] is 0 or 128, $"room {role} anchors a window to unavailable actor {code[pc]} at {start}.");
                    windows[code[start] == 11 ? 0 : 1] = true;
                    hasText[code[start] == 11 ? 0 : 1] = false;
                    pc++;
                    break;
                case 18: // EVENTNAME
                    Check(windows[code[pc]], "speaker name has no open window.");
                    pc += 2;
                    break;
                case 28: // STORYMSG
                    Check(windows[code[pc]], "message has no open window.");
                    hasText[code[pc]] = true;
                    driver.eventComTMPindex = pc;
                    ToranDiscoveryTeienHint.Prefix(driver, out bool reading);
                    try
                    {
                        string content = "Native message";
                        ToranDiscoveryTeienHintText.Postfix("message", 1078000045, ref content);
                        Check((content != "Native message") == (role == Kamandol && code[pc + 1] == 0 && code[pc + 2] == 8),
                            "the shipwright hint was missing or leaked into a different native message.");
                    }
                    finally { ToranDiscoveryTeienHint.Finalizer(reading); }
                    if (code[pc + 1] == 1 && code[pc + 2] == 0) receipts++;
                    messages++;
                    pc += 3;
                    break;
                case 2: // PUSHMARU
                    Check((windows[0] && hasText[0]) || (windows[1] && hasText[1]), $"advance before a native message at {start}.");
                    break;
                case 9:
                    OldSrcBase.game_work.tmpEventFlagS[code[pc]] |= code[pc + 1];
                    pc += 2;
                    break;
                case 5: // EVENTSENTAKU
                    Check(windows[1] && code.AsSpan(pc, 3).SequenceEqual(new byte[] { 0, 2, 1 }),
                        "the two-choice Tir window is unavailable.");
                    pc += 3;
                    break;
                case 1: windows[code[pc++]] = false; break;
                case 12: windows[0] = false; break;
                case 24: windows[1] = false; break;
                case 31: // PADD, resolved through this room's native map-local actor table.
                    Check(code[pc] == 0, $"unexpected PADD operand at {start}.");
                    driver.eventComTMPindex = pc;
                    if (ToranDiscoveryStoryParty.Prefix(driver, EVENT_COMMAND.PADD, out var grant))
                    {
                        ToranOpenParty.Active = [.. ToranOpenParty.Active, role];
                        OldSrcBase.game_work.party_data.player_kazu++;
                        OldSrcBase.game_work.member_flag[role] |= 9;
                    }
                    ToranDiscoveryStoryParty.Postfix(grant);
                    Check(ToranOpenParty.Recruited.Contains(role), $"the native grant missed role {role}.");
                    grants++;
                    pc++;
                    break;
                case 47:
                    Check(code[pc] == 130, "unexpected choice selector.");
                    pc = accept ? Array.IndexOf(code, code[pc + 1], pc + 3) : pc + 2;
                    Check(pc > start, "choice label missing.");
                    break;
                case 46:
                    pc = Array.IndexOf(code, code[pc], pc + 1);
                    Check(pc > start, "forward jump label missing.");
                    break;
                case 65: Check(code[pc++] == 150, "unexpected pickup sound."); break;
                case 15: Check(code[pc++] == 0, "unexpected workshop scenery index."); break;
                case 80: // ITEMSPL mode 0 gives the original Engine.
                    Check(code[pc] == 0 && code[pc + 1] == 176, "unexpected workshop item.");
                    var party = OldSrcBase.game_work.party_data;
                    party.party_item[party.party_item_kazu++] = code[pc + 1];
                    pc += 2;
                    break;
                case 70: case 250: case 251: case 252: break;
                case 253:
                    Check(messages > 0 && windows.All(open => !open), "talk ended without a message or left an open window.");
                    return (grants, receipts);
                default: throw new InvalidDataException($"Teien role {role} executed unexpected 0x{code[start]:X2} at {start}.");
            }
        }
        throw new InvalidDataException("Teien conversation has no native END.");
    }
}
