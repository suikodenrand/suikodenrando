using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;

Gsd2ShopChecks.Run(args.Length > 1 ? args[1] : null);

var campaign = AvatarRuntime.Current = new();
var table = G_item_c_data.item_data_table;
for (int i = 0; i < 180; i++) table.Add(new ITEM_BASE { nedan = i * 11 });
var native = new OMISE_DATA { syohin = new([25, 83, 62, 149, 160]), message = new([19, 37]) };
var nativeArmor = new byte[] { 4, 5, 18, 19, 69, 45, 34, 55 };
OldSrcBase.game_work.party_data.vil_no = 25;
var observed = new HashSet<string>();

void Require(bool success, string detail)
{
    if (!success) throw new InvalidOperationException(detail);
}

var openingGoods = new HashSet<byte>();
var quotes = new HashSet<int>();
for (int seed = 0; seed < 256; seed++)
{
    var plan = new OpenWorldShopPlan("variety-" + seed, variety: true);
    foreach (var counter in OpenWorldShopPlan.OriginalShops())
    {
        var stock = plan.Stock(counter.Stock, counter.Index, true, true);
        Require(stock.Length == stock.Distinct().Count() && stock.Length == counter.Stock.Length &&
            stock.SequenceEqual(plan.Stock(counter.Stock, counter.Index, true, true)), "Repeated or unstable goods.");
        for (int i = 0; i < stock.Length; i++)
        {
            if (counter.Stock[i] is 100 or 101 or 160 or 161 or 162 or 163)
                Require(stock[i] == counter.Stock[i], "Quest stock moved.");
            if (OpenWorldShopPlan.IsRetailEquipment(counter.Stock[i]))
                Require(OpenWorldShopPlan.IsRetailEquipment(stock[i]), "A gear shop received a consumable.");
        }
        if (counter.Index == 0 && counter.Stock[0] == 25)
            Require(stock[0] == 25 && plan.PurchasePrice(25, 100, 0) <= 100, "No cheap healing at the start.");
        if (counter.Index == 15 && counter.Stock[0] == 25) openingGoods.Add(stock[0]);
    }
    quotes.Add(plan.PurchasePrice(142, 100, 15));
}
Require(openingGoods.Count >= 15 && quotes.Min() >= 51 && quotes.Min() < 65 && quotes.Max() is > 210 and <= 220,
    "Seven Seals shop variety or resale protection regressed.");

for (int seed = 0; seed < 128; seed++)
{
    campaign.CampaignSeed = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
    var plan = new OpenWorldShopPlan(campaign.CampaignSeed);
    var goods = OpenWorldShopPlan.OriginalShops().Where(shop => shop.Stock[0] == 25).ToArray();
    var results = goods.Select(shop => plan.Stock(shop.Stock, shop.Index, true, false)).ToArray();
    Require(results.All(items => items.Distinct().Count() == items.Length) &&
        results.SelectMany(items => items.Skip(1)).OrderBy(id => id)
            .SequenceEqual(goods.SelectMany(shop => shop.Stock.Skip(1)).OrderBy(id => id)),
        "Open World duplicated stock or lost non-supply items.");
    Require(goods.Where((shop, i) => results[i].Contains((byte)142)).Single().VillageId is not ("vac" or "vz2" or "vz3" or "vz5"),
        "Killer Orb must have exactly one accessible counter.");
    foreach (var shop in goods)
    {
        var items = plan.Stock(shop.Stock, shop.Index, true, false);
        for (int i = 0; i < items.Length; i++)
            if (shop.Stock[i] is 100 or 101 or >= 160 and <= 163)
                Require(items[i] == shop.Stock[i], "A quest item moved.");
    }
    var opened = native;
    S1Shops.Open(ref opened);
    Require(!ReferenceEquals(native, opened) && ReferenceEquals(opened.message, native.message), "Shop asset or dialogue ownership changed");
    var expected = plan.Stock(native.syohin.ToArray(), 25, true, true);
    Require(opened.syohin.SequenceEqual(expected) && expected.Distinct().Count() == expected.Length && expected[^1] == 160,
        "Native stock must match its seed, remain unique and preserve Sugar");
    var armor = plan.Stock(nativeArmor, 25, false, true);
    Require(armor.Distinct().Count() == nativeArmor.Length && armor[0] is >= 1 and <= 7 &&
        armor[2] is >= 9 and <= 21 && armor[4] is >= 67 and <= 70, "Armor must preserve playable slot distribution");
    Require(plan.Stock(nativeArmor, 25, true, false).SequenceEqual(nativeArmor) &&
        plan.Stock(native.syohin.ToArray(), 25, false, true).SequenceEqual(native.syohin), "Shop switches are independent");
    Require(plan.Stock([25, 26], 0, true, true)[0] == 25, "Gregminster must stock Medicine at the start");
    observed.Add(Convert.ToHexString(expected));
    h_omise_c.omise_work.omise_data = opened;
    var baseline = table.Select(item => item.nedan).ToArray();
    S1ShopPurchasePatch.Prefix(out var listing);
    var listed = expected.Select(id => table[id].nedan).ToArray();
    S1ShopPurchasePatch.Prefix(out var nestedListing);
    Require(nestedListing is null, "Nested buying callback multiplied prices");
    S1ShopPurchasePatch.Finalizer(nestedListing);
    Require(expected.Select(id => table[id].nedan).SequenceEqual(listed), "Nested callback cleared the outer quote");
    S1ShopPurchasePatch.Finalizer(listing);
    Require(baseline.SequenceEqual(table.Select(item => item.nedan)), "Selling and other systems must see the original catalog");
    S1ShopPurchasePatch.Prefix(out var payment);
    for (int i = 0; i < expected.Length; i++)
    {
        int id = expected[i];
        Require(listed[i] == table[id].nedan && listed[i] == plan.PurchasePrice((byte)id, baseline[id], 25)
            && listed[i] >= baseline[id] / 2 && (id != 160 || listed[i] == baseline[id]), "Price differs at payment or touches quest pricing");
    }
    S1ShopPurchasePatch.Finalizer(payment);
    S1Shops.Close();
    Require(S1Shops.BeginPurchase() is null && baseline.SequenceEqual(table.Select(item => item.nedan)), "Shop exit leaked a price");
}
Require(native.syohin.SequenceEqual(new byte[] { 25, 83, 62, 149, 160 }) && observed.Count > 100, "Seed variety or native source stock lost");
campaign.CampaignRules = new(OpenWorldFeatures.Prices);
var priceOnly = native;
S1Shops.Open(ref priceOnly);
Require(priceOnly.syohin.SequenceEqual(native.syohin), "Price-only option changed stock");
campaign.CampaignRules = new(OpenWorldFeatures.None);
var disabled = native;
S1Shops.Open(ref disabled);
Require(ReferenceEquals(disabled, native) && S1Shops.BeginPurchase() is null, "Disabled settings touched stock or price");
campaign.CampaignRules = new(OpenWorldFeatures.EquipmentShops);
S1Shops.Open(ref disabled);
Require(ReferenceEquals(disabled, native), "Equipment-only shuffle rewrote the item shop");
campaign.CampaignRules = new(OpenWorldFeatures.EquipmentShops | OpenWorldFeatures.Prices);
var quoted = native;
S1Shops.Open(ref quoted);
h_omise_c.omise_work.omise_data = quoted;
campaign.CampaignSeed = "next-save";
Require(S1Shops.BeginPurchase() is null, "The previous campaign's quote leaked into a different seed");
campaign.IsAdmitted = false;
S1Shops.Open(ref disabled);
Require(ReferenceEquals(disabled, native) && S1Shops.BeginPurchase() is null, "An unbound story save acquired shop rules");
AvatarRuntime.Current = null;
S1Shops.Open(ref disabled);
Require(ReferenceEquals(disabled, native), "Inactive runtime acquired a randomized shop");
Console.WriteLine("128 seeded native-adapter shop replays passed (item and armor stock, quote, debit, resale and independent switches).");
SevenSealsShopChecks.Run(args.Length > 0 ? 10000 : 256);
S1ShopEquipmentChecks.Run();

// Optional rows decoded from the user's own village assets and EVENTSHOP commands.
if (args.Length > 0)
{
    using var retail = JsonDocument.Parse(File.ReadAllText(args[0]));
    var shelves = OpenWorldShopPlan.OriginalShops();
    Require(retail.RootElement.GetArrayLength() == shelves.Length && retail.RootElement.EnumerateArray().All(row =>
        shelves.Any(s => s.VillageId == row.GetProperty("village").GetString() && s.Counter == row.GetProperty("slot").GetInt32() &&
            s.Index == row.GetProperty("index").GetInt32() && s.Stock.SequenceEqual(row.GetProperty("items").EnumerateArray().Select(i => i.GetByte())))),
        "The retail fixture does not match the decoded village indexes and shelves.");
    for (int seed = 0; seed < 128; seed++)
    {
        var plan = new OpenWorldShopPlan(seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var expected = new HashSet<byte>();
        var offered = new HashSet<byte>();
        foreach (var row in retail.RootElement.EnumerateArray())
        {
            byte[] original = row.GetProperty("items").EnumerateArray().Select(item => item.GetByte()).ToArray();
            byte[] shelf = plan.Stock(original, row.GetProperty("index").GetInt32(), true, true);
            Require(shelf.Length == original.Length && shelf.Distinct().Count() == shelf.Length, "Native shelf lost a slot or contains duplicates");
            for (int i = 0; i < original.Length; i++)
                if (original[i] is 100 or 101 or >= 160 and <= 163)
                    Require(shelf[i] == original[i], "Progression merchandise moved");
            expected.UnionWith(original);
            offered.UnionWith(shelf);
        }
        Require(expected.SetEquals(offered), "A formerly purchasable item disappeared from the world");
    }
    Console.WriteLine($"Verified all {retail.RootElement.GetArrayLength()} supplied native counters across 128 seeds.");
}

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed class AvatarRuntime
    {
        internal static AvatarRuntime? Current;
        internal bool IsAdmitted = true;
        internal AvatarRuntime Profile => this;
        internal AvatarRuntime? Discovery => this;
        internal AvatarRuntime Seals => this;
        internal bool ReusableTalisman { get; set; }
        internal bool Guarded { get; set; }
        internal bool IsOpenWorld = true;
        internal string CampaignSeed = "";
        internal OpenWorldOptions CampaignRules = new();
        internal void Fail(string message) => throw new InvalidOperationException(message);
    }
}
