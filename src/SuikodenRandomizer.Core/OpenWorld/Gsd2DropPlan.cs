using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.Core.OpenWorld;

/// <summary>Suikoden II packs an item's category and charges in the second byte of its drop.</summary>
public sealed class Gsd2DropPlan
{
    // Distinct native (item_no, use_cnt) pairs among chance-based monster drops.
    // Keep category and charges together so replacements are valid inventory entries.
    private static readonly (byte Usage, byte[] Items)[] Pool =
    {
        (0x00, new byte[] { 1 }),
        (0x01, new byte[] { 8, 10, 11, 14, 16, 17, 19, 31, 32, 33, 34, 60, 65, 67 }),
        (0x02, new byte[] { 2, 6, 7, 12, 15 }),
        (0x03, new byte[] { 1, 2, 5, 10, 13, 20 }),
        (0x04, new byte[] { 1, 2, 3, 4, 5 }),
        (0x05, new byte[] { 1, 2 }),
        (0x06, new byte[] { 1, 3 }),
        (0x07, new byte[] { 1, 2 }),
        (0x08, new byte[] { 1, 4 }),
        (0x10, new byte[] { 2, 3, 4, 5, 6, 7, 9, 10, 11, 16, 17, 19, 20, 21, 25, 27, 28, 30, 36, 38, 39,
            41, 43, 47, 49, 50, 51, 52, 53, 55, 56, 57, 58, 61, 62, 64, 65, 66, 67, 68, 69, 73,
            74, 76, 77, 78, 79, 84 }),
        (0x20, new byte[] { 2, 4, 5, 6, 8, 10, 19, 20, 21, 23, 24, 25, 26, 27, 28, 30, 31, 65, 66, 69, 72,
            73, 74, 76, 77, 78, 79, 80, 81, 82, 85, 92, 95, 96 }),
        (0x30, new byte[] { 2, 3 }),
        (0x40, new byte[] { 41 }),
        (0x50, new byte[] { 13, 14, 21, 39, 40, 41, 54, 63 }),
        (0x63, new byte[] { 169 }),
        (0x64, new byte[] { 15, 67, 85, 86, 161 }),
        (0x65, new byte[] { 23, 124, 187, 189, 191 }),
        (0x66, new byte[] { 199, 204 }),
        (0x68, new byte[] { 211, 215 }),
        (0xC0, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15, 16, 18, 19, 20, 21, 22 }),
    };
    // Native byte probabilities and their observed frequencies. 255 is a guaranteed award.
    private static readonly (byte Rate, int Count)[] Rates = { (1, 1), (2, 68), (3, 2), (5, 272), (10, 185), (15, 34), (20, 2) };
    private readonly Dictionary<int, (byte Item, byte Usage)> _replacement = new();
    private readonly string _seed;

    public Gsd2DropPlan(string seed)
    {
        _seed = seed;
        var items = new List<int>();
        foreach (var (usage, ids) in Pool)
            foreach (var id in ids) items.Add(id | usage << 8);
        var shuffled = items.ToArray();
        new SeededShuffle("s2.story.enemy-drops.v1", seed).Shuffle(shuffled);
        for (int i = 0; i < shuffled.Length; i++)
        {
            int donor = shuffled[(i + 1) % shuffled.Length];
            _replacement[shuffled[i]] = ((byte)donor, (byte)(donor >> 8));
        }
    }

    public static IEnumerable<(byte Item, byte Usage)> EligibleDrops()
    {
        foreach (var (usage, items) in Pool)
            foreach (byte item in items) yield return (item, usage);
    }

    public (byte Item, byte Usage) Replacement(byte item, byte usage) =>
        _replacement.TryGetValue(item | usage << 8, out var donor) ? donor : (item, usage);

    public (byte Item, byte Usage, byte Rate) Roll(string monster, int slot, byte item, byte usage, byte rate, bool shuffleItems, bool shuffleRarity)
    {
        if (item == 0 || rate is 0 or 255) return (item, usage, rate);
        if (shuffleItems) (item, usage) = Replacement(item, usage);
        if (shuffleRarity)
        {
            var rng = new SeededShuffle("s2.story.enemy-rarity.v1." + monster, _seed);
            // Draw slots in native order so their rates are independent and retries are deterministic.
            int draw = 0;
            for (int i = 0; i <= slot; i++) draw = rng.Next(564);
            foreach (var (value, count) in Rates)
            {
                if (draw < count) { rate = value; break; }
                draw -= count;
            }
        }
        return (item, usage, rate);
    }
}
