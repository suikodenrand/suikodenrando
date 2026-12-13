using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2ChestChecks
{
    private const int End = 65535;

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    internal static void Run(string[] args)
    {
        var game = BootProgram._game_data_src = new IMPORT_GAME_DATA();
        var area = new NestData<NestData<HAVE2_DATA>>();
        game.g_takara_item_tbl.Add(area);
        int[][] original =
        {
            new[] { 1, 2, 7, 8, (80 << 8) + 9, End },
            new[] { 1, 2, 7, 8, (80 << 8) + 9, End },
            new[] { 2, 7, 8, End },
            new[] { 10, 13, 18, 19, 20, 21, 22, End },
            new[] { (32 << 8) + 13, (32 << 8) + 14, 6, 35, (9 << 8) + 1, End }
        };
        foreach (var map in original)
        {
            var row = new NestData<HAVE2_DATA>();
            foreach (var item in map) row.data.Add(new() { kind = (byte)(item >> 8), no = (byte)item });
            area.data.Add(row);
        }
        var run = Gsd2Runtime.Current = new Gsd2Runtime { ShuffleStoryChests = true };
        var stock = BootProgram.GetTakaraItemTableData(0, 0);
        var view = stock;
        Gsd2CampaignChests.Postfix(ref view);
        Check(view == stock, "Treasure shuffle touched unbound S2 game.");
        run.IsAdmitted = true;
        run.ShuffleStoryChests = false;
        Gsd2CampaignChests.Postfix(ref view);
        Check(view == stock, "Disabled S2 treasure shuffle replaced a table.");
        run.ShuffleStoryChests = true;
        string? first = null;
        for (int sample = 0; sample < 2; sample++)
        {
            run.CampaignSeed = sample.ToString();
            var plan = Gsd2ChestPlan.Build(run.CampaignSeed, original);
            var pools = plan.Keys.Select(key => original[key.Row][key.Index]).Order().ToArray();
            Check(plan.Values.Select(key => original[key.Row][key.Index]).Order().SequenceEqual(pools), "Chest shuffle altered reward counts.");
            Check(plan.Keys.All(k => Gsd2ChestPlan.IsOrdinary(original[k.Row][k.Index])), "A protected chest entered the shuffle.");
            int[][] actual = new int[original.Length][];
            for (int map = 0; map < original.Length; map++)
            {
                var native = BootProgram.GetTakaraItemTableData(0, map);
                view = native;
                Gsd2CampaignChests.Postfix(ref view);
                actual[map] = new int[view.Count];
                for (int slot = 0; slot < view.Count; slot++)
                {
                    int source = original[map][slot];
                    var expected = plan.TryGetValue((map, slot), out var donor) ? area.data[donor.Row].data[donor.Index] : native[slot];
                    Check(view[slot] == expected && (native[slot].kind << 8 | native[slot].no) == source, "S2 native chest payload changed or escaped the view.");
                    actual[map][slot] = view[slot].kind << 8 | view[slot].no;
                }
            }
            Check(actual[0].SequenceEqual(actual[1]) && actual[2].Take(3).SequenceEqual(actual[0].Skip(1).Take(3)), "S2 alternate dungeon states disagree on their rewards.");
            string current = string.Join(",", actual.SelectMany(row => row));
            Check(first is null || first != current, "A new campaign seed reused the previous chest mapping.");
            first = current;
        }
        Gsd2Runtime.Current = null;
        if (args is ["--chest-corpus", var path]) CheckGameData(path);
    }

    private static void CheckGameData(string path)
    {
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream);
        var rows = doc.RootElement.GetProperty("data").GetProperty("g_takara_item_tbl").EnumerateArray()
            .SelectMany(area => area.GetProperty("data").EnumerateArray())
            .Select(map => map.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("kind").GetInt32() << 8 | item.GetProperty("no").GetInt32()).ToArray())
            .ToArray();
        var stock = rows.SelectMany(row => row).Where(Gsd2ChestPlan.IsOrdinary).Order().ToArray();
        for (int seed = 0; seed < 64; seed++)
        {
            var plan = Gsd2ChestPlan.Build(seed.ToString(), rows);
            Check(plan.Count == stock.Length && plan.Values.Select(v => rows[v.Row][v.Index]).Order().SequenceEqual(stock), "Installed S2 treasure corpus lost or gained rewards.");
            int Result(int area, int map, int slot)
            {
                int row = 36 * area + map;
                return plan.TryGetValue((row, slot), out var d) ? rows[d.Row][d.Index] : rows[row][slot];
            }
            for (int i = 0; i < 3; i++)
                Check(Result(4, 13, i) == Result(4, 7, i) && Result(6, 14, i) == Result(6, 1, i + 3), "Installed alternate dungeon variants diverged.");
        }
        Console.WriteLine($"Verified {stock.Length} ordinary treasure slots on 64 seeds against the installed Suikoden II game table.");
    }
}
