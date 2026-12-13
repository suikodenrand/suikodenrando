using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.Core.Discovery;

// The flag is the saved identity of a chest, including its alternate map layouts.
// Keep existing seal and keepsake locations so old saves retain all their finds.
public sealed class OpenWorldChestPlan
{
    private const int Medicine = 25;
    public const int VaultItem = 86;
    private readonly Dictionary<string, string> _partyItems = new();
    private readonly Dictionary<string, int> _relocated = new();
    private readonly Dictionary<int, int> _replacements = new();
    private readonly string? _arrowsChest;
    internal TreasureShuffleProfile? Treasure { get; }
    internal bool OpenWorld { get; }

    // Liberation keys accompany actual inventory rewards. Never trade a
    // shuffled reward for a Seven Seals item or relocate it to a Medicine chest.
    public static OpenWorldChestPlan Liberation(TreasureShuffleProfile? treasure) => new(null, treasure, true);

    internal OpenWorldChestPlan(LiberationSealPlan? seals, TreasureShuffleProfile? treasure, bool openWorld)
    {
        Treasure = treasure;
        OpenWorld = openWorld;
        if (openWorld)
        {
            // Replace the reward after ordinary shuffling. A sound set can be in
            // any chest, including one displaced by a seal. Leave the saved story
            // profile, its fingerprint and every other prize in place.
            int[] unused =
            {
                81, VaultItem, 171, 172, 173, // Mirror, cane, Sound/Window Orbs and Illustrated War Scroll
                91, 92, 93, 95, 96, 97,      // Sound and window sets
                99, 102, 103, 104, 105,      // HQ paints
                106, 107, 110, 111, 112, 113 // Old books
            };
            int[] loot =
            {
                73, 166, 140, 144, 147, // Escape Talisman, Flowing, Clone, Spark and Sunbeam
                72, 37, 76, 51, 77, 83, // Mega Medicine, equipment and rune pieces
                26, 58, 59, 60, 61,
                43, 53, 74, 75, 78, 79
            };
            if (treasure != null) new SeededShuffle("s1-open-world-extra-chests-v1", treasure.Seed).Shuffle(loot);
            for (int i = 0; i < unused.Length; i++) _replacements.Add(unused[i], loot[i]);
        }
        if (seals == null) return;
        if (seals.EscapeTalismanChest is { } talisman)
        {
            // Preserve existing reward rolls and substitute a useful single-use
            // recovery item wherever the old consumable would have appeared.
            _replacements.Add(73, 72);
            foreach (int id in _replacements.Keys.ToArray())
                if (_replacements[id] == 73) _replacements[id] = 72;
            _partyItems.Add(talisman.LocationId, LiberationSealPlan.EscapeTalisman);
        }
        foreach (var key in seals.TravelKeys) _partyItems.Add(key.Value.LocationId, key.Key);
        foreach (var (bank, mask, stars) in seals.Chests)
        {
            if (!S1TreasureCatalog.TryGetChest(bank, mask, out var chest) || !chest.IsShuffleEligible)
                throw new InvalidOperationException("Invalid seal chest.");
            _partyItems.Add(chest.LocationId, LiberationSealPlan.Name(stars));
        }
        if (treasure != null)
        {
            var extra = LiberationSealPlan.ExtraChest(treasure.Seed);
            _arrowsChest = extra.LocationId;
            _partyItems[extra.LocationId] = _partyItems.TryGetValue(extra.LocationId, out string? seal)
                ? seal + " and 10 arrows" : "10 arrows";
        }

        // Spend only duplicate Medicine slots. Never discard unique gear or a
        // recruitment item to make room for a quest reward. Catalog order is stable.
        var medicine = new Queue<TreasureChest>(S1TreasureCatalog.Chests.Where(c =>
            c.IsShuffleEligible && PartyItems(c) == null && Ordinary(c) == Medicine));
        foreach (var chest in S1TreasureCatalog.Chests)
        {
            if (PartyItems(chest) == null || Ordinary(chest) == Medicine) continue;
            _relocated.Add(medicine.Dequeue().LocationId, Ordinary(chest));
        }
    }

    private int Ordinary(TreasureChest chest) => Treasure?.Assignments[chest.LocationId] ?? chest.OriginalItemId;

    public string? PartyItems(TreasureChest chest) => _partyItems.TryGetValue(chest.LocationId, out var names) ? names : null;

    public bool HasArrows(TreasureChest chest) => _arrowsChest == chest.LocationId;

    public int VaultReward => OpenWorld ? _replacements[VaultItem] : VaultItem;

    public int? InventoryItem(TreasureChest chest)
    {
        if (PartyItems(chest) != null) return null;
        int item = _relocated.TryGetValue(chest.LocationId, out int displaced) ? displaced : Ordinary(chest);
        return _replacements.TryGetValue(item, out int reward) ? reward : item;
    }
}
