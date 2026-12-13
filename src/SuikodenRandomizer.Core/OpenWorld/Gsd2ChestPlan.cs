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
                for (int alias = 0; alias < sources.Count; alias++) result.Add(sources[alias], donors[alias]);
            }
        }
        return result;
    }
}
