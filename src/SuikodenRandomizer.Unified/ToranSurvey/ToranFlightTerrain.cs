extern alias GSD1;

using System;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightTerrain
{
    internal enum Entry { Waiting, Ready, Failed }
    internal static MonoBehaviour? Host { get; set; }
    private const double BoundaryTimeout = 5;
    private static Request? _next;
    private static (IntPtr Field, int Area, double Until) _retry;

    private sealed class Request
    {
        internal readonly byte Area;
        internal readonly IntPtr Field;
        internal GSD1.FieldManager? Loader;
        internal GSD1.FIELD_DATA? Data;
        internal bool Loaded, StartedBackground, Failed;
        internal double? WaitingSince;

        internal Request(byte area, IntPtr field) { Area = area; Field = field; }

        internal void Release()
        {
            // Pending coroutines complete on the persistent host after a turn or
            // title transition. Only their own FieldManager owns these leases.
            if (Loaded && Loader is { } loader)
            {
                Loader = null;
                loader.UnloadFieldData();
            }
        }
    }

    internal static void Discard()
    {
        var previous = _next;
        _next = null;
        try { ToranFlightBackground.Discard(); }
        finally { previous?.Release(); }
    }

    internal static void Anticipate(GSD1.Fmain_c field, int area, int heading)
    {
        if (!GSD1.OldSrcBase.global_work.is_hd_mode ||
            !ToranFlightScenery.LookAhead(area, field.map_offsetX, field.map_offsetY, heading, out byte target) ||
            CoolingDown(field, target)) return;
        // A brief change of direction near a corner need not launch overlapping I/O.
        if (_next is { Loaded: false, Failed: false } pending && pending.Area != target) return;
        Prepare(field, target);
    }

    private static bool CoolingDown(GSD1.Fmain_c field, byte area) =>
        _retry.Field == field.Pointer && _retry.Area == area && Time.realtimeSinceStartupAsDouble < _retry.Until;

    internal static bool TryRecenter(GSD1.Fmain_c field, int area)
    {
        if (!GSD1.OldSrcBase.global_work.is_hd_mode || field.f_work.move_counter != 0 ||
            !ToranFlightScenery.TryOverlap(area, field.map_offsetX, field.map_offsetY, out var site) ||
            CoolingDown(field, site.Area)) return false;
        // Never block steering, consume a step or invoke the stock loading screen
        // for a scenery improvement. Re-evaluate the current tile each poll.
        var entry = TryEnter(field, site.Area, site.X, site.Y, field.f_work.move_dir, ToranFlightHandoff.Kind.Overlap);
        if (entry == Entry.Failed)
            _retry = (field.Pointer, site.Area, Time.realtimeSinceStartupAsDouble + BoundaryTimeout);
        return entry == Entry.Ready;
    }

    internal static void AnticipateLanding(GSD1.Fmain_c field, byte area)
    {
        if (GSD1.OldSrcBase.global_work.is_hd_mode && (_next is null || _next.Area == area))
            Prepare(field, area);
    }

    private static Request Prepare(GSD1.Fmain_c field, byte area)
    {
        var request = _next;
        if (request is null || request.Area != area || request.Field != field.Pointer)
        {
            Discard();
            _next = request = new Request(area, field.Pointer);
            try
            {
                var current = GSD1.OldSrcBase.global_work.field_manager;
                if (current.field_cache.TryGetValue(area, out var data) && data is not null)
                {
                    request.Data = data;
                    request.Loaded = true;
                }
                else
                {
                    // Stock GetFieldData caches null on a miss. Clear that marker
                    // so stock fmain can retry even if our prefetch fails.
                    current.field_cache.Remove(area);
                    // A miss on the game's active manager unloads all existing
                    // fields. Keep the asynchronous request in its own cache.
                    if (Host is { } host)
                    {
                        request.Loader = new GSD1.FieldManager();
                        host.StartCoroutine(LoadData(request, request.Loader).WrapToIl2Cpp());
                    }
                    else request.Failed = true;
                }
            }
            catch (Exception error) { Fail(request, error.Message); }
        }
        PrepareArtwork(request);
        return request;
    }

    private static void PrepareArtwork(Request request)
    {
        if (request.Loaded && !request.StartedBackground && !request.Failed)
        {
            try
            {
                request.StartedBackground = true;
                if (request.Data is null || !ToranFlightBackground.Begin(request.Area, request.Data))
                    Fail(request, "native terrain artwork unavailable");
            }
            catch (Exception error) { Fail(request, error.Message); }
        }
    }

    private static IEnumerator LoadData(Request request, GSD1.FieldManager loader)
    {
        yield return loader.FieldDataLoadAsync(request.Area);
        request.Loaded = true;
        if (!ReferenceEquals(request, _next)) { request.Release(); yield break; }
        if (loader.field_cache.TryGetValue(request.Area, out var data) && data is not null)
        {
            request.Data = data;
            PrepareArtwork(request);
        }
        else Fail(request, "native field data unavailable");
    }

    private static void Fail(Request request, string detail)
    {
        request.Failed = true;
        ToranCampaign.Current?.Runtime.Trace($"TORAN DISCOVERY terrain stream for field {request.Area}: {detail}.");
    }

    internal static Entry TryEnter(GSD1.Fmain_c field, byte area, ushort x, ushort y, byte heading, ToranFlightHandoff.Kind kind)
    {
        if (!GSD1.OldSrcBase.global_work.is_hd_mode) return Entry.Failed;
        var request = Prepare(field, area);
        bool handedOff = false;
        try
        {
            if (request.Failed) return Entry.Failed;
            if (ToranFlightBackground.FailedFor(area))
            {
                Fail(request, "native terrain artwork could not be prepared");
                return Entry.Failed;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            request.WaitingSince ??= now;
            if (request.Data is null || !ToranFlightBackground.IsReadyFor(area))
            {
                if (now - request.WaitingSince.Value < BoundaryTimeout) return Entry.Waiting;
                Fail(request, "timed out at the chart boundary");
                return Entry.Failed;
            }
            var data = request.Data;
            var active = GSD1.OldSrcBase.global_work.field_manager;
            if (request.Loader is { } loader)
            {
                // Preserve the original field's shared artwork while its actor is
                // alive. The native cache releases all leases on its next unload.
                if (!active.field_cache.TryGetValue(area, out var existing) || existing is null)
                {
                    active.field_cache[area] = data;
                    loader.field_cache.Remove(area);
                }
                else if (existing.Pointer != data.Pointer)
                {
                    Fail(request, "field cache changed during preparation");
                    return Entry.Failed;
                }
            }
            int sourceArea = GSD1.OldSrcBase.game_work.party_data.area_no;
            handedOff = ToranFlightHandoff.TrySwitch(field, data, area, x, y, heading, kind);
            if (!handedOff)
            {
                Fail(request, "native chart unavailable at handoff");
                return Entry.Failed;
            }
            double waitMs = (now - request.WaitingSince.Value) * 1000;
            double swapMs = (Time.realtimeSinceStartupAsDouble - now) * 1000;
            ToranCampaign.Current?.Runtime.Trace($"TORAN DISCOVERY HD chart {sourceArea}->{area} at {x},{y}, {kind}, heading {heading}, wait {waitMs:F0} ms, handoff {swapMs:F1} ms.");
            return Entry.Ready;
        }
        catch (Exception error)
        {
            // A diagnostic failure after commit must not trigger a second switch.
            if (handedOff) return Entry.Ready;
            Fail(request, error.Message);
            return Entry.Failed;
        }
        finally
        {
            if (handedOff || request.Failed) Discard();
        }
    }
}
