extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using SuikodenRandomizer.Core.OpenWorld;
using NativeRewards = Il2CppSystem.Collections.Generic.List<GSD2.HAVE2_DATA>;
using Overlay = GSD2.EventOverlayClass.Overlay_AddItem2;

namespace SuikodenRandomizer.Suikoden2Plugin;

// The native event asks for its scripted category and ID, not a slot index. Leave that
// lookup intact. Both the popup and the inventory grant subsequently read this same window.
[HarmonyPatch(typeof(Overlay), nameof(Overlay.AI2EV_SetItem))]
internal static class Gsd2CampaignChests
{
    private sealed class Row
    {
        internal readonly NativeRewards Stock;
        internal readonly GSD2.HAVE2_DATA?[] Donors;
        internal Row(NativeRewards stock)
        {
            Stock = stock;
            Donors = new GSD2.HAVE2_DATA?[stock.Count];
        }
    }

    private static IntPtr _gameData;
    private static string? _seed;
    private static Dictionary<(int Area, int Map), Row> _rows = new();

    [HarmonyPostfix]
    internal static void Postfix(Overlay __instance, Overlay.ADD_ITEM2_EV __0)
    {
        if (Gsd2Runtime.Current is not { IsAdmitted: true, ShuffleStoryChests: true } run) return;
        try
        {
            if (__0?.ai_win is not { get_item: { } original } window ||
                __instance.para is not { Count: >= 4 } args || args[0] != 0 ||
                args[1] != window.add_item_no || args[2] != window.add_use_cnt ||
                GSD2.OldSrcBase.sys_work?.mcon is not { } map ||
                GSD2.BootProgram._game_data_src is not { } data) return;

            if (_seed != run.CampaignSeed || _gameData != data.Pointer)
            {
                if (data.g_takara_item_tbl is not { Count: > 0 }) return;
                _rows = Snapshot(data, run.CampaignSeed);
                _seed = run.CampaignSeed;
                _gameData = data.Pointer;
            }

            if (!_rows.TryGetValue((map.ano, map.vno), out var row)) return;
            byte number = window.add_item_no;
            byte use = window.add_use_cnt;
            int slot = -1;
            for (int i = 0; i < row.Stock.Count; i++)
            {
                var entry = row.Stock[i];
                if (entry is null || entry.kind == 255 || entry.no == 255) break;
                if (entry.no != number || ((entry.kind ^ use) & 0x70) != 0) continue;
                if (slot >= 0)
                {
                    slot = ResolveRepeated(__instance, map, number, use);
                    break;
                }
                if (entry.union_data?.Pointer != original.Pointer || row.Donors[i] is null) return;
                slot = i;
            }
            if ((uint)slot >= (uint)row.Donors.Length || row.Donors[slot] is not { } donor ||
                donor.union_data is not { NameID: > 0 } payload) return;
            var source = row.Stock[slot];
            if (source.no != number || ((source.kind ^ use) & 0x70) != 0) return;

            // Preserve count/flag bits, identification, stock cancel/retry logic and flag writes.
            byte donorNumber = donor.no;
            byte donorUse = (byte)((use & 0x8f) | (donor.kind & 0x70));
            try
            {
                window.get_item = payload;
                window.add_item_no = donorNumber;
                window.add_use_cnt = donorUse;
            }
            catch
            {
                window.get_item = original;
                window.add_item_no = number;
                window.add_use_cnt = use;
                throw;
            }
        }
        catch (Exception error) { run.Trace("Using original treasure pickup: " + error.Message); }
    }

    private static int ResolveRepeated(Overlay overlay, GSD2.MACHICON map, byte number, byte use)
    {
        // ECOverlayGo temporarily advances the cursor over the seven-byte command during Entry.
        if (map.econ is not { coml: { } lines } events || overlay.cno >= lines.Count ||
            lines[overlay.cno] is not { command: { } command } line) return -1;
        int pos = line.cmdIdx - 7;
        if (pos < 0 || pos > command.Count - 7 || command[pos] != 0x1e || command[pos + 2] != 4 ||
            command[pos + 3] != 0 || command[pos + 4] != number || command[pos + 5] != use ||
            command[pos + 6] != overlay.para[3]) return -1;
        return Gsd2ChestPlan.RepeatedSlot(map.ano, map.vno, events.mno, line.cno, pos, (use & 0x70) << 8 | number);
    }

    private static Dictionary<(int Area, int Map), Row> Snapshot(GSD2.IMPORT_GAME_DATA data, string seed)
    {
        var table = data.g_takara_item_tbl;
        var rows = new List<Row>();
        var places = new List<(int Area, int Map)>();
        var items = new List<int[]>();
        var result = new Dictionary<(int Area, int Map), Row>();
        for (int a = 0; a < table.Count; a++)
        {
            if (table[a]?.data is not { } area) continue;
            for (int m = 0; m < area.Count; m++)
            {
                if (area[m]?.data is not { Count: > 0 } stock) continue;
                var row = new Row(stock);
                var keys = new int[stock.Count];
                for (int i = 0; i < keys.Length; i++) keys[i] = stock[i] is { } item ? item.kind << 8 | item.no : -1;
                rows.Add(row);
                places.Add((a, m));
                items.Add(keys);
                result.Add((a, m), row);
            }
        }
        foreach (var (slot, donor) in Gsd2ChestPlan.BuildDelivery(seed, items, places))
            rows[slot.Row].Donors[slot.Index] = rows[donor.Row].Stock[donor.Index];
        return result;
    }
}
