extern alias GSD1;

using System;
using HarmonyLib;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine;
using ShareUI.Menu;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class AvatarPartyItems
{
    static partial void UseTalisman(UIMainItemMenu menu) =>
        menu.SetItemDescriptionText(LiberationSealPlan.EscapeTalisman, ToranEscapeTalisman.Request());
}

// A native room load supplies the actual entry coordinates. A temporary
// synthetic event runs only when the player has left the item menu.
internal static class ToranEscapeTalisman
{
    private static readonly byte[] Marker = { 0x54, 0xfd, 0x65, 0xfd };
    private sealed record Pending(ToranCampaign Run, EscapeEntrance Target, byte Area, byte Village, byte Map, double Expiry);
    private static Pending? _pending;
    private static ToranCampaign? _preparedRun;
    private static IntPtr _preparedEntry;

    private static bool CurrentRoom(out GSD1.PARTY_DATA party, out EscapeRegion region)
    {
        party = GSD1.OldSrcBase.game_work?.party_data!;
        region = EscapeRegion.None;
        if (party is not { field_village_flag: 0 } ||
            GSD1.OldSrcBase.global_work?.village_c?.vil is not { } asset) return false;
        region = EscapeEntrance.RegionOf(asset.name, party.map_no);
        return region != EscapeRegion.None;
    }

    internal static void EnterRoom(GSD1.Village_c village)
    {
        if (ToranCampaign.Current is not { Talisman: { } state } run ||
            village.fm_party_data is not { field_village_flag: 0 } party || village.vil is not { } asset) return;
        _pending = null;
        // Side trips preserve the dungeon entrance. CurrentRoom and Prepare still
        // use RegionOf, so these rooms cannot become escape targets or launch sites.
        var region = (asset.name, party.area_no, party.vil_no, party.map_no) switch
        {
            ("vi1", 8, 0, <= 3) => EscapeRegion.Qlon,
            ("vb3", 1, 2, 28) => EscapeRegion.Lepant,
            ("vf4", 5, 4, 1) => EscapeRegion.SeekValley,
            _ => EscapeEntrance.RegionOf(asset.name, party.map_no)
        };
        bool allowNew = !run.TalismanRestoring && region != run.TalismanRegion;
        run.TalismanRestoring = false;
        run.TalismanRegion = region;
        var entrance = EscapeEntrance.Observe(state.Entrance, region, party.area_no, party.vil_no, party.map_no,
            village.player?.map_x ?? party.x, village.player?.map_y ?? party.y, allowNew);
        run.Talisman = new(entrance, state.WidePlacement);
    }

    internal static void EnterField()
    {
        if (ToranCampaign.Current is not { Talisman: { } state } run) return;
        run.Talisman = new(widePlacement: state.WidePlacement);
        run.TalismanRestoring = false;
        run.TalismanRegion = EscapeRegion.None;
        _pending = null;
        _preparedRun = null;
        _preparedEntry = IntPtr.Zero;
    }

    internal static void Prepare(ToranCampaign run, string asset, int map, GSD1.EVENT_VL room)
    {
        if (run.Talisman is null || EscapeEntrance.RegionOf(asset, map) == EscapeRegion.None ||
            room.eventDat is not { } events || events.Count != room.mapEventMax) return;
        var entry = new GSD1.EVENT_WK
        {
            flag1 = 0,
            eventPut = new(Array.Empty<byte>()),
            eventForm = new(new byte[] { 7, 0, 0, 6 }),
            eventCom = new(Marker)
        };
        events.Add(entry);
        _preparedRun = run;
        _preparedEntry = entry.Pointer;
        room.mapEventMax = events.Count;
    }

    internal static string Request()
    {
        if (ToranCampaign.Current is not { Talisman: { } state } run ||
            run.Seals.EscapeTalismanChest is not { } chest) return "The Escape Talisman has not been found.";
        if (_preparedRun != run || _preparedEntry == IntPtr.Zero || !CurrentRoom(out var party, out var region) || state.Target(AvatarKeyItems.Collected(chest), region) is not { } entry)
            return "The Escape Talisman cannot be used here.";
        _pending = new(run, entry, party.area_no, party.vil_no, party.map_no, Time.realtimeSinceStartupAsDouble + 30);
        return "Close the menu to return to the entrance.";
    }

    private static bool Ready(Pending pending)
    {
        if (ToranCampaign.Current != pending.Run || Time.realtimeSinceStartupAsDouble > pending.Expiry ||
            !CurrentRoom(out var p, out var region) || region != pending.Target.Region ||
            (p.area_no, p.vil_no, p.map_no) != (pending.Area, pending.Village, pending.Map))
        {
            _pending = null;
            return false;
        }
        if (!pending.Run.Runtime.IsActive || pending.Run.Seals.EscapeTalismanChest is not { } chest || !AvatarKeyItems.Collected(chest) || pending.Run.Dialogue.Count != 0 || ToranNativeDialogue.OwnsInput ||
            GSD1.WindowManager.Instance is not { } manager ||
            manager.menuWindow is { IsOpen: true } or { IsOpening: true } ||
            manager.hdMessageWindow is { IsOpen: true } or { IsOpening: true } ||
            manager.IsOpenCommonDialogWindow() || !UIManager.IsFadeInEnd) return false;
        return true;
    }

    private static bool IsMarker(GSD1.Event_c driver) =>
        _preparedRun == ToranCampaign.Current && _preparedEntry != IntPtr.Zero &&
        driver.eventWK is { flag1: 0 } entry && entry.Pointer == _preparedEntry &&
        ToranDiscoveryChest.BytesMatch(entry.eventCom, Marker);

    internal static void Filter(GSD1.Event_c driver, int mode, ref byte result)
    {
        if (mode == 0 && IsMarker(driver) && _pending is { } pending && Ready(pending)) result = 1;
    }

    internal static void Dispatch(GSD1.Event_c driver)
    {
        if (driver.eventComTMPindex != 0 || !IsMarker(driver) ||
            !ToranDiscoveryChest.BytesMatch(driver.eventComTMP, Marker) || _pending is not { } pending || !Ready(pending)) return;
        driver.eventComTMP = new(pending.Target.Transfer(pending.Area, pending.Village));
        _pending = null;
        pending.Run.Runtime.Trace($"ESCAPE TALISMAN return to {pending.Target.Region} {pending.Target.Area}/{pending.Target.Village}/{pending.Target.Map}.");
    }
}

[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.InitPlayer))]
internal static class ToranTalismanRoomEntry
{
    [HarmonyPostfix] private static void Postfix(GSD1.Village_c __instance) => ToranEscapeTalisman.EnterRoom(__instance);
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.fieldInit))]
internal static class ToranTalismanFieldEntry
{
    [HarmonyPostfix] private static void Postfix() => ToranEscapeTalisman.EnterField();
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranTalismanForm
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, int __1, ref byte __result)
        => ToranEscapeTalisman.Filter(__instance, __1, ref __result);
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranTalismanCommand
{
    [HarmonyPrefix] private static void Prefix(GSD1.Event_c __instance) => ToranEscapeTalisman.Dispatch(__instance);
}

[HarmonyPatch(typeof(GSD1.EVENT_VL), nameof(GSD1.EVENT_VL.CopyFrom))]
internal static class ToranTalismanRoomEvents
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(GSD1.EVENT_VL __instance, GSD1.EVENT_VL __0)
    {
        if (ToranCampaign.Current is not { Talisman: { } state } run ||
            __0 is null || __0.Pointer == __instance.Pointer ||
            GSD1.OldSrcBase.global_work?.village_c is not { fm_party_data: { } party, vil: { } asset } ||
            asset.eventData is not { } originals || party.map_no >= originals.Count ||
            originals[party.map_no]?.Pointer != __0.Pointer) return;
        ToranEscapeTalisman.Prepare(run, asset.name, party.map_no, __instance);
    }
}
