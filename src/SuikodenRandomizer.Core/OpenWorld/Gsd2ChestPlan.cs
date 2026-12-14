using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.OpenWorld;

public static class Gsd2ChestPlan
{
    public static bool IsOrdinary(int packed)
    {
        int kind = packed >> 8;
        int item = packed & 255;
        return kind switch
        {
            0 => item is 1 or 2 or 7 or 8 or 10 or 13 or >= 18 and <= 27 or 34,
            16 => item is > 0 and < 255,
            32 => item is > 0 and < 255 and not (13 or 14), // Bright Shield and Black Sword.
            _ => false
        };
    }

    // Each row is one map's treasure table, including quest items and termination markers.
    // Alternate map states sometimes carry the same treasures in a duplicate or partial row.
    // Shuffle these locations together and retain the exact multiset of native reward records.
    public static IReadOnlyDictionary<(int Row, int Index), (int Row, int Index)> Build(string seed, IReadOnlyList<int[]> rows)
        => BuildCore(seed, rows, null);

    // Keep the original v1 permutation, including the number/order of RNG draws. Alternative
    // scripts for one flag need one physical reward even if they occupy different table slots.
    public static IReadOnlyDictionary<(int Row, int Index), (int Row, int Index)> BuildDelivery(
        string seed, IReadOnlyList<int[]> rows, IReadOnlyList<(int Area, int Map)> places)
    {
        if (places.Count != rows.Count) throw new ArgumentException("Missing S2 treasure coordinates.", nameof(places));
        return BuildCore(seed, rows, places);
    }

    // Repeated native keys can indicate different chests or branches of a single event.
    // These alternatives share a success flag within the same town and the same original key.
    public static int CanonicalSlot(int area, int map, int slot) => (area, map, slot) switch
    {
        (2, 20, 1 or 2) => 0, // event 24/80
        (2, 20, 7) => 6,      // event 24/40
        (5, 2, 2) => 1,       // event 31/40
        (7, 9, 7 or 8) => slot - 2, // treasure 06/10 and 06/20
        _ => slot
    };

    // The event index is COMMAND_LINE.cno, not the overlay's active line index.
    // Use the submap array index, since the serialized mapno can itself repeat.
    public static int RepeatedSlot(int area, int map, int submap, int script, int offset, int key)
        => (area, map, submap, script, offset, key) switch
        {
            (2, 20, 0, 61, 10, 0x1022) => 0,
            (2, 20, 0, 62, 15, 0x1022) => 1,
            (2, 20, 0, 65, 15, 0x1022) => 2,
            (2, 20, 0, 231, 11, 0x2004) => 6,
            (2, 20, 0, 233, 11, 0x2004) => 7,
            (5, 2, 3, 1 or 2, 9, 0x2006) => script,
            (7, 9, 1, >= 6 and <= 8, 12, 0x103c) => script - 6,
            (7, 9, 3, 2, 12, 0x103c) => 4,
            (7, 9, 5 or 6, 4, 12, 0x1029) => submap == 5 ? 5 : 7,
            (7, 9, 5 or 6, 5, 12, 0x104f) => submap == 5 ? 6 : 8,
            (9, 1, 2, 45 or 47, 9, 0x0001) => script == 45 ? 3 : 4,
            _ => -1
        };

    private static IReadOnlyDictionary<(int Row, int Index), (int Row, int Index)> BuildCore(
        string seed, IReadOnlyList<int[]> rows, IReadOnlyList<(int Area, int Map)>? places)
    {
        var layouts = rows.Select(row => string.Join(",", row)).ToArray();
        var groups = new Dictionary<(string Layout, int Slot), List<(int Row, int Index)>>();
        for (int row = 0; row < rows.Count; row++)
        {
            if (!rows[row].Any(IsOrdinary)) continue;
            int[] entries = rows[row];
            int length = Array.IndexOf(entries, 0xffff);
            if (length < 0) length = entries.Length;
            string layout = layouts[row];
            int offset = 0;
            // The two shortened dungeon variants omit a contiguous section of the full table.
            // Restrict matching to three or more identical consecutive rewards.
            if (length >= 3)
            {
                for (int candidate = 0; candidate < rows.Count; candidate++)
                {
                    int[] full = rows[candidate];
                    if (full.Length <= entries.Length) continue;
                    for (int i = 0; i + length <= full.Length; i++)
                    {
                        if (!entries.AsSpan(0, length).SequenceEqual(full.AsSpan(i, length))) continue;
                        layout = layouts[candidate];
                        offset = i;
                        break;
                    }
                    if (layout != layouts[row]) break;
                }
            }
            for (int i = 0; i < length; i++)
            {
                if (!IsOrdinary(entries[i])) continue;
                var key = (layout, offset + i);
                if (!groups.TryGetValue(key, out var aliases)) groups.Add(key, aliases = new());
                aliases.Add((row, i));
            }
        }
        var result = new Dictionary<(int Row, int Index), (int Row, int Index)>();
        foreach (var bucket in groups.Values.GroupBy(slots => slots.Count))
        {
            var groupsOfSize = bucket.ToArray();
            int[] shuffled = Enumerable.Range(0, groupsOfSize.Length).ToArray();
            new SeededShuffle("s2.story.treasure.v1." + bucket.Key, seed).Shuffle(shuffled);
            for (int i = 0; i < shuffled.Length; i++)
            {
                var sources = groupsOfSize[shuffled[i]];
                var donors = groupsOfSize[shuffled[(i + 1) % shuffled.Length]];
                // Equal item IDs in different layouts can have different embedded stats.
                // For delivery use the same native record across an entire alias group.
                for (int alias = 0; alias < sources.Count; alias++) result.Add(sources[alias], donors[places is null ? alias : 0]);
            }
        }
        if (places is not null)
        {
            for (int row = 0; row < rows.Count; row++)
            {
                var (area, map) = places[row];
                for (int i = 0; i < rows[row].Length; i++)
                {
                    int slot = CanonicalSlot(area, map, i);
                    if (slot != i && rows[row][i] == rows[row][slot] && result.ContainsKey((row, i)) &&
                        result.TryGetValue((row, slot), out var donor)) result[(row, i)] = donor;
                }
            }
        }
        return result;
    }
}
