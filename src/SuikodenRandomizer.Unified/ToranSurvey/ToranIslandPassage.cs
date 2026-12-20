extern alias GSD1;

using HarmonyLib;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    // A transfer in progress belongs to this visit only. Never serialize it.
    internal ToranAirshipBerth? PendingIslandBerth { get; set; }
}

// These edits are made on the map's working copy. Use the native choice window
// and cross-village transfers, with no prologue party setup or dragon cutscene.
internal static class ToranIslandPassage
{
    // The landing is on the trail beside Futch, clear of Black and the south exit.
    internal const byte LandingX = 25, LandingY = 20;
    internal const byte CourtyardX = 132, CourtyardY = 22;
    private static readonly byte[] Never = { 7, 0, 0, 6 };
    private static readonly byte[] Stand = { 6, 255, 0, 6 };
    private static readonly byte[] Talk = { 5, 6 };
    private static readonly byte[] TowerForm = { 7, 2, 2, 6, 6, 6, 6, 6 };
    private static readonly byte[] TowerStaging =
    {
        48, 58, 5, 7, 1, 1, 10, 7, 1, 2, 23, 7, 2, 1, 17, 7, 2, 2, 25, 7, 3, 1, 12, 7, 3, 2, 26,
        7, 4, 1, 8, 7, 4, 2, 24, 7, 1, 0, 0, 7, 2, 0, 0, 7, 3, 0, 0, 7, 4, 0, 0, 49, 253, 253, 253, 253, 253
    };

    internal static bool IsTowerSetup(GSD1.EVENT_WK entry) =>
        entry is { flag1: 16, image: 0, x: 0, y: 0 } &&
        ToranDiscoveryChest.BytesMatch(entry.eventForm, TowerForm) &&
        ToranDiscoveryChest.BytesMatch(entry.eventCom, TowerStaging);

    private static readonly byte[] Outbound =
    {
        11, 4, 4, 0, 6, 2, 12, // Courtyard map messages 6 and 13 are scoped below.
        23, 128, 18, 1, 8, 4, 1, 13, 5, 0, 2, 1, 24,
        47, 130, 252, 3, 250, 0, 3, 0, LandingX, LandingY, 253, 252, 253
    };
    private static readonly byte[] Inbound =
    {
        11, 1, 28, 0, 0, 1, 2, 12, // Futch's original localized return question and answers.
        23, 128, 18, 1, 8, 28, 1, 0, 2, 28, 1, 0, 4, 5, 0, 2, 1, 25, 24,
        47, 130, 252, 3, 250, 0, 9, 0, CourtyardX, CourtyardY, 253, 252, 253
    };

    internal static void Prepare(ToranCampaign run, string village, int map, GSD1.EVENT_VL working)
    {
        var events = working.eventDat;
        if (events is null || events.Count != working.mapEventMax) return;
        switch (village, map, events.Count)
        {
            case ("vaa", 0, 27) when events[9] is { flag1: 3, image: 19, x: 131, y: 26 } &&
                events[13] is { flag1: 1027, image: 255, x: 138, y: 26 }:
                // Keep Black's normal roar. Futch offers the trip on every visit.
                events[9].eventPut = new(Stand);
                events[9].eventForm = new(Talk);
                events[9].eventCom = new(Outbound);
                events[13].eventPut = new(Stand);
                events[13].eventForm = new(Talk);
                Block(10, 11, 12, 14, 21, 22, 23, 24, 25);
                // The palace door still goes to the guarded lower hall.
                events[16].eventCom = new(new byte[] { 65, 174, 10, 10, 3, 250, 11, 8, 1, 35, 103, 253 });
                break;
            case ("vaa", 10, 5):
                Block(3, 4);
                break;
            case ("va4", 0, 14) when events[2] is { flag1: 3, image: 19, x: 25, y: 14 } &&
                events[1] is { flag1: 1027, image: 255, x: 20, y: 17 }:
                // Some startup events run on loading the room, before input is enabled.
                // Remove the off-map staging commands as well as their conditions.
                Block(3, 7, 8, 11, 12);
                foreach (int i in new[] { 3, 7, 8, 11, 12 }) events[i].eventCom = new(new byte[] { 253 });
                events[2].eventCom = new(Inbound);
                // Keep FF for actual field arrivals. Shuttle and pre-fix saves have no
                // trustworthy field entry; retain the original safe courtyard fallback.
                if (run.Liberation is not null || !run.IslandFieldEntry)
                    events[9].eventCom = new(new byte[] { 3, 250, 0, 9, 0, CourtyardX, CourtyardY, 253 });
                break;
            case ("va4", 3, 10) when events[3] is { flag1: 3, image: 26, x: 20, y: 12 }:
                // Keep the seeded Clay Doll encounter and its completion bit. Skip
                // the scene that moves the five original prologue party members.
                events[3].eventCom = new(new byte[] { 71, 0, 9, 2, 1, 253 });
                Block(4);
                break;
            case ("va4", 10, 13):
                // Hide the story roles before shuffled graphics are resolved. Retain
                // native actor ordinals and leave independently appended recruits alone.
                if (run.Liberation is null && IsTowerSetup(events[9]) &&
                    events[6] is { flag1: 3, image: 6, x: 254, y: 254 } &&
                    events[7] is { flag1: 3, image: 1, x: 254, y: 254 })
                {
                    Block(6, 7);
                    events[6].eventCom = new(new byte[] { 253 });
                    events[7].eventCom = new(new byte[] { 253 });
                }
                Block(1, 8, 9, 10, 11, 12);
                break;
            case ("va4", 11, 4):
                Block(1, 2, 3);
                break;
        }

        void Block(params int[] indices)
        {
            foreach (int index in indices)
            {
                events[index].eventForm = new(Never);
                if (events[index].eventPut is { Count: > 0 }) events[index].eventPut = new(Never);
            }
        }
    }

    internal static void RecordFieldArrival(ToranCampaign run, GSD1.PARTY_DATA party)
    {
        run.PendingIslandBerth = null;
        if (run.Liberation is null && ToranOpenParty.Enabled(run))
            run.IslandFieldEntry = party.area_no == 0 && party.vil_no == 3 && party.map_no == 0;
    }

    internal static void RecordShuttle(ToranCampaign run, GSD1.Event_c driver)
    {
        run.PendingIslandBerth = null;
        if (run.Liberation is not null || !ToranOpenParty.Enabled(run)) return;
        // SetEventMap is called only when the accepted choice executes VILLAGEOUT.
        if (driver.eventComTMPindex == Outbound.Length - 9 && IsGuide(driver))
            run.IslandFieldEntry = false;
        // Do not require IslandFieldEntry here. Older stranded players can
        // visit via Black and take the return flight to recover their airship.
        if (driver.eventComTMPindex == Inbound.Length - 9 && driver.eventNo == 2 &&
            driver.eventWK is { flag1: 3, image: 19, x: 25, y: 14 } actor &&
            GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0, area_no: 0, vil_no: 3, map_no: 0 } &&
            GSD1.OldSrcBase.global_work?.village_c?.vil?.name == "va4" &&
            ToranDiscoveryChest.BytesMatch(actor.eventCom, Inbound) &&
            ToranDiscoveryChest.BytesMatch(driver.eventComTMP, Inbound) &&
            run.ParkedAirship is { } berth && ToranIslandMoorings.OnMagiciansIsland(berth))
            run.PendingIslandBerth = berth;
    }

    internal static void Arrived(ToranCampaign run, int x, int y)
    {
        if (run.PendingIslandBerth is not { } berth) return;
        run.PendingIslandBerth = null;
        if ((x, y) != (CourtyardX, CourtyardY) || run.Liberation is not null ||
            !run.Runtime.IsActive || !ToranOpenParty.Enabled(run) || run.ParkedAirship != berth ||
            GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0, area_no: 0, vil_no: 9, map_no: 0 } ||
            GSD1.OldSrcBase.global_work?.village_c?.vil?.name != "vaa") return;
        run.IslandFieldEntry = false;
        run.ParkAirship(ToranAirshipBerths.Gregminster);
        // Some cross-village transfers retain the previous field offset.
        // Keep an already valid Gregminster return on a shuttle round trip.
        if (GSD1.OldSrcBase.global_work?.fmain_c is { field_apx: 0 } field &&
            ToranIslandMoorings.IslandFieldOffset(field.map_offsetX, field.map_offsetY))
            ToranDiscoveryWorld.SetFieldReturn();
        run.Notify("Your airship is waiting just outside Gregminster's south gate.");
    }

    internal static bool IsGuide(GSD1.Event_c driver) =>
        driver.eventNo == 9 && driver.eventWK is { flag1: 3, image: 19, x: 131, y: 26 } actor &&
        GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0, area_no: 0, vil_no: 9, map_no: 0 } &&
        GSD1.OldSrcBase.global_work?.village_c?.vil?.name == "vaa" &&
        ToranDiscoveryChest.BytesMatch(actor.eventCom, Outbound) &&
        ToranDiscoveryChest.BytesMatch(driver.eventComTMP, Outbound);
}

// Also recover an already misplaced player on the first controllable frame.
// Both map axes are unsigned. Script coordinates such as -2 arrive here as 254.
[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.NewPlayerMove))]
internal static class ToranDiscoveryIslandBounds
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Village_c __instance)
    {
        if (__instance.player is not { } player || (player.map_x < 48 && player.map_y < 48) ||
            ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0, area_no: 0, map_no: 0 } party) return;

        bool island = party.vil_no == 3 && __instance.vil?.name == "va4";
        bool courtyard = party.vil_no == 9 && __instance.vil?.name == "vaa" && player.map_x == 138 && player.map_y == 254;
        if (!island && !courtyard) return;
        run.Runtime.Trace($"TORAN DISCOVERY correcting Black's landing in {__instance.vil?.name}/0 from ({player.map_x}, {player.map_y}).");
        // InitPlayer creates a new HUMAN without its animation sprites. Calling
        // it after map load leaves HUMAN.dir unreadable in movement and drawing.
        player.map_x = island ? ToranIslandPassage.LandingX : ToranIslandPassage.CourtyardX;
        player.map_y = island ? ToranIslandPassage.LandingY : ToranIslandPassage.CourtyardY;
        player.map_dx = player.map_dy = 0;
        __instance.map_offset_adjust();
        __instance.map_offset_limit();
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMsg))]
internal static class ToranDiscoveryFlightMessage
{
    private const int Question = 1011000007, Answers = 1011000014;
    [ThreadStatic] private static int _reading;

    internal static bool IsBorrowed(GSD1.Event_c driver) =>
        driver.backLogMessageId is Question or Answers && ToranIslandPassage.IsGuide(driver);

    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, out int __state)
    {
        __state = _reading;
        _reading = 0;
        if (__instance.eventComTMPindex is 3 or 13 && ToranCampaign.Current is { } run &&
            ToranOpenParty.Enabled(run) && ToranIslandPassage.IsGuide(__instance))
            _reading = __instance.eventComTMPindex == 3 ? Question : Answers;
    }

    [HarmonyFinalizer] internal static void Finalizer(int __state) => _reading = __state;

    internal static void Replace(string category, int id, ref string text)
    {
        if (_reading == 0 || id != _reading || category != "message") return;
        text = id == Question ? "Black can take you to∠Magician's Island. Fly there?" : "Fly to the island.∠Stay here.";
    }
}
