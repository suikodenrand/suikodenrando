using System;
using System.Globalization;

namespace SuikodenRandomizer.Core.OpenWorld;

/// <summary>Seeded retail stock and purchase prices for the original S1 item and armor counters.</summary>
public sealed partial class OpenWorldShopPlan
{
    // Shop goods in the supported HD town data, grouped by use or equipment slot.
    // Restrictions deliberately leave paints, seeds, Sugar and other quest goods on their original shelves.
    private static readonly int[][] RetailGroups =
    {
        new[] { 26, 62, 63, 64, 65, 66, 71, 72, 73, 83, 142, 143, 145, 149, 151, 152 },
        new[] { 1, 2, 3, 4, 5, 6, 7 },
        new[] { 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 },
        new[] { 27, 28, 29, 30, 32, 33, 34, 38, 39, 40, 42, 43, 44, 45, 46, 47, 48, 50, 51, 54, 55 },
        new[] { 67, 68, 69, 70 },
    };
    private const byte Medicine = 25;
    public static bool IsRetailEquipment(ushort itemId)
    {
        for (int group = 1; group < RetailGroups.Length; group++)
            if (Array.IndexOf(RetailGroups[group], (int)itemId) >= 0) return true;
        return false;
    }

    private readonly string _seed;
    private readonly bool _variety;
    private readonly bool _reusableTalisman;
    private readonly byte[] _replacement = new byte[256];
    private readonly bool[] _equipment = new bool[256];

    public OpenWorldShopPlan(string seed, bool openWorld = true, bool variety = false, bool reusableTalisman = false,
        bool normalGearPool = false)
    {
        _openWorld = openWorld;
        _variety = openWorld && variety;
        _seed = seed;
        _reusableTalisman = openWorld && reusableTalisman;
        // Partition the substitution permutation before the two independent
        // shelf shuffles. Otherwise a normal item can exist only on an alternate map.
        var normal = new bool[256];
        if (_variety && normalGearPool)
            foreach (var shop in OriginalShops())
                if (!Alternate(shop) && IsRetailEquipment(shop.Stock[0]))
                    foreach (byte item in shop.Stock) normal[item] = true;
        for (int group = 0; group < RetailGroups.Length; group++)
        {
            int[] original = RetailGroups[group];
            var replacements = (int[])original.Clone();
            new SeededShuffle("s1.openworld.shop.stock.v1." + group.ToString(CultureInfo.InvariantCulture), seed).Shuffle(replacements);
            if (group != 0 && _variety && normalGearPool)
                for (int i = 0; i < original.Length; i++)
                {
                    bool required = normal[original[i]];
                    if (normal[replacements[i]] == required) continue;
                    int other = Array.FindIndex(replacements, i + 1, id => normal[id] == required);
                    (replacements[i], replacements[other]) = (replacements[other], replacements[i]);
                }
            for (int i = 0; i < original.Length; i++)
            {
                _replacement[original[i]] = (byte)replacements[i];
                _equipment[original[i]] = group != 0;
            }
        }
    }

    public byte[] Stock(byte[] original, int village, bool shuffleItems, bool shuffleEquipment)
    {
        if (original.Length == 0 || !(_equipment[original[0]] ? shuffleEquipment : shuffleItems))
            return WithoutTalisman((byte[])original.Clone());
        var shelf = ItemShelf(original, village);
        if (shelf == null)
        {
            // Preserve the existing equipment, story and nonstandard shop rules.
            shelf = (byte[])original.Clone();
            for (int i = 0; i < shelf.Length; i++)
            {
                byte replacement = _replacement[shelf[i]];
                if (replacement != 0) shelf[i] = replacement;
            }
        }
        // Medicine is the common first item in every item shop. Gregminster keeps
        // this inexpensive recovery item. Other towns can have a different basic supply.
        if (shelf[0] == Medicine && village != 0)
        {
            int[] supplies = _variety
                ? [Medicine, 26, 62, 63, 64, 65, 66, 71, 72, 73, 83, 142, 143, 145, 149, 151, 152]
                : [Medicine, 26, 71, 72, 73];
            new SeededShuffle("s1.openworld.shop.supplies.v1." + village.ToString(CultureInfo.InvariantCulture), _seed).Shuffle(supplies);
            foreach (int id in supplies)
            {
                if (Array.IndexOf(shelf, (byte)id, 1) >= 0) continue;
                shelf[0] = (byte)id;
                break;
            }
        }
        return WithoutTalisman(shelf);
    }

    private byte[] WithoutTalisman(byte[] shelf)
    {
        if (!_reusableTalisman || Array.IndexOf(shelf, (byte)73) < 0) return shelf;
        // Preserve counter capacity; prefer an unused recovery item.
        for (int i = 0; i < shelf.Length; i++)
            if (shelf[i] == 73)
            {
                foreach (byte id in new byte[] { 72, 71, 26, 25, 83 })
                {
                    if (Array.IndexOf(shelf, id) >= 0) continue;
                    shelf[i] = id;
                    break;
                }
                if (shelf[i] == 73) shelf[i] = 72;
            }
        return shelf;
    }

    public int PurchasePrice(byte item, int original, int village)
    {
        if (original <= 0 || (item != Medicine && _replacement[item] == 0)) return original;
        string domain = string.Format(CultureInfo.InvariantCulture, "s1.openworld.shop.price.v1.{0}.{1}", village, item);
        var rng = new SeededShuffle(domain, _seed);
        int percent = _variety ? 51 + rng.Next(170) : 65 + rng.Next(81);
        if (_variety && village == 0 && item == Medicine) percent = Math.Min(percent, 100);
        // Native resale uses half the normal price. Every randomized quote stays above it.
        return (int)Math.Clamp(((long)original * percent + 50) / 100, 1, int.MaxValue);
    }
}
