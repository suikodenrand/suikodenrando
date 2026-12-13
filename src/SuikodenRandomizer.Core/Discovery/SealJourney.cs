using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.Core.Discovery;

// Legacy is reserved for saves predating guardians and the travel item shuffle.
public enum SealTravel { Legacy, Progressive, Free }

public static class SealJourney
{
    public const string Pass = "Kwaba Pass", Boat = "Boat License", Flight = "Wind Rune Core";
    public static string? Purpose(string item) => item switch
    {
        LiberationSealPlan.EscapeTalisman => "Return to the entrance of a dungeon. Reusable.",
        Pass => "Bears the seal of the guards at Kwaba.",
        Boat => "Allows the bearer to sail the lake and rivers.",
        Flight => "Powers the airship. Its first berth is outside Kaku.",
        _ => null
    };

    public static string Pickup(string item) => Purpose(item) != null
        ? "Found the " + item + "." : throw new ArgumentOutOfRangeException(nameof(item));

    public static string? Refusal(string? item) => item switch
    {
        Pass => "You need a Kwaba Pass to cross.",
        Boat => "Passage requires a Boat License.",
        Flight => "You need a Wind Rune Core to fly beyond here.",
        _ => null
    };

    // These are overheard details, never directions. Use the actual collection
    // bit so even two prizes in the same part of the trail can have different clues.
    public static string Conversation(string item, TreasureChest chest, bool collected)
    {
        if (collected) return item switch
        {
            Pass => "Always fold a letter with the wax on the outside. I learned that the hard way.",
            Boat => "My brother still gets seasick. Even when he's the one rowing.",
            _ => "Listen. You can hear the gulls again."
        };
        return (chest.FlagIndex, chest.FlagMask) switch
        {
            (170, 1 or 2) => "One of the bandits came down with red wax on his boots. Said he hardly got past the lookout.",
            (170, 4 or 8) => "The bandits let the courier go. Kept his papers, though. What use have they for papers up there?",
            (170, 32 or 64) => "I saw a scrap of Imperial ribbon on the shady side of the bandits' trail.",
            (170, 128) or (171, 1) => "A bandit tried to sell me a stamped sheet. Said he'd carried it down from the high caves.",
            (171, 2 or 4 or 8) => "The courier had both saddlebags when he set out for the mountain inn. One was empty when he got there.",
            (171, 64) => "The innkeeper found a courier's pouch. Some traveler took it up the trail at first light.",
            (171, 128) or (172, 1) => "Men who sleep at that mountain inn sometimes reach the far end of the trail a few papers short.",
            // Newer layouts can put either key on the same walking route.
            // Keep the old boat rumors for the forest and the old core rumors for the ruins.
            (174, 16 or 32) when item == Flight => "Just inside the trees, I heard the wind whistling through a stone.",
            (174, 64) when item == Flight => "I felt a gust on the high fork, but not a leaf stirred overhead.",
            (174, 128) when item == Flight => "At sunset the wind sings among the roots deep in the woods.",
            (175, 1) when item == Flight => "The wind on the sunny fork blew my hat straight up through the branches.",
            (174, 16) => "A boatman went looking for a sheet of paper under the first trees. He came back with a fistful of leaves.",
            (174, 32) => "The ferryman swears a magpie took his papers. It nests low, just inside the trees.",
            (174, 64) => "The leaves are thick on the high fork. Even the harbor clerk couldn't find what he dropped there.",
            (174, 128) => "Deep in the woods, a scrap of sailcloth snagged on the sunset side of the trail.",
            (175, 1) => "The old skipper always took the fork that caught the morning sun. He never did get his papers back.",
            (175, 2) => "The flags on that ruined landing still flutter when the lake is flat as glass.",
            (175, 4 or 8) => "They say a draft runs through the island's broken halls. The doors blew off years ago.",
            (175, 32 or 64 or 128) => "My lantern went out under the island. Halfway in, and the flame bent sideways.",
            (176, 1 or 2 or 4) => "The deeper you go under those old walls out on the water, the louder the wind gets.",
            (173, 64 or 128) or (174, 1 or 2) when item == Flight => "The servants in the big house hear a howling wind even with the shutters closed.",
            (173, 64 or 128) or (174, 1 or 2) => "A boatman left his papers at the big house. The servants are still waiting for him.",
            (174, 4 or 8) when item == Flight => "A gust blew the commander's hat off indoors. They say it came from a parcel.",
            (174, 4 or 8) => "A clerk mislaid a bundle of sailing papers in the commander's house.",
            (176, 8 or 16 or 32 or 64 or 128) or (177, 1 or 2) when item == Flight => "Beyond the forest, the wind whistles from inside a stone along the mountain trail.",
            (176, 8 or 16 or 32 or 64 or 128) or (177, 1 or 2) => "A traveler carrying official papers took the mountain trail beyond the forest.",
            (180, 32) when item == Flight => "The guards up north say the wind keeps blowing their gate open from the inside.",
            (180, 32) => "A guard up north took delivery of a boatman's papers and forgot to pass them on.",
            (178, 64 or 128) or (179, 1 or 2 or 4 or 8 or 16) => "A soldier found a stone among the castle stores. It hums like wind in the trees.",
            (187, 64) => "An inventor by the river received a parcel meant for an airship.",
            _ => throw new InvalidOperationException("No local rumor for this travel chest.")
        };
    }

    // v2 pools use exact reviewed chest flags. Avoid side paths that still
    // need a story-dependent door, a scripted teleport or a different vehicle.
    public static bool WideBoatCandidate(TreasureChest chest) => chest.AreaName == "Great Forest" ||
        (chest.FlagIndex, chest.FlagMask) is (173, 64 or 128) or (174, 1 or 2 or 4 or 8) or
        (176, 8 or 16 or 32 or 64 or 128) or (177, 1 or 2) or (180, 32);

    public static bool WideCoreCandidate(TreasureChest chest) => WideBoatCandidate(chest) ||
        chest.AreaName == "Toran Lake Castle" ||
        (chest.FlagIndex, chest.FlagMask) is (178, 64 or 128) or (179, 1 or 2 or 4 or 8 or 16) or (187, 64);

    // Use only ordinary, independently collectible chests with reviewed approaches.
    // The starter routes, west entrance to the forest, and the ruins are each
    // reachable before obtaining their corresponding key. No recruitment required.
    internal static IReadOnlyDictionary<string, TreasureChest> Place(string seed, LiberationSealPlan seals)
    {
        var keys = new Dictionary<string, TreasureChest>();
        if (seals.Travel == SealTravel.Progressive)
        {
            var extra = LiberationSealPlan.ExtraChest(seed);
            var candidates = LiberationSealPlan.EligibleChests.Where(c => c.LocationId != extra.LocationId &&
                seals.Chests.All(s => s.Bank != c.FlagIndex || s.Mask != c.FlagMask)).ToArray();
            void Pick(string item, Func<TreasureChest, bool> eligible, bool wide = false)
            {
                var pool = candidates.Where(c => eligible(c) && !keys.Values.Contains(c)).ToArray();
                if (pool.Length == 0) throw new InvalidOperationException("No verified travel chest for " + item);
                string domain = wide ? "s1.seals.travel.v2." : "s1.seals.travel.v1.";
                keys.Add(item, pool[new SeededShuffle(domain + item, seed).Next(pool.Length)]);
            }
            Pick(Pass, c => c.AreaName is "Mt. Seifu" or "Mt. Tigerwolf");
            Pick(Boat, seals.WideTravelPlacement ? WideBoatCandidate : c => c.AreaName == "Great Forest", seals.WideTravelPlacement);
            Pick(Flight, seals.WideTravelPlacement ? WideCoreCandidate : c => c.AreaName == "Toran Lake Castle", seals.WideTravelPlacement);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, TreasureChest>(keys);
    }

    // All normal exits toward the capital stay open. The finale has no flight
    // dependency. An airship is only necessary when the seed uses a remote site.
    public static string? Required(int area, int village = -1, int map = -1, bool wide = false) => (area, village, map) switch
    {
        (0, 5, 2) or (11, 4, 2) => Pass,
        (1, 4 or 48 or >= 16 and <= 47, _) => Boat,
        (1, _, _) => Pass,
        // A new campaign may walk through the native Forest/Dwarf Trail
        // and across Garan to Northern Checkpoint. No water or flight gates
        // are opened, and the whole regional chart is not marked accessible.
        (2, 0 or 3 or 7, _) when wide => Pass,
        (3, 5 or 6, _) when wide => Pass,
        (2, 6 or 8, _) => Pass, // west entrance to Great Forest on overlapping charts
        (5 or 6 or 7, _, _) or (9, 2, _) => Flight,
        (2 or 3 or 4 or 9 or 10, _, _) => Boat,
        _ => null
    };

    // Native FB exits from the exact walkable corridor, not arbitrary
    // cross-chart transfers. Coordinates are operands of VILLAGEOUT FB.
    public static string? FieldTransferRequired(string asset, int map, int area, int x, int y, bool wide) =>
        wide && (asset, map, area, x, y) is ("vb6", 6, 2, 59, 38) or
            ("vb4", 0, 3, 129, 54) or ("vd7", 0, 3, 79, 25)
            ? Pass : Required(area);

    public static string? Blocked(string? required, bool pass, bool boat, bool flight) =>
        required == null ? null : !pass ? Pass : required == Pass ? null :
        !boat ? Boat : required == Boat || flight ? null : Flight;
}
