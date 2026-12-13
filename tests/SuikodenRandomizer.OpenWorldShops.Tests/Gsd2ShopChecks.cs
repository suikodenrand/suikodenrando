using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed class Gsd2Runtime
    {
        internal static Gsd2Runtime? Current;
        internal bool IsAdmitted = true;
        internal string CampaignSeed = "";
        internal OpenWorldOptions CampaignRules = new();
    }
}

internal static class Gsd2ShopChecks
{
    internal static void Run(string? retailPath)
    {
        var run = Gsd2Runtime.Current = new();
        var shop = new DOUGUCON
        {
            typ = 0,
            miseno = 4,
            dkaz = 3,
            hkaz = 2,
            ddat = new()
            {
                doug = [new() { dno = 2 }, new() { dno = 34 }, new() { sno = 1, dno = 61 }],
                hori = [new() { sno = 1, dno = 4 }, new() { dno = 6 }, new() { sno = 1, dno = 75 }]
            },
            // The first rare is still waiting for its timer. The third is the recruitment brooch.
            hdat = [new() { mno = 1, kosuu = 4, dhno = 6 }, new() { mno = 2, kosuu = 1, sno = 1, dhno = 75 }],
            dodat = [new() { dhno = 2 }, new() { dhno = 34 }, new() { sno = 1, dhno = 61 }]
        };
        var coverage = new HashSet<(sbyte, sbyte)>();
        var shops = new List<(byte, byte)[]>();
        if (retailPath is not null)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(retailPath));
            foreach (var town in doc.RootElement.EnumerateObject())
                foreach (var counter in town.Value.EnumerateArray())
                    shops.Add(counter.GetProperty("doug").EnumerateArray().Concat(counter.GetProperty("hori").EnumerateArray())
                        .Select(slot => (slot.GetProperty("sno").GetByte(), slot.GetProperty("dno").GetByte())).ToArray());
            Check(shops.Count == 112, "Missing retail shops.");
        }

        for (int seed = 0; seed < 128; seed++)
        {
            run.CampaignSeed = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var plan = new Gsd2ShopPlan(run.CampaignSeed);
            run.CampaignRules = new(features: OpenWorldFeatures.ItemShops | OpenWorldFeatures.Prices);
            shop.dodat[0].dhno = 2;
            shop.dodat[2].dhno = 61;
            shop.hdat[0].dhno = 6;
            Gsd2Shops.Open(shop);
            Gsd2ShopRareFinds.Postfix(shop);
            Check(shop.dodat[0].dhno == plan.Merchandise(0, 2) && shop.dodat[1].dhno == 34 && shop.ddat.doug[0].dno == 2 &&
                  shop.hdat[0].dhno == plan.Merchandise(0, 6) && shop.hdat[0].mno == 1 && shop.hdat[0].kosuu == 4 &&
                  shop.hdat[1].dhno == 75 && shop.hdat[1].kosuu == 1, "Seeded retail rows or native rare timers/quantities changed.");
            coverage.Add((shop.dodat[0].dhno, shop.dodat[2].dhno));
            uint price = 100;
            Gsd2ShopPurchase.Prefix(shop, out var prior);
            Gsd2ShopPrice.Postfix(0, shop.dodat[0].dhno, ref price);
            Gsd2ShopPurchase.Prefix(shop, out var nested);
            uint checkout = 100;
            Gsd2ShopPrice.Postfix(0, shop.dodat[0].dhno, ref checkout);
            Gsd2ShopPurchase.Finalizer(nested);
            Gsd2ShopPurchase.Finalizer(prior);
            Check(price == checkout && price == plan.Price(4, 0, shop.dodat[0].dhno, 100) && price >= 65 && price <= 145, "Checkout quote differs.");
            price = 100;
            Gsd2ShopPrice.Postfix(0, shop.dodat[0].dhno, ref price);
            Check(price == 100, "Purchase price leaked to resale.");
            foreach (var rows in shops)
            {
                var changed = rows.Select(r => (r.Item1, plan.Merchandise(r.Item1, r.Item2))).ToArray();
                Check(changed.Distinct().Count() == rows.Distinct().Count(), "A real town lost merchandise to a duplicate.");
            }
        }
        Check(coverage.Count > 70, "S2 shop seed variety missing.");
        run.CampaignRules = new(features: OpenWorldFeatures.EquipmentShops);
        shop.dodat[0].dhno = 2;
        Gsd2Shops.Open(shop);
        Check(shop.dodat[0].dhno == 2, "Armor-only shuffle modified the item counter.");
        shop.typ = 1;
        Gsd2Shops.Open(shop);
        Check(shop.dodat[2].dhno == Gsd2Shops.Plan(run.CampaignSeed).Merchandise(1, 61), "Armor counter ignored equipment toggle.");
        run.IsAdmitted = false;
        shop.dodat[2].dhno = 61;
        Gsd2Shops.Open(shop);
        Check(shop.dodat[2].dhno == 61, "Unbound save received new shop goods.");
        Gsd2Runtime.Current = null;
        Console.WriteLine($"128 S2 native shop replays passed. Retail tables checked per seed: {shops.Count}.");
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
