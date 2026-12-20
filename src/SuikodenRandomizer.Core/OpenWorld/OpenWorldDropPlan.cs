using System;

namespace SuikodenRandomizer.Core.OpenWorld;

/// <summary>Seeded replacements for the three native item/chance pairs on an S1 enemy.</summary>
public sealed class OpenWorldDropPlan
{
    // All distinct item IDs actually awarded by the supported monster assets.
    // A one-to-one shuffle keeps every native drop obtainable somewhere in its pool.
    private static readonly int[] Items =
    {
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26,
        27, 29, 30, 31, 34, 35, 36, 37, 39, 40, 41, 43, 44, 45, 47, 48, 49, 50, 51, 52, 53, 54,
        55, 56, 58, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 76, 77, 78, 83, 94, 98,
        114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131,
        132, 133, 134, 135, 139, 149, 150, 153, 154, 155, 164, 165, 166, 167, 168, 169
    };

    // Percentage and frequency among the 165 populated native drop slots.
    private static readonly (byte Percent, int Count)[] Chances =
    {
        (2, 17), (3, 1), (4, 3), (5, 12), (6, 57), (7, 9), (8, 10), (9, 10),
        (10, 25), (12, 4), (13, 4), (14, 1), (15, 7), (18, 1), (20, 2), (80, 2)
    };
    private readonly byte[] _replacement = new byte[256];
    private readonly string _seed;
    private readonly bool _reusableTalisman;

    public OpenWorldDropPlan(string seed, bool reusableTalisman = false)
    {
        _seed = seed;
        _reusableTalisman = reusableTalisman;
        int[] shuffled = (int[])Items.Clone();
        new SeededShuffle("s1.openworld.enemy-drops.v1", seed).Shuffle(shuffled);
        for (int i = 0; i < shuffled.Length; i++)
            _replacement[shuffled[i]] = (byte)shuffled[(i + 1) % shuffled.Length];
    }

    public void Apply(string monster, byte[] pairs, bool shuffleItems, bool shuffleRarity)
    {
        if (pairs.Length != 6) return;
        var rates = shuffleRarity ? new SeededShuffle("s1.openworld.enemy-rarity.v1." + monster, _seed) : null;
        for (int i = 0; i < pairs.Length; i += 2)
        {
            // This slot is selected before the native roll modulo 100.
            // A forced reward must not enter either shuffle or consume a draw.
            if (pairs[i] == 0 || pairs[i + 1] is 0 or >= 100) continue;
            if (shuffleItems && _replacement[pairs[i]] != 0) pairs[i] = _replacement[pairs[i]];
            if (_reusableTalisman && pairs[i] == 73) pairs[i] = 72;
            if (rates is null) continue;
            int draw = rates.Next(165);
            foreach (var (percent, count) in Chances)
            {
                if (draw < count) { pairs[i + 1] = percent; break; }
                draw -= count;
            }
        }
    }
}
