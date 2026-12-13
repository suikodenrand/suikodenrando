extern alias GSD1;

using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryPassages
{
    // The map initialization interpreter reads these records from the asset,
    // so it also needs to skip the original cutscene setup on older saves.
    internal static bool IsSettlementStorySetup(string? village, int map, int index, GSD1.EVENT_WK entry)
    {
        byte[]? form = (village, map, index) switch
        {
            ("ve2", 22, 7) => [7, 205, 2, 8, 205, 4, 6, 6, 6, 6, 6],
            ("ve2", 22, 8) => [7, 205, 8, 8, 205, 16, 6, 6, 6, 6, 6],
            ("ve2", 22, 9) => [7, 205, 16, 6, 6, 6, 6, 6],
            ("vb6", 6, 8) => [8, 16, 1, 7, 15, 64, 6, 6, 6, 6, 6],
            ("vb6", 6, 28) => [8, 17, 16, 7, 17, 4, 6, 6, 6, 6, 6],
            ("vi1", 0, 18) => [7, 205, 4, 8, 211, 1, 6, 6, 6, 6, 6],
            ("vi1", 0, 19) => [7, 205, 4, 6, 6, 6, 6, 6],
            ("vi1", 0, 20) => [7, 211, 8, 8, 211, 16, 6, 6, 6, 6, 6],
            ("vi1", 3, 9) => [7, 211, 64, 8, 211, 128, 6, 6, 6, 6, 6],
            _ => null
        };
        return form is not null && entry is { flag1: 16, image: 0, x: 0, y: 0, eventCom.Count: > 1 } &&
            entry.eventCom[0] == 48 && ToranDiscoveryChest.BytesMatch(entry.eventForm, form);
    }

    private static void PrepareSevenSealsSettlements(string village, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        if (events is null || events.Count != room.mapEventMax) return;
        switch (village, map, events.Count)
        {
            case ("ve2", 22, 11) when events[0] is { flag1: 3, image: 35, x: 254, y: 254, eventCom.Count: >= 150 } portal &&
                ToranDiscoveryChest.BytesMatch(portal.eventForm, [7, 205, 2, 8, 205, 4, 11, 20, 26, 12, 48, 49, 6, 6, 6, 6, 6]) &&
                portal.eventCom.ToArray().AsSpan(142).StartsWith(new byte[] { 3, 250, 8, 0, 0, 23, 23, 253 }) &&
                events[4] is { flag1: 0, x: 0, y: 0, eventCom.Count: 301 } sword &&
                ToranDiscoveryChest.BytesMatch(sword.eventForm, [7, 205, 8, 8, 205, 16, 11, 22, 24, 12, 35, 37, 6, 6, 6, 6, 6]):
                // The sword scenery starts at (22,36). Face it and use the
                // native Decide button from the path below the sword.
                UseTransfer(sword, [11, 22, 24, 12, 37, 39, 4, 0, 3, 6], [3, 250, 8, 0, 0, 23, 35, 253]);
                Disable(0, 1, 2, 3, 7, 8, 9);
                break;
            case ("vi1", 0, 28) when events[0] is { flag1: 3, image: 8, x: 23, y: 33 } villageScene &&
                ToranDiscoveryChest.BytesMatch(villageScene.eventForm, [7, 205, 4, 8, 211, 1, 6, 6, 6, 6, 6]) &&
                ToranDiscoveryChest.BytesMatch(events[23].eventCom, [17, 128, 0, 14, 10, 5, 3, 1, 19, 27, 253, 253, 253, 253, 253]) &&
                ToranDiscoveryChest.BytesMatch(events[25].eventCom, [17, 128, 0, 14, 10, 5, 3, 2, 19, 27, 253, 253, 253, 253, 253]) &&
                ToranDiscoveryChest.BytesMatch(events[27].eventCom, [17, 128, 0, 3, 3, 19, 40, 253, 253, 253, 253, 253]):
                // Return to the lower cave path, on the exit side of the stairs.
                UseTransfer(villageScene, [11, 22, 24, 12, 32, 32, 4, 0, 6], [3, 250, 4, 1, 22, 23, 51, 253]);
                Disable(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 18, 19, 20, 22, 24, 26);
                foreach (int resident in new[] { 12, 13, 14 })
                    events[resident].eventPut = StripFlagTests(events[resident].eventPut, 2);
                // The stock door rectangles end inside the building sprites.
                // Keep the original destinations and use their paved approaches.
                OpenPastDoor(23, 11, 13, 49, 1, 27);
                OpenPastDoor(25, 36, 38, 56, 2, 27);
                OpenPastDoor(27, 45, 47, 29, 3, 40);
                // The Boar Orb's lower clearing is disconnected from the village lane.
                MovePastChest(21, 8, 66, 187, 2, 18, 57);
                break;
            case ("vi1", 1, 1) when ToranDiscoveryChest.BytesMatch(events[0].eventCom, [3, 0, 12, 47, 253, 253, 253, 253, 253]):
                events[0].eventCom = new(new byte[] { 3, 0, 12, 50, 253 });
                break;
            case ("vi1", 2, 3) when ToranDiscoveryChest.BytesMatch(events[2].eventCom, [3, 0, 37, 54, 253, 253, 253, 253, 253]):
                events[2].eventCom = new(new byte[] { 3, 0, 37, 57, 253 });
                // The resident blocks the narrow approach to the Champion's Orb.
                MovePastChest(1, 27, 9, 186, 128, 27, 19);
                break;
            case ("vi1", 3, 12) when ToranDiscoveryChest.BytesMatch(events[10].eventCom, [3, 0, 46, 25, 253, 253, 253, 253, 253]):
                // Keep the ordinary shrine exit and chest. The inner passage
                // leads to the second version of the story scene.
                Disable(0, 1, 2, 3, 4, 5, 6, 7, 9, 11);
                events[10].eventCom = new(new byte[] { 3, 0, 46, 30, 253 });
                break;
            case ("vb6", 6, 36) when events[33] is { flag1: 7, image: 154, x: 27, y: 18 } &&
                events[34] is { flag1: 7, image: 154, x: 34, y: 29 } &&
                events[35] is { flag1: 7, image: 153, x: 8, y: 24 }:
                // The late-story flag selects the permanent village residents.
                // Enable their native conversations on the room copy alone.
                Disable(5);
                for (int scene = 7; scene <= 32; scene++) Disable(scene);
                foreach (int resident in new[] { 33, 34, 35 })
                    OpenKoboldResident(resident, placement: true);
                break;
            case ("vb6", 11, 3) when events[1] is { flag1: 3, image: 80, x: 23, y: 10 } gon &&
                ToranDiscoveryChest.BytesMatch(gon.eventPut, [17, 80, 7, 19, 8, 6, 255, 0, 6, 6, 6, 6]):
                // Retain the native membership exclusion and party requirement.
                gon.eventPut = new(new byte[] { 17, 80, 6, 255, 0, 6, 6, 6, 6 });
                break;
            case ("vb6", 12, 9) when events[1] is { flag1: 3, image: 153, x: 31, y: 23 } &&
                events[3] is { flag1: 3, image: 65, x: 16, y: 23 } fuSuLu &&
                events[5] is { flag1: 3, image: 51, x: 19, y: 8 }:
                OpenKoboldResident(1, placement: true);
                OpenKoboldResident(2);
                OpenKoboldResident(3, placement: true);
                OpenKoboldResident(5, placement: true);
                MoveFuSuLu(fuSuLu);
                break;
            case ("vb6", 13, 3) when events[1] is { flag1: 3, image: 154, x: 23, y: 11 } &&
                events[2] is { flag1: 2, x: 23, y: 15 }:
                OpenKoboldResident(1, placement: true);
                OpenKoboldResident(2);
                break;
        }

        void Disable(params int[] indices)
        {
            foreach (int index in indices)
            {
                var entry = events[index];
                entry.eventForm = new(Never);
                if (entry.eventPut is { Count: > 0 }) entry.eventPut = new(Never);
            }
        }

        void OpenPastDoor(int index, byte left, byte right, byte y, byte destination, byte arrivalY)
        {
            var entry = events[index];
            entry.eventForm = new(new byte[] { 11, left, right, 12, y, y, 4, 0, 6 });
            entry.eventCom = new(new byte[] { 3, destination, 19, arrivalY, 253 });
        }

        void MovePastChest(int index, int oldX, int oldY, byte bank, byte mask, ushort x, ushort y)
        {
            var entry = events[index];
            if (entry is not { flag1: 32, image: 0 } || entry.x != oldX || entry.y != oldY ||
                !ToranDiscoveryChest.BytesMatch(entry.eventPut, [8, bank, mask, 6, 0, 6, 6, 6, 6]) ||
                !ToranDiscoveryChest.BytesMatch(entry.eventForm, [8, bank, mask, 5, 6, 6, 6, 6, 6])) return;
            // Native drawing and interaction both use the coordinates on this record.
            entry.x = x;
            entry.y = y;
        }

        void OpenKoboldResident(int index, bool placement = false)
        {
            var entry = events[index];
            if (HasKoboldChapterGate(entry.eventForm))
                entry.eventForm = StripFlagTests(entry.eventForm, 1);
            if (placement && HasKoboldChapterGate(entry.eventPut))
                entry.eventPut = StripFlagTests(entry.eventPut, 1);
        }
    }

    private static bool HasKoboldChapterGate(Il2CppStructArray<byte> bytes) =>
        bytes is { Count: > 3 } && bytes[0] == 7 && bytes[1] == 19 && bytes[2] == 8;

    private static void MoveFuSuLu(GSD1.EVENT_WK actor)
    {
        // The stock square is behind the dining-room wall. His accepted
        // branch walks along the old departure route before hiding the actor.
        // Skip the move and its wait without shifting either choice target.
        const int departure = 126;
        byte[] walkAndWait = [50, 1, 1, 7, 2, 15, 5, 51];
        if (actor.eventCom is not { Count: >= departure + 11 } script) return;
        var commands = script.ToArray();
        if (!commands.AsSpan(departure).StartsWith(walkAndWait) ||
            !commands.AsSpan(departure + walkAndWait.Length).StartsWith(new byte[] { 58, 1, 253 })) return;
        Array.Fill(commands, NoOperation, departure, walkAndWait.Length);
        actor.eventCom = new(commands);
        actor.x = 27;
        actor.y = 9;
    }

    private static void UseTransfer(GSD1.EVENT_WK entry, byte[] form, byte[] commands)
    {
        entry.flag1 = 0;
        entry.image = entry.x = entry.y = 0;
        entry.eventPut = new(Array.Empty<byte>());
        entry.eventForm = new(form);
        entry.eventCom = new(commands);
    }
}
