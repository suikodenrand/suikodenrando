extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Treasure;
using System;
using System.Collections.Generic;

using Site = SuikodenRandomizer.AvatarPlugin.ToranWorldSites.ChestSite;
using Location = SuikodenRandomizer.AvatarPlugin.ToranWorldSites.Location;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventItem))]
internal static class ToranDiscoveryChest
{
    private static readonly Site[] Sites = ToranWorldSites.Chests;

    internal static void CreditKeyChest(ToranCampaign run, TreasureChest chest)
    {
        foreach (var site in Sites)
            if (site.Flag == chest.FlagIndex && site.Mask == chest.FlagMask)
                run.Credit(site.Check);
    }

    // Multiple world-map entrances can load the same village event asset.
    internal static bool InGreatForest(GSD1.PARTY_DATA party) =>
        (party.area_no, party.vil_no) is (1, 5) or (2, 6);

    private static Location Locate(GSD1.PARTY_DATA party) => (party.area_no, party.vil_no) switch
    {
        (0, 6) or (11, 5) => Location.Seifu,
        (0, 7 or 8) or (11, 6 or 7) => Location.Tigerwolf,
        _ => InGreatForest(party) ? Location.GreatForest : Location.Other
    };

    internal static bool BytesMatch(Il2CppStructArray<byte>? actual, IReadOnlyList<byte> expected)
    {
        if (actual is null || actual.Count != expected.Count) return false;
        for (int i = 0; i < expected.Count; i++)
            if (actual[i] != expected[i]) return false;
        return true;
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GSD1.Event_c __instance, out Site? __state)
    {
        __state = null;
        if (ToranCampaign.Current is not { } campaign || campaign.Liberation is not null) return;
        try
        {
            var party = GSD1.OldSrcBase.game_work?.party_data;
            if (party is null
                || __instance.eventWK is not { flag1: 0x20 } chest
                || chest.eventPut is not { Count: 9 } put || put[0] != 8 || put[3] != 6 || put[4] != 0)
                return;

            var place = Locate(party);
            foreach (var site in Sites)
            {
                if (site.Place != place || site.Map != party.map_no || site.X != chest.x || site.Y != chest.y
                    || put[1] != site.Flag || put[2] != site.Mask
                    || (campaign.Mask & (1 << site.Check)) != 0) continue;
                if (S1TreasureCatalog.TryGetChest(site.Flag, site.Mask, out var native)
                    && __instance.eventComTMPindex == native.ItemOperandOffset
                    && BytesMatch(__instance.eventComTMP, native.Script))
                    __state = site;
                return;
            }
        }
        catch (Exception error) { campaign.Runtime.Fail("Toran chest identification failed: " + error.Message); }
    }

    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, Site? __state, bool __runOriginal)
    {
        if (!__runOriginal || __state is not { } site || ToranCampaign.Current is not { } campaign) return;
        try
        {
            if (__instance.eventKettei == 1)
                campaign.Credit(site.Check);
            else if (__instance.eventKettei == 0)
            {
                // The stock chest sets this bit before the grant. Re-arm it if the bag was full.
                GSD1.OldSrcBase.game_work.tmpEventFlagS[site.Flag] &= (byte)~site.Mask;
                campaign.Notify("Your inventory is full. Make room and return to the chest.");
            }
        }
        catch (Exception error) { campaign.Runtime.Fail("Toran chest reward failed: " + error.Message); }
    }
}
