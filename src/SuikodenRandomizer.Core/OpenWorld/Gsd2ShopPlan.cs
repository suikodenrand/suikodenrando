using System;
using System.Collections.Generic;
using System.Globalization;

namespace SuikodenRandomizer.Core.OpenWorld;

public sealed class Gsd2ShopPlan
{
    // Merchandise actually sold by the retail town shops. Keep equipment in its
    // original slot and rare-only goods out of ordinary stock. Medicine, Escape
    // Talismans, recipes, hammers, the Rose Brooch and other quest goods stay put.
    private static readonly (int Type, int[] Items)[] Groups =
    {
        (0, new[] { 2, 3, 4, 5, 6, 8, 9, 10, 12, 13, 15, 16, 18, 19, 30 }),
        (1, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }), (1, new[] { 10, 12 }),
        (1, new[] { 13, 14, 15, 16, 17, 18, 19, 20, 22, 23, 25, 26, 28, 35 }),
        (1, new[] { 24, 29, 31, 32, 37 }),
        (1, new[] { 38, 39, 40, 43 }),
        (1, new[] { 45, 46, 47, 65 }), (1, new[] { 50, 51, 52, 66 }),
        (1, new[] { 55, 56, 57, 58, 59, 60, 61, 64, 67, 68, 69, 74, 77, 79 }),
        (1, new[] { 70, 72, 73, 80, 81, 82, 83 }),
    };

    private readonly string _seed;
    private readonly Dictionary<(int Type, int Id), byte> _stock = new();

    public Gsd2ShopPlan(string seed)
    {
        _seed = seed;
        for (int i = 0; i < Groups.Length; i++)
        {
            var (type, goods) = Groups[i];
            var shuffled = (int[])goods.Clone();
            new SeededShuffle("s2.story.shop.stock.v1." + i.ToString(CultureInfo.InvariantCulture), seed).Shuffle(shuffled);
            for (int slot = 0; slot < goods.Length; slot++)
                _stock[(type, goods[slot])] = (byte)shuffled[slot];
        }
    }

    public byte Merchandise(byte type, byte item) => _stock.TryGetValue((type, item), out var donor) ? donor : item;

    // Enumerate the planner's eligible keys without exposing writable copies of the groups.
    public static IEnumerable<(byte Type, byte Item)> EligibleGoods()
    {
        foreach (var (type, items) in Groups)
            foreach (int item in items) yield return ((byte)type, (byte)item);
    }

    public uint Price(int store, int type, int item, uint original)
    {
        if (original == 0 || !_stock.ContainsKey((type, item))) return original;
        string domain = string.Format(CultureInfo.InvariantCulture, "s2.story.shop.price.v1.{0}.{1}.{2}", store, type, item);
        long percent = 65 + new SeededShuffle(domain, _seed).Next(81);
        return (uint)Math.Clamp(((long)original * percent + 50) / 100, 1, int.MaxValue);
    }
}
