using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.Core.OpenWorld;

public sealed partial class OpenWorldShopPlan
{
    public sealed class Shelf(string villageId, int index, int counter, byte[] stock)
    {
        public string VillageId { get; } = villageId;
        public int Index { get; } = index;
        public int Counter { get; } = counter;
        public byte[] Stock { get; } = stock;
    }

    // Original HD counters. Each plan owns its copies. Alternate story maps
    // must not be the only source of an item in an Open World campaign.
    public static Shelf[] OriginalShops() =>
    [
        new("va1", 0, 3, [25, 26]),
        new("va1", 0, 6, [1, 2, 9, 10, 11, 27, 30]),
        new("va2", 1, 3, [25, 73, 26]),
        new("va2", 1, 5, [2, 10, 11, 32, 46, 67]),
        new("va3", 2, 3, [25, 26]),
        new("va3", 2, 6, [2, 3, 10, 11, 12, 38, 42]),
        new("va5", 5, 3, [25, 63]),
        new("vac", 12, 3, [25, 72, 83, 73]),
        new("vac", 12, 6, [7, 19, 20, 21, 70, 40, 51]),
        new("vb1", 14, 3, [25, 26, 63]),
        new("vb2", 15, 3, [25, 26, 73]),
        new("vb2", 15, 6, [3, 12, 13, 67, 38, 32, 47, 11]),
        new("vb3", 16, 5, [14, 15, 68, 28, 33, 43, 48]),
        new("vb6", 43, 3, [25, 72, 71, 143]),
        new("vb6", 43, 6, [25, 71, 145, 64]),
        new("vc2", 50, 3, [25, 72, 152]),
        new("vc2", 50, 7, [4, 12, 15, 16, 39]),
        new("vc4", 52, 3, [25, 26]),
        new("vc4", 52, 5, [2, 3, 13, 17, 54, 44]),
        new("vd1", 55, 3, [25, 72, 71]),
        new("vd1", 55, 5, [4, 5, 17, 18, 29, 51, 50]),
        new("vd2", 56, 3, [25, 72, 142, 163, 101]),
        new("vd3", 57, 3, [25, 26, 66, 162, 100]),
        new("ve1", 62, 3, [25, 72, 26, 65, 151, 161]),
        new("ve1", 62, 5, [5, 6, 19, 21, 40]),
        new("vg1", 72, 3, [25, 83, 62, 149, 160]),
        new("vg1", 72, 6, [4, 5, 18, 19, 69, 45, 34, 55]),
        new("vz2", 82, 3, [25, 73]),
        new("vz2", 82, 5, [2, 10, 11, 32, 46, 67]),
        new("vz3", 83, 3, [25, 26]),
        new("vz3", 83, 6, [2, 3, 10, 11, 12, 38, 42]),
        new("vz5", 84, 3, [25, 63]),
    ];

    private readonly bool _openWorld;
    private Shelf[]? _original, _rolled;

    private byte[]? ItemShelf(byte[] stock, int village)
    {
        if (!_openWorld || (!_variety && stock[0] != Medicine)) return null;
        if (_original == null)
        {
            _original = OriginalShops();
            _rolled = OriginalShops();
            ShuffleSlots(_rolled, false);
            ShuffleSlots(_rolled, true);
            if (_variety)
            {
                // Keep complete, legal gear sets, then mix physical slots independently.
                foreach (var shop in _rolled)
                    if (_equipment[shop.Stock[0]])
                        for (int i = 0; i < shop.Stock.Length; i++)
                            if (_equipment[shop.Stock[i]]) shop.Stock[i] = _replacement[shop.Stock[i]];
                ShuffleSlots(_rolled, false, true);
                ShuffleSlots(_rolled, true, true);
            }
        }
        for (int i = 0; i < _original.Length; i++)
        {
            // The Great Forest has two item counters with the same village ID.
            var source = _original[i];
            if (source.Index == village && stock.AsSpan().SequenceEqual(source.Stock))
                return (byte[])_rolled![i].Stock.Clone();
        }
        return null;
    }

    public static bool Alternate(Shelf shop) => shop.VillageId is "vac" or "vz2" or "vz3" or "vz5";

    private void ShuffleSlots(Shelf[] shops, bool alternate, bool gear = false)
    {
        var slots = new List<(byte[] Shelf, int Slot)>();
        foreach (var shop in shops)
        {
            bool variant = Alternate(shop);
            if (variant != alternate || (gear ? !_equipment[shop.Stock[0]] : shop.Stock[0] != Medicine)) continue;
            // Slot zero uses the existing basic supply roll. Unlisted items
            // (paints, flower seeds and Sugar) stay with their shopkeepers.
            for (int i = gear ? 0 : 1; i < shop.Stock.Length; i++)
                if (_replacement[shop.Stock[i]] != 0) slots.Add((shop.Stock, i));
        }

        // Exchange physical shelf positions. A repeated Antitoxin can no longer
        // turn a single rare orb into nine copies or remove it from the world.
        string domain = alternate ? "s1.openworld.alternate.v2" : "s1.openworld.items.v2";
        var rng = new SeededShuffle(gear ? domain + ".gear" : domain, _seed);
        for (int pass = 0; pass < 8; pass++)
            foreach (var (left, i) in slots)
            {
                var (right, j) = slots[rng.Next(slots.Count)];
                if (ReferenceEquals(left, right) || Array.IndexOf(left, right[j]) >= 0 || Array.IndexOf(right, left[i]) >= 0) continue;
                (left[i], right[j]) = (right[j], left[i]);
            }
    }
}
