using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.Core.Discovery;

public sealed class LiberationSealPlan
{
    // Preserve the exact ordering of earlier saves and the separate 10 arrows roll.
    private static readonly (int Bank, byte Mask)[][] OriginalRoutes =
    {
        new[] { (170, (byte)1), (170, (byte)2) },       // Mt. Seifu
        new[] { (171, (byte)2), (171, (byte)4) },       // Mt. Tigerwolf
        new[] { (172, (byte)4), (172, (byte)8) },       // Magician's Island
        new[] { (174, (byte)16), (174, (byte)32) },     // Great Forest outer trail
        new[] { (176, (byte)8), (176, (byte)16) },      // Dwarf Trail
        new[] { (178, (byte)64), (178, (byte)128) },    // Pannu Yakuta
        new[] { (179, (byte)32), (179, (byte)64) },     // Scarleticia
        new[] { (180, (byte)1), (180, (byte)2) },       // Soniere
        new[] { (182, (byte)8), (182, (byte)16) },      // Moravia
        new[] { (183, (byte)8), (183, (byte)16) }       // Qlon
    };

    // Only include pre-finale item chests with native collection flags. Group by
    // destination before rolling so a large dungeon doesn't dominate the draw.
    public static IReadOnlyList<TreasureChest> EligibleChests { get; } = Array.AsReadOnly(
        S1TreasureCatalog.Chests.Where(c => c.IsShuffleEligible && Reachable(c)).ToArray());
    private static readonly TreasureChest[][] Destinations =
        EligibleChests.GroupBy(c => c.AreaName, StringComparer.Ordinal).Select(group => group.ToArray()).ToArray();

    private static bool Reachable(TreasureChest chest)
    {
        // Reviewed approaches from the original entrances, including Open World
        // transfers. Never infer access to a second chest from its area name.
        int allowed = chest.FlagIndex switch
        {
            170 => 0xEF, // Mt. Seifu
            171 => 0xCF, // Mt. Seifu, Mt. Tigerwolf
            172 => 0x0D, // Mt. Tigerwolf, Magician's Island
            173 => 0xF4, // Kouan
            174 => 0xFF, // Kouan, Great Forest
            175 => 0xEF, // Great Forest, Toran Lake Castle
            176 => 0xFF, // Toran Lake Castle, Dwarf Trail
            177 => 0x03, // Dwarf Trail
            178 => 0xC0, // Pannu Yakuta
            179 => 0x1F, // Pannu Yakuta
            180 => 0xE0, // Northern Checkpoint, Dragons' Den
            181 => 0x2F, // Dragons' Den, Seek Valley
            182 => 0xFC, // Secret Factory, Moravia, Shasarazade
            183 => 0xFF, // Shasarazade, Qlon
            184 => 0xF1, // Qlon
            185 => 0x07, // Neclord's Castle
            186 => 0x08, // Moravia
            187 => 0xC8, // Dragon Knights' Fortress, Teien, Liukan's Hermitage
            188 => 0x01, // Shasarazade
            _ => 0
        };
        return (chest.FlagMask & allowed) != 0;
    }

    // IDs in the contact table are part of the saved seed algorithm.
    public const int ContactCount = 8;
    public const int AllSeals = 0x7f;
    public const int Opened = 0x80;
    public const string FortressName = "Pirates' Fortress";
    private readonly (int Stars, int Favor)[] _contacts = new (int, int)[ContactCount];

    public LiberationSealPlan(string seed, bool originalChests = false) : this(seed, originalChests, SealTravel.Legacy) { }

    public LiberationSealPlan(string seed, bool originalChests, SealTravel travel, bool reusableTalisman = false,
        bool fortressLayout = false, bool wideTalismanPlacement = false)
    {
        if (originalChests && travel != SealTravel.Legacy) throw new ArgumentException("Incompatible seal layout.");
        if (fortressLayout && travel == SealTravel.Legacy) throw new ArgumentException("Pirates' Fortress requires Seven Seals.");
        Travel = travel;
        WideTravelPlacement = wideTalismanPlacement && travel == SealTravel.Progressive;
        OriginalChests = originalChests;
        FortressLayout = fortressLayout;
        var rng = new SeededShuffle("s1-liberation-seals-v1", seed);
        int[] stars = Enumerable.Range(1, 7).ToArray();
        int[] locations = Enumerable.Range(0, OriginalRoutes.Length).ToArray();
        int[] contacts = Enumerable.Range(0, ContactCount).ToArray();
        rng.Shuffle(stars);
        rng.Shuffle(locations);
        rng.Shuffle(contacts);
        var chests = new (int Bank, byte Mask, int Stars)[3];
        if (originalChests)
        {
            for (int i = 0; i < chests.Length; i++)
            {
                var route = OriginalRoutes[locations[i]];
                var chest = route[rng.Next(route.Length)];
                chests[i] = (chest.Bank, chest.Mask, stars[i]);
            }
        }
        else
        {
            var placement = new SeededShuffle("s1-seal-chests-v2", seed);
            var destinations = Enumerable.Range(0, Destinations.Length).ToArray();
            placement.Shuffle(destinations);
            for (int i = 0; i < chests.Length; i++)
            {
                var area = Destinations[destinations[i]];
                var chest = area[placement.Next(area.Length)];
                chests[i] = (chest.FlagIndex, chest.FlagMask, stars[i]);
            }
        }
        Chests = Array.AsReadOnly(chests);
        var target = chests[new SeededShuffle("s1-seal-courier-v1", seed).Next(chests.Length)];
        if (!S1TreasureCatalog.TryGetChest(target.Bank, target.Mask, out var courier))
            throw new InvalidOperationException("Unknown courier seal chest.");
        CourierChest = courier;
        for (int i = 0; i < 4; i++)
            _contacts[contacts[i]] = (stars[3 + i], i < 2 ? 0 : i - 1);
        if (fortressLayout)
        {
            // The lake route requires Pass and Boat, both placed before the
            // fortress. Replace a keeper with no favor prerequisite. Keep all
            // three key placements and both keeper favors on their old streams.
            int site = new SeededShuffle("s1-seal-pirate-fortress-v1", seed).Next(5);
            if (site < 2)
            {
                FortressSeal = _contacts[contacts[site]].Stars;
                _contacts[contacts[site]] = default;
            }
        }
        TravelKeys = SealJourney.Place(seed, this);
        if (wideTalismanPlacement && !reusableTalisman) throw new ArgumentException("Wide placement requires a reusable talisman.");
        if (reusableTalisman)
        {
            if (!Guarded) throw new ArgumentException("Reusable talisman requires Seven Seals.");
            var extra = ExtraChest(seed);
            var pool = EligibleChests.Where(c => wideTalismanPlacement || c.AreaName is "Mt. Seifu" or "Mt. Tigerwolf")
                .Where(c => c.LocationId != extra.LocationId &&
                    Chests.All(s => s.Bank != c.FlagIndex || s.Mask != c.FlagMask) &&
                    TravelKeys.Values.All(k => k.LocationId != c.LocationId)).ToArray();
            EscapeTalismanChest = pool[new SeededShuffle(wideTalismanPlacement ? "s1.escape-talisman.v2" : "s1.escape-talisman.v1", seed).Next(pool.Length)];
        }
    }

    public const string EscapeTalisman = "Escape Talisman";
    public TreasureChest? EscapeTalismanChest { get; }
    public bool ReusableTalisman => EscapeTalismanChest != null;
    public SealTravel Travel { get; }
    public bool WideTravelPlacement { get; }
    public bool Guarded => Travel != SealTravel.Legacy;
    public bool FortressLayout { get; }
    public int FortressSeal { get; }
    public IReadOnlyDictionary<string, TreasureChest> TravelKeys { get; }
    public bool OriginalChests { get; }
    public TreasureChest CourierChest { get; }
    public IReadOnlyList<(int Bank, byte Mask, int Stars)> Chests { get; }
    public (int Stars, int Favor) Contact(int id) => (uint)id < ContactCount ? _contacts[id] : default;
    public static bool Has(int progress, int stars) =>
        stars is >= 1 and <= 7 && (progress & (1 << (stars - 1))) != 0;
    public static int Count(int progress) => Enumerable.Range(1, 7).Count(s => Has(progress, s));
    public static string Name(int stars) => stars + "-Star Seal";
    public static bool Valid(int value) => (uint)value < Opened || value == (Opened | AllSeals);

    private OpenWorldChestPlan? _rewards;

    public OpenWorldChestPlan Rewards(TreasureShuffleProfile? treasure) => Rewards(treasure, openWorld: true);

    public OpenWorldChestPlan Rewards(TreasureShuffleProfile? treasure, bool openWorld) =>
        _rewards != null && ReferenceEquals(_rewards.Treasure, treasure) && _rewards.OpenWorld == openWorld
            ? _rewards : _rewards = new(this, treasure, openWorld);

    public static TreasureChest ExtraChest(string seed)
    {
        var rng = new SeededShuffle("s1-chest-keepsake-v1", seed);
        var route = OriginalRoutes[rng.Next(OriginalRoutes.Length)];
        var site = route[rng.Next(route.Length)];
        if (!S1TreasureCatalog.TryGetChest(site.Bank, site.Mask, out var chest) || !chest.IsShuffleEligible)
            throw new InvalidOperationException("Unknown chest in the saved treasure plan.");
        return chest;
    }
}
