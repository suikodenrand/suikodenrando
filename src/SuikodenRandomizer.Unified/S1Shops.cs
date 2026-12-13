extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.OpenWorld;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.h_omise_c), nameof(GSD1.h_omise_c.init_omise))]
internal static class S1Shops
{
    private static ShopPrices? _prices;

    [HarmonyPrefix]
    internal static void Open(ref GSD1.OMISE_DATA __0)
    {
        _prices = null;
        if (AvatarRuntime.Current is not { IsAdmitted: true, CampaignRules: { } options } runtime ||
            __0?.syohin is not { Count: > 0 } original ||
            GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party) return;
        bool talisman = runtime.Discovery?.Seals.ReusableTalisman == true;
        if (!talisman && !options.ShuffleItemShops && !options.ShuffleEquipmentShops && !options.ShufflePrices) return;
        try
        {
            // MAPINFO.index identifies the village from either its land chart or the lake.
            var village = GSD1.VillageManager.GetVillageInfo(party.area_no, party.vil_no);
            if (village is null) return;
            var plan = new OpenWorldShopPlan(runtime.CampaignSeed, runtime.Profile.IsOpenWorld,
                runtime.Discovery?.Seals.Guarded == true, talisman, normalGearPool: options.SevenSealsV7);
            byte[] originalStock = original.ToArray();
            byte[] stock = plan.Stock(originalStock, village.index, options.ShuffleItemShops, options.ShuffleEquipmentShops);
            if (!options.ShufflePrices && stock.AsSpan().SequenceEqual(originalStock)) return;
            // init_omise retains this record. Keep the source map asset intact for revisits
            // and preserve the shopkeeper's own introduction, buy/sell and exit dialogue.
            var data = new GSD1.OMISE_DATA { syohin = new Il2CppStructArray<byte>(stock), message = __0.message };
            if (options.ShufflePrices) _prices = new ShopPrices(runtime, data, stock, village.index, plan);
            __0 = data;
        }
        catch (Exception e) { runtime.Fail("Could not prepare shop stock: " + e.Message); }
    }

    internal sealed class ShopPrices
    {
        private sealed class Quote(GSD1.ITEM_BASE item, int price)
        {
            internal readonly GSD1.ITEM_BASE Item = item;
            internal readonly int Price = price;
            internal int Original;
        }

        private readonly AvatarRuntime _runtime;
        private readonly string _seed;
        private readonly GSD1.OMISE_DATA _data;
        private readonly List<Quote> _quotes = new();
        private int _applied;

        internal ShopPrices(AvatarRuntime runtime, GSD1.OMISE_DATA data, byte[] stock, int village, OpenWorldShopPlan plan)
        {
            _runtime = runtime;
            _seed = runtime.CampaignSeed;
            _data = data;
            var seen = new HashSet<byte>();
            var definitions = GSD1.G_item_c_data.item_data_table;
            foreach (byte id in stock)
            {
                if (id == 0 || !seen.Add(id)) continue;
                if (id >= definitions.Count || definitions[id] is not { } item)
                    throw new InvalidOperationException("Missing merchandise " + id + ".");
                int nativePrice = item.nedan;
                int price = plan.PurchasePrice(id, nativePrice, village);
                if (price != nativePrice) _quotes.Add(new Quote(item, price));
            }
        }

        internal bool Enter()
        {
            if (_applied != 0 || _quotes.Count == 0 || !ReferenceEquals(_runtime, AvatarRuntime.Current) ||
                !_runtime.IsAdmitted || _runtime.CampaignRules?.ShufflePrices != true || _runtime.CampaignSeed != _seed ||
                GSD1.h_omise_c.omise_work?.omise_data?.Pointer != _data.Pointer) return false;
            try
            {
                foreach (var quote in _quotes)
                {
                    quote.Original = quote.Item.nedan;
                    _applied++;
                    quote.Item.nedan = quote.Price;
                }
                return true;
            }
            catch
            {
                Restore();
                throw;
            }
        }

        internal void Restore()
        {
            while (_applied > 0)
            {
                var quote = _quotes[--_applied];
                quote.Item.nedan = quote.Original;
            }
        }
    }

    internal static ShopPrices? BeginPurchase() => _prices is { } prices && prices.Enter() ? prices : null;

    internal static void Close() => _prices = null;
}

[HarmonyPatch]
internal static class S1ShopPurchasePatch
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> TargetMethods()
    {
        // The list reads ITEM_BASE.nedan for display and affordability; the kau
        // handlers read the same field to confirm quantity, grant items and debit potch.
        foreach (string name in new[] { nameof(GSD1.h_omise_c.make_syohin_list), nameof(GSD1.h_omise_c.omise_kau),
            nameof(GSD1.h_omise_c.omise_kau01), nameof(GSD1.h_omise_c.omise_kau02), nameof(GSD1.h_omise_c.omise_kau04),
            nameof(GSD1.h_omise_c.omise_kau99) })
            yield return AccessTools.DeclaredMethod(typeof(GSD1.h_omise_c), name) ?? throw new MissingMethodException(name);
    }

    [HarmonyPrefix]
    internal static void Prefix(out S1Shops.ShopPrices? __state) => __state = S1Shops.BeginPurchase();

    // Sell, appraisal, blacksmith and non-shop code always see the native value.
    [HarmonyFinalizer]
    internal static void Finalizer(S1Shops.ShopPrices? __state) => __state?.Restore();
}

[HarmonyPatch(typeof(GSD1.h_omise_c), nameof(GSD1.h_omise_c.omise_exit))]
internal static class S1ShopExitPatch
{
    [HarmonyPostfix]
    private static void Postfix() => S1Shops.Close();
}
