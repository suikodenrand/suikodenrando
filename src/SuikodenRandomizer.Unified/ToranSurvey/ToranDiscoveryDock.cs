extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryDock
{
    private static readonly byte[] SideDoor = { 17, 128, 0, 14, 10, 5, 3, 3, 23, 27, 253, 253, 253, 253, 253 };
    private static readonly byte[] SideDoorForm = { 11, 5, 5, 12, 32, 32, 4, 0, 6, 6, 6, 6, 6 };
    private static readonly byte[] Ferryman =
    {
        11, 1, 18, 0, 38, 28, 0, 0, 29, 2, 12, 23, 128, 18, 1, 8, 28, 1, 0, 30, 5, 0, 2, 1, 24,
        47, 130, 251, 70, 9, 24, 16, 9, 35, 64, 3, 252, 1, 0, 19, 61, 253, 251, 70, 253, 253, 253, 253, 253
    };

    internal static bool AtHqDock(GSD1.PARTY_DATA party) => party.area_no is 1 or 9
        && party.vil_no is 16 or 24 or 32 && party.map_no == 0;

    internal static bool AtRuins(GSD1.PARTY_DATA party) => party.area_no is 1 or 9
        && party.vil_no == 4 && party.map_no == 0;

    internal static void Begin(GSD1.Event_c driver)
    {
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (driver.eventComTMPindex != 0 || party is null || (!AtHqDock(party) && !AtRuins(party))
            || driver.eventWK is not { } entry) return;
        var cmd = driver.eventComTMP;
        byte[]? route = null;
        if (AtHqDock(party))
        {
            // The stock side door on each castle's landing. Keep its facing and door animation.
            if (entry.flag1 == 0 && ToranDiscoveryChest.BytesMatch(cmd, SideDoor)
                && ToranDiscoveryChest.BytesMatch(entry.eventForm, SideDoorForm))
                route = new byte[] { 17, 128, 0, 14, 10, 5, 3, 250, 1, 4, 0, 16, 43, 253 };
        }
        else if (entry is { flag1: 3, image: 38, x: 14, y: 33 } && ToranDiscoveryChest.BytesMatch(cmd, Ferryman))
        {
            // Preserve the native question, both answers, and the offered Kaku return. Drop the
            // two story-quest flag writes on the accepted branch. Stock choices seek SIGN_B.
            route = new byte[Ferryman.Length - 5];
            Array.Copy(Ferryman, route, 29);
            new byte[] { 3, 250, 1, 1, 0, 19, 61 }.CopyTo(route, 29);
            Array.Copy(Ferryman, 41, route, 36, Ferryman.Length - 41);
        }
        if (route is not null) driver.eventComTMP = new Il2CppStructArray<byte>(route);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryDockPassagePatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is not { } campaign) return;
        try { ToranDiscoveryDock.Begin(__instance); }
        catch (Exception error) { campaign.Runtime.Fail("Toran dock passage failed: " + error.Message); }
    }
}
