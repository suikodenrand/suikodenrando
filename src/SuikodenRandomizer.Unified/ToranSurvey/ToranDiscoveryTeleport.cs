extern alias GSD1;

using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventShopCommand))]
internal static class ToranDiscoveryTeleportServicePatch
{
    [HarmonyPrefix]
    private static bool Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is not { } campaign
            || GSD1.OldSrcBase.game_work?.party_data is not { area_no: 1 or 9, map_no: 2 } party
            || (party.vil_no, __instance.eventNo) is not ((32, 1) or (24, 9) or (16, 9))
            || __instance.eventComTMPindex != 30 || __instance.eventComTMP is not { Count: 39 } command
            || command[4] != 97 || command[29] != 67 || command[30] != 255
            || command[31] != 3 || command[32] != 253) return true;

        // Viki has already spoken and the player accepted her offer. Skip only
        // the two operands of the HQ service command and let the native scene end.
        __instance.eventComTMPindex += 2;
        campaign.Notify("Viki's travel magic is quiet. You can leave from the dock.");
        return false;
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.field_matataki_func))]
internal static class ToranDiscoveryMirrorPatch
{
    [HarmonyPrefix]
    private static bool Prefix(GSD1.G_cmd_c.COMMAND_WORK __0, GSD1.PLAYER_DATA __1, ref int __result)
    {
        if (ToranCampaign.Current is not { } campaign) return true;
        // The stock no-effect field-item handler clears the pending use callback.
        __result = GSD1.G_cmd_c.field_dummy_func(__0, __1);
        campaign.Notify("The Blinking Mirror is dark. Travel by ship.");
        return false;
    }
}
