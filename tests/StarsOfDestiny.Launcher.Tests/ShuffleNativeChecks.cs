using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;

internal static class ShuffleNativeChecks
{
    internal static void Run()
    {
        string? game = Environment.GetEnvironmentVariable("SOD_GAME_DIR");
        string? assets = Environment.GetEnvironmentVariable("SOD_S2_REA_ASSETS");
        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(assets)) return;

        var actual = ShuffleNativeData.Load(game);
        using var gameData = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(assets, "gamedata.json")));
        using var strings = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(assets, "text_gsd2_en.json")));
        using var table = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(assets, "text_gsd2_tbl.json")));
        var text = strings.RootElement.GetProperty("data").GetProperty("textList").EnumerateArray()
            .ToDictionary(t => t.GetProperty("id").GetUInt32(), t => t.GetProperty("text").GetString());
        var links = table.RootElement.GetProperty("data").GetProperty("tableList").EnumerateArray()
            .ToDictionary(t => t.GetProperty("srcId").GetUInt32(), t => t.GetProperty("dstId").GetUInt32());
        string? Name(JsonElement record)
        {
            uint id = record.GetProperty("name").GetUInt32();
            var name = text[links.TryGetValue(id, out uint target) ? target : id];
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        var data = gameData.RootElement.GetProperty("data");
        string[] kinds = { "dogu_data", "bogu_data", "embl_data", "food_data", "trade_data", "ex_it_data", "dish_data" };
        var areas = data.GetProperty("g_takara_item_tbl");
        int row = 0;
        for (int a = 0; a < areas.GetArrayLength(); a++)
        {
            var maps = areas[a].GetProperty("data");
            for (int m = 0; m < maps.GetArrayLength(); m++)
            {
                var entries = maps[m].GetProperty("data");
                if (entries.GetArrayLength() == 0) continue;
                if (actual.Places[row] != (a, m) || actual.Rows[row].Length != entries.GetArrayLength())
                    throw new InvalidDataException($"S2 chest order differs at {a}/{m}.");
                for (int i = 0; i < entries.GetArrayLength(); i++)
                {
                    int kind = entries[i].GetProperty("kind").GetInt32(), id = entries[i].GetProperty("no").GetInt32();
                    string? name = kind == 255 ? null : Name(entries[i].GetProperty(kinds[kind >> 4]));
                    if (actual.Rows[row][i] != (kind << 8 | id) || actual.NameAt(row, i) != name)
                        throw new InvalidDataException($"S2 reward differs at {a}/{m}/{i}.");
                }
                row++;
            }
        }
        if (row != actual.Rows.Count) throw new InvalidDataException("Additional unverified S2 treasure rows.");
        for (int k = 0; k < kinds.Length; k++)
        {
            int i = 0;
            foreach (var item in data.GetProperty("ovit_data").GetProperty(kinds[k]).EnumerateArray())
            {
                if (Name(item) != actual.ItemName(k << 4, i) || item.GetProperty("botch").GetInt32() != actual.ItemValue(k << 4, i))
                    throw new InvalidDataException($"S2 catalog differs at {kinds[k]}[{i}].");
                i++;
            }
        }
        var characters = data.GetProperty("all_data_table");
        var stats = characters.GetProperty("c_varia_dat");
        var supplies = data.GetProperty("ovit_data").GetProperty("dogu_data");
        for (byte i = 0; i < supplies.GetArrayLength(); i++)
            if (actual.SupplyUses(i) != supplies[i].GetProperty("cnt").GetByte())
                throw new InvalidDataException($"S2 supply use count differs at {i}.");
        for (int i = 0; i < stats.GetArrayLength(); i++)
        {
            int level = stats[i].GetProperty("buki_lv").GetInt32();
            int type = characters.GetProperty("_serialized_ckd_info")[i].GetProperty("data")[1].GetInt32() & 15;
            int? weapon = type != 6 && level is >= 1 and <= 16 ? level : null;
            if (actual.Level(i) != stats[i].GetProperty("level").GetInt32() || actual.WeaponLevel(i) != weapon)
                throw new InvalidDataException($"S2 donor differs at {i}.");
            var (items, uses, fixedCount) = actual.StartingPockets(i);
            var pockets = stats[i].GetProperty("item_eqp").EnumerateArray().ToArray();
            if (fixedCount != characters.GetProperty("c_kotei_dat")[i].GetProperty("soubi_henkou").GetInt32() >> 6 ||
                !items.SequenceEqual(pockets.Select(p => p.GetProperty("item_no").GetByte())) ||
                !uses.SequenceEqual(pockets.Select(p => p.GetProperty("use_cnt").GetByte())))
                throw new InvalidDataException($"S2 pocket layout differs at {i}.");
        }
        var plan = Gsd2ChestPlan.BuildDelivery("f9f93352a2", actual.Rows, actual.Places);
        var donor = plan[(actual.Places.ToList().IndexOf((1, 7)), 0)];
        if (actual.Places[donor.Row] != (6, 1) || donor.Index != 7 || actual.NameAt(donor.Row, donor.Index) != "Double-Edged Orb")
            throw new InvalidDataException("S2 pond trace donor mismatch.");
        RejectMissingAndCorrupt();
        if (Environment.GetEnvironmentVariable("SOD_S2_BATTLE_RECORDS") is { Length: > 0 } battleRecords)
            CheckBattles(game, battleRecords);
        if (Environment.GetEnvironmentVariable("SOD_S2_SHOP_RECORDS") is { Length: > 0 } shopRecords)
            CheckShops(game, shopRecords, actual);
        Console.WriteLine("Verified local S2 bundle data against the independent REA export and rejected invalid input.");
    }

    private static void CheckBattles(string game, string battleRecords)
    {
        var actual = ShuffleBattleData.Load(new ShuffleBundleCatalog(game));
        using var expected = JsonDocument.Parse(File.ReadAllBytes(battleRecords));
        JsonElement Find(string kind, string id) => expected.RootElement.GetProperty("gsd2-classic-battle-" + kind + "-" + id);
        foreach (var actor in actual.Actors.Values)
        {
            var row = Find("monster_data", actor.Id);
            var drops = row.GetProperty("item_data").EnumerateArray().ToArray();
            if (actor.NameId != row.GetProperty("name_id").GetInt32() || actor.Hp != row.GetProperty("hp").GetUInt16() ||
                actor.Level != row.GetProperty("level").GetByte() || actor.Potch != row.GetProperty("mochi_kin").GetUInt16() ||
                actor.Flags != row.GetProperty("seishitsu_flg").GetUInt16() ||
                !actor.Stats.SequenceEqual(row.GetProperty("para").EnumerateArray().Select(x => x.GetUInt16())) ||
                !actor.Items.SequenceEqual(drops.Select(x => x.GetProperty("item_no").GetByte())) ||
                !actor.Usage.SequenceEqual(drops.Select(x => x.GetProperty("use_cnt").GetByte())) ||
                !actor.Rates.SequenceEqual(row.GetProperty("item_prob").EnumerateArray().Select(x => x.GetByte())))
                throw new InvalidDataException("Native S2 actor mismatch: " + actor.Id);
        }
        string[] callbacks = ["battle_start", "phase_start", "phase_end", "battle_end", "command", "battle_main"];
        foreach (var group in actual.Groups.Values)
        {
            var row = Find("monster_party", group.Id);
            var script = row.GetProperty("data");
            if (!group.Codes.SequenceEqual(row.GetProperty("monster_code").EnumerateArray().Select(x => x.GetByte())) ||
                group.Flags != row.GetProperty("party_flg").GetUInt32() || group.Item != row.GetProperty("item_no").GetInt32() ||
                !group.Callbacks.SequenceEqual(callbacks.Select(k => script.GetProperty(k + "_func_index").GetInt32())) ||
                group.Commands != script.GetProperty("be_data").GetProperty("command_num").GetInt32())
                throw new InvalidDataException("Native S2 formation mismatch: " + group.Id);
        }
        foreach (var bank in actual.Banks.Values)
        {
            var row = Find("battle", bank.Id);
            if (!bank.Actors.Select(a => a?.Id).SequenceEqual(row.GetProperty("monster_data").EnumerateArray().Select(x => x.GetString())) ||
                !bank.Rows.Select(a => a.Id).SequenceEqual(row.GetProperty("monster_party").EnumerateArray().Select(x => x.GetString())))
                throw new InvalidDataException("Native S2 battle order or alias mismatch: " + bank.Id);
        }
        Console.WriteLine($"Verified S2 native battle catalog: {actual.Banks.Count} banks, {actual.Groups.Count} formations and {actual.Actors.Count} enemies.");
    }

    private static void CheckShops(string game, string shopRecords, ShuffleNativeData items)
    {
        var shops = ShuffleShopData.Load(new ShuffleBundleCatalog(game));
        using var expected = JsonDocument.Parse(File.ReadAllBytes(shopRecords));
        static ShuffleShopData.Product[] Products(JsonElement shelf) => shelf.EnumerateArray()
            .Select(e => new ShuffleShopData.Product(e.GetProperty("sno").GetByte(), e.GetProperty("dno").GetByte())).ToArray();
        int verified = 0;
        foreach (var pair in expected.RootElement.EnumerateObject())
        {
            var counters = shops.Counters.Where(s => pair.Name == $"gsd2-classic-machi-{s.Town}-{s.Town}").ToArray();
            if (counters.Length != pair.Value.GetArrayLength()) throw new InvalidDataException("Counter mismatch at " + pair.Name);
            for (int i = 0; i < counters.Length; i++)
            {
                var entry = pair.Value[i];
                if (!counters[i].Regular.SequenceEqual(Products(entry.GetProperty("doug"))) ||
                    !counters[i].Rare.SequenceEqual(Products(entry.GetProperty("hori"))))
                    throw new InvalidDataException("Wrong shelf order at " + pair.Name);
                verified++;
            }
        }
        if (verified != shops.Counters.Count) throw new InvalidDataException("Extra S2 shop stock.");
        const string seed = "f9f93352a2";
        var plan = new Gsd2ShopPlan(seed);
        var sorted = shops.Counters.OrderBy(c => c.Town, StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("SOD_S2_SHOP_EVENTS") is { Length: > 0 } events)
        {
            using var eventData = JsonDocument.Parse(File.ReadAllBytes(events));
            foreach (var counter in sorted)
            {
                var keys = eventData.RootElement.EnumerateArray()
                    .Where(e => e.GetProperty("key").GetString() == counter.Town &&
                        e.GetProperty("wrapper").GetInt32() == counter.Index)
                    .Select(e => e.GetProperty("typ").GetInt32() * 256 + e.GetProperty("miseno").GetInt32())
                    .Distinct().OrderBy(k => k);
                if (!counter.Vendors.Where(v => v.Kind != ShuffleShopData.ShopKind.Rune).Select(v => v.Key).SequenceEqual(keys))
                    throw new InvalidDataException("Wrong shop key at " + counter.Town);
            }
        }
        if (Environment.GetEnvironmentVariable("SOD_S2_RUNE_EVENTS") is { Length: > 0 } runeEvents)
        {
            using var runeData = JsonDocument.Parse(File.ReadAllBytes(runeEvents));
            if (runeData.RootElement.GetArrayLength() != 34) throw new InvalidDataException("Incomplete rune shop data.");
            foreach (var counter in sorted)
            {
                var keys = runeData.RootElement.EnumerateArray().Where(e => e.GetProperty("key").GetString() == counter.Town &&
                        e.GetProperty("wrapper").GetInt32() == counter.Index && e.GetProperty("overlay").GetInt32() == 13)
                    .Select(e => e.GetProperty("miseno").GetByte()).Distinct().OrderBy(k => k);
                if (!counter.Vendors.Where(v => v.Kind == ShuffleShopData.ShopKind.Rune).Select(v => v.Number).SequenceEqual(keys))
                    throw new InvalidDataException("Wrong rune shop at " + counter.Town);
            }
        }
        if (items.ItemValue(0, 1) != 10) throw new InvalidDataException("Unexpected Medicine price unit.");
        foreach (var stock in new[] { OpenWorldFeatures.None, OpenWorldFeatures.ItemShops,
            OpenWorldFeatures.EquipmentShops, OpenWorldFeatures.ItemShops | OpenWorldFeatures.EquipmentShops })
            foreach (var prices in new[] { OpenWorldFeatures.None, OpenWorldFeatures.Prices })
            {
                var options = new OpenWorldOptions(stock | prices);
                var table = ShuffleWorldTables.Build(2, seed, options, items.ItemName, items.ItemValue,
                    name: items.Text, shops: shops).First();
                int row = 0, priced = 0, unknown = 0, native = 0;
                foreach (var counter in sorted)
                {
                    int position = 0;
                    foreach (var (type, item) in counter.Regular.Concat(counter.Rare))
                    {
                        bool rare = position++ >= counter.Regular.Length;
                        byte donor = plan.Merchandise(type, item);
                        int atItem = options.ShuffleItemShops ? donor : item;
                        int atEquipment = options.ShuffleEquipmentShops ? donor : item;
                        for (int v = 0; v < Math.Max(1, counter.Vendors.Length); v++)
                        {
                            var (changed, cells) = table.Rows[row++];
                            if (cells.Length != table.Headers.Length || !cells[0].EndsWith(counter.Town, StringComparison.Ordinal) ||
                                cells[1] != counter.Index.ToString() || !cells[3].Contains($"[{type << 4}/{item}]") ||
                                cells[2].StartsWith("Possible rare", StringComparison.Ordinal) != rare)
                                throw new InvalidDataException("Incorrect S2 list at " + counter.Town);
                            if (counter.Vendors.Length == 0)
                            {
                                if (changed || cells[4] != "Unconfirmed" || !cells[5].Contains($"[{type << 4}/{atItem}]") ||
                                    !cells[5].Contains($"[{type << 4}/{atEquipment}]") || cells[7] != "—")
                                    throw new InvalidDataException("Inferred an S2 vendor without an opener.");
                                unknown++;
                                continue;
                            }
                            var vendor = counter.Vendors[v];
                            if (vendor.Kind == ShuffleShopData.ShopKind.Rune)
                            {
                                int original = (items.ItemValue(type << 4, item) ?? throw new InvalidDataException()) * 10;
                                if (changed || cells[4] != $"Rune · {vendor.Number}" || cells[3] != cells[5] ||
                                    cells[6] != original.ToString() || cells[7] != cells[6])
                                    throw new InvalidDataException("Rune counter reported a randomized product or price.");
                                native++;
                                continue;
                            }
                            int sold = vendor.Kind == ShuffleShopData.ShopKind.Item ? atItem : atEquipment;
                            if (!cells[5].Contains($"[{type << 4}/{sold}]"))
                                throw new InvalidDataException("Incorrect product at " + counter.Town);
                            uint normal = (uint)(items.ItemValue(type << 4, sold) ?? throw new InvalidDataException()) * 10;
                            uint quote = options.ShufflePrices ? plan.Price(vendor.Key, type, sold, normal) : normal;
                            if (cells[6] != normal.ToString() || cells[7] != quote.ToString() ||
                                changed != (sold != item || normal != quote))
                                throw new InvalidDataException("S2 purchase price mismatch at " + counter.Town);
                            priced++;
                        }
                    }
                }
                // vd17 list 14 (ten products) and vf03 list 12 (seven) each serve two counters.
                if (row != 459 || priced != 362 || native != 77 || unknown != 20 || table.Rows.Count != row ||
                    table.Rows.Count(r => r.Cells[0].EndsWith("vj17", StringComparison.Ordinal) && r.Cells[4] == "Rune · 11" &&
                        r.Cells[3].Contains("[16/")) != 2 ||
                    table.Rows.Count(r => r.Cells[0].EndsWith("vf03", StringComparison.Ordinal) && r.Cells[1] == "12" &&
                        r.Cells[4] is "Rune · 0" or "Rune · 13") != 14 ||
                    !table.Rows.Any(r => r.Cells[0] == "Ryube Village · vb05"))
                    throw new InvalidDataException($"S2 displayed stock is incomplete ({row} rows, {priced} quotes, {unknown} unconfirmed).");
                if (options.ShuffleItemShops && options.ShufflePrices)
                {
                    var quotes = table.Rows.Select(r => r.Cells).Where(c => c[0].EndsWith("vd17", StringComparison.Ordinal)
                        && c[1] == "14" && c[3].Contains("[0/2]") && c[5].Contains("[0/6]") && c[6] == "700");
                    if (!quotes.Any(c => c[4] == "Item · 10" && c[7] == "672") ||
                        !quotes.Any(c => c[4] == "Item · 18" && c[7] == "714"))
                        throw new InvalidDataException("A story-dependent quote was lost on the shared S2 shelf.");
                }
            }
        Console.WriteLine($"Verified S2 shops and all eight stock/price combinations: {verified} lists, 319 regular and 123 possible rare products, 362 standard and 77 rune quotes, 20 unresolved slots.");
    }

    private static void RejectMissingAndCorrupt()
    {
        var root = Directory.CreateTempSubdirectory("sod-shuffle-reader-");
        try
        {
            string directory = Path.Combine(root.FullName, "Suikoden I and II HD Remaster_Data", "StreamingAssets", "aa", "StandaloneWindows64");
            Directory.CreateDirectory(directory);
            try { ShuffleNativeData.Load(root.FullName); throw new InvalidOperationException("Missing bundle accepted."); }
            catch (FileNotFoundException) { }
            File.WriteAllBytes(Path.Combine(directory, "767d62e1d6c5928ae3e13393a2b63b91.bundle"), new byte[23384]);
            try { ShuffleNativeData.Load(root.FullName); throw new InvalidOperationException("Corrupt bundle accepted."); }
            catch (InvalidDataException) { }
            File.WriteAllBytes(Path.Combine(directory, "..", "catalog.json"), new byte[4096]);
            try { _ = new ShuffleBundleCatalog(root.FullName); throw new InvalidOperationException("Corrupt catalog accepted."); }
            catch (InvalidDataException) { }
        }
        finally { root.Delete(true); }
    }
}
