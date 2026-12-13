using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using Shelf = SuikodenRandomizer.Core.OpenWorld.OpenWorldShopPlan.Shelf;

internal static class SevenSealsShopChecks
{
    private static bool Normal(Shelf shelf) => shelf.VillageId is not ("vac" or "vz2" or "vz3" or "vz5");
    private static bool Gear(byte id) => OpenWorldShopPlan.IsRetailEquipment(id);
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run(int seeds)
    {
        var shelves = OpenWorldShopPlan.OriginalShops();
        var required = shelves.Where(Normal).SelectMany(s => s.Stock).Where(Gear).ToHashSet();
        var retail = shelves.SelectMany(s => s.Stock).Where(Gear).ToHashSet();
        Check(shelves.Count(Normal) == 25 && required.Count == 42 && retail.Count == 45 &&
            retail.Except(required).Order().SequenceEqual(new byte[] { 7, 20, 70 }), "The normal retail pool changed.");
        for (int n = 0; n < seeds; n++)
        {
            string seed = n.ToString(CultureInfo.InvariantCulture);
            var plan = new OpenWorldShopPlan(seed, variety: true, reusableTalisman: true, normalGearPool: true);
            var legacy = new OpenWorldShopPlan(seed, variety: true, reusableTalisman: true);
            var normal = new HashSet<byte>();
            var all = new HashSet<byte>();
            foreach (var shop in shelves)
            {
                byte[] result = plan.Stock(shop.Stock, shop.Index, true, true);
                Check(result.Length == shop.Stock.Length && result.Distinct().Count() == result.Length, "Repeated or lost stock.");
                if (Gear(shop.Stock[0]))
                {
                    Check(result.All(Gear) && plan.Stock(shop.Stock, shop.Index, true, false).SequenceEqual(shop.Stock),
                        "A gear counter gained a consumable or ignored the shuffle switch.");
                    if (Normal(shop)) normal.UnionWith(result);
                    all.UnionWith(result);
                }
                else
                {
                    Check(result.SequenceEqual(legacy.Stock(shop.Stock, shop.Index, true, true)), "Gear redistribution changed item stock.");
                    for (int i = 0; i < result.Length; i++)
                        if (shop.Stock[i] is 100 or 101 or >= 160 and <= 163)
                            Check(result[i] == shop.Stock[i], "Quest merchandise moved.");
                }
                foreach (byte id in result)
                    Check(plan.PurchasePrice(id, 1000, shop.Index) == legacy.PurchasePrice(id, 1000, shop.Index),
                        "The price for the same item and town changed.");
            }
            Check(normal.SetEquals(required) && all.SetEquals(retail), $"Seed {seed} stranded equipment on an alternate map.");
        }
        CheckBindings(shelves);
        Console.WriteLine($"Seven Seals retained 42 normal retail gear items on 25 regular counters across {seeds} seeds. Seed 32 v6 and v7 reloads passed.");
    }

    private static void CheckBindings(Shelf[] shelves)
    {
        const string seed = "32";
        var prior = (AvatarRuntime.Current, OldSrcBase.game_work.party_data.vil_no, h_omise_c.omise_work.omise_data);
        var profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
        var folder = Directory.CreateTempSubdirectory("s1-retail-");
        try
        {
            foreach (bool revised in new[] { false, true })
            {
                string id = revised ? "new" : "old";
                var rules = new OpenWorldOptions(OpenWorldOptions.DefaultFeatures, OpenWorldRecruitmentMode.Roster, 2, 1, true,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses, sevenSealsV7: revised);
                ToranOpenWorldRulesBinding.Store(folder.FullName, id, profile, rules);
                var loaded = ToranOpenWorldRulesBinding.Load(folder.FullName, id, profile);
                Check(loaded.SevenSealsV7 == revised, "A reload changed the retail policy.");
                var plan = new OpenWorldShopPlan(seed, variety: true, reusableTalisman: true, normalGearPool: revised);
                foreach (var settings in new[] { rules, loaded })
                {
                    AvatarRuntime.Current = new() { CampaignSeed = seed, Guarded = true, ReusableTalisman = true, CampaignRules = settings };
                    var shields = new List<Shelf>();
                    foreach (var shop in shelves)
                    {
                        OldSrcBase.game_work.party_data.vil_no = (byte)shop.Index;
                        var asset = new OMISE_DATA { syohin = new(shop.Stock), message = new([19, 37]) };
                        var opened = asset;
                        S1Shops.Open(ref opened);
                        var expected = plan.Stock(shop.Stock, shop.Index, true, true);
                        Check(opened.syohin.SequenceEqual(expected) && asset.syohin.SequenceEqual(shop.Stock) &&
                            ReferenceEquals(opened.message, asset.message), "A runtime shelf diverged from its plan or modified its source.");
                        if (expected.Contains((byte)67)) shields.Add(shop);
                        h_omise_c.omise_work.omise_data = opened;
                        var table = G_item_c_data.item_data_table;
                        S1ShopPurchasePatch.Prefix(out var listing);
                        try
                        {
                            foreach (byte item in expected)
                                Check(table[item].nedan == plan.PurchasePrice(item, item * 11, shop.Index), "Wrong purchase quote.");
                        }
                        finally { S1ShopPurchasePatch.Finalizer(listing); S1Shops.Close(); }
                        Check(expected.All(item => table[item].nedan == item * 11), "A purchase quote leaked to resale.");
                    }
                    Check(revised ? shields.Any(Normal) : shields is [{ VillageId: "vac", Counter: 6 }],
                        "Seed 32 lost its Wooden Shield repair or the v1.0.1 roll changed.");
                }
            }
        }
        finally
        {
            (AvatarRuntime.Current, OldSrcBase.game_work.party_data.vil_no, h_omise_c.omise_work.omise_data) = prior;
            folder.Delete(true);
        }
    }
}
