extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Linq;

namespace SuikodenRandomizer.AvatarPlugin;

// map_init makes a fresh EVENT_VL and deep-copies its EVENT_WK records before it
// places actors or evaluates arrival events. Edit that working copy on every visit.
[HarmonyPatch(typeof(GSD1.EVENT_VL), nameof(GSD1.EVENT_VL.CopyFrom))]
internal static partial class ToranDiscoveryPassages
{
    static partial void PrepareFinale(ToranCampaign run, string village, int map, GSD1.EVENT_VL working);

    // Both native condition interpreters reject EVENTFCHK with a zero bit mask,
    // regardless of the player's story flags. Keep actor slots and record order.
    private static readonly byte[] Never = { 7, 0, 0, 6 };

    [HarmonyPostfix]
    internal static void Postfix(GSD1.EVENT_VL __instance, GSD1.EVENT_VL __0)
    {
        if (ToranCampaign.Current is not { } campaign || __0 is null || __instance.Pointer == __0.Pointer) return;
        try
        {
            var village = GSD1.OldSrcBase.global_work?.village_c;
            if (village?.fm_party_data is not { } party || village.vil is not { } asset) return;
            int map = party.map_no;
            var originals = asset.eventData;
            if (originals is null || map >= originals.Count || originals[map]?.Pointer != __0.Pointer) return;
            if (OpenPassages(asset.name, map, __instance))
                campaign.Runtime.Trace($"TORAN DISCOVERY opened travel events in {asset.name}/{map}.");
            if (ToranOpenParty.Enabled(campaign)) ToranDiscoveryRecruit.OpenCastleRequirements(asset.name, map, __instance, __0);
            ToranDiscoveryKamandol.Prepare(campaign, asset.name, map, __instance, __0);
            if (ToranOpenParty.Enabled(campaign))
            {
                PrepareTownEvents(campaign, asset.name, map, __instance);
                if (campaign.Liberation is null) PrepareSevenSealsSettlements(asset.name, map, __instance);
                ToranSpecialChests.Prepare(campaign, asset.name, map, __instance);
                ToranIslandPassage.Prepare(campaign, asset.name, map, __instance);
                ToranDiscoverySupport.RemoveWorldActors(asset.name, map, __instance, __0);
            }
            campaign.Boss.PrepareOriginalBosses(campaign, asset.name, map, __instance);
            PrepareFinale(campaign, asset.name, map, __instance);
            if (ToranOpenParty.Enabled(campaign))
            {
                if (asset.name == "vb2") ToranDiscoveryGaspar.Prepare(party, __instance, campaign.Options.GasparInKaku);
                // Room patches above depend on the original event count. Add new actors last.
                ToranDiscoveryAutomaticRecruits.Place(campaign, asset.name, map, __instance, __0);
                PlaceResidents(campaign, asset.name, map, __instance, __0);
            }
        }
        catch (Exception error) { campaign.Runtime.Fail("Opening discovery passages failed: " + error.Message); }
    }

    private static void PrepareTownEvents(ToranCampaign campaign, string asset, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        if (events is null || events.Count != room.mapEventMax) return;
        if (asset == "vb3")
        {
            OpenKouan(map, room);
            return;
        }
        switch (asset, map, events.Count)
        {
            case ("va1", 0, 71):
                // Native guard dialogue ends at CLOSE. The following scripted shove
                // assumes the player approached from the story's designated side.
                TalkOnly(30, 121, 62, 76, 3, 7);
                TalkOnly(33, 121, 137, 50, 5, 8);
                TalkOnly(35, 122, 34, 76, 6, 9);
                break;
            case ("vc2", 9, 6) when events[1] is { flag1: 3, image: 150, x: 31, y: 17 } chief:
                // The introduction and the post-Vault Burning Mirror scene both stage
                // four specific party members. Keep the chief and his native idle reply.
                for (int i = 2; i <= 5; i++)
                    if (events[i] is not { flag1: 3, image: 150, x: 0, y: 0 } || events[i].eventPut is { Count: > 0 }) return;
                var reply = events[5];
                if (!ToranDiscoveryChest.BytesMatch(reply.eventForm, new byte[] { 5, 6, 6, 6, 6, 6 }) ||
                    !ToranDiscoveryChest.BytesMatch(reply.eventCom, new byte[] { 23, 0, 18, 1, 150, 28, 1, 0, 20, 2, 24, 253, 253, 253, 253, 253 })) return;
                chief.eventForm = new(reply.eventForm.ToArray());
                chief.eventCom = new(reply.eventCom.ToArray());
                for (int i = 2; i <= 5; i++)
                {
                    events[i].eventForm = new(Never);
                    events[i].eventCom = new(new byte[] { 253 });
                }
                break;
            case ("vd3", 4, 11):
                RequireInteraction(9, 39, 13);
                // Rikon Inn also stages a story party upstairs. Keep Lotte and the stairs.
                if (events[0] is not { flag1: 3, image: 2, x: 11, y: 22 } ||
                    events[0].eventCom is not { Count: 226 } scene || scene[0] != 9 || scene[1] != 193 || scene[2] != 2 ||
                    events[3] is not { image: 56, x: 9, y: 11 }) break;
                foreach (int i in new[] { 0, 1, 2, 6, 7, 8 })
                {
                    events[i].eventForm = new(Never);
                    if (events[i].eventPut is { Count: > 0 }) events[i].eventPut = new(Never);
                    events[i].eventCom = new(new byte[] { 253 });
                }
                break;
            // Moose's two interactions share one actor. Native placement 17 hides
            // it if either low membership bit is set on role 72, even when that
            // role has a different identity. Only the verified recruitment script
            // has already had its minimum opened by OpenCastleRequirements.
            case ("ve1", 4, 4) when campaign.Liberation is null && campaign.Seals.Guarded &&
                GSD1.OldSrcBase.game_work?.member_flag is { Count: > 72 } flags && (flags[72] & 3) != 0 &&
                events[0] is
                {
                    flag1: 3, image: 72, x: 13, y: 24, eventForm.Count: 15, eventForm: [20, 255, 0, ..], eventCom.Count: 89,
                    eventPut: [17, 72, 6, 250, 0, 6, 6, 6, 6], eventCom: [.., 67, 3, 3, 251, 253, 253, 253, 253, 253]
                } &&
                events[1] is
                {
                    flag1: 1, image: 72, eventCom.Count: 52, eventForm: [5, 6, 6, 6, 6, 6],
                    eventCom: [.., 67, 3, 3, 251, 253, 253, 253, 253, 253]
                } &&
                events[2] is
                {
                    flag1: 7, image: 125, x: 30, y: 28, eventPut: [6, 250, 0, 6, 6, 6, 6],
                    eventForm: [5, 6, 6, 6, 6, 6], eventCom: [11, 1, 4, 0, 4, 2, 12, 253, 253, 253, 253, 253]
                } resident:
                // Close the resident's original dialogue, then open the same
                // local blacksmith. Retain native prices, sharpening cap and exit.
                resident.eventCom = new(new byte[] { 11, 1, 4, 0, 4, 2, 12, 67, 3, 3, 253, 253 });
                break;
            case ("vf1", 2, 4): RequireInteraction(1, 24, 26); break;
            case ("vf1", 3, 3): RequireInteraction(0, 10, 34); break;
            case ("vh1", 6, 8) when campaign.Liberation is null:
                KeepMoraviaCrossing(events[6]);
                break;
            case ("vf2", 0, 9) when ToranDiscoveryRoomStartup.IsSeekValley(room):
                // The dragon's return depends on flags set during a fortress
                // cutscene. Keep the east trail and use the south edge of the
                // clearing for departure. The archived shuttle expects FF.
                foreach (int i in new[] { 0, 2, 3, 4, 5, 6 })
                {
                    events[i].eventForm = new(Never);
                    if (events[i].eventPut is { Count: > 0 }) events[i].eventPut = new(Never);
                }
                var exit = events[1];
                exit.flag1 = 0;
                exit.image = 0;
                exit.eventForm = new(new byte[] { 11, 13, 28, 12, 22, 23, 4, 2, 6 });
                exit.eventCom = new(campaign.Liberation is null ? ToranDiscoverySeekValley.SouthExit() : new byte[] { 3, 255, 253 });
                break;
        }

        void RequireInteraction(int index, int x, int y)
        {
            // With 230:2 clear the stock form succeeds anywhere, even without input.
            // Its END-only command changes nothing, so it wins every movement scan.
            // TAP (5) makes the engine check both the action button and the spot's coordinates.
            var spot = events[index];
            if (spot is not { flag1: 2, image: 0 } || spot.x != x || spot.y != y || spot.eventPut is { Count: > 0 } ||
                !ToranDiscoveryChest.BytesMatch(spot.eventForm, new byte[] { 8, 230, 2, 6, 6, 6, 6, 6 }) ||
                !ToranDiscoveryChest.BytesMatch(spot.eventCom, new byte[] { 253, 253, 253, 253, 253 })) return;
            spot.eventForm = new(new byte[] { 8, 230, 2, 5, 6, 6, 6, 6, 6 });
            campaign.Runtime.Trace($"TORAN DISCOVERY restored interaction at {asset}/{map} event {index} ({x},{y}).");
        }

        void TalkOnly(int index, int image, int x, int y, byte window, byte line)
        {
            var actor = events[index];
            if (actor.flag1 != 7 || actor.image != image || actor.x != x || actor.y != y ||
                actor.eventCom is not { Count: >= 10 } script || script[7] != 50 || script[8] != 128) return;
            byte[] dialogue = { 11, window, 4, 0, line, 2, 12, 253 };
            for (int n = 0; n < dialogue.Length - 1; n++)
                if (script[n] != dialogue[n]) return;
            actor.eventForm = new(new byte[] { 5, 6 });
            actor.eventCom = new(dialogue);
        }
    }

    private static void KeepMoraviaCrossing(GSD1.EVENT_WK scene)
    {
        if (scene is not { flag1: 0, image: 0, x: 0, y: 0 } ||
            !ToranDiscoveryChest.BytesMatch(scene.eventForm, new byte[] { 11, 49, 49, 12, 49, 49, 8, 35, 1, 6, 6, 6, 6, 6 }) ||
            !ToranDiscoveryChest.BytesMatch(scene.eventCom, new byte[] {
                16, 42, 44, 17, 128, 3, 59, 3, 8, 15, 23, 52, 2, 15, 0, 42, 44, 23, 0, 42, 44,
                50, 64, 0, 3, 3, 1, 5, 50, 65, 2, 3, 3, 1, 5, 51, 23, 65, 18, 1, 23, 28, 1, 0, 52, 2, 24,
                17, 64, 2, 11, 64, 18, 0, 15, 28, 0, 0, 53, 2, 12, 50, 64, 3, 6, 2, 3, 5, 51, 10, 20,
                64, 254, 15, 19, 44, 50, 64, 1, 4, 5, 51, 11, 64, 18, 0, 15, 28, 0, 0, 54, 2, 12,
                50, 64, 1, 3, 5, 50, 65, 1, 1, 0, 3, 5, 51, 57, 9, 35, 1, 253, 253, 253, 253, 253 })) return;

        // The stairs land on this scene's trigger. Place the crossing as the stock
        // scene does and set its completion bit so the native room setup keeps it on reload.
        scene.eventCom = new(new byte[] { 64, 254, 15, 19, 44, 9, 35, 1, 253 });
    }

    // Kouan has separate front doors, guards, indoor locks and scripted rescue
    // events. Do not set plot bits to open either house, even on a return visit.
    private static void OpenKouan(int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        switch (map, events.Count)
        {
            case (0, 21) when events[11] is { flag1: 3, image: 121, x: 50, y: 20 } &&
                events[12] is { flag1: 3, image: 44, x: 12, y: 49 } &&
                ToranDiscoveryChest.BytesMatch(events[5].eventCom, new byte[] { 17, 128, 0, 14, 10, 2, 3, 5, 45, 38, 253, 253, 253, 253, 253 }) &&
                ToranDiscoveryChest.BytesMatch(events[7].eventCom, new byte[] { 17, 128, 0, 14, 10, 2, 65, 7, 65, 52, 3, 20, 39, 38, 253, 253, 253, 253, 253 }):
                // Use the two original unlocked transfers. Lepant's doorway
                // overlaps the building sprite, so accept the adjacent row too.
                Skip(4, 4);
                events[7].eventForm = new(new byte[] { 11, 11, 13, 12, 47, 48, 4, 0, 6 });
                Skip(8, 18);
                break;
            case (2, 16) when events[7] is { image: 15, x: 6, y: 15 } && events[10].image == 47:
                // The inn's post-theft ambush is independent of Krin's invitation.
                Skip(7, 9);
                break;
            case (5, 16) when events[4] is { image: 30, x: 39, y: 17 } && events[11].flag1 == 16:
                Skip(4, 15); // Commander Kraze's guards and forced party change.
                break;
            case (7, 8) when ToranDiscoveryChest.BytesMatch(events[0].eventCom, new byte[] { 3, 5, 9, 8, 253, 253, 253, 253, 253 }):
                Skip(3, 7); // Keep the stairs and both upstairs doors.
                break;
            case (9, 16) when events[6] is { flag1: 3, image: 0, x: 29, y: 8 } &&
                events[8] is { flag1: 3, image: 113, x: 27, y: 13 }:
                Skip(1, 15); // Rescue, story lineup and automatic Juppo grant.
                break;
            case (11, 2) when ToranDiscoveryChest.BytesMatch(events[1].eventCom, new byte[] { 3, 0, 28, 42, 253, 253, 253, 253, 253 }):
                // Without Krin's rope, (28,42) is inside the wall.
                events[1].eventCom = new(new byte[] { 3, 0, 29, 45, 253 });
                break;
            case (17, 12):
                // Without Tir in the roster, these END-only forms win every movement scan.
                // Require interaction while keeping the robots and their separate trap scripts.
                byte[] missingTir = { 17, 8, 6, 6, 6, 6, 6 };
                byte[] emptyScript = { 253, 253, 253, 253, 253 };
                byte[] interaction = { 17, 8, 5, 6 };
                for (int i = 3; i <= 7; i++)
                {
                    if (events[i] is { flag1: 3, image: 200 } robot &&
                        ToranDiscoveryChest.BytesMatch(robot.eventForm, missingTir) &&
                        ToranDiscoveryChest.BytesMatch(robot.eventCom, emptyScript))
                        robot.eventForm = new(interaction);
                }
                break;
            case (20, 9) when events[8] is { flag1: 3, image: 39, x: 21, y: 27 } &&
                ToranDiscoveryChest.BytesMatch(events[2].eventCom, new byte[] { 65, 7, 65, 51, 3, 0, 12, 49, 253, 253, 253, 253, 253 }):
                Skip(1, 1); // Locked from inside. Event 2 remains the exit.
                Skip(8, 8); // Juppo's meeting requires Viktor, Gremio and Cleo.
                break;
            case (30, 3) when events[1] is { flag1: 2, x: 19, y: 16, eventCom.Count: 101 }:
                Skip(1, 1); // The sword scene stages a fixed party and starts the theft.
                break;
        }

        void Skip(int first, int last)
        {
            for (int i = first; i <= last; i++)
            {
                var entry = events[i];
                if (entry.eventPut is { Count: > 0 }) entry.eventPut = new(Never);
                entry.eventForm = new(Never);
                entry.eventCom = new(new byte[] { 253 });
            }
        }
    }

    internal static bool OpenPassages(string asset, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        if (events is null || events.Count != room.mapEventMax) return false;
        switch (asset, map, events.Count)
        {
            case ("va1", 0, 71): // Keep the city, shops and south gate open without the palace or escape sequences.
                Block(2, 4, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23);
                Block(25, 26, 38, 39, 40, 41, 42, 43, 44, 45, 46);
                OpenStreetDoor(3, 44, true);
                OpenStreetDoor(6, 79);
                OpenStreetDoor(16, 36);
                break;
            case ("vb6", 1, 5) when events[2] is { flag1: 0 } loop &&
                ToranDiscoveryChest.BytesMatch(loop.eventForm, new byte[] { 15, 4, 15, 9, 15, 75, 15, 51, 11, 60, 60, 6, 6, 6, 6, 6 }) &&
                ToranDiscoveryChest.BytesMatch(loop.eventCom, new byte[] { 3, 1, 3, 30, 253, 253, 253, 253, 253 }):
                // Remove the guide check that sends the player back. All four trail exits are native.
                Block(2);
                break;
            case ("va4", 0, 14): // Magician's Island originally relied on Futch's dragon for the return trip.
                Open(0, 1); // The original trail north leads into the island.
                Block(3, 7, 8, 11, 12);
                // Replace the original forced arrival scene with an ordinary southbound
                // exit at the edge of the clearing. FF restores the actual field entry.
                events[9].eventForm = new Il2CppStructArray<byte>(new byte[] { 12, 32, 34, 4, 2, 6 });
                events[9].eventCom = new Il2CppStructArray<byte>(new byte[] { 3, 255, 253 });
                break;
            case ("vd2", 0, 25): // Teien. Keep the wharf choice, both hull layouts and its return to the lake.
                Block(0, 3, 4, 19);
                Open(16, 1);
                Open(17, 1);
                FixBoatDecline(events[16], 46, 95);
                FixBoatDecline(events[17], 46, 95);
                Open(20, 1); // Use Kamandol's normal workshop door.
                break;
            case ("vb4", 0, 30): // Garan. Remove both the sentries and the wartime party setup.
                BlockRange(0, 9);
                Block(14, 15, 17);
                break;
            case ("vb2", 0, 36): // Kaku. Keep the free-sailing prompt on the original pier.
                Block(11, 21, 22, 34, 35);
                Open(8, 1);
                break;
            case ("vs2", 0, 26): // Shasarazade. The military landing and forced return use the same pier.
                BlockRange(0, 16);
                Block(18, 19);
                Open(17, 1);
                break;
            case ("vg1", 0, 51): // Kirov. Skip the scripted supply landing and its position reset.
                Block(0, 1, 2, 3, 5, 6);
                Open(4, 1);
                FixBoatDecline(events[43], 47, 13);
                break;
            case ("vd3", 0, 23): // Rikon. Use the stock river boat choice without starting the rapids quest.
                Block(0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 15);
                Open(7, 1, 1);
                var riverBoat = events[7];
                if (riverBoat.eventCom is not { Count: >= 4 } boat || boat[0] != 9 || boat[1] != 193 || boat[2] != 8)
                    throw new InvalidOperationException("Unrecognized Rikon boarding script.");
                riverBoat.eventCom = new Il2CppStructArray<byte>(boat.ToArray()[3..]);
                break;
            case ("va6", 0, 11): // Kwaba's central gate and the two approach cutscenes.
                Block(2, 3, 4, 5, 6);
                break;
            case ("va6", 1, 8): Block(7); break;
            case ("va6", 2, 7): Block(4); break;
            case ("ve4", 0, 28): // Lorimar. Run the native open-gate scenery and collision setup.
                BlockRange(0, 15);
                Block(18, 25);
                Open(26, 1);
                break;
            case ("vd7", 0, 28): // Northern Checkpoint. Leave its chest, recruits and both field exits.
                Block(3, 4, 5, 6, 15, 16, 17, 18, 19, 20);
                break;
            case ("vf1", 0, 14): // Dragons' Den. Allow the original choice to enter the cave.
                Block(0, 1, 2, 3);
                Open(11, 1);
                break;
            case ("vf1", 7, 5): // The interior has three story variants of the same westward passage.
                Block(2, 3);
                Open(4, 3);
                break;
            case ("vf1", 8, 17):
                BlockRange(0, 12);
                Open(13, 1);
                break;
            case ("va8", 5, 8): // Mt. Tigerwolf. Both mountain exits and the ordinary inn door.
                Block(2, 4, 5, 6, 7);
                Open(3, 1);
                break;
            case ("va8", 10, 15):
                Block(0, 2, 3, 4, 5, 6);
                break;
            case ("vc1", 5, 6): // Dwarf Trail ambush on the mountain road.
                Block(3, 4);
                break;
            case ("vc3", 0, 8): // Put the Dwarves' Vault guard at his spot beside the doorway.
                Block(2, 3, 4);
                Open(5, 1, 1);
                break;
            case ("vc6", 0, 27): // Pannu Yakuta's military blockade and arrival battle.
                BlockRange(5, 26);
                break;
            case ("vd5", 0, 11): // Soniere Prison. The real prison door has its own event.
                BlockRange(0, 5);
                break;
            case ("vd6", 0, 28): // Scarleticia. Keep the castle doors and remove the rose barrier.
                BlockRange(0, 18);
                Open(19, 1);
                break;
            case ("ve2", 0, 17): // Qlon's cave entrance and its open scenery.
                Block(0, 1, 13);
                Open(12, 1);
                Open(14, 1);
                break;
            case ("ve6", 0, 32): // Neclord's castle forecourt. Walk to the original entrance without the wedding scene.
                BlockRange(0, 23);
                BlockRange(26, 30);
                KeepCastleTransfer(25, 10, 2, 1, 31, 58);
                break;
            case ("ve3", 1, 7): // The return door normally starts the same scene in the forecourt.
                Block(3, 6);
                KeepCastleTransfer(4, 7, 5, 0, 39, 10);
                break;
            case ("vh1", 0, 20): // Moravia. The Griffith escort takes control in front of the gate.
                BlockRange(5, 19);
                break;
            case ("vf3", 0, 16): // Keep the fortress entrance and its recruit, bypass forced dragon travel.
                Block(0, 1, 2, 3, 4, 6, 13, 14);
                break;
            default: return false;
        }
        return true;

        void Block(params int[] indices)
        {
            foreach (int index in indices) Disable(index);
        }

        void BlockRange(int first, int last)
        {
            for (int index = first; index <= last; index++) Disable(index);
        }

        void Disable(int index)
        {
            var entry = events[index];
            entry.eventForm = new Il2CppStructArray<byte>(Never);
            if (entry.eventPut is { Count: > 0 }) entry.eventPut = new Il2CppStructArray<byte>(Never);
        }

        void Open(int index, int formFlags, int placementFlags = 0)
        {
            var entry = events[index];
            entry.eventForm = StripFlagTests(entry.eventForm, formFlags);
            if (placementFlags > 0) entry.eventPut = StripFlagTests(entry.eventPut, placementFlags);
        }

        void OpenStreetDoor(int index, byte row, bool removeLock = false)
        {
            var form = events[index].eventForm.ToArray();
            if (form.Length < 9 || form[0] != 11 || form[3] != 12 || form[4] != row || form[5] != row ||
                form[6] != 4 || form[7] != 0 || (removeLock && !form.AsSpan(8).StartsWith(new byte[] { 8, 5, 64, 6 })))
                throw new InvalidOperationException("Unrecognized Gregminster street door.");
            // Three building sprites cover their original trigger's edge. Allow the
            // adjoining walkable half-tile while still requiring the player to face the door.
            form[5]++;
            if (removeLock) form[8] = 6;
            events[index].eventForm = new Il2CppStructArray<byte>(form);
        }

        void KeepCastleTransfer(int index, int offset, byte village, byte floor, byte x, byte y)
        {
            var entry = events[index];
            var commands = entry.eventCom.ToArray();
            byte[] travel = { 3, 252, village, floor, x, y, 253 };
            if (!commands.AsSpan(offset).StartsWith(travel))
                throw new InvalidOperationException("Unrecognized Neclord's Castle door.");
            entry.eventCom = new Il2CppStructArray<byte>(commands[offset..]);
        }
    }

    private static void FixBoatDecline(GSD1.EVENT_WK entry, byte x, byte y)
    {
        // SIGN_B scans raw bytes for the selected label. In these stock menus FB
        // also occurs inside VILLAGEOUT FB, so No can execute its coordinates as a flag write.
        // Use FC as the label, as on the normal Kaku boat. Keep both menu entries and the transfer.
        const int choice = 18;
        byte[] expected = { 0x2F, 0x82, 0xFB, 0x42, 12, 3, 0xFB, 9, x, y, 0xFB, 0xFD };
        var commands = entry.eventCom.ToArray();
        if (commands.Length < choice + expected.Length || !commands.AsSpan(choice, expected.Length).SequenceEqual(expected))
            throw new InvalidOperationException("Unrecognized Lake Toran boat choice.");
        commands[choice + 2] = commands[choice + 10] = 0xFC;
        entry.eventCom = new Il2CppStructArray<byte>(commands);
    }

    private static Il2CppStructArray<byte> StripFlagTests(Il2CppStructArray<byte> original, int count)
    {
        var bytes = original.ToArray();
        int end = count * 3;
        if (end >= bytes.Length) throw new InvalidOperationException("Incomplete passage conditions.");
        for (int i = 0; i < end; i += 3)
            if (bytes[i] is not (7 or 8)) throw new InvalidOperationException("Unrecognized passage conditions.");
        // Preserve the remaining native position, input, placement data and terminator.
        return new Il2CppStructArray<byte>(bytes[end..]);
    }
}

// map_para_event reads the original VIL records, bypassing the patched working
// copy. It calls GoEventForm(index, 1) before running each startup command.
// Match both the original closed and open records before overriding gate setup.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryRoomStartup
{
    private static readonly byte[] SeekForm = { 7, 209, 16, 8, 209, 4, 11, 15, 23, 12, 14, 22, 6, 6, 6, 6, 6 };
    private static readonly byte[] SeekDragon = { 9, 209, 4, 41, 220, 1, 41, 209, 16, 16, 19, 17, 17, 128, 2, 26, 0, 66, 13, 78, 1, 3, 254, 14, 60, 253, 253, 253, 253, 253 };
    private static readonly byte[] SeekTrail = { 3, 1, 2, 9, 253, 253, 253, 253, 253 };

    internal static bool IsSeekValley(GSD1.EVENT_VL room) =>
        room.eventDat is { Count: 9 } entries && room.mapEventMax == 9 &&
        entries[0] is { flag1: 1027, image: 255, x: 254, y: 254 } &&
        entries[1] is { flag1: 1, image: 255, x: 0, y: 0 } exit &&
        exit.eventPut is not { Count: > 0 } &&
        ToranDiscoveryChest.BytesMatch(exit.eventForm, SeekForm) &&
        ToranDiscoveryChest.BytesMatch(exit.eventCom, SeekDragon) &&
        ToranDiscoveryChest.BytesMatch(entries[8].eventCom, SeekTrail);

    private sealed record Setup(int Count, byte Result, byte[] Form, byte[] Commands);
    private static readonly Setup LorimarClosed = new(28, 0, [8, 202, 1, 6, 6, 6, 6, 6],
        [48, 64, 254, 0, 42, 11, 15, 1, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup LorimarOpen = new(28, 1, [7, 202, 1, 6, 6, 6, 6, 6],
        [48, 64, 254, 1, 42, 11, 15, 0, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup Scarleticia = new(28, 1, [7, 197, 1, 6, 6, 6, 6, 6],
        [48, 15, 0, 15, 1, 15, 2, 15, 3, 15, 4, 15, 5, 15, 6, 15, 7, 15, 8, 15, 9,
            15, 10, 15, 11, 15, 12, 15, 13, 15, 14, 15, 15, 15, 16, 15, 17, 15, 18, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup QlonScene = new(17, 0, [17, 90, 7, 205, 1, 8, 205, 2, 6, 6, 6, 6, 6],
        [48, 58, 2, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup QlonOpen = new(17, 1, [7, 205, 2, 6, 6, 6, 6, 6],
        [48, 15, 0, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup SeekArrival = new(9, 0, [7, 220, 1, 8, 209, 16, 6, 6, 6, 6, 6],
        [48, 7, 128, 1, 19, 7, 128, 2, 253, 49, 253, 253, 253, 253, 253]);
    private static readonly Setup SeekReturn = new(9, 0, [7, 209, 16, 8, 209, 4, 6, 6, 6, 6, 6],
        [48, 7, 0, 1, 19, 7, 0, 2, 20, 49, 253, 253, 253, 253, 253]);
    private static readonly byte[] SeekStaging = { 48, 17, 128, 2, 7, 0, 1, 19, 7, 0, 2, 255, 7, 128, 1, 19, 7, 128, 2, 252, 38, 0, 2, 49, 253, 253, 253, 253, 253 };
    private static readonly Setup SeekFirst = new(9, 0, [7, 220, 1, 8, 209, 1, 8, 209, 16, 6, 6, 6, 6, 6], SeekStaging);
    private static readonly Setup SeekRepeat = new(9, 0, [7, 220, 1, 7, 209, 1, 8, 209, 16, 6, 6, 6, 6, 6], SeekStaging);
    private static readonly byte[] GuardianStaging = { 48, 52, 5, 2, 1, 22, 42, 1, 1, 28, 42, 35, 1, 22, 45,
        3, 1, 28, 45, 32, 1, 25, 45, 58, 0, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] KouanInn = { 48, 7, 128, 1, 12, 7, 128, 2, 15, 52, 3, 2, 2, 12, 18, 1, 2, 12, 12, 35, 0, 6, 12, 17, 128, 3, 17, 3, 1, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] KrazeSoldiers = { 48, 7, 1, 1, 9, 7, 1, 2, 10, 7, 2, 1, 13, 7, 2, 2, 9, 7, 3, 1, 16, 7, 3, 2, 10, 7, 4, 1, 11, 7, 4, 2, 16, 7, 5, 1, 14, 7, 5, 2, 13, 17, 1, 1, 17, 2, 1, 17, 3, 1, 17, 4, 1, 17, 5, 1, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] KrazeSentries = { 48, 7, 6, 1, 36, 7, 6, 2, 15, 7, 7, 1, 36, 7, 7, 2, 19, 90, 6, 1, 90, 7, 1, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] Pahn = { 48, 7, 0, 1, 27, 7, 0, 2, 22, 9, 14, 64, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] Lepant = { 48, 7, 1, 1, 26, 7, 1, 2, 8, 9, 14, 128, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] RikonInn = { 48, 7, 3, 1, 254, 7, 3, 2, 254, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] Island = { 48, 7, 128, 1, 23, 7, 128, 2, 254, 38, 0, 0, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] IslandScene = { 48, 58, 0, 58, 1, 38, 1, 4, 49, 253, 253, 253, 253, 253 };
    private static readonly byte[] Courtyard = { 48, 65, 16, 7, 128, 1, 138, 7, 128, 2, 254, 58, 4, 58, 5, 7, 5, 5, 38, 119, 9, 49, 253, 253, 253, 253, 253 };

    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, int __0, int __1, ref byte __result)
    {
        if (__1 != 1 ||
            ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            GSD1.OldSrcBase.global_work?.village_c is not { fm_party_data: { } party } room ||
            __instance.eventWK is not { flag1: 16 } entry) return;
        if (run.Liberation is null && __result != 0 &&
            ToranDiscoveryPassages.IsSettlementStorySetup(room.vil?.name, party.map_no, __0, entry))
        {
            __result = 0;
            return;
        }
        if (party.map_no == 0 && room.vil is { name: "ve4" or "vd6" or "ve2" or "vf2", eventData.Count: > 0 } asset &&
            asset.eventData[0] is { } original)
        {
            var setup = (asset.name, __0) switch
            {
                ("ve4", 25) => LorimarClosed,
                ("ve4", 26) => LorimarOpen,
                ("vd6", 19) => Scarleticia,
                ("ve2", 13) => QlonScene,
                ("ve2", 14) => QlonOpen,
                ("vf2", 3) => SeekArrival,
                ("vf2", 4) => SeekReturn,
                ("vf2", 5) => SeekFirst,
                ("vf2", 6) => SeekRepeat,
                _ => null
            };
            if (setup is not null && original.mapEventMax == setup.Count && original.eventDat?.Count == setup.Count &&
                entry is { image: 0, x: 0, y: 0 } && ToranDiscoveryChest.BytesMatch(entry.eventForm, setup.Form) &&
                ToranDiscoveryChest.BytesMatch(entry.eventCom, setup.Commands) &&
                (asset.name != "vf2" || IsSeekValley(original)))
                __result = setup.Result;
            return;
        }
        if (__result == 0) return;
        // map_para_event reads the original asset. The working copy alone
        // cannot stop it moving the prologue party onto the tower floor.
        if (run.Liberation is null && party.map_no == 10 && __0 == 9 &&
            room.vil is { name: "va4", eventData.Count: > 10 } tower &&
            tower.eventData[10] is { mapEventMax: 13, eventDat.Count: 13 } &&
            ToranIslandPassage.IsTowerSetup(entry))
        {
            __result = 0;
            return;
        }
        var expected = (room.vil?.name, party.map_no, __0) switch
        {
            // The guardian adapter starts combat with the current party. The stock
            // startup command tries to place the five original story actors first.
            ("vb5g", 1, 3) when run.Liberation is null && party is { area_no: 1 or 9, vil_no: 48 } &&
                entry is { image: 0, x: 0, y: 0 } &&
                ToranDiscoveryChest.BytesMatch(entry.eventForm, new byte[] { 7, 12, 64, 6, 6, 6, 6, 6 }) => GuardianStaging,
            ("vb3", 2, 9) => KouanInn,
            ("vb3", 5, 5) => KrazeSoldiers,
            ("vb3", 5, 11) => KrazeSentries,
            ("vb3", 9, 2) => Pahn,
            ("vb3", 9, 5) => Lepant,
            ("vd3", 4, 8) => RikonInn,
            ("va4", 0, 7) => Island,
            ("va4", 0, 8 or 11) => IslandScene,
            ("vaa", 0, 22 or 24) => Courtyard,
            _ => null
        };
        if (expected is null || !ToranDiscoveryChest.BytesMatch(entry.eventCom, expected)) return;
        __result = 0;
        run.Runtime.Trace($"TORAN DISCOVERY skipped story setup in {room.vil?.name}/{party.map_no} event {__0}.");
    }
}
