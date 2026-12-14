using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;
using Overlay = EventOverlayClass.Overlay_AddItem2;

internal static class Gsd2ChestChecks
{
    private const int End = 65535;
    private const string PondSeed = "f9f93352a2";

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    private static void Load(int[][] rows, (int Area, int Map)[] places)
    {
        var game = BootProgram._game_data_src = new IMPORT_GAME_DATA();
        for (int i = 0; i < rows.Length; i++)
        {
            var (a, m) = places[i];
            while (game.g_takara_item_tbl.Count <= a) game.g_takara_item_tbl.Add(new());
            var area = game.g_takara_item_tbl[a].data;
            while (area.Count <= m) area.Add(new());
            foreach (int key in rows[i])
                area[m].data.Add(new() { kind = (byte)(key >> 8), no = (byte)key });
        }
    }

    // Independent fixture coordinates for the pond and repeated keys. Submap means the
    // script array position, which can differ from the map number printed in the event.
    private static (int Submap, int Script, int Offset, byte OverlayId) EventAt(int a, int m, int i) => (a, m, i) switch
    {
        (1, 7, 0) => (1, 4, 12, 1),
        (1, 16, 0) => (1, 5, 12, 1),
        (2, 20, 0) => (0, 61, 10, 8),
        (2, 20, 1) => (0, 62, 15, 8),
        (2, 20, 2) => (0, 65, 15, 8),
        (2, 20, 6) => (0, 231, 11, 8),
        (2, 20, 7) => (0, 233, 11, 8),
        (5, 2, 1) => (3, 1, 9, 2),
        (5, 2, 2) => (3, 2, 9, 2),
        (7, 9, 0) => (1, 6, 12, 2),
        (7, 9, 1) => (1, 7, 12, 2),
        (7, 9, 2) => (1, 8, 12, 2),
        (7, 9, 4) => (3, 2, 12, 2),
        (7, 9, 5) => (5, 4, 12, 2),
        (7, 9, 6) => (5, 5, 12, 2),
        (7, 9, 7) => (6, 4, 12, 2),
        (7, 9, 8) => (6, 5, 12, 2),
        (9, 1, 3) => (2, 45, 9, 1),
        (9, 1, 4) => (2, 47, 9, 1),
        _ => (0, 0, 0, 0)
    };

    private static (Overlay Overlay, Overlay.ADD_ITEM2_EV Event) Lookup(int a, int m, int i, int key, byte extra = 0)
    {
        var (submap, script, offset, id) = EventAt(a, m, i);
        var map = OldSrcBase.sys_work.mcon;
        map.ano = a;
        map.vno = m;
        map.econ.mno = submap;
        byte number = (byte)key;
        byte use = (byte)((key >> 8) | extra);
        byte[] command = new byte[offset + 9];
        new byte[] { 0x1e, id, 4, 0, number, use, 0, 0x29, 2 }.CopyTo(command, offset);
        map.econ.coml[1] = new() { cno = script, command = new(command), cmdIdx = offset + 7 };
        var overlay = new Overlay { cno = 1, para = new(new byte[] { 0, number, use, 0 }) };
        var ev = new Overlay.ADD_ITEM2_EV { ai_win = new() { add_item_no = number, add_use_cnt = use } };
        overlay.AI2EV_SetItem(ev);
        return (overlay, ev);
    }

    private static void ExpectStock((Overlay Overlay, Overlay.ADD_ITEM2_EV Event) pickup)
    {
        var (overlay, ev) = pickup;
        var w = ev.ai_win;
        var before = (w.get_item, w.add_item_no, w.add_use_cnt, w.wflg);
        Gsd2CampaignChests.Postfix(overlay, ev);
        Check(before == (w.get_item, w.add_item_no, w.add_use_cnt, w.wflg), "Unqualified S2 pickup was modified.");
    }

    private static void CheckGuards(Gsd2Runtime run)
    {
        run.IsAdmitted = false;
        ExpectStock(Lookup(1, 7, 0, 8));
        run.IsAdmitted = true;
        run.ShuffleStoryChests = false;
        ExpectStock(Lookup(1, 7, 0, 8));
        run.ShuffleStoryChests = true;
        var pickup = Lookup(1, 7, 0, 8);
        pickup.Overlay.para[0] = 3;
        ExpectStock(pickup);
        pickup.Overlay.para[0] = 0;
        pickup.Overlay.para[1]++;
        ExpectStock(pickup);
        pickup.Overlay.para[1] = 8;
        pickup.Event.ai_win.get_item = new();
        ExpectStock(pickup);
        pickup.Event.ai_win.get_item = null;
        ExpectStock(pickup);
        ExpectStock(Lookup(1, 7, 0, 0x1008)); // Same ID as the pond, wrong category.
        pickup = Lookup(7, 9, 4, 0x103c);
        var line = pickup.Overlay.mcon.econ.coml[1];
        line.cmdIdx--;
        ExpectStock(pickup);
        line.cmdIdx++;
        line.command[line.cmdIdx - 7] = 0;
        ExpectStock(pickup);
        line.command[line.cmdIdx - 7] = 0x1e;
        line.cno = 111;
        ExpectStock(pickup);
    }

    private static void Replay(string seed, int[][] rows, (int Area, int Map)[] places, byte extra = 0)
    {
        Gsd2Runtime.Current!.CampaignSeed = seed;
        var raw = Gsd2ChestPlan.Build(seed, rows);
        var delivery = Gsd2ChestPlan.BuildDelivery(seed, rows, places);
        int Key((int Row, int Index) index) => rows[index.Row][index.Index];
        var pool = rows.SelectMany(row => row).Where(Gsd2ChestPlan.IsOrdinary).Order();
        Check(raw.Values.Select(Key).Order().SequenceEqual(pool), "Chest shuffle altered reward counts.");
        Check(raw.Keys.All(k => Gsd2ChestPlan.IsOrdinary(Key(k))) && raw.Keys.ToHashSet().SetEquals(delivery.Keys),
            "A protected chest entered the shuffle or an ordinary reward was omitted.");

        for (int r = 0; r < rows.Length; r++)
        {
            var (a, m) = places[r];
            var native = BootProgram.GetTakaraItemTableData(a, m);
            // Reverse order to catch access-order counters in repeated-key routing.
            for (int i = rows[r].Length - 1; i >= 0; i--)
            {
                int key = rows[r][i];
                Check((native[i].kind << 8 | native[i].no) == key, "The original native table changed.");
                if (key == End) continue;
                var pickup = Lookup(a, m, i, key, extra);
                var w = pickup.Event.ai_win;
                Check(w.get_item is not null, "Native lookup failed on its own original key.");
                if (!delivery.TryGetValue((r, i), out var d))
                {
                    ExpectStock(pickup);
                    continue;
                }
                int canonical = (a, m, i) switch
                {
                    (2, 20, 1 or 2) => 0,
                    (2, 20, 7) => 6,
                    (5, 2, 2) => 1,
                    (7, 9, 7 or 8) => i - 2,
                    _ => i
                };
                Check(Key(d) == Key(raw[(r, canonical)]) && d == delivery[(r, canonical)], "S2 saved assignment or alias changed.");
                var place = places[d.Row];
                var donor = BootProgram.GetTakaraItemTableData(place.Area, place.Map)[d.Index];
                var args = pickup.Overlay.para.ToArray();
                Gsd2CampaignChests.Postfix(pickup.Overlay, pickup.Event);
                if (w.get_item != donor.union_data || w.add_item_no != donor.no || w.add_use_cnt != (donor.kind | extra) ||
                    w.wflg != 0 || !args.SequenceEqual(pickup.Overlay.para.ToArray()))
                    throw new InvalidOperationException($"S2 pickup mismatch at {a}/{m}/{i} on {seed}. Expected {donor.kind}/{donor.no}, got {w.add_use_cnt}/{w.add_item_no}.");
            }
        }
    }

    internal static void Run(string[] args)
    {
        var previous = OldSrcBase.sys_work.mcon;
        OldSrcBase.sys_work.mcon = new();
        try
        {
            int[][] rows =
            {
                new[] { 1, 2, 7, 8, 0x5009, End },
                new[] { 1, 2, 7, 8, 0x5009, End },
                new[] { 2, 7, 8, End },
                new[] { 0x200d, 0x200e, 6, 35, 0x0902, End },
                new[] { 8, 34, 0x1010, 0x1003, End },
                new[] { 8, 34, 0x1010, 0x1003, End },
                new[] { 0x1022, 0x1022, 0x1022, 0x502d, 0x500c, 0x500c, 0x2004, 0x2004, End },
                new[] { 0x1008, 0x2006, 0x2006, End },
                new[] { 0x103c, 0x103c, 0x103c, 0x3007, 0x103c, 0x1029, 0x104f, 0x1029, 0x104f, End },
                new[] { 0x2052, 20, 0x101f, 1, 1, 2, End }
            };
            (int Area, int Map)[] places = { (0, 0), (0, 1), (0, 2), (0, 3), (1, 7), (1, 16), (2, 20), (5, 2), (7, 9), (9, 1) };
            Load(rows, places);
            var run = Gsd2Runtime.Current = new Gsd2Runtime { IsAdmitted = true, ShuffleStoryChests = true };
            CheckGuards(run);
            foreach (string seed in new[] { PondSeed, "0", "1", PondSeed })
            {
                Replay(seed, rows, places);
                Replay(seed, rows, places, 0x8f);
                var d = Gsd2ChestPlan.BuildDelivery(seed, rows, places);
                for (int i = 0; i < 3; i++) Check(d[(0, i + 1)] == d[(1, i + 1)] && d[(0, i + 1)] == d[(2, i)], "Partial aliases diverged.");
            }
            Load(rows, places);
            Replay(PondSeed, rows, places);
            if (args is ["--chest-corpus", var path]) CheckGameData(path);
        }
        finally
        {
            Gsd2Runtime.Current = null;
            BootProgram._game_data_src = null;
            OldSrcBase.sys_work.mcon = previous;
        }
    }

    private static void CheckGameData(string path)
    {
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream);
        var rows = doc.RootElement.GetProperty("data").GetProperty("g_takara_item_tbl").EnumerateArray()
            .SelectMany(area => area.GetProperty("data").EnumerateArray())
            .Select(map => map.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("kind").GetInt32() << 8 | item.GetProperty("no").GetInt32()).ToArray())
            .ToArray();
        Check(rows.Length == 12 * 36 && rows.Sum(r => r.Count(Gsd2ChestPlan.IsOrdinary)) == 162, "Unexpected S2 treasure corpus.");
        var places = Enumerable.Range(0, rows.Length).Select(i => (i / 36, i % 36)).ToArray();
        const int pond = 36 + 7;
        var trace = Gsd2ChestPlan.Build(PondSeed, rows);
        var shuffled = rows[pond].Select((k, i) => trace.TryGetValue((pond, i), out var d) ? rows[d.Row][d.Index] : k);
        Check(shuffled.SequenceEqual(new[] { 0x2052, 0x1052, 0x1008, 0x101e, End }) && trace[(pond, 0)] == (6 * 36 + 1, 7),
            "v1.0.3 pond trace changed or the ordered input table is wrong.");
        // Reproduce the old getter substitution. The surviving ID 8 has the wrong category.
        Load(new[] { shuffled.ToArray() }, new[] { (1, 7) });
        Check(Lookup(1, 7, 0, 8).Event.ai_win.get_item is null, "Old shuffled lookup unexpectedly found 0/8.");
        Load(rows, places);
        var original = Lookup(1, 7, 0, 8);
        var resolved = original.Event.ai_win;
        Check(resolved.get_item == BootProgram.GetTakaraItemTableData(1, 7)[0].union_data, "Original pond lookup failed.");
        Gsd2Runtime.Current!.CampaignSeed = PondSeed;
        Gsd2CampaignChests.Postfix(original.Overlay, original.Event);
        var orb = BootProgram.GetTakaraItemTableData(6, 1)[7];
        Check(resolved.add_item_no == 82 && resolved.add_use_cnt == 32 && resolved.get_item == orb.union_data,
            "Pond pickup did not resolve the expected orb, or confused it with the hat.");
        ExpectStock(original); // A repeated postfix must leave the already resolved reward intact.
        var valid = orb.union_data;
        orb.union_data = null;
        ExpectStock(Lookup(1, 7, 0, 8));
        orb.union_data = new() { NameID = 0 };
        ExpectStock(Lookup(1, 7, 0, 8));
        orb.union_data = valid;
        foreach (string seed in Enumerable.Range(0, 256).Select(s => s.ToString()).Prepend(PondSeed))
        {
            Replay(seed, rows, places);
            var d = Gsd2ChestPlan.BuildDelivery(seed, rows, places);
            foreach (var (r, full, skip) in new[] { (pond + 9, pond, 0), (4 * 36 + 13, 4 * 36 + 7, 0), (6 * 36 + 14, 6 * 36 + 1, 3) })
                for (int i = 0; i < rows[r].Length - 1; i++)
                    if (Gsd2ChestPlan.IsOrdinary(rows[r][i])) Check(d[(r, i)] == d[(full, i + skip)], "S2 alternate dungeon payloads diverged.");
        }
        Console.WriteLine("Verified 162 S2 ordinary pickups on 257 seeds including the pond trace, repeated keys and alternate layouts.");
    }
}
