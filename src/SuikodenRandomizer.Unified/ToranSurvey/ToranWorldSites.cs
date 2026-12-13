using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Core.Scenes;

namespace SuikodenRandomizer.AvatarPlugin;

// Original check numbers remain stable for stored discovery visits and seal locations.
internal static class ToranWorldSites
{
    internal static readonly RecruitmentSceneDefinition[] RewardScenes =
        { Scene("vb4:0:10"), Scene("vb2:5:10"), Scene("vb6:8:1") };
    private static RecruitmentSceneDefinition Scene(string key) =>
        RecruitmentSceneRegistry.ByKey(key) ?? throw new InvalidOperationException("Unknown recruit event " + key);

    internal enum Location { Other, GreatForest, Seifu, Tigerwolf }
    internal readonly record struct ChestSite(int Check, Location Place, byte Map, int X, int Y, byte Flag, byte Mask);

    // Both openings on map 2 and all three branches on map 4 have their own native collection bit.
    internal static readonly ChestSite[] Chests =
    {
        new(3, Location.GreatForest, 2, 18, 19, 174, 0x10), new(4, Location.GreatForest, 2, 29, 42, 174, 0x20),
        new(5, Location.GreatForest, 4, 24, 5, 174, 0x40), new(6, Location.GreatForest, 4, 10, 22, 174, 0x80),
        new(7, Location.GreatForest, 4, 33, 25, 175, 0x01),
        new(8, Location.Seifu, 1, 56, 14, 170, 0x02), new(9, Location.Tigerwolf, 0, 32, 16, 171, 0x02)
    };

    internal readonly record struct Keeper(int Id, string Village, int Map, int RoomSize, int X, int Y, byte Image, byte Facing)
    {
        internal int Event => RoomSize;
    }

    // Each sprite is a four-direction human already available in that map's
    // HITO_DATA and OPD tables. The numbers are image IDs, never actor slots.
    // Verify these alongside the shared footprints in verify_recruit_sites.py.
    private static readonly Dictionary<(string Village, int Map), byte[]> KeeperSprites = new()
    {
        [("va3", 0)] = [119, 125, 136],
        [("va3", 5)] = [130],
        [("va3", 8)] = [136],
        [("va5", 0)] = [125, 128],
        [("va5", 1)] = [119],
        [("va5", 2)] = [125, 129, 130],
        [("va5", 3)] = [130, 136],
        [("va7", 0)] = [114],
        [("va7", 9)] = [114],
        [("vb1", 0)] = [125, 127, 128, 129],
        [("vb1", 2)] = [131],
        [("vb1", 3)] = [130, 136],
        [("vb1", 4)] = [125, 126, 136],
        [("vb1", 5)] = [125, 127, 128],
        [("vb2", 0)] = [125, 132],
        [("vb2", 1)] = [129],
        [("vb2", 5)] = [125],
        [("vb3", 0)] = [125],
        [("vb3", 1)] = [125, 129],
        [("vb3", 2)] = [129],
        [("vb3", 3)] = [130],
        [("vb3", 4)] = [131],
        [("vb6", 0)] = [136, 148],
        [("vb6", 7)] = [146, 148],
        [("vb6", 10)] = [146],
        [("vc2", 0)] = [149, 151],
        [("vc2", 3)] = [151],
        [("vc2", 6)] = [151],
        [("vc2", 8)] = [149, 151],
        [("vc3", 0)] = [152],
        [("vc4", 1)] = [143, 144],
        [("vc6", 2)] = [137],
        [("vd1", 0)] = [119, 127, 136],
        [("vd2", 0)] = [119, 126, 136],
        [("vd2", 3)] = [119],
        [("vd2", 4)] = [119],
        [("vd3", 0)] = [125, 129, 148],
        [("vd3", 1)] = [119],
        [("vd3", 2)] = [119],
        [("ve1", 0)] = [125, 132, 148],
        [("ve1", 2)] = [119, 129],
        [("ve1", 3)] = [119, 125],
        [("ve1", 4)] = [125],
        [("ve1", 5)] = [129],
        [("ve6", 0)] = [125, 148],
        [("vf1", 0)] = [159],
        [("vf3", 1)] = [159, 160],
        [("vg1", 0)] = [119, 125, 126, 130],
    };

    internal static Keeper[] PlanKeepers(string seed) => PlanKeepers(seed, new LiberationSealPlan(seed), PlanRecruits(seed));

    internal static Keeper[] PlanKeepers(string seed, LiberationSealPlan seals, RecruitSite[] recruits)
    {
        // Reserve even dormant alternate meetings so the keeper never moves
        // after a recruitment, a save/load or the seventh seal. Choose areas
        // before rooms to give smaller settlements the same chance.
        var occupied = recruits.Select(r => (r.Village, r.Map)).ToHashSet();
        var available = Rooms.Where(r => KeeperSprites.ContainsKey((r.Village, r.Map)) && !occupied.Contains((r.Village, r.Map)))
            .GroupBy(r => Area(r.Village)).Select(g => g.ToArray()).ToList();
        var random = new OpenWorldRecruitRoll(seed, CombatCatalog.TirId, "seal-keepers-v1");
        var result = new List<Keeper>(4);
        for (int id = 0; id < LiberationSealPlan.ContactCount; id++)
        {
            if (seals.Contact(id).Stars == 0) continue;
            int index = random.Next(available.Count);
            var area = available[index];
            available.RemoveAt(index);
            var room = area[random.Next(area.Length)];
            var square = room.Squares[random.Next(room.Squares.Length)];
            var images = KeeperSprites[(room.Village, room.Map)];
            result.Add(new(id, room.Village, room.Map, room.Size, square.X, square.Y,
                images[random.Next(images.Length)], (byte)random.Next(4)));
        }
        return result.ToArray();
    }

    internal readonly record struct Local(Keeper Actor, string Item);

    // Keep the existing seed streams and room reservations intact. The first
    // traveler lives in the imperial foothills, the second in a forest settlement
    // and the last in the port on Lake Toran. None requires the key they discuss.
    internal static Local[] PlanLocals(string seed, LiberationSealPlan seals, RecruitSite[] recruits, Keeper[] keepers)
    {
        if (seals.Travel != SealTravel.Progressive) return Array.Empty<Local>();
        var occupied = recruits.Select(r => (r.Village, r.Map)).Concat(keepers.Select(k => (k.Village, k.Map))).ToHashSet();
        var available = Rooms.Where(r => KeeperSprites.ContainsKey((r.Village, r.Map)) &&
            !occupied.Contains((r.Village, r.Map))).ToArray();

        Local Pick(int id, string item, params string[] villages)
        {
            var random = new OpenWorldRecruitRoll(seed, CombatCatalog.TirId, "local-rumor-v1." + item);
            var pool = available.Where(r => villages.Contains(r.Village)).ToArray();
            // Sarady has four suitable rooms and reserves at most two for
            // fighters and one for a keeper. It is still north of the barrier.
            if (pool.Length == 0 && item == SealJourney.Pass)
                pool = available.Where(r => r.Village == "va5").ToArray();
            var room = pool[random.Next(pool.Length)];
            var square = room.Squares[random.Next(room.Squares.Length)];
            var images = KeeperSprites[(room.Village, room.Map)];
            return new(new(id, room.Village, room.Map, room.Size, square.X, square.Y,
                images[random.Next(images.Length)], (byte)random.Next(4)), item);
        }

        return
        [
            Pick(0, SealJourney.Pass, seals.TravelKeys[SealJourney.Pass].AreaName == "Mt. Seifu" ? "va7" : "va5", "va3"),
            Pick(1, SealJourney.Boat, "vb6"),
            Pick(2, SealJourney.Flight, "vb2")
        ];
    }

    // Story joins and paired recruits are handled by a single explicit offer.
    // Keep this set separate from local fighters whose native quests still work.
    internal static readonly int[] StoryRoles =
    {
        0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 12, 13, 14, 15, 16, 17, 18, 19, 21, 23, 25,
        26, 28, 29, 30, 31, 32, 33, 35, 36, 37, 38, 39, 41, 42, 43, 45, 48, 49, 63, 75
    };

    // These local offers require inaccessible plot flags, HQ staff or a larger
    // roster than the 75 fighters in Open World. Leave their native scripts
    // available too. Everyone else has an alternate meeting at seven seals.
    private static readonly int[] BlockedByStory = { 11, 40, 51, 62, 65, 68, 80, 81, 101, 107 };
    internal readonly record struct RecruitSite(int Role, bool Late, string Village, int Map, int RoomSize,
        int Event, int X, int Y, int MessageId, byte Facing);
    internal const int FortressChallengeX = 27, FortressChallengeY = 8;
    internal static readonly RecruitSite[] FortressRecruits =
    {
        new(11, false, "vb8", 1, 10, 1, 23, 20, 1034000001, 0),
        new(41, false, "vb8", 1, 10, 8, 27, 18, 1034000001, 0),
        new(43, false, "vb8", 1, 10, 9, 17, 21, 1034000001, 0)
    };
    private readonly record struct Script(int Index, int Image, int X = 254, int Y = 254);
    private readonly record struct Square(int X, int Y);
    private sealed record Room(string Village, int Map, int Size, int MessageId, Square[] Squares);

    // The old placement table reused these dormant story actors. Suppress them
    // independently of the new locations, including when loading an older run.
    private static readonly (string Village, int Map, int Size, Script[] Slots)[] OldScenes =
    {
        ("va4", 3, 10, [new(6, 2), new(8, 1)]),
        ("va4", 10, 13, [new(3, 26), new(5, 2)]),
        ("va5", 1, 16, [new(8, 1), new(9, 2)]),
        ("va6", 0, 11, [new(7, 117)]),
        ("va7", 0, 7, [new(2, 114)]),
        ("vb1", 0, 17, [new(9, 121), new(10, 121), new(11, 121)]),
        ("vb1", 5, 27, [new(20, 121), new(21, 121)]),
        ("vb2", 0, 36, [new(21, 32, 17, 65), new(22, 38, 19, 66)]),
        ("vb2", 2, 2, [new(1, 17, 33, 17)]),
        ("vb2", 5, 12, [new(3, 3, 14, 11)]),
        ("vb3", 0, 21, [new(15, 15, 31, 42), new(18, 30, 48, 23)]),
        ("vb3", 2, 16, [new(1, 30)]),
        ("vb4", 0, 30, [new(0, 35, 45, 14), new(2, 2, 41, 14), new(3, 6, 39, 17), new(6, 17, 35, 14)]),
        ("vb6", 6, 36, [new(11, 9), new(12, 75), new(13, 21), new(16, 121)]),
        ("vc1", 8, 3, [new(2, 14)]),
        ("vc4", 0, 9, [new(6, 36), new(7, 9)]),
        ("vc4", 1, 16, [new(10, 138), new(11, 143), new(12, 143)]),
        ("vc6", 0, 27, [new(12, 9), new(13, 75), new(14, 155), new(15, 156)]),
        ("vd3", 0, 23, [new(8, 35), new(9, 17), new(10, 2), new(3, 20)]),
        ("vd5", 0, 11, [new(0, 122, 35, 18), new(4, 122, 42, 18)]),
        ("vd6", 0, 28, [new(3, 6), new(4, 1), new(5, 3), new(6, 75), new(7, 35)]),
        ("vd7", 0, 28, [new(4, 42, 33, 12), new(7, 121, 255, 255), new(8, 27, 255, 255), new(9, 115, 255, 255), new(11, 21, 255, 255)]),
        ("ve2", 0, 17, [new(2, 90)]),
        ("ve2", 1, 16, [new(5, 1, 255, 255), new(6, 35, 255, 255)]),
        ("ve4", 0, 28, [new(9, 27), new(10, 1), new(11, 23), new(12, 23)]),
        ("ve6", 0, 32, [new(1, 63), new(18, 121), new(23, 33)]),
        ("vf1", 0, 14, [new(4, 50)]),
        ("vf3", 0, 16, [new(4, 29, 255, 255), new(6, 29, 25, 42)]),
        ("vg1", 0, 51, [new(0, 32, 42, 58), new(1, 5, 20, 60), new(2, 13, 39, 64), new(3, 24)]),
        ("vg3", 1, 9, [new(2, 5, 45, 18)]),
        ("vh1", 0, 20, [new(5, 122, 28, 15), new(6, 122, 34, 15), new(8, 122, 31, 22)]),
    };

    internal static IEnumerable<(int Index, int Image, int X, int Y)> SkippedScripts(string village, int map, int count)
    {
        foreach (var scene in OldScenes)
            if (scene.Village == village && scene.Map == map && scene.Size == count)
                foreach (var slot in scene.Slots)
                    yield return (slot.Index, slot.Image, slot.X, slot.Y);
    }

    // One appended actor per room. Each candidate has an approach from an
    // entrance and space to walk past it. Include animated scenery, resident
    // actors, chests and transfers when checking the two-cell footprint.
    // Recheck exported terrain with tools/s1_open_world/verify_recruit_sites.py.
    // MessageId is the argument to GetSystemText for sce_msg[0].ids[0],
    // before the language table resolves aliases. For example, Mt. Tigerwolf
    // requests 1009000002 even though English reuses the text of 1006000023.
    private static readonly Room[] Rooms =
    {
        new("va2", 1, 4, 1003000074, [new(13, 24), new(31, 21), new(30, 27), new(19, 19), new(33, 15)]),
        new("va2", 2, 3, 1003000074, [new(15, 42), new(14, 31), new(30, 29), new(24, 30), new(18, 13), new(16, 19), new(28, 41)]),
        new("va2", 4, 12, 1003000074, [new(28, 18), new(27, 38), new(13, 18), new(25, 32), new(9, 11), new(20, 19), new(9, 43)]),
        new("va2", 5, 3, 1003000074, [new(34, 37), new(32, 12), new(15, 32), new(14, 41), new(14, 15), new(28, 33), new(17, 9)]),
        new("va2", 6, 4, 1003000074, [new(3, 16), new(25, 21), new(38, 26), new(3, 24), new(36, 13), new(32, 25), new(22, 15)]),
        new("va2", 7, 6, 1003000074, [new(32, 27), new(20, 27), new(21, 10), new(31, 21), new(21, 16), new(26, 27)]),
        new("va2", 8, 2, 1003000074, [new(18, 21), new(20, 10), new(31, 15), new(32, 21), new(25, 24), new(25, 17), new(18, 27)]),
        new("va2", 9, 3, 1003000074, [new(32, 27), new(27, 21), new(15, 25), new(23, 27), new(18, 19), new(27, 10), new(21, 12)]),
        new("va2", 10, 3, 1003000074, [new(16, 26), new(29, 21), new(28, 14), new(15, 18), new(32, 27), new(22, 26), new(30, 9)]),
        new("va3", 0, 20, 1004000088, [new(58, 41), new(44, 68), new(4, 39), new(43, 85), new(72, 85), new(38, 72), new(60, 83)]),
        new("va3", 3, 2, 1004000088, [new(43, 39), new(25, 42), new(47, 25), new(14, 43), new(19, 36), new(55, 41), new(9, 25)]),
        new("va3", 4, 3, 1004000088, [new(12, 25), new(12, 18), new(43, 22), new(30, 19), new(5, 17), new(32, 25), new(37, 18)]),
        new("va3", 5, 3, 1004000088, [new(17, 31), new(18, 24), new(28, 24), new(31, 31), new(11, 31), new(33, 18), new(15, 18)]),
        new("va3", 7, 3, 1004000088, [new(22, 38), new(7, 38), new(39, 16), new(6, 31), new(12, 22), new(14, 35), new(31, 22)]),
        new("va3", 8, 3, 1004000088, [new(5, 15), new(6, 26), new(26, 25), new(16, 10), new(26, 13), new(13, 22)]),
        new("va4", 1, 2, 1005000006, [new(37, 42), new(29, 48), new(50, 30), new(38, 35), new(14, 20), new(20, 18), new(44, 29)]),
        new("va4", 2, 3, 1005000006, [new(16, 36), new(21, 28), new(35, 14), new(15, 30)]),
        new("va4", 3, 10, 1005000006, [new(27, 26), new(34, 17), new(16, 35), new(17, 25), new(7, 24), new(22, 25)]),
        new("va4", 4, 2, 1005000006, [new(33, 24), new(28, 40), new(34, 50), new(26, 48), new(34, 30), new(31, 13), new(35, 44)]),
        new("va4", 5, 2, 1005000006, [new(22, 17), new(30, 16), new(15, 17), new(6, 25), new(30, 23), new(36, 22), new(24, 31)]),
        new("va4", 6, 4, 1005000006, [new(23, 33), new(10, 24), new(23, 21), new(35, 22), new(10, 30), new(30, 31), new(37, 31)]),
        new("va4", 7, 12, 1005000006, [new(39, 27), new(38, 21), new(37, 13), new(33, 29)]),
        new("va4", 10, 13, 1005000006, [new(15, 33), new(32, 35), new(31, 23), new(25, 36), new(36, 14), new(12, 16), new(41, 22)]),
        new("va4", 12, 3, 1005000006, [new(33, 37), new(34, 29), new(27, 33), new(40, 28), new(43, 16), new(37, 14)]),
        new("va5", 0, 7, 1006000023, [new(31, 24), new(30, 9), new(42, 10), new(44, 35), new(24, 25), new(29, 29), new(31, 15)]),
        new("va5", 1, 16, 1006000023, [new(3, 17), new(5, 30), new(19, 17), new(20, 34), new(23, 28), new(25, 10), new(6, 39)]),
        new("va5", 2, 5, 1006000023, [new(34, 15), new(30, 23), new(14, 26), new(24, 9), new(20, 15)]),
        new("va5", 3, 4, 1006000023, [new(29, 20), new(11, 16), new(18, 12), new(35, 21), new(14, 26), new(30, 27)]),
        new("va6", 0, 11, 1007000006, [new(29, 12), new(32, 26), new(21, 25), new(33, 12), new(40, 26)]),
        new("va6", 1, 8, 1007000006, [new(36, 21), new(21, 17), new(12, 10), new(30, 14), new(30, 21), new(39, 15), new(5, 17)]),
        new("va6", 2, 7, 1007000006, [new(34, 22), new(7, 24), new(36, 12), new(27, 16), new(13, 24), new(20, 17), new(40, 20)]),
        new("va7", 0, 7, 1008000001, [new(29, 54), new(38, 57), new(17, 37), new(45, 44), new(21, 30), new(23, 38), new(22, 57)]),
        new("va7", 1, 4, 1008000001, [new(14, 39), new(41, 86), new(50, 19), new(39, 49), new(45, 26), new(25, 37), new(33, 28)]),
        new("va7", 2, 5, 1008000001, [new(57, 62), new(40, 63), new(37, 46), new(33, 95), new(48, 90), new(19, 39), new(13, 89)]),
        new("va7", 3, 2, 1008000001, [new(18, 20), new(31, 21), new(26, 8), new(26, 14)]),
        new("va7", 4, 2, 1008000001, [new(16, 15), new(15, 22), new(28, 20), new(27, 14), new(22, 21)]),
        new("va7", 5, 2, 1008000001, [new(18, 20), new(26, 23), new(26, 16), new(12, 18)]),
        new("va7", 6, 5, 1008000001, [new(20, 26), new(29, 12), new(36, 15), new(28, 26), new(34, 21), new(10, 22), new(42, 12)]),
        new("va7", 7, 2, 1008000001, [new(28, 24)]),
        new("va7", 8, 2, 1008000001, [new(19, 22), new(19, 16)]),
        new("va7", 9, 12, 1008000001, [new(25, 16), new(34, 41), new(24, 25), new(16, 40), new(13, 20), new(5, 26), new(56, 30)]),
        new("va7", 10, 2, 1008000001, [new(24, 20), new(22, 27), new(28, 40), new(17, 16), new(26, 14), new(23, 33), new(30, 21)]),
        new("va7", 11, 3, 1008000001, [new(17, 55), new(33, 22), new(53, 20), new(11, 54), new(57, 53), new(58, 47), new(39, 23)]),
        new("va7", 12, 3, 1008000001, [new(22, 8), new(28, 34), new(21, 35), new(14, 12), new(27, 28), new(30, 11)]),
        new("va8", 0, 6, 1009000002, [new(13, 16), new(22, 21), new(34, 8), new(24, 31), new(15, 9), new(28, 4)]),
        new("va8", 1, 3, 1009000002, [new(33, 28), new(24, 29), new(12, 22), new(17, 9), new(15, 34)]),
        new("va8", 2, 3, 1009000002, [new(29, 32), new(50, 26), new(10, 34), new(57, 30), new(18, 18), new(64, 34), new(18, 28)]),
        new("va8", 3, 2, 1009000002, [new(23, 31), new(21, 20), new(13, 14), new(19, 14), new(14, 20), new(28, 16)]),
        new("va8", 4, 3, 1009000002, [new(18, 31), new(44, 34), new(33, 18), new(12, 34), new(27, 28), new(34, 25), new(12, 28)]),
        new("va8", 5, 8, 1009000002, [new(35, 14), new(34, 20), new(40, 20), new(42, 14)]),
        new("va8", 6, 2, 1009000002, [new(30, 19), new(32, 34), new(29, 11), new(35, 19), new(28, 27), new(34, 27)]),
        new("va8", 7, 3, 1009000002, [new(22, 53), new(7, 41), new(35, 46), new(12, 51), new(29, 48), new(11, 35), new(17, 11)]),
        new("va8", 8, 4, 1009000002, [new(18, 12), new(16, 19), new(30, 13), new(28, 22), new(35, 13), new(24, 32), new(24, 16)]),
        new("va8", 9, 6, 1009000002, [new(11, 28), new(32, 27), new(17, 49), new(22, 10), new(23, 26), new(17, 22), new(16, 15)]),
        new("vb1", 0, 17, 1027000047, [new(53, 37), new(17, 34), new(16, 20), new(41, 60), new(28, 52), new(23, 27), new(21, 46)]),
        new("vb1", 1, 3, 1027000047, [new(30, 13), new(37, 22), new(37, 16), new(10, 26), new(16, 26), new(24, 21), new(24, 10)]),
        new("vb1", 2, 3, 1027000047, [new(10, 26), new(19, 21), new(16, 27), new(10, 17), new(25, 18)]),
        new("vb1", 3, 4, 1027000047, [new(9, 22), new(28, 22), new(10, 16), new(35, 21), new(22, 20), new(15, 27), new(36, 27)]),
        new("vb1", 4, 14, 1027000047, [new(41, 26), new(50, 21), new(33, 21), new(20, 25)]),
        new("vb1", 5, 27, 1027000047, [new(33, 44), new(20, 49), new(16, 42), new(6, 46), new(37, 50), new(14, 51), new(31, 51)]),
        new("vb2", 0, 36, 1028000063, [new(31, 32), new(35, 15), new(22, 40), new(41, 16), new(32, 41), new(15, 24), new(57, 30)]),
        new("vb2", 1, 3, 1028000063, [new(31, 23), new(12, 23), new(18, 19), new(37, 21)]),
        new("vb2", 2, 2, 1028000063, [new(11, 24), new(17, 25), new(10, 15), new(23, 12), new(35, 27), new(16, 15), new(29, 27)]),
        new("vb2", 3, 3, 1028000063, [new(15, 17), new(41, 13), new(48, 17), new(26, 19), new(56, 19), new(25, 26), new(9, 17)]),
        new("vb2", 4, 3, 1028000063, [new(22, 20), new(36, 23), new(30, 19), new(13, 15), new(26, 13), new(7, 18), new(24, 26)]),
        new("vb2", 5, 12, 1028000063, [new(30, 11), new(29, 17), new(37, 13), new(29, 26)]),
        new("vb3", 0, 21, 1029000045, [new(33, 26), new(55, 63), new(25, 53), new(43, 42), new(31, 61), new(55, 57), new(25, 24)]),
        new("vb3", 1, 5, 1029000045, [new(11, 22), new(25, 18), new(9, 15), new(17, 27), new(35, 25), new(29, 26), new(21, 11)]),
        new("vb3", 2, 16, 1029000045, [new(39, 25)]),
        new("vb3", 3, 3, 1029000045, [new(28, 20), new(11, 15), new(14, 25), new(34, 16), new(22, 20), new(32, 26)]),
        new("vb3", 4, 3, 1029000045, [new(12, 18), new(25, 18), new(12, 24), new(18, 15), new(18, 22), new(31, 22), new(22, 9)]),
        new("vb3", 5, 16, 1029000045, [new(30, 34), new(38, 36), new(12, 16), new(18, 25), new(51, 13), new(51, 31), new(12, 25)]),
        new("vb3", 6, 2, 1029000045, [new(12, 17), new(13, 27), new(24, 25), new(34, 27), new(26, 10), new(18, 19), new(32, 10)]),
        new("vb3", 7, 8, 1029000045, [new(19, 37), new(16, 9), new(11, 39), new(37, 38), new(48, 36), new(39, 22), new(14, 16)]),
        new("vb3", 8, 2, 1029000045, [new(31, 21), new(20, 15), new(19, 23), new(28, 15), new(31, 9), new(25, 21)]),
        new("vb3", 9, 16, 1029000045, [new(16, 11), new(15, 23), new(39, 25), new(29, 21), new(38, 19), new(39, 13), new(9, 22)]),
        new("vb3", 11, 2, 1029000045, [new(21, 15), new(14, 14), new(29, 11), new(30, 17)]),
        new("vb3", 13, 9, 1029000045, [new(55, 9), new(52, 42), new(55, 36), new(47, 9), new(54, 19), new(41, 13), new(58, 42)]),
        new("vb3", 14, 6, 1029000045, [new(19, 19), new(32, 19), new(13, 23), new(26, 18), new(33, 25)]),
        new("vb3", 15, 1, 1029000045, [new(22, 19), new(13, 20), new(31, 17), new(17, 13), new(38, 19), new(7, 20), new(39, 25)]),
        new("vb3", 17, 12, 1029000045, [new(15, 37), new(6, 11), new(32, 11), new(22, 38), new(11, 29), new(9, 23), new(21, 32)]),
        new("vb3", 20, 9, 1029000045, [new(55, 29), new(23, 16), new(15, 42), new(57, 42), new(46, 38), new(32, 27), new(40, 27)]),
        new("vb4", 0, 30, 1030000001, [new(69, 36), new(19, 34), new(62, 34), new(4, 36), new(10, 34)]),
        new("vb5", 9, 3, 1031000001, [new(30, 11), new(41, 25), new(54, 10), new(13, 24), new(55, 37), new(38, 9), new(13, 36)]),
        new("vb5", 10, 4, 1031000001, [new(39, 26), new(14, 25), new(50, 20), new(12, 14), new(33, 29), new(45, 28), new(27, 22)]),
        new("vb5", 11, 3, 1031000001, [new(23, 18), new(22, 12)]),
        new("vb5", 12, 3, 1031000001, [new(11, 15), new(5, 15), new(9, 22), new(17, 16), new(16, 22), new(39, 10), new(25, 13)]),
        new("vb5", 13, 5, 1031000001, [new(29, 39), new(23, 27), new(42, 40), new(12, 28), new(49, 39), new(36, 8), new(42, 22)]),
        new("vb5", 14, 3, 1031000001, [new(31, 16), new(39, 16), new(20, 21), new(15, 15), new(9, 17), new(29, 10), new(22, 14)]),
        new("vb5", 15, 3, 1031000001, [new(36, 18), new(11, 19), new(21, 17), new(28, 15), new(14, 13), new(8, 13)]),
        new("vb5", 16, 5, 1031000001, [new(16, 30), new(16, 11), new(50, 38), new(35, 34), new(10, 15), new(43, 38), new(39, 11)]),
        new("vb5", 17, 3, 1031000001, [new(25, 18), new(21, 24)]),
        new("vb5", 18, 3, 1031000001, [new(15, 18), new(35, 15), new(13, 24), new(27, 16), new(21, 21), new(7, 22), new(33, 9)]),
        new("vb5", 19, 5, 1031000001, [new(18, 14), new(36, 31), new(50, 40), new(8, 14), new(57, 14), new(36, 22), new(44, 37)]),
        new("vb6", 0, 10, 1032000048, [new(41, 34), new(54, 8), new(37, 22), new(20, 15), new(26, 26), new(41, 14), new(25, 35)]),
        new("vb6", 1, 5, 1032000048, [new(40, 31), new(52, 28), new(20, 33), new(32, 31), new(23, 27), new(7, 25), new(40, 37)]),
        new("vb6", 2, 6, 1032000048, [new(12, 22), new(36, 7), new(14, 29), new(14, 35), new(28, 10), new(8, 10), new(8, 29)]),
        new("vb6", 3, 9, 1032000048, [new(37, 25), new(38, 8), new(10, 21), new(11, 27)]),
        new("vb6", 4, 7, 1032000048, [new(15, 35), new(27, 32), new(28, 22), new(35, 33), new(26, 38), new(39, 27), new(21, 29)]),
        new("vb6", 5, 2, 1032000048, [new(36, 20), new(36, 12), new(22, 17), new(8, 22), new(30, 17), new(15, 21), new(39, 26)]),
        new("vb6", 6, 36, 1032000048, [new(7, 29), new(32, 21), new(20, 25), new(39, 27), new(17, 38), new(13, 29), new(26, 26)]),
        new("vb6", 7, 4, 1032000048, [new(22, 27), new(25, 12), new(19, 18)]),
        new("vb6", 8, 3, 1032000048, [new(17, 26), new(32, 17), new(29, 26), new(35, 26), new(11, 26)]),
        new("vb6", 10, 7, 1032000048, [new(35, 20), new(11, 25), new(17, 22), new(31, 26), new(25, 21), new(12, 15)]),
        new("vb6", 11, 3, 1032000048, [new(19, 22), new(28, 23)]),
        new("vb6", 13, 3, 1032000048, [new(15, 25), new(30, 10), new(30, 23), new(15, 18), new(24, 22), new(17, 12), new(31, 16)]),
        new("vb8", 1, 10, 1034000001, [new(41, 28), new(33, 28), new(5, 31), new(12, 11), new(7, 24), new(19, 7), new(12, 31)]),
        new("vc1", 0, 3, 1052000001, [new(18, 38), new(20, 28), new(46, 18), new(34, 25), new(41, 24), new(48, 25), new(48, 12)]),
        new("vc1", 1, 3, 1052000001, [new(32, 20), new(24, 34)]),
        new("vc1", 2, 4, 1052000001, [new(17, 23), new(20, 16)]),
        new("vc1", 3, 2, 1052000001, [new(12, 17), new(12, 7), new(36, 15)]),
        new("vc1", 4, 4, 1052000001, [new(13, 26), new(26, 36), new(46, 40), new(11, 32), new(33, 36), new(20, 40)]),
        new("vc1", 5, 6, 1052000001, [new(52, 10), new(74, 11), new(57, 30), new(35, 14), new(41, 18), new(60, 10), new(51, 31)]),
        new("vc1", 6, 3, 1052000001, [new(13, 10), new(15, 19), new(35, 15), new(19, 11), new(41, 17), new(27, 6)]),
        new("vc1", 7, 3, 1052000001, [new(8, 26), new(5, 32)]),
        new("vc1", 8, 3, 1052000001, [new(7, 28), new(18, 24), new(38, 29), new(21, 10), new(13, 31), new(10, 20), new(16, 16)]),
        new("vc1", 9, 3, 1052000001, [new(9, 23), new(33, 12), new(15, 24), new(15, 15)]),
        new("vc1", 10, 3, 1052000001, [new(21, 45), new(18, 51), new(19, 17), new(7, 53), new(25, 36), new(25, 18), new(24, 24)]),
        new("vc2", 0, 16, 1053000070, [new(30, 89), new(24, 87), new(25, 71), new(26, 63), new(36, 79), new(15, 87), new(45, 81)]),
        new("vc2", 1, 2, 1053000070, [new(25, 10), new(22, 23), new(22, 16), new(16, 24)]),
        new("vc2", 2, 1, 1053000070, [new(31, 22), new(23, 19), new(23, 10), new(17, 23)]),
        new("vc2", 3, 2, 1053000070, [new(28, 10), new(31, 21), new(20, 22)]),
        new("vc2", 4, 3, 1053000070, [new(25, 21), new(18, 23), new(31, 22)]),
        new("vc2", 5, 4, 1053000070, [new(19, 13), new(19, 19), new(13, 17)]),
        new("vc2", 6, 5, 1053000070, [new(24, 17), new(26, 23)]),
        new("vc2", 7, 1, 1053000070, [new(21, 16), new(28, 19), new(23, 25)]),
        new("vc2", 8, 4, 1053000070, [new(8, 22), new(47, 13), new(35, 21), new(49, 22), new(54, 16), new(31, 12), new(8, 16)]),
        new("vc2", 9, 6, 1053000070, [new(37, 15), new(14, 20), new(40, 24), new(26, 19), new(53, 14), new(5, 16), new(24, 13)]),
        new("vc2", 10, 9, 1053000070, [new(35, 23), new(15, 23), new(22, 22), new(9, 11), new(21, 14), new(42, 21), new(29, 18)]),
        new("vc2", 11, 2, 1053000070, [new(19, 18), new(29, 17), new(30, 23), new(13, 16), new(16, 24)]),
        new("vc3", 0, 8, 1054000001, [new(13, 24), new(13, 11), new(31, 17), new(23, 22), new(15, 18), new(30, 23), new(32, 11)]),
        new("vc3", 1, 2, 1054000001, [new(34, 27), new(12, 20), new(21, 12), new(27, 11), new(21, 19), new(37, 15), new(28, 25)]),
        new("vc3", 2, 2, 1054000001, [new(37, 12), new(36, 27), new(26, 21), new(27, 13), new(10, 19), new(10, 25), new(30, 27)]),
        new("vc3", 3, 2, 1054000001, [new(19, 13), new(37, 24), new(12, 17), new(33, 10), new(9, 24), new(25, 22), new(15, 23)]),
        new("vc3", 4, 3, 1054000001, [new(32, 27), new(14, 15), new(32, 17), new(14, 24), new(30, 9), new(24, 21), new(16, 9)]),
        new("vc3", 5, 12, 1054000001, [new(25, 1), new(41, 3), new(18, 9), new(34, 2), new(4, 14), new(18, 3), new(43, 13)]),
        new("vc3", 6, 2, 1054000001, [new(29, 20), new(25, 27), new(18, 24), new(30, 9), new(16, 16), new(13, 10), new(33, 26)]),
        new("vc3", 7, 2, 1054000001, [new(20, 9), new(20, 18), new(35, 26), new(13, 19), new(12, 27), new(19, 24), new(37, 13)]),
        new("vc3", 8, 2, 1054000001, [new(20, 11), new(16, 20), new(26, 13), new(27, 26), new(12, 27), new(19, 27), new(33, 10)]),
        new("vc3", 9, 2, 1054000001, [new(20, 27), new(16, 17), new(32, 19), new(14, 25), new(14, 9), new(31, 10), new(29, 25)]),
        new("vc3", 10, 5, 1054000001, [new(42, 61), new(25, 57), new(33, 39), new(60, 11), new(15, 53), new(62, 18), new(59, 58)]),
        new("vc3", 11, 2, 1054000001, [new(32, 27), new(30, 19), new(18, 20), new(24, 20), new(17, 14), new(30, 12), new(17, 26)]),
        new("vc3", 12, 2, 1054000001, [new(24, 11), new(20, 19), new(37, 14), new(9, 17), new(9, 25), new(15, 9), new(37, 23)]),
        new("vc3", 13, 2, 1054000001, [new(12, 17), new(19, 19), new(25, 27), new(16, 27), new(26, 12), new(27, 20), new(37, 11)]),
        new("vc3", 14, 2, 1054000001, [new(13, 12), new(31, 11), new(13, 26), new(30, 21), new(23, 22), new(15, 19), new(32, 27)]),
        new("vc3", 15, 24, 1054000001, [new(39, 10), new(10, 11), new(24, 13), new(33, 11), new(4, 10), new(18, 2)]),
        new("vc3", 16, 2, 1054000001, [new(25, 27), new(31, 9), new(14, 10), new(13, 25), new(15, 19), new(31, 27), new(30, 20)]),
        new("vc3", 17, 2, 1054000001, [new(32, 10), new(14, 12), new(37, 26), new(21, 24), new(20, 10), new(12, 24), new(37, 16)]),
        new("vc3", 18, 2, 1054000001, [new(14, 20), new(23, 25), new(21, 12), new(14, 27), new(21, 19), new(27, 14), new(33, 9)]),
        new("vc3", 19, 2, 1054000001, [new(15, 19), new(17, 12), new(31, 26), new(30, 17), new(24, 27), new(31, 9), new(14, 27)]),
        new("vc3", 20, 5, 1054000001, [new(23, 50), new(59, 52), new(60, 35), new(20, 40), new(45, 11), new(13, 53), new(31, 13)]),
        new("vc3", 21, 16, 1054000001, [new(37, 40), new(40, 27), new(17, 26), new(47, 20), new(23, 35), new(31, 17), new(16, 16)]),
        new("vc3", 22, 4, 1054000001, [new(26, 33), new(32, 33), new(9, 18), new(30, 20), new(19, 17), new(38, 19), new(48, 19)]),
        new("vc3", 23, 2, 1054000001, [new(28, 19), new(31, 12), new(18, 18), new(17, 25), new(29, 26), new(13, 12)]),
        new("vc3", 24, 2, 1054000001, [new(25, 14), new(18, 23), new(33, 26), new(18, 9), new(27, 26), new(25, 20), new(31, 9)]),
        new("vc3", 25, 2, 1054000001, [new(25, 24), new(21, 18), new(31, 23), new(30, 10), new(22, 12), new(17, 25), new(14, 10)]),
        new("vc3", 26, 5, 1054000001, [new(40, 31), new(34, 11), new(46, 50), new(37, 55), new(10, 54), new(40, 39), new(63, 20)]),
        new("vc3", 27, 1, 1054000001, [new(31, 17), new(23, 25), new(33, 23), new(13, 22), new(15, 14), new(29, 11)]),
        new("vc3", 28, 1, 1054000001, [new(22, 26), new(29, 11), new(13, 12), new(29, 25), new(15, 25), new(29, 18), new(16, 19)]),
        new("vc3", 29, 3, 1054000001, [new(9, 61), new(17, 59), new(41, 21), new(52, 11), new(35, 11), new(35, 17), new(19, 49)]),
        new("vc3", 30, 4, 1054000001, [new(32, 29), new(31, 36), new(32, 20), new(23, 19), new(25, 30), new(11, 22), new(47, 20)]),
        new("vc3", 31, 2, 1054000001, [new(29, 20), new(13, 14), new(17, 23), new(24, 9), new(30, 13), new(30, 26), new(23, 22)]),
        new("vc3", 32, 2, 1054000001, [new(25, 24), new(17, 18), new(28, 13), new(22, 11), new(19, 24), new(31, 27), new(16, 10)]),
        new("vc3", 33, 1, 1054000001, [new(19, 21), new(19, 11), new(27, 12), new(32, 26), new(26, 19), new(13, 11), new(13, 22)]),
        new("vc4", 0, 9, 1055000065, [new(28, 36), new(34, 36), new(15, 22), new(37, 22), new(21, 28), new(28, 24), new(40, 30)]),
        new("vc4", 1, 16, 1055000065, [new(7, 22), new(7, 49), new(57, 22), new(31, 34), new(50, 12), new(56, 30), new(31, 43)]),
        new("vc4", 2, 2, 1055000065, [new(19, 11), new(18, 21), new(30, 26), new(31, 17)]),
        new("vc4", 3, 3, 1055000065, [new(33, 19), new(25, 21), new(12, 20), new(18, 9), new(17, 26), new(24, 10), new(32, 13)]),
        new("vc4", 4, 3, 1055000065, [new(14, 24), new(34, 21), new(24, 11), new(34, 15)]),
        new("vc4", 5, 3, 1055000065, [new(32, 16), new(12, 18), new(16, 10), new(32, 22), new(30, 10), new(14, 24)]),
        new("vc4", 7, 3, 1055000065, [new(29, 18), new(11, 16), new(32, 24), new(30, 11), new(23, 17), new(35, 18), new(12, 22)]),
        new("vc4", 9, 9, 1055000065, [new(37, 18), new(40, 24), new(43, 18)]),
        new("vc4", 10, 2, 1055000065, [new(32, 18), new(11, 16), new(31, 12), new(21, 27), new(17, 10), new(25, 14), new(27, 24)]),
        new("vc6", 0, 27, 1057000012, [new(17, 38), new(44, 34), new(26, 25), new(29, 31), new(37, 28), new(19, 26), new(36, 35)]),
        new("vc6", 1, 10, 1057000012, [new(38, 62), new(34, 36), new(53, 56), new(23, 65), new(31, 56), new(53, 27), new(44, 39)]),
        new("vc6", 2, 3, 1057000012, [new(28, 13), new(31, 23), new(11, 24), new(14, 17)]),
        new("vc6", 3, 3, 1057000012, [new(35, 22), new(31, 16), new(20, 23), new(11, 20), new(21, 15)]),
        new("vc6", 4, 7, 1057000012, [new(27, 30), new(37, 44), new(31, 44), new(15, 69), new(35, 24), new(9, 65), new(27, 37)]),
        new("vc6", 5, 1, 1057000012, [new(35, 30), new(11, 29), new(32, 14), new(30, 24), new(11, 16), new(35, 36), new(17, 18)]),
        new("vc6", 6, 2, 1057000012, [new(16, 33), new(32, 20), new(24, 34), new(16, 27), new(26, 19), new(17, 21), new(14, 15)]),
        new("vc6", 7, 9, 1057000012, [new(46, 15), new(20, 25), new(11, 59), new(53, 57), new(20, 15), new(49, 30), new(34, 30)]),
        new("vc6", 8, 2, 1057000012, [new(13, 25), new(31, 14), new(31, 24), new(15, 13), new(11, 19)]),
        new("vc6", 9, 2, 1057000012, [new(34, 22), new(16, 23), new(30, 16), new(11, 14), new(18, 14)]),
        new("vc6", 10, 2, 1057000012, [new(28, 18), new(30, 24), new(22, 19), new(7, 23), new(15, 24), new(12, 16), new(36, 22)]),
        new("vc6", 11, 1, 1057000012, [new(25, 25), new(30, 19), new(34, 12), new(9, 21), new(10, 12), new(24, 18), new(17, 24)]),
        new("vc6", 12, 2, 1057000012, [new(9, 13), new(37, 17), new(31, 22), new(18, 23), new(15, 16), new(9, 23), new(35, 11)]),
        new("vc6", 13, 3, 1057000012, [new(36, 36), new(26, 34), new(21, 57), new(51, 52), new(28, 40), new(9, 37), new(7, 50)]),
        new("vc6", 15, 2, 1057000012, [new(29, 16), new(18, 19), new(18, 14), new(28, 23), new(18, 25)]),
        new("vc6", 16, 2, 1057000012, [new(11, 14), new(29, 23), new(33, 15), new(13, 26), new(9, 20), new(18, 20), new(36, 22)]),
        new("vd1", 0, 47, 1077000080, [new(23, 26), new(76, 70), new(41, 32), new(9, 19), new(50, 66), new(27, 69), new(80, 17)]),
        new("vd1", 1, 6, 1077000080, [new(29, 25), new(15, 24)]),
        new("vd1", 4, 3, 1077000080, [new(29, 21), new(16, 22), new(23, 21)]),
        new("vd1", 6, 26, 1077000080, [new(20, 19), new(6, 24), new(32, 19)]),
        new("vd1", 7, 4, 1077000080, [new(7, 21), new(29, 21), new(16, 21), new(23, 23)]),
        new("vd2", 0, 25, 1078000037, [new(64, 52), new(68, 12), new(50, 28), new(66, 41), new(34, 23), new(61, 10), new(66, 27)]),
        new("vd2", 1, 6, 1078000037, [new(30, 26), new(16, 25), new(13, 13)]),
        new("vd2", 2, 3, 1078000037, [new(33, 13), new(13, 13)]),
        new("vd2", 3, 2, 1078000037, [new(15, 13), new(33, 26), new(23, 18), new(17, 26), new(31, 13)]),
        new("vd2", 4, 8, 1078000037, [new(17, 24), new(29, 25), new(14, 18), new(8, 25)]),
        new("vd3", 0, 23, 1079000062, [new(49, 49), new(33, 17), new(31, 30), new(38, 41), new(14, 64), new(39, 18), new(6, 65)]),
        new("vd3", 1, 6, 1079000062, [new(29, 24), new(17, 24)]),
        new("vd3", 2, 3, 1079000062, [new(29, 26), new(18, 18), new(30, 10), new(16, 24), new(18, 11)]),
        new("vd3", 3, 5, 1079000062, [new(30, 18), new(42, 23), new(12, 24), new(41, 14), new(33, 24), new(5, 22), new(16, 18)]),
        new("vd3", 4, 11, 1079000062, [new(26, 19), new(37, 21)]),
        new("vd4", 0, 9, 1080000001, [new(43, 35), new(39, 21), new(16, 54), new(42, 29), new(33, 20), new(9, 45), new(24, 49)]),
        new("vd4", 1, 2, 1080000001, [new(25, 19), new(16, 15), new(32, 19), new(31, 26), new(16, 21), new(33, 13), new(17, 27)]),
        new("vd5", 0, 11, 1081000003, [new(51, 57), new(23, 40), new(31, 5), new(56, 22), new(33, 30), new(38, 43), new(25, 26)]),
        new("vd5", 1, 17, 1081000003, [new(48, 71), new(48, 80)]),
        new("vd5", 2, 2, 1081000003, [new(7, 15), new(26, 56), new(7, 25), new(31, 22), new(33, 36), new(7, 40), new(33, 45)]),
        new("vd5", 3, 2, 1081000003, [new(10, 33), new(30, 24), new(32, 42), new(18, 18), new(31, 36), new(36, 29), new(23, 24)]),
        new("vd5", 4, 2, 1081000003, [new(24, 50), new(31, 52), new(12, 15), new(16, 43), new(11, 25), new(10, 37), new(34, 20)]),
        new("vd5", 5, 2, 1081000003, [new(12, 24), new(19, 22), new(34, 22), new(25, 20), new(32, 34), new(7, 31), new(31, 42)]),
        new("vd5", 6, 3, 1081000003, [new(12, 12), new(11, 24), new(17, 32), new(11, 31), new(17, 18), new(11, 18), new(17, 24)]),
        new("vd6", 0, 28, 1082000001, [new(66, 82), new(35, 19), new(24, 20), new(67, 88), new(14, 83), new(20, 11), new(5, 26)]),
        new("vd6", 1, 4, 1082000001, [new(55, 30), new(39, 43), new(12, 23), new(20, 45), new(4, 34), new(42, 27), new(12, 29)]),
        new("vd6", 2, 12, 1082000001, [new(52, 47), new(30, 32), new(28, 21), new(15, 25), new(37, 49), new(24, 44), new(32, 40)]),
        new("vd6", 3, 6, 1082000001, [new(42, 24), new(30, 36), new(36, 34), new(49, 21), new(43, 46), new(7, 27), new(19, 27)]),
        new("vd7", 0, 28, 1083000003, [new(51, 49), new(8, 60), new(37, 63), new(59, 35), new(5, 25), new(20, 57), new(44, 48)]),
        new("ve1", 0, 55, 1102000063, [new(57, 57), new(57, 66), new(50, 16), new(66, 42), new(31, 40), new(54, 44), new(59, 33)]),
        new("ve1", 1, 17, 1102000063, [new(11, 47), new(21, 45), new(59, 23), new(14, 38), new(20, 38), new(8, 40), new(4, 48)]),
        new("ve1", 2, 4, 1102000063, [new(13, 26), new(9, 33), new(17, 32), new(36, 30), new(30, 34), new(7, 26), new(34, 11)]),
        new("ve1", 3, 5, 1102000063, [new(5, 34), new(49, 27), new(31, 28), new(33, 20), new(49, 18), new(43, 27), new(9, 27)]),
        new("ve1", 4, 4, 1102000063, [new(12, 35), new(33, 34), new(14, 9), new(20, 11), new(25, 28), new(39, 29), new(33, 11)]),
        new("ve1", 5, 4, 1102000063, [new(33, 41), new(7, 30), new(17, 45), new(37, 34), new(2, 39), new(15, 33), new(3, 45)]),
        new("ve2", 0, 17, 1103000001, [new(74, 32), new(75, 55), new(23, 48), new(47, 63), new(24, 62), new(71, 42), new(69, 60)]),
        new("ve2", 1, 16, 1103000001, [new(76, 51), new(17, 50), new(18, 59), new(54, 21), new(28, 64), new(18, 36), new(52, 56)]),
        new("ve2", 3, 4, 1103000001, [new(15, 22), new(55, 29), new(25, 18), new(31, 22), new(19, 15), new(69, 18), new(18, 46)]),
        new("ve2", 4, 3, 1103000001, [new(16, 11), new(29, 12), new(25, 22)]),
        new("ve2", 5, 3, 1103000001, [new(32, 14), new(22, 22)]),
        new("ve2", 6, 6, 1103000001, [new(30, 56), new(53, 45), new(79, 54), new(72, 47), new(40, 45), new(19, 51), new(32, 50)]),
        new("ve2", 7, 3, 1103000001, [new(16, 31), new(44, 26), new(33, 24), new(41, 34), new(27, 24), new(15, 38), new(44, 42)]),
        new("ve2", 8, 9, 1103000001, [new(75, 16), new(89, 21), new(100, 28), new(49, 30), new(50, 23), new(22, 24), new(90, 54)]),
        new("ve2", 9, 2, 1103000001, [new(21, 14), new(25, 22), new(31, 12), new(31, 18)]),
        new("ve2", 10, 2, 1103000001, [new(18, 9), new(28, 14), new(18, 15)]),
        new("ve2", 11, 3, 1103000001, [new(44, 31), new(22, 26), new(52, 21), new(15, 26), new(32, 27), new(13, 8), new(51, 27)]),
        new("ve2", 12, 3, 1103000001, [new(23, 18), new(18, 8), new(16, 14)]),
        new("ve2", 13, 2, 1103000001, [new(44, 31), new(15, 32), new(14, 39), new(25, 19), new(38, 24), new(22, 26), new(12, 56)]),
        new("ve2", 14, 5, 1103000001, [new(64, 93), new(45, 45), new(17, 23), new(21, 35), new(35, 44), new(51, 45), new(23, 17)]),
        new("ve2", 15, 4, 1103000001, [new(32, 57), new(35, 63), new(69, 52), new(63, 55), new(29, 63), new(35, 30), new(63, 19)]),
        new("ve2", 16, 3, 1103000001, [new(27, 26), new(21, 28), new(19, 38)]),
        new("ve2", 17, 3, 1103000001, [new(18, 14), new(20, 20), new(30, 18)]),
        new("ve2", 18, 3, 1103000001, [new(44, 34), new(89, 51), new(56, 47), new(14, 17), new(48, 44), new(40, 18), new(62, 47)]),
        new("ve2", 19, 3, 1103000001, [new(20, 20), new(17, 14), new(33, 14), new(27, 22)]),
        new("ve2", 20, 3, 1103000001, [new(33, 17), new(12, 19), new(26, 23), new(39, 18), new(32, 24)]),
        new("ve2", 21, 2, 1103000001, [new(16, 12), new(28, 8), new(25, 21), new(30, 14)]),
        new("ve2", 22, 11, 1103000001, [new(77, 62), new(21, 64), new(37, 57), new(51, 57), new(66, 48), new(66, 55), new(43, 58)]),
        new("ve2", 23, 3, 1103000001, [new(17, 40), new(26, 30)]),
        new("ve3", 1, 7, 1104000001, [new(57, 33), new(45, 12), new(41, 50), new(26, 52), new(34, 28), new(11, 46), new(4, 34)]),
        new("ve3", 2, 2, 1104000001, [new(34, 52), new(21, 12), new(40, 15), new(40, 35), new(15, 30), new(43, 55), new(26, 34)]),
        new("ve3", 3, 2, 1104000001, [new(20, 53), new(38, 54), new(13, 50), new(9, 43), new(26, 54), new(23, 46), new(15, 41)]),
        new("ve3", 4, 6, 1104000001, [new(48, 20), new(89, 21), new(27, 17), new(41, 20), new(100, 15), new(70, 18), new(58, 20)]),
        new("ve3", 5, 10, 1104000001, [new(40, 23), new(26, 57), new(52, 56), new(51, 34), new(34, 50), new(28, 31), new(42, 52)]),
        new("ve3", 6, 2, 1104000001, [new(9, 22), new(29, 22)]),
        new("ve3", 7, 2, 1104000001, [new(26, 19), new(25, 13), new(11, 18), new(14, 12), new(26, 25), new(12, 24)]),
        new("ve3", 8, 2, 1104000001, [new(28, 25), new(19, 26)]),
        new("ve3", 9, 2, 1104000001, [new(25, 15), new(13, 15)]),
        new("ve3", 11, 6, 1104000001, [new(13, 57), new(42, 57), new(33, 52), new(40, 41), new(45, 48), new(20, 55), new(47, 26)]),
        new("ve3", 12, 2, 1104000001, [new(11, 14), new(25, 26), new(12, 25), new(26, 20)]),
        new("ve3", 13, 2, 1104000001, [new(15, 18), new(26, 23), new(22, 16), new(12, 26)]),
        new("ve3", 14, 4, 1104000001, [new(16, 21), new(22, 17), new(22, 23)]),
        new("ve3", 15, 9, 1104000001, [new(4, 38), new(19, 51), new(21, 21), new(12, 38), new(10, 54), new(44, 57), new(21, 28)]),
        new("ve3", 17, 2, 1104000001, [new(13, 23), new(25, 23)]),
        new("ve3", 18, 2, 1104000001, [new(25, 19), new(11, 20), new(25, 13), new(12, 12)]),
        new("ve3", 19, 2, 1104000001, [new(14, 15), new(25, 21), new(13, 23)]),
        new("ve4", 0, 28, 1105000001, [new(59, 63), new(66, 54), new(58, 40), new(25, 73), new(17, 62), new(71, 67), new(41, 34)]),
        new("ve6", 0, 32, 1107000001, [new(14, 13), new(25, 14), new(53, 23), new(63, 36), new(40, 49), new(12, 7), new(65, 11)]),
        new("vf1", 0, 14, 1127000001, [new(12, 33), new(6, 34), new(23, 32), new(31, 34), new(41, 31), new(5, 28), new(30, 28)]),
        new("vf1", 1, 2, 1127000001, [new(21, 15), new(20, 20), new(20, 25), new(15, 39), new(16, 14), new(18, 30)]),
        new("vf1", 2, 4, 1127000001, [new(12, 26), new(9, 38), new(10, 20), new(23, 20), new(14, 21), new(9, 15)]),
        new("vf1", 3, 3, 1127000001, [new(20, 39), new(18, 9), new(17, 31), new(12, 12), new(13, 25)]),
        new("vf1", 4, 3, 1127000001, [new(43, 33), new(24, 38), new(28, 17), new(44, 11), new(21, 15), new(30, 32), new(24, 30)]),
        new("vf1", 5, 2, 1127000001, [new(14, 26), new(12, 34), new(11, 18), new(20, 21)]),
        new("vf1", 6, 2, 1127000001, [new(21, 32), new(16, 28), new(19, 23), new(19, 14)]),
        new("vf1", 7, 5, 1127000001, [new(47, 20), new(41, 18), new(65, 19), new(19, 11), new(13, 12), new(37, 11), new(25, 8)]),
        new("vf1", 8, 17, 1127000001, [new(38, 44), new(58, 38), new(44, 46), new(51, 43), new(56, 28), new(56, 18), new(57, 44)]),
        new("vf1", 9, 2, 1127000001, [new(30, 9), new(20, 17), new(17, 35), new(15, 28), new(24, 11)]),
        new("vf1", 10, 6, 1127000001, [new(17, 20), new(32, 24), new(10, 17), new(40, 18), new(6, 26), new(4, 18), new(39, 24)]),
        new("vf2", 0, 9, 1128000001, [new(7, 13), new(13, 6), new(35, 11), new(25, 6), new(29, 17)]),
        // Keep the fifth roll in the west clearing. The former northeast edge
        // square was inaccessible in a live campaign despite the terrain audit.
        new("vf2", 1, 6, 1128000001, [new(9, 6), new(17, 13), new(15, 7), new(52, 15), new(11, 13), new(39, 2), new(45, 7)]),
        new("vf2", 3, 2, 1128000001, [new(21, 16), new(10, 14), new(27, 13)]),
        new("vf2", 4, 4, 1128000001, [new(10, 13), new(20, 32), new(17, 25), new(25, 24), new(30, 18), new(9, 19), new(17, 19)]),
        new("vf2", 5, 2, 1128000001, [new(27, 7), new(13, 11), new(20, 11)]),
        new("vf2", 6, 2, 1128000001, [new(6, 15), new(22, 9), new(16, 15)]),
        new("vf2", 7, 2, 1128000001, [new(9, 13)]),
        new("vf2", 8, 5, 1128000001, [new(19, 28), new(25, 23), new(25, 14), new(21, 36), new(8, 20)]),
        new("vf3", 0, 16, 1129000012, [new(57, 21), new(51, 33), new(58, 11), new(57, 37), new(47, 45), new(51, 39), new(53, 27)]),
        new("vf3", 1, 10, 1129000012, [new(15, 44), new(9, 45), new(3, 48), new(41, 43), new(29, 45), new(3, 42), new(35, 44)]),
        new("vf3", 2, 27, 1129000012, [new(17, 40), new(3, 49), new(31, 47), new(38, 25), new(9, 45), new(41, 48), new(29, 41)]),
        new("vg1", 0, 51, 1152000036, [new(18, 17), new(12, 38), new(45, 24), new(5, 39), new(28, 33), new(18, 35), new(16, 26)]),
        new("vg1", 1, 2, 1152000036, [new(16, 20), new(25, 10), new(30, 27), new(17, 26)]),
        new("vg1", 2, 2, 1152000036, [new(30, 24), new(15, 25)]),
        new("vg1", 3, 2, 1152000036, [new(23, 20), new(29, 24), new(15, 19), new(16, 13), new(30, 17), new(16, 25)]),
        new("vg1", 4, 3, 1152000036, [new(19, 19), new(29, 14), new(25, 20), new(29, 27), new(18, 25), new(31, 20), new(16, 12)]),
        new("vg1", 5, 11, 1152000036, [new(41, 29), new(22, 32), new(4, 31), new(16, 22), new(15, 34), new(29, 34)]),
        new("vg1", 6, 3, 1152000036, [new(3, 22), new(29, 35), new(35, 39), new(9, 11), new(4, 37), new(10, 22), new(10, 38)]),
        new("vg2", 0, 17, 1153000002, [new(7, 40), new(21, 18), new(43, 18), new(12, 29), new(10, 23), new(8, 17), new(23, 40)]),
        new("vg2", 1, 6, 1153000002, [new(20, 35), new(11, 26), new(56, 27), new(31, 31), new(5, 32), new(12, 37), new(38, 35)]),
        new("vg2", 2, 2, 1153000002, [new(12, 22), new(33, 18), new(28, 24), new(16, 16), new(18, 25), new(34, 25), new(18, 10)]),
        new("vg2", 3, 5, 1153000002, [new(19, 23), new(19, 14), new(29, 26)]),
        new("vg2", 4, 2, 1153000002, [new(15, 23), new(23, 19), new(29, 27), new(31, 16), new(18, 11)]),
        new("vg2", 5, 2, 1153000002, [new(28, 30), new(22, 39), new(35, 40), new(18, 29), new(30, 19), new(15, 41), new(13, 18)]),
        new("vg3", 0, 9, 1154000001, [new(45, 38), new(57, 39), new(53, 11), new(19, 20), new(29, 40), new(51, 39), new(48, 2)]),
        // Only five squares in this interior clear the scenery and the exit. Keep all seven
        // draw indices for existing seeds. Just one of these alternatives ever spawns.
        new("vg3", 1, 9, 1154000001, [new(55, 34), new(57, 34), new(55, 35), new(56, 34), new(56, 35), new(55, 34), new(57, 34)]),
        new("vh1", 0, 20, 1177000001, [new(60, 14), new(4, 9), new(53, 13), new(25, 40), new(10, 12), new(35, 34), new(37, 40)]),
        new("vh1", 1, 6, 1177000001, [new(29, 22), new(8, 27), new(21, 13), new(21, 29), new(58, 29), new(40, 29), new(28, 12)]),
        new("vh1", 2, 3, 1177000001, [new(24, 16), new(34, 13), new(11, 18), new(22, 10), new(35, 19), new(18, 17)]),
        new("vh1", 3, 2, 1177000001, [new(27, 20), new(4, 16), new(8, 23), new(35, 10), new(35, 18), new(10, 17), new(21, 16)]),
        new("vh1", 4, 2, 1177000001, [new(35, 21), new(24, 20), new(27, 14)]),
        new("vh1", 6, 8, 1177000001, [new(12, 43), new(16, 43), new(12, 46), new(9, 44), new(15, 46), new(41, 46)]),
        new("vh1", 7, 2, 1177000001, [new(15, 14), new(28, 15), new(22, 14), new(34, 13)]),
        new("vh1", 8, 2, 1177000001, [new(16, 33), new(14, 39), new(19, 21), new(27, 49), new(33, 49), new(31, 39), new(27, 16)]),
        new("vh1", 9, 2, 1177000001, [new(18, 18), new(31, 23), new(27, 16), new(40, 15), new(41, 22), new(40, 9), new(8, 11)]),
        new("vh1", 11, 3, 1177000001, [new(9, 14), new(37, 21), new(29, 15), new(22, 11), new(19, 19), new(25, 21), new(35, 10)]),
        new("vh1", 12, 3, 1177000001, [new(18, 13), new(41, 17), new(25, 22), new(13, 20), new(35, 15), new(29, 15), new(11, 10)]),
        new("vh1", 13, 6, 1177000001, [new(26, 10), new(6, 17), new(35, 9), new(6, 11), new(18, 10)]),
        new("vh1", 15, 2, 1177000001, [new(5, 10), new(21, 17), new(25, 11), new(8, 19), new(40, 14), new(18, 23), new(29, 18)]),
        new("vs1", 1, 6, 1452000001, [new(26, 31), new(29, 37), new(17, 36), new(25, 25)]),
        new("vs1", 2, 16, 1452000001, [new(11, 53), new(10, 24), new(11, 41), new(11, 34), new(11, 47)]),
        new("vs1", 4, 6, 1452000001, [new(30, 18), new(32, 11), new(30, 52)]),
        new("vs1", 5, 4, 1452000001, [new(33, 40), new(19, 39), new(29, 24), new(8, 40)]),
        new("vs2", 0, 26, 1453000001, [new(53, 1), new(33, 6), new(34, 14), new(27, 6), new(41, 1), new(37, 20), new(39, 8)]),
    };

    // Alternate exterior/interior assets share a single landmark's allowance.
    internal static string Area(string village) => village switch
    {
        "ve6" => "ve3", // Neclord's Castle
        "vs1" => "vs2", // Shasarazade
        _ => village
    };

    internal static int Limit(string area) => area switch
    {
        "va4" or "va7" or "va8" or "vb5" or "vb6" or "vc1" or "vc3" or "vc6" or
        "vd5" or "vd6" or "ve2" or "ve3" or "vf1" or "vf2" or "vh1" or "vs2" => 3,
        "va2" or "va3" or "va5" or "vc4" or "vd4" => 2,
        _ => 1 // Towns with native recruitment, and single-room checkpoints.
    };

    // Great Forest includes both settlements and the forest trail. Qlon
    // contains both the temple and the cave. Reserve at most one town slot
    // across the settlement rooms, even when more trail or cave slots remain.
    private static bool Settlement(Room room) => room.Village switch
    {
        "vb6" => room.Map is 0 or >= 6,
        "ve2" => room.Map <= 1,
        _ => false
    };

    private static readonly Room[][] Areas = Rooms.GroupBy(room => Area(room.Village)).Select(g => g.ToArray()).ToArray();

    internal static RecruitSite[] PlanRecruits(string seed, bool fortressLayout = false)
    {
        // Preserve role order and unlock conditions in existing saves. A
        // separate stream lets us change facing without reshuffling the seed.
        var random = new OpenWorldRecruitRoll(seed, CombatCatalog.TirId, "field-meetings-v1");
        var facing = new OpenWorldRecruitRoll(seed, CombatCatalog.TirId, "field-facing-v1");
        var primary = StoryRoles.Concat(BlockedByStory).ToArray();
        var late = CombatCatalog.NormalCombatIds.Except(primary).ToArray();
        Shuffle(primary);
        Shuffle(late);
        var roles = primary.Concat(late).ToArray();
        var plan = new List<RecruitSite>(roles.Length);
        var groups = Areas.Select(PickRooms).ToArray();
        // Spread early meetings across every multi-room destination. Mix
        // single-slot villages into the remaining pool so anyone, including
        // an alternate seven-seal recruit, can appear in a village.
        var first = groups.Where(group => group.Length > 1).Select(group => group[0]).ToArray();
        var rest = groups.SelectMany(group => group.Skip(group.Length > 1 ? 1 : 0)).ToArray();
        Shuffle(rest);
        var early = first.Concat(rest).Take(primary.Length).ToArray();
        Shuffle(early);
        foreach (var room in early.Concat(rest.Skip(primary.Length - first.Length)))
        {
            var position = room.Squares[random.Next(room.Squares.Length)];
            plan.Add(new(roles[plan.Count], plan.Count >= primary.Length, room.Village, room.Map, room.Size,
                room.Size, position.X, position.Y, room.MessageId, (byte)facing.Next(4)));
            if (plan.Count != roles.Length) continue;
            if (fortressLayout)
                foreach (var pirate in FortressRecruits)
                    plan[plan.FindIndex(site => site.Role == pirate.Role)] = pirate;
            return plan.ToArray();
        }
        throw new InvalidOperationException("There are too few accessible Open World recruitment sites.");

        Room[] PickRooms(Room[] source)
        {
            var options = (Room[])source.Clone();
            Shuffle(options);
            int limit = Limit(Area(source[0].Village));
            var selected = new List<Room>(limit);
            foreach (var room in options)
            {
                if (Settlement(room) && selected.Any(Settlement)) continue;
                selected.Add(room);
                if (selected.Count == limit) break;
            }
            return selected.ToArray();
        }

        void Shuffle<T>(T[] values)
        {
            for (int i = values.Length - 1; i > 0; --i)
            {
                int j = random.Next(i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
        }
    }
}
