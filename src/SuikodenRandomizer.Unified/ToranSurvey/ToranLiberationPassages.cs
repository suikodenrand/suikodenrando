extern alias GSD1;

using HarmonyLib;
using StarsOfDestiny.Liberation;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.EVENT_VL), nameof(GSD1.EVENT_VL.CopyFrom))]
internal static class ToranDiscoveryLiberationPassages
{
    // Bind by original room count and ordinal. Only ever change the temporary working
    // copy, preserving chest signatures, native event table indices and extra recruits.
    internal static bool StoryScene(string asset, int map, int count, int index) => (asset, map, count, index) switch
    {
        // Leave Rockland's ordinary door (6) usable without the old Grady chapter flags.
        ("va2", 0, 46, 5 or 21 or 22) => true,
        ("vb5", 0, 8, 2 or 4) => true,
        ("vb7d", 1, 13, >= 0 and <= 3) => true,
        ("vc6", 14, 14, >= 1 and <= 13) => true,
        ("vd4", 0, 9, 0) => true,
        ("ve3", 5, 10, >= 0 and <= 4) => true,
        ("vf3", 2, 27, 1 or 2 or 3 or 4 or 5 or 9 or 13 or 19 or 20) => true,
        ("vh1", 1, 6, 4) or ("vh1", 6, 8, 6) or ("vh1", 13, 6, 2) => true,
        _ => false
    };

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(GSD1.EVENT_VL __instance, GSD1.EVENT_VL __0)
    {
        if (ToranCampaign.Current is not { Liberation: not null } run || __0 is null || __instance.Pointer == __0.Pointer) return;
        try
        {
            var village = GSD1.OldSrcBase.global_work?.village_c;
            if (village?.fm_party_data is not { } party || village.vil is not { } asset ||
                asset.eventData is not { } table || party.map_no >= table.Count || table[party.map_no]?.Pointer != __0.Pointer ||
                __instance.eventDat is not { } events || __0.eventDat is not { } original || events.Count < original.Count) return;
            string name = asset.name;
            int map = party.map_no;
            for (int i = 0; i < original.Count; i++)
            {
                if (!StoryScene(name, map, original.Count, i) || events[i] is not { } entry ||
                    entry.Pointer == original[i]?.Pointer || entry.flag1 == 32) continue;
                entry.eventForm = new(new byte[] { 7, 0, 0, 6 });
                if (entry.eventPut is { Count: > 0 }) entry.eventPut = new(new byte[] { 7, 0, 0, 6 });
                entry.eventCom = new(new byte[] { 253 });
            }
            if (name == "vc6" && map == 14 && original.Count == 14 && events[0] is { flag1: 8 } exit &&
                exit.Pointer != original[0]?.Pointer)
            {
                exit.flag1 = 0;
                exit.eventCom = new(new byte[] { 3, 16, 23, 23, 253 });
            }
            // Before earning flight a shuttle ride has no field entry at Seek Valley.
            // Once flying, preserve the native south exit to a parked ship. The landing
            // also offers the return shuttle regardless of how the party arrived.
            if (name == "vf2" && map == 0 && run.Liberation is { AirshipAvailable: false } &&
                original.Count == 9 && events[1] is { flag1: 0 } south &&
                south.Pointer != original[1]?.Pointer && ToranDiscoveryChest.BytesMatch(south.eventCom, new byte[] { 3, 255, 253 }))
                south.eventCom = new(new byte[] { 3, 250, 5, 2, 0, 49, 57, 253 });
            ToranLiberationField.Prepare(run, name, map, __instance, __0);
        }
        catch (Exception error) { run.Runtime.Fail("Liberation room preparation failed. " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryLiberationForms
{
    private static string? Blocked(Session story, string asset, int room, int number) => (asset, room, number) switch
    {
        ("va6", 0, 0) or ("va6", 2, 0 or 1 or 2) => ToranLiberationRoutes.Locked(story, "kwaba"),
        ("vb2", 0, 8) or ("vd2", 0, 16 or 17) => ToranLiberationRoutes.Locked(story, "ferry"),
        ("vb6", 1, 1) => ToranLiberationRoutes.Locked(story, "forest"),
        ("vc6", 13, 1) when !story.Has("dragon") => "Defeat the dragon in the throne room first.",
        ("vd3", 0, 7) => ToranLiberationRoutes.Locked(story, "rapids"),
        ("vd7", 0, 1) => ToranLiberationRoutes.FieldDenied(story, 7),
        ("ve4", 0, 22 or 23 or 24) => ToranLiberationRoutes.Locked(story, "lorimar"),
        ("ve3", 5, 7) when !story.Has("paintings") => "Solve the gallery paintings to open that passage.",
        ("ve3", 15, 7 or 8) => ToranLiberationRoutes.Locked(story, "organ"),
        ("vf1", 0, 11) => ToranLiberationRoutes.FieldDenied(story, 5),
        ("vh1", 6, 4) => ToranLiberationRoutes.Locked(story, "tower"),
        ("vs2", 0, 22) => ToranLiberationRoutes.Locked(story, "assault"),
        _ => null
    };

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(GSD1.Event_c __instance, int __0, int __1, ref byte __result)
    {
        if (ToranCampaign.Current is not { Liberation: { } story } run) return;
        try
        {
            if (__result != 0 && ToranLiberationField.Filter(run, __instance, __1, ref __result)) return;
            if (__result == 0 || GSD1.OldSrcBase.global_work?.village_c is not { fm_party_data: { } party, vil: { } asset }) return;
            if (__1 == 1)
            {
                // Some stock setup forms run against the original before CopyFrom.
                if (asset.eventData is { } rooms && party.map_no < rooms.Count && rooms[party.map_no]?.eventDat is { } list &&
                    ToranDiscoveryLiberationPassages.StoryScene(asset.name, party.map_no, list.Count, __0)) __result = 0;
                return;
            }
            if (__1 != 0 || Blocked(story, asset.name, party.map_no, __0) is not { } reason) return;
            __result = 0;
            run.NotifyAtPassage(reason);
        }
        catch (Exception error) { run.Runtime.Fail("Liberation passage check failed. " + error.Message); }
    }
}
