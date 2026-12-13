extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.Core.Treasure;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.AvatarPlugin;

// VIL assets hold the original event tables. The room interpreter works on
// EVENT_VL.CopyFrom clones and treasure shuffle only swaps the ITEM operand
// in its temporary command buffer. Keep no live Unity references after reading.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventItem))]
internal static class LiberationChests
{
    private sealed record Source(Chest Observed, TreasureChest Stock, int X, int Y);
    internal sealed record Claim(ToranCampaign Run, Session Session, Ticket Ticket, TreasureChest Stock);

    private sealed class Preflight(Session session)
    {
        internal readonly Session Session = session;
        internal readonly Queue<IGrouping<string, Chest>> Villages = new(session.Data.Chests
            .Where(c => session.Data.Placements.ContainsKey(c.ObjectiveId)).GroupBy(c => c.AssetName));
        internal readonly Dictionary<(int Bank, byte Mask), Source> Sources = new();
        internal AsyncOperationHandle<GSD1.VIL>? Load;
        internal double Started;
        internal bool Verified, Failed;

        internal void Release()
        {
            var lease = Load;
            Load = null;
            if (lease is not null && lease.IsValid()) Addressables.Release<GSD1.VIL>(lease);
        }

        internal void Read(GSD1.VIL village, IGrouping<string, Chest> locations)
        {
            if (village.name != locations.Key || village.eventData is not { } rooms)
                throw new InvalidDataException($"Wrong village table for {locations.Key}.");
            foreach (var location in locations)
            {
                int map = location.MapIndex, index = location.EventIndex;
                if ((uint)map >= rooms.Count || rooms[map] is not { eventDat: { } events } room ||
                    events.Count != room.mapEventMax || (uint)index >= events.Count ||
                    events[index] is not { flag1: 32, eventPut: { Count: 9 } put, eventCom: { } script } row ||
                    put[0] != 8 || put[3] != 6 || put[4] != 0 ||
                    !S1TreasureCatalog.TryGetChest(put[1], put[2], out var stock) ||
                    !stock.IsShuffleEligible || !ToranDiscoveryChest.BytesMatch(script, stock.Script) ||
                    stock.ItemOperandOffset + 14 >= script.Count || script[stock.ItemOperandOffset + 14] != 0xfd)
                    throw new InvalidDataException($"Unrecognized chest at {locations.Key}/{map}/{index}.");
                var bytes = new byte[script.Count];
                for (int i = 0; i < bytes.Length; i++) bytes[i] = script[i];
                var observed = Chest.FromOriginal(village.name, map, index, bytes[stock.ItemOperandOffset], bytes);
                if (!Sources.TryAdd((stock.FlagIndex, stock.FlagMask), new(observed, stock, row.x, row.y)))
                    throw new InvalidDataException($"Duplicate chest flag at {locations.Key}/{map}/{index}.");
            }
        }
    }

    private static Preflight? _state;
    internal static bool Ready(ToranCampaign run) => run.Liberation is null ||
        (_state is { Verified: true } state && ReferenceEquals(state.Session, run.Liberation));

    internal static void Update(ToranCampaign? run)
    {
        if (_state != null && !ReferenceEquals(_state.Session, run?.Liberation))
        {
            var old = _state;
            _state = null;
            try { old.Release(); }
            catch (Exception ex) { run?.Runtime.Trace("Liberation chest release failed. " + ex.Message); }
        }
        if (run?.Liberation is not { } session) return;
        var state = _state ??= new(session);
        if (state.Verified || state.Failed) return;
        try
        {
            if (state.Villages.TryPeek(out var group))
            {
                if (state.Load is not { } load)
                {
                    state.Started = Time.realtimeSinceStartupAsDouble;
                    state.Load = Addressables.LoadAssetAsync<GSD1.VIL>(
                        (Il2CppSystem.String)$"gsd1-classic-vil-{group.Key}-{group.Key}");
                    return;
                }
                if (!load.IsValid()) throw new InvalidDataException($"Invalid village handle for {group.Key}.");
                if (!load.IsDone && Time.realtimeSinceStartupAsDouble - state.Started < 30) return;
                if (!load.IsDone || load.Status != AsyncOperationStatus.Succeeded || load.Result is not { } village)
                    throw new InvalidDataException($"Could not load the original {group.Key} table.");
                state.Read(village, group);
                state.Release();
                state.Villages.Dequeue();
                if (state.Villages.Count > 0) return;
            }
            var check = session.Data.InspectSources(state.Sources.Values.Select(s => s.Observed));
            if (!check.Allowed) throw new InvalidDataException(check.Message + " " + check.ObjectiveId);
            state.Verified = true;
            run.Runtime.Trace($"LIBERATION verified {state.Sources.Count} original key chests.");
        }
        catch (Exception error)
        {
            state.Failed = true;
            try { state.Release(); }
            catch (Exception ex) { run.Runtime.Trace("Liberation chest release failed. " + ex.Message); }
            string message = "Liberation chest verification failed. " + error.Message;
            run.Notify(message);
            run.Runtime.Fail(message);
        }
    }

    private static void SetOpened(TreasureChest chest, bool opened)
    {
        if (GSD1.OldSrcBase.game_work?.tmpEventFlagS is not { } flags || chest.FlagIndex >= flags.Count)
            throw new InvalidOperationException("Chest flags are unavailable.");
        if (opened) flags[chest.FlagIndex] |= chest.FlagMask;
        else flags[chest.FlagIndex] &= (byte)~chest.FlagMask;
    }

    private static bool Stop(ToranCampaign run, GSD1.Event_c driver, TreasureChest stock, string message, bool claimed = false)
    {
        // Skip the receipt too. The stock script can write its collection
        // flag before ITEM, so undo it on rejection to allow a later retry.
        driver.eventComTMPindex = stock.ItemOperandOffset + 14;
        driver.eventKettei = 0;
        SetOpened(stock, claimed);
        run.Notify(message);
        return false;
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First + 1)]
    internal static bool Prefix(GSD1.Event_c __instance, out Claim? __state)
    {
        __state = null;
        if (ToranCampaign.Current is not { Liberation: { } session } run ||
            __instance.eventWK is not { flag1: 32, eventPut: { Count: >= 5 } put } row ||
            put[0] != 8 || put[3] != 6 || put[4] != 0 ||
            !S1TreasureCatalog.TryGetChest(put[1], put[2], out var stock) ||
            !stock.IsShuffleEligible || __instance.eventComTMPindex != stock.ItemOperandOffset) return true;
        try
        {
            if (!Ready(run))
                return Stop(run, __instance, stock, "Checking key item locations. Please try again.");
            if (!_state!.Sources.TryGetValue((put[1], put[2]), out var source)) return true;
            var observed = source.Observed;
            // Some authored map numbers differ from their event table indices.
            // The verified collection bit uniquely identifies this table row.
            var check = session.InspectChest(observed.AssetName, observed.MapIndex, observed.EventIndex,
                observed.ItemId, observed.CommandSha256);
            if (check.Status == Status.Claimed)
                return Stop(run, __instance, stock, check.Message, true);
            if (GSD1.OldSrcBase.global_work?.village_c?.vil?.name != observed.AssetName ||
                __instance.eventNo != observed.EventIndex || row.x != source.X || row.y != source.Y ||
                !ToranDiscoveryChest.BytesMatch(__instance.eventComTMP, source.Stock.Script))
                return Stop(run, __instance, stock, "This chest has changed. Its key item remains unclaimed.");
            if (check.Status != Status.Ready)
                return Stop(run, __instance, stock, check.Status == Status.Locked ? "Requires " + check.Message + "." : check.Message);
            var ticket = session.BeginChest(observed.AssetName, observed.MapIndex, observed.EventIndex,
                observed.ItemId, observed.CommandSha256);
            if (ticket is null) return Stop(run, __instance, stock, "Please try again after the current action.");
            __state = new(run, session, ticket, stock);
            return true;
        }
        catch (Exception error)
        {
            run.Runtime.Fail("Liberation chest admission failed. " + error.Message);
            return false;
        }
    }

    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, Claim? __state, bool __runOriginal)
    {
        if (__state is not { } claim) return;
        if (!ReferenceEquals(claim.Run, ToranCampaign.Current) || claim.Run.Liberation != claim.Session)
        {
            claim.Session.FinishChest(claim.Ticket, Outcome.Cancelled);
            return;
        }
        try
        {
            bool success = __runOriginal && __instance.eventKettei == 1;
            SetOpened(claim.Stock, success);
            var result = claim.Session.FinishChest(claim.Ticket,
                success ? Outcome.Success : __runOriginal && __instance.eventKettei == 0 ? Outcome.InventoryFull : Outcome.Cancelled);
            if (success)
            {
                if (!result.Changed || result.AwardedKey == null)
                    throw new InvalidOperationException("The native reward has no matching key ticket.");
                claim.Run.Runtime.Trace($"LIBERATION chest={claim.Ticket.ObjectiveId} key={result.AwardedKey}");
                claim.Run.Notify($"Found {result.Message}!");
            }
            else if (__runOriginal && __instance.eventKettei == 0)
                claim.Run.Notify("Your inventory is full. Make room and return to the chest.");
            else if (__runOriginal) throw new InvalidOperationException("Unexpected native chest grant result.");
        }
        catch (Exception error)
        {
            claim.Session.FinishChest(claim.Ticket, Outcome.Cancelled);
            claim.Run.Runtime.Fail("Liberation chest grant failed. " + error.Message);
        }
    }

    [HarmonyFinalizer]
    internal static Exception? Finalizer(Claim? __state, Exception? __exception)
    {
        if (__state is { } claim && __exception is not null)
        {
            claim.Session.FinishChest(claim.Ticket, Outcome.Cancelled);
            claim.Run.Runtime.Fail("The native key chest grant was interrupted. Reload your save. " + __exception.Message);
        }
        return __exception;
    }
}
