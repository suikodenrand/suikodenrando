extern alias GSD1;

using System;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Site = SuikodenRandomizer.AvatarPlugin.ToranWorldSites.RecruitSite;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryAutomaticRecruits
{
    private static readonly byte[] Never = { 7, 0, 0, 6 };
    private static readonly byte[] Talk = { 5, 6 };
    private const byte MemberIn = 0x45, End = 0xfd, Marker = 0x52;
    internal const int Question = 6, Answers = 17, GrantOperand = 29, Joined = 44, AcceptedEnd = 51;

    private const int SpeechLength = 11, ScriptLength = AcceptedEnd + 6;
    internal const int SectionStride = SpeechLength + 1;
    internal static int Offset(GSD1.Event_c driver) => driver.eventComTMP.Count - ScriptLength;
    internal static int EndCursor(GSD1.Event_c driver) => Offset(driver) + AcceptedEnd;

    internal static bool IsRelocated(int role) => ToranWorldSites.StoryRoles.Contains(role);

    internal static bool Available(ToranCampaign run, Site site) =>
        (!site.Late || (run.Liberation?.Has("march") ?? (run.SealCount == 7))) && !ToranOpenParty.IsLost(site.Role) &&
        !ToranOpenParty.IsRecruited(run, site.Role);

    internal static string[] Sections(ToranCampaign run, Site site)
    {
        var sections = ToranDialogueText.RecruitSections(run, site.Role);
        return site == ToranWorldSites.FortressRecruits[0]
            ? ["Walk north into the alcove to challenge the guardian.", .. sections]
            : sections;
    }

    // Keep native EVENTNAME for the portrait and mapped name. The second answer
    // jumps over both MEMADD and the joining fanfare. Once membership sticks,
    // use Lotte's EVENTSND 150 and WINOP / PUSHMARU / WINCL / EVENTWWAIT.
    // All three messages use the village's verified story entry (0,0), even
    // in rooms with no local message table. The marker follows both ENDs.
    internal static byte[] Invitation(int role, int sections = 1) => ToranDialogueText.Chain(new byte[]
    {
        11, 128, 18, 0, (byte)role, 28, 0, 0, 0, 2, 12,
        23, 128, 18, 1, 8, 28, 1, 0, 0, 5, 0, 2, 1, 24,
        47, 130, 252, MemberIn, (byte)role,
        10, 5, 65, 150, 0, 0, 10, 10, 12, 2, 18, 0, (byte)role, 28, 0, 0, 0, 2, 1, 0, 70,
        End, 252, End, Marker, (byte)role, End
    }, SpeechLength, sections);

    internal static void Place(ToranCampaign run, string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (working.Pointer == original.Pointer || working.eventDat is not { } room || original.eventDat is not { } stock ||
            room.Count != stock.Count || working.mapEventMax != room.Count) return;
        SuppressStoryMeetings(village, map, working, original);
        ToranPiratesFortress.Prepare(run, village, map, working, original);
        foreach (var site in run.RecruitSites)
        {
            if (site.Village != village || site.Map != map || site.RoomSize != stock.Count || site.Event != room.Count ||
                site.Facing > 3 || !Available(run, site)) continue;

            // InitHumanSprite sizes both actor lists from this copy's mapEventMax.
            // Append only after all original room scripts have been prepared, so
            // every native actor and command keeps its index.
            room.Add(new GSD1.EVENT_WK
            {
                flag1 = 3,
                image = checked((ushort)site.Role),
                x = checked((ushort)site.X),
                y = checked((ushort)site.Y),
                eventPut = new(new byte[] { 6, 255, site.Facing, 6 }),
                eventForm = new(Talk),
                eventCom = new(Invitation(site.Role, Sections(run, site).Length))
            });
            working.mapEventMax = room.Count;
        }
    }

    internal static bool IsMeeting(GSD1.Event_c driver, int role) =>
        TryMeeting(driver, out var site) && site.Role == role && driver.eventComTMPindex == Offset(driver) + GrantOperand;

    internal static bool TryMeeting(GSD1.Event_c driver, out Site site)
    {
        site = default;
        if (driver.eventComTMP is not { Count: >= ScriptLength } code) return false;
        int offset = code.Count - ScriptLength;
        if (offset % SectionStride != 0 || code[offset + AcceptedEnd + 3] != Marker ||
            code[offset + AcceptedEnd + 4] != code[offset + GrantOperand] ||
            driver.eventWK is not { flag1: 3 } actor || actor.image != code[offset + GrantOperand] ||
            ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            GSD1.OldSrcBase.global_work?.village_c is not { } village ||
            village.fm_party_data is not { field_village_flag: 0 } party) return false;
        // Earlier guarded campaigns keep their seeded meetings and can also
        // use these native actor slots. Both paths share the same roster grant.
        var candidates = village.vil?.name == "vb8" && party.map_no == 1 && !run.Seals.FortressLayout &&
            ToranPiratesFortress.Enabled(run)
            ? ToranWorldSites.FortressRecruits.Concat(run.RecruitSites) : run.RecruitSites;
        foreach (var candidate in candidates)
        {
            if (candidate.Role != actor.image || candidate.Village != village.vil?.name || candidate.Map != party.map_no ||
                candidate.Event != driver.eventNo || candidate.X != actor.x || candidate.Y != actor.y) continue;
            int sections = Sections(run, candidate).Length;
            if (sections != 1 + offset / SectionStride) return false;
            var expected = Invitation(candidate.Role, sections);
            if (!ToranDiscoveryChest.BytesMatch(code, expected) || !ToranDiscoveryChest.BytesMatch(actor.eventCom, expected)) return false;
            site = candidate;
            return true;
        }
        return false;
    }
    private static readonly (string, int, int, int, int, int)[] OldScenes =
    {
        ("vd4", 0, 0, 7, 23, 18), ("vd1", 1, 0, 45, 23, 13), ("vd1", 6, 1, 21, 38, 9),
        ("vb2", 6, 11, 38, 27, 21), ("vb3", 2, 3, 15, 24, 19), ("vb3", 2, 14, 15, 24, 19),
        ("ve2", 1, 0, 18, 41, 50), ("ve1", 1, 2, 63, 17, 22), ("ve1", 1, 4, 33, 23, 22)
    };

    private static void SuppressStoryMeetings(string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        var room = working.eventDat;
        var stock = original.eventDat;
        // Leave the original townspeople at the fountain. The old Viktor scene
        // and McDohl house actors must not offer a second encounter in the capital.
        if (village == "va1" && map == 0 && stock.Count == 71 &&
            stock[37] is { flag1: 3, image: 35, x: 63, y: 24 })
            Hide(37);
        if (village == "va1" && map == 3 && stock.Count == 18 &&
            stock[15] is { flag1: 3, image: 35, x: 6, y: 17 })
        {
            Hide(15);
            Hide(16);
        }
        if (village == "va1" && map == 5 && stock.Count == 5 &&
            stock[3] is { image: 2, x: 26, y: 12 } && stock[4] is { image: 1, x: 19, y: 16 })
        {
            Hide(3);
            Hide(4);
        }

        void Hide(int index)
        {
            room[index].eventForm = new(Never);
            if (stock[index].eventPut is { Count: > 0 }) room[index].eventPut = new(Never);
        }

        // Retire the old cutscene actors even if this seed has no recruit here.
        foreach (var (index, image, x, y) in ToranWorldSites.SkippedScripts(village, map, stock.Count))
            HideScene(index, image, x, y);

        foreach (var (asset, floor, index, image, x, y) in OldScenes)
            if (asset == village && floor == map) HideScene(index, image, x, y);

        void HideScene(int index, int image, int x, int y)
        {
            if ((uint)index >= stock.Count ||
                stock[index] is not { flag1: 3 } source || source.image != image ||
                source.x != x || source.y != y) return;
            Hide(index);
            for (int i = index + 1; i < stock.Count && stock[i] is { x: 0, y: 0 } line &&
                line.image == image && (line.flag1 & 1) != 0 && line.eventPut is not { Count: > 0 }; i++)
                Hide(i);
        }

        // The dragon-knight scene grants Futch through Joshua. The prison scene
        // forces the original Elf Village sequence before its actors can join.
        if (village == "vf3" && map == 2 && stock.Count > 13 &&
            stock[13] is GSD1.EVENT_WK { flag1: 3, image: 77, x: 23, y: 20 } joshua &&
            joshua.eventCom is { Count: > 1 } code && code[0] == 65)
        {
            for (int i = 0; i < stock.Count; i++)
            {
                if (stock[i]?.image != 77) continue;
                room[i].eventForm = new Il2CppStructArray<byte>(Never);
                if (stock[i].eventPut is { Count: > 0 }) room[i].eventPut = new Il2CppStructArray<byte>(Never);
            }
        }
        if (village == "vc4" && map == 0 && stock.Count == 9 &&
            stock[5] is GSD1.EVENT_WK { flag1: 0, image: 0 } cell &&
            cell.eventForm is { Count: > 3 } condition && condition[0] == 18 && condition[1] == 6)
            room[5].eventForm = new Il2CppStructArray<byte>(Never);
        if (village == "vc4" && map == 1 && stock.Count == 16 &&
            stock[9] is GSD1.EVENT_WK { flag1: 3, image: 36, x: 254, y: 254 })
            for (int i = 9; i <= 12; i++)
            {
                room[i].eventForm = new Il2CppStructArray<byte>(Never);
                if (stock[i].eventPut is { Count: > 0 }) room[i].eventPut = new Il2CppStructArray<byte>(Never);
            }
        if (village == "vc4" && map == 11 && stock.Count == 7 &&
            stock[1] is GSD1.EVENT_WK { flag1: 3, image: 36, x: 12, y: 8 })
            for (int i = 1; i < stock.Count; i++)
            {
                room[i].eventForm = new Il2CppStructArray<byte>(Never);
                if (stock[i].eventPut is { Count: > 0 }) room[i].eventPut = new Il2CppStructArray<byte>(Never);
            }
    }
}

// Native EVENTNAME normally allows portraits only for characters listed in
// the room's face table or present in the active party. Seeded recruits can
// be absent from both. Let the existing face converter map their canonical ID.
[HarmonyPatch(typeof(GSD1.Event_c), "face_matter_chk")]
internal static class ToranRecruitPortrait
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, int __1, int __2, ref short __result)
    {
        if (__result != -1 || __2 != 0 || !ToranDiscoveryAutomaticRecruits.TryMeeting(__instance, out var site) ||
            __1 != site.Role) return;
        // EVENTNAME consumes its operands and leaves the cursor on STORYMSG.
        // The invitation's message offsets refer to the operand after it.
        int cursor = __instance.eventComTMPindex + 1;
        int offset = ToranDiscoveryAutomaticRecruits.Offset(__instance);
        int section = cursor - ToranDiscoveryAutomaticRecruits.Question;
        if (cursor - offset == ToranDiscoveryAutomaticRecruits.Joined ||
            (section >= 0 && section <= offset && section % ToranDiscoveryAutomaticRecruits.SectionStride == 0))
            __result = checked((short)site.Role);
    }
}

// The game can query other strings while drawing a dialogue. Only replace
// the village's exact scene text in the matching, marked message command.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMsg2))]
internal static class ToranRecruitInvitation
{
    internal sealed record Line(ToranCampaign Campaign, int TextId, string Text);
    [ThreadStatic] private static Line? _reading;

    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, out Line? __state)
    {
        __state = _reading;
        _reading = null;
        int cursor = __instance.eventComTMPindex;
        if (ToranCampaign.Current is not { } run || !ToranDiscoveryAutomaticRecruits.TryMeeting(__instance, out var site)) return;
        int offset = ToranDiscoveryAutomaticRecruits.Offset(__instance);
        int question = cursor - ToranDiscoveryAutomaticRecruits.Question;
        string? text = (cursor - offset) switch
        {
            ToranDiscoveryAutomaticRecruits.Answers => ToranDialogueText.RecruitAnswers(),
            ToranDiscoveryAutomaticRecruits.Joined => ToranDialogueText.RecruitJoined(run, site.Role),
            _ when question >= 0 && question <= offset && question % ToranDiscoveryAutomaticRecruits.SectionStride == 0 =>
                ToranDiscoveryAutomaticRecruits.Sections(run, site)[question / ToranDiscoveryAutomaticRecruits.SectionStride],
            _ => null
        };
        if (text != null) _reading = new(run, site.MessageId, text);
    }

    [HarmonyFinalizer] internal static void Finalizer(Line? __state) => _reading = __state;

    internal static void Replace(string category, int id, ref string text)
    {
        if (_reading is { } line && category == "message" && line.TextId == id &&
            ReferenceEquals(line.Campaign, ToranCampaign.Current)) text = line.Text;
    }
}

// Do not offer the same fighter twice if talked to again before a room reload.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranRecruitRepeat
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance)
    {
        if (__instance.eventComTMPindex == 0 && ToranDiscoveryAutomaticRecruits.TryMeeting(__instance, out var site) &&
            ToranCampaign.Current is { } run && !ToranDiscoveryAutomaticRecruits.Available(run, site))
            __instance.eventComTMPindex = ToranDiscoveryAutomaticRecruits.EndCursor(__instance);
    }
}
