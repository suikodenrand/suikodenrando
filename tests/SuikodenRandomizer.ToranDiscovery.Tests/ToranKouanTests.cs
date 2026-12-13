using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using static ToranPassageTests;

internal static class ToranKouanTests
{
    private static void Check(bool condition, string error)
    {
        if (!condition) throw new InvalidOperationException(error);
    }

    private static bool Hidden(EVENT_WK entry) =>
        entry.eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 }) &&
        (entry.eventPut.Count == 0 || entry.eventPut.SequenceEqual(new byte[] { 7, 0, 0, 6 }));

    private static bool Transfers(EVENT_WK entry, byte room, byte x, byte y) =>
        entry.eventCom.ToArray().AsSpan().IndexOf(new byte[] { 3, room, x, y, 253 }) >= 0;

    internal static void CheckDoors(EVENT_VL? street = null)
    {
        if (street is null)
        {
            street = new() { eventDat = Enumerable.Range(0, 21).Select(_ => new EVENT_WK()).ToList() };
            street.eventDat[5].eventForm = new([11, 49, 51, 12, 20, 20, 4, 0, 6]);
            street.eventDat[5].eventCom = new([17, 128, 0, 14, 10, 2, 3, 5, 45, 38, 253, 253, 253, 253, 253]);
            street.eventDat[7].eventForm = new([7, 14, 16, 11, 11, 13, 12, 47, 47, 4, 0, 6]);
            street.eventDat[7].eventCom = new([17, 128, 0, 14, 10, 2, 65, 7, 65, 52, 3, 20, 39, 38, 253, 253, 253, 253, 253]);
            street.eventDat[9].eventForm = new([8, 13, 64, 11, 44, 52, 12, 23, 23, 4, 0, 6]);
            street.eventDat[11] = new() { flag1 = 3, image = 121, x = 50, y = 20, eventPut = new([6, 255, 0, 6]) };
            street.eventDat[12] = new() { flag1 = 3, image = 44, x = 12, y = 49, eventPut = new([6, 255, 0, 6]) };
        }
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        try
        {
            for (int i = 0; i < 2; i++)
            {
                var room = Visit("vb3", 0, street).eventDat;
                Check(run.Runtime.Error is null && At(room[7], 12, 47, 0) && At(room[7], 12, 48, 0) &&
                    !At(room[7], 12, 49, 0) && !At(room[7], 12, 48, 2) && Transfers(room[7], 20, 39, 38) &&
                    Hidden(room[8]) && Hidden(room[12]), "Lepant's entrance is locked, obstructed or immediately reenters.");
                Check(Hidden(room[4]) && At(room[5], 50, 20, 0) && !At(room[5], 50, 21, 0) &&
                    Transfers(room[5], 5, 45, 38) && Enumerable.Range(9, 3).All(j => Hidden(room[j])),
                    "The commander’s entrance is blocked by sentries or lost its transition.");
            }
            run.OpenWorld = false;
            var story = Visit("vb3", 0, street).eventDat;
            Check(!At(story[7], 12, 47, 0) && At(story[9], 50, 23, 0) && !Hidden(story[11]),
                "Opening Kouan modified the original story gates.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    internal static void Replay(Dictionary<(string, int), EVENT_VL> rooms)
    {
        CheckDoors(rooms[("vb3", 0)]);
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        try
        {
            int chests = 0;
            foreach (var map in new[] { 2, 5, 6, 7, 8, 9, 11, 12, 13, 14, 15, 17, 20, 28, 29, 30 })
            {
                var source = rooms[("vb3", map)];
                var copy = Visit("vb3", map, source).eventDat;
                Check(run.Runtime.Error is null, $"Kouan room {map} failed to load.");
                for (int i = 0; i < source.eventDat.Count; i++)
                {
                    var original = source.eventDat[i];
                    if (original.flag1 == 32)
                    {
                        chests++;
                        Check(copy[i].eventForm == original.eventForm && copy[i].eventCom == original.eventCom,
                            $"Lost a Kouan chest at {map}/{i}.");
                    }
                    if (original.flag1 != 16) continue;
                    var driver = new Event_c { eventWK = original };
                    byte enabled = 1;
                    ToranDiscoveryRoomStartup.Postfix(driver, i, 1, ref enabled);
                    Check(enabled == (map is 2 or 5 or 9 ? 0 : 1), $"Incorrect Kouan room setup at {map}/{i}.");
                    run.OpenWorld = false;
                    enabled = 1;
                    ToranDiscoveryRoomStartup.Postfix(driver, i, 1, ref enabled);
                    Check(enabled == 1, "A native Kouan story initializer was blocked.");
                    run.OpenWorld = true;
                }
                bool safe = map switch
                {
                    2 => Hidden(copy[7]) && copy[10].image == 47 && copy[10].eventCom == source.eventDat[10].eventCom,
                    5 => Transfers(copy[1], 0, 50, 21) && Transfers(copy[2], 6, 37, 19) && Transfers(copy[3], 7, 9, 12) &&
                        Hidden(copy[6]) && Hidden(copy[14]) && Hidden(copy[15]),
                    7 => Transfers(copy[0], 5, 9, 8) && Transfers(copy[1], 8, 27, 26) && Transfers(copy[2], 9, 27, 26) &&
                        Enumerable.Range(3, 5).All(i => Hidden(copy[i])),
                    9 => Transfers(copy[0], 7, 47, 21) && Hidden(copy[6]) && Hidden(copy[8]) && Hidden(copy[15]),
                    11 => Transfers(copy[1], 0, 29, 45),
                    20 => Hidden(copy[1]) && At(copy[2], 39, 42, 2) && Transfers(copy[2], 0, 12, 49) &&
                        Transfers(copy[0], 13, 45, 35) && Transfers(copy[3], 28, 21, 59) && Hidden(copy[8]),
                    30 => Transfers(copy[0], 29, 19, 7) && Hidden(copy[1]),
                    _ => true
                };
                Check(safe, $"A story encounter or missing exit still blocks Kouan room {map}.");
            }
            Check(chests == 11, "Missing Kouan treasure.");
            Console.WriteLine("Kouan front doors, exits, roof landing, original recruitment and all 11 chests passed.");

            for (int visit = 0; visit < 2; visit++)
            {
                var hall = Visit("vb3", 13, rooms[("vb3", 13)]).eventDat;
                var robots = Visit("vb3", 17, rooms[("vb3", 17)]).eventDat;
                Check(At(hall[2], 25, 33, 1) && Transfers(hall[2], 17, 5, 28) &&
                    At(robots[0], 3, 28, 3) && Transfers(robots[0], 13, 24, 33) &&
                    At(robots[1], 19, 7, 0) && Transfers(robots[1], 13, 35, 11),
                    "The robot maze entrance or one of its exits changed.");
                foreach (var (x, y) in new[] { (5, 28), (19, 9) })
                {
                    Check(Enumerable.Range(3, 5).All(i => !At(robots[i], x, y, 0, tirMembership: 0)),
                        "With Tir absent, a robot's empty script still takes control on arrival.");
                }
                CheckNativePuzzle(rooms[("vb3", 17)], robots, 3, 11, 7);
                Check(At(robots[11], 5, 16, 0) && Transfers(robots[11], 13, 24, 33),
                    "The native robot trap can no longer send the party back to the hall.");

                var roulette = Visit("vb3", 28, rooms[("vb3", 28)]).eventDat;
                Check(At(roulette[0], 21, 62, 2) && Transfers(roulette[0], 20, 9, 39) &&
                    At(roulette[1], 21, 5, 0) && Transfers(roulette[1], 29, 19, 28),
                    "The roulette room lost its return or onward exit.");
                CheckNativePuzzle(rooms[("vb3", 28)], roulette, 2, 6);
            }
            run.OpenWorld = false;
            var originalRobots = Visit("vb3", 17, rooms[("vb3", 17)]).eventDat;
            Check(At(originalRobots[3], 5, 28, 0, tirMembership: 0), "The original story robot form changed.");
            Console.WriteLine("Both robot maze entries leave movement free with Tir absent. Robot traps, roulette and exits passed.");
        }
        finally { ToranCampaign.Current = previous; }
    }

    private static void CheckNativePuzzle(EVENT_VL source, List<EVENT_WK> working, int first, int last, int lastRobot = -1)
    {
        for (int i = first; i <= last; i++)
        {
            var original = source.eventDat[i];
            var entry = working[i];
            Check((entry.flag1, entry.image, entry.x, entry.y) == (original.flag1, original.image, original.x, original.y) &&
                entry.eventPut == original.eventPut && entry.eventCom == original.eventCom &&
                (i <= lastRobot ? entry.eventForm.SequenceEqual(new byte[] { 17, 8, 5, 6 }) : entry.eventForm == original.eventForm),
                $"Lepant puzzle record {i} changed in the working copy.");
        }
    }
}
