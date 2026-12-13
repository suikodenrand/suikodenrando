using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.Discovery;

// Both layouts of the first two chests use the same persistent collection bits.
// Select the two XP sites separately from the amounts and from all item rolls.
public sealed class OpenWorldPayoutChest
{
    public static IReadOnlyList<OpenWorldPayoutChest> All { get; } = Array.AsReadOnly(new OpenWorldPayoutChest[]
    {
        new("va2", 9, 32, 14, 172, 128, 700),
        new("va2", 9, 32, 20, 173, 1, 1000),
        new("va7", 4, 21, 16, 170, 16, 1000),
        new("va8", 9, 32, 22, 172, 2, 1000),
        new("vb3", 13, 16, 38, 173, 8, 700),
        new("vb5", 10, 16, 39, 175, 16, 2000),
        new("vc3", 25, 32, 17, 178, 8, 5000),
        new("ve2", 11, 7, 20, 184, 4, 5000)
    });

    private OpenWorldPayoutChest(string village, int map, int x, int y, byte bank, byte mask, int amount)
    {
        Village = village;
        Map = map;
        X = x;
        Y = y;
        FlagIndex = bank;
        FlagMask = mask;
        OriginalAmount = amount;
    }

    public string Village { get; }
    public int Map { get; }
    public int X { get; }
    public int Y { get; }
    public byte FlagIndex { get; }
    public byte FlagMask { get; }
    public int OriginalAmount { get; }

    public bool IsExperience(string? seed)
    {
        if (seed == null) return false;
        int[] indices = Enumerable.Range(0, All.Count).ToArray();
        new SeededShuffle("s1-open-world-xp-chests-v1", seed).Shuffle(indices);
        return this == All[indices[0]] || this == All[indices[1]];
    }

    public int Reward(string? seed)
    {
        if (seed == null) return OriginalAmount;
        var rng = new SeededShuffle($"s1-open-world-payout-v1-{FlagIndex:X2}-{FlagMask:X2}", seed);
        // 20% small, 60% ordinary, 15% large and 5% jackpot. No zero awards.
        bool xp = IsExperience(seed);
        return rng.Next(100) switch
        {
            < 20 => 1 + rng.Next(xp ? 49 : 99),
            < 80 => xp ? 50 + rng.Next(950) : 100 + rng.Next(4900),
            < 95 => xp ? 1000 + rng.Next(1500) : 5000 + rng.Next(20000),
            _ => xp ? 2500 + rng.Next(2501) : 25000 + rng.Next(75000)
        };
    }
}
