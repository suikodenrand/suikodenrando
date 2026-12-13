extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.Core.OpenWorld;

namespace SuikodenRandomizer.Suikoden2Plugin;

[HarmonyPatch(typeof(GSD2.dougu), nameof(GSD2.dougu.ShopDouguInit))]
internal static class Gsd2Shops
{
    private static string? _seed;
    private static Gsd2ShopPlan? _plan;

    internal static Gsd2ShopPlan Plan(string seed)
    {
        if (_plan is null || _seed != seed)
        {
            _plan = new Gsd2ShopPlan(seed);
            _seed = seed;
        }
        return _plan;
    }

    private static Gsd2ShopPlan? StockPlan(GSD2.DOUGUCON shop)
    {
        if (Gsd2Runtime.Current is not { IsAdmitted: true } run) return null;
        // typ selects the native dougu_data or bougu_data shop save table.
        return (shop.typ == 0 && run.CampaignRules.ShuffleItemShops || shop.typ == 1 && run.CampaignRules.ShuffleEquipmentShops)
            ? Plan(run.CampaignSeed) : null;
    }

    [HarmonyPostfix]
    internal static void Open(GSD2.DOUGUCON __result)
    {
        if (__result?.ddat?.doug is not { } source || __result.dodat is not { } rows ||
            StockPlan(__result) is not { } plan) return;
        int count = Math.Min(__result.dkaz, Math.Min(source.Count, rows.Count));
        for (int i = 0; i < count; i++)
            if (source[i] is { } original && rows[i] is { } row)
                Replace(row, original.sno, original.dno, plan);
    }

    private static void Replace(GSD2.SP_DHDAT row, byte type, byte item, Gsd2ShopPlan plan)
    {
        byte donor = plan.Merchandise(type, item);
        if (donor != item) row.dhno = (sbyte)donor;
    }

    internal static void Rare(GSD2.DOUGUCON shop)
    {
        if (shop?.ddat?.hori is not { } source || shop.hdat is not { } rows || StockPlan(shop) is not { } plan) return;
        // The engine compacts whichever rare finds are available. mno still points
        // to that find's original definition and saved timer/remaining quantity.
        for (int i = 0; i < Math.Min((int)shop.hkaz, rows.Count); i++)
            if (rows[i] is { } row && (uint)row.mno < source.Count && source[row.mno] is { } original)
                Replace(row, original.sno, original.dno, plan);
    }
}

[HarmonyPatch(typeof(GSD2.dougu), nameof(GSD2.dougu.SDHoridashiCheck))]
internal static class Gsd2ShopRareFinds
{
    [HarmonyPostfix] internal static void Postfix(GSD2.DOUGUCON __0) => Gsd2Shops.Rare(__0);
}

[HarmonyPatch]
internal static class Gsd2ShopPurchase
{
    [ThreadStatic] internal static GSD2.DOUGUCON? Current;

    // These are the native stock list, input/scroll and confirmation calls that
    // read G2_item_value. Confirm puts its checked quote in kintmp for the debit.
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { nameof(GSD2.dougu.SDUriOpen), nameof(GSD2.dougu.SDUriCom), nameof(GSD2.dougu.SDUriOk) })
            yield return AccessTools.DeclaredMethod(typeof(GSD2.dougu), name) ?? throw new MissingMethodException(name);
    }
    [HarmonyPrefix]
    internal static void Prefix(GSD2.DOUGUCON __0, out GSD2.DOUGUCON? __state)
    {
        __state = Current;
        Current = __0;
    }
    [HarmonyFinalizer] internal static void Finalizer(GSD2.DOUGUCON? __state) => Current = __state;
}

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_item_value))]
internal static class Gsd2ShopPrice
{
    [HarmonyPostfix]
    internal static void Postfix(int __1, int __2, ref uint __result)
    {
        if (Gsd2ShopPurchase.Current is not { typ: 0 or 1 } shop ||
            Gsd2Runtime.Current is not { IsAdmitted: true } run || !run.CampaignRules.ShufflePrices) return;
        __result = Gsd2Shops.Plan(run.CampaignSeed).Price(shop.typ * 256 + shop.miseno, __1, __2, __result);
    }
}
