extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using SuikodenRandomizer.Core.OpenWorld;
using NativeRewards = Il2CppSystem.Collections.Generic.List<GSD2.HAVE2_DATA>;

namespace SuikodenRandomizer.Suikoden2Plugin;

[HarmonyPatch(typeof(GSD2.BootProgram), nameof(GSD2.BootProgram.GetTakaraItemTableData))]
internal static class Gsd2CampaignChests
{
    private static IntPtr _gameData;
    private static string? _seed;
    private static Dictionary<IntPtr, GSD2.HAVE2_DATA[]> _replacements = new();

    [HarmonyPostfix]
    internal static void Postfix(ref NativeRewards __result)
    {
        if (__result is not { Count: > 0 } || Gsd2Runtime.Current is not { IsAdmitted: true, ShuffleStoryChests: true } run ||
            GSD2.BootProgram._game_data_src is not { } data) return;
        try
        {
            if (_seed != run.CampaignSeed || _gameData != data.Pointer)
            {
                if (data.g_takara_item_tbl is not { Count: > 0 } table) return;
                var rows = new List<NativeRewards>();
                for (int i = 0; i < table.Count; i++)
                {
                    if (table[i]?.data is not { } area) continue;
                    for (int j = 0; j < area.Count; j++)
                        if (area[j]?.data is { Count: > 0 } row) rows.Add(row);
                }
                var items = new List<int[]>(rows.Count);
                foreach (var row in rows)
                {
                    var keys = new int[row.Count];
                    for (int i = 0; i < row.Count; i++) keys[i] = row[i] is { } item ? item.kind << 8 | item.no : -1;
                    items.Add(keys);
                }
                var replacements = new Dictionary<IntPtr, GSD2.HAVE2_DATA[]>();
                foreach (var (slot, donor) in Gsd2ChestPlan.Build(run.CampaignSeed, items))
                {
                    var row = rows[slot.Row];
                    if (!replacements.TryGetValue(row.Pointer, out var copy))
                    {
                        copy = new GSD2.HAVE2_DATA[row.Count];
                        for (int i = 0; i < row.Count; i++) copy[i] = row[i];
                        replacements.Add(row.Pointer, copy);
                    }
                    copy[slot.Index] = rows[donor.Row][donor.Index];
                }
                _replacements = replacements;
                _seed = run.CampaignSeed;
                _gameData = data.Pointer;
            }
            if (!_replacements.TryGetValue(__result.Pointer, out var selected)) return;
            var result = new NativeRewards(selected.Length);
            foreach (var item in selected) result.Add(item);
            __result = result;
        }
        catch (Exception error) { run.Trace("Using original treasure table: " + error.Message); }
    }
}
