extern alias GSD1;

using System;
using HarmonyLib;
using UnityEngine.AddressableAssets;

namespace SuikodenRandomizer.AvatarPlugin;

// Field loading, menu return and _fdraw all ask this method whether the party
// owns the Suiko Map (0x52). Templeton's recruitment scene is skipped in Open
// World. Unlock the native map at that check so existing saves and full party
// inventories work without changing items, story flags or the map's UI state.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.smap_chk))]
internal static class ToranDiscoveryFieldMap
{
    [HarmonyPostfix]
    internal static void Postfix(ref bool __result)
    {
        if (!__result && ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run))
            __result = true;
    }

    // field_exit releases these two objects by value. DestroySmap reads the
    // base sprite (not the flight override), and the walker data is unloaded
    // separately from its actor. Leave every tracked object to the game.
    internal static void BeforeFieldExit(GSD1.Fmain_c field)
    {
        if (ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run)) return;
        try
        {
            var tracked = Addressables.m_AddressablesInstance?.m_resultToHandle;
            if (tracked is null) return;
            var map = field.smap;
            if (map != null && map.sprite is { } sprite && sprite != null && !tracked.ContainsKey(sprite))
            {
                map.sprite = null;
                run.Runtime.Trace("TORAN DISCOVERY detached an untracked minimap sprite at field exit.");
            }
            var work = field.f_work;
            if (work?.a_data_hd is { } walker && walker != null && !tracked.ContainsKey(walker))
            {
                work.a_data_hd = null;
                run.Runtime.Trace("TORAN DISCOVERY detached untracked HD walking data at field exit.");
            }
        }
        catch (Exception error)
        {
            // Ownership could not be established. Native teardown must still run.
            run.Runtime.Trace("TORAN DISCOVERY field asset lookup failed. " + error.Message);
        }
    }
}
