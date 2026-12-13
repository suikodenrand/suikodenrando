extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

// Futch keeps his travel dialogue on both sides of Black's flight regardless of his seeded meeting.
internal static partial class AvatarPresentation
{
    static partial void PreserveIslandGuide(GSD1.Village_c village, ref bool preserve) =>
        preserve = village.fm_party_data is { map_no: 0 } && village.vil?.name is "vaa" or "va4" &&
            ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run);
}

// A field recruit can travel to another region, so the room's original
// sprite table need not contain their character. Load the selected donor's
// original field asset for this specific, build-matched meeting.
[HarmonyPatch(typeof(GSD1.Village_c), "h2DACreate", new Type[] { typeof(int), typeof(int) })]
internal static class ToranDiscoveryAutomaticSprites
{
    [HarmonyPrefix, HarmonyPriority(Priority.High)]
    private static bool Prefix(GSD1.Village_c __instance, int __0, int __1, ref GSD1.AnimeSPRITE __result)
    {
        if (ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            __instance.fm_party_data is not { } party || __instance.vil is not { } asset ||
            asset.eventData is not { } rooms || party.map_no >= rooms.Count || rooms[party.map_no]?.eventDat is not { } stock) return true;
        foreach (var site in run.RecruitSites)
        {
            if (site.Role != __0 || site.Village != asset.name || site.Map != party.map_no ||
                site.RoomSize != stock.Count || site.Event != stock.Count ||
                !ToranDiscoveryAutomaticRecruits.Available(run, site)) continue;
            if (!run.Runtime.IsActive) run.Runtime.EnsureProxy("Open World recruit on arrival", false, force: true);
            // h2DACreate can fall back to the room or party sprite when the
            // requested donor has not loaded. Never pass a synthetic actor ID.
            return !AvatarPresentation.TryCreateFieldSprite(__instance, __0, __1, ref __result, loadOriginalActor: true);
        }
        return true;
    }
}
