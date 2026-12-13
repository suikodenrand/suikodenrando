extern alias GSD1;

using BepInEx.Unity.IL2CPP.Utils.Collections;
using System;
using System.Collections;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightBackground
{
    private sealed record Request(byte Area, GSD1.FieldBGManager Source, GSD1.FIELD_DATA Data,
        GSD1.FieldBGManager._LoadHD_d__34 Routine)
    {
        internal bool Abandoned;
        internal bool Failed;
        internal bool LeaseReleased;
        internal GameObject? Root;
        internal AsyncInstantiateOperation? Instantiation;
        internal GSD1.FieldBGManager? Manager;
        internal ResourceLoader? Loader => Routine._loader_5__2;
    }

    private static Request? _pending;
    private static (byte Area, GSD1.FieldBGManager Source, GSD1.FIELD_DATA Data)? _next;

    internal static bool Begin(byte area, GSD1.FIELD_DATA data)
    {
        var source = GSD1.FieldBGManager.m_instance;
        var host = ToranFlightTerrain.Host;
        if (!source || !host || !GSD1.OldSrcBase.global_work.is_hd_mode) return false;
        if (_pending is { } current)
        {
            _next = null;
            if (current.Area == area && current.Source == source && current.Data.Pointer == data.Pointer)
            {
                current.Abandoned = false;
                return !current.Failed && current.Loader is { } loader && (loader.IsLoading || loader.Asset);
            }
            current.Abandoned = true;
            if (!ReleaseIfFinished(current))
            {
                _next = (area, source, data);
                return true;
            }
        }

        var charts = GSD1.G1_fdata_c.area_info;
        if (charts is null || area >= charts.Length || charts[area] is not { } info) return false;

        // The first native yield starts the installed chart's own resource load.
        // The following native yield would instantiate it outside a hidden parent.
        var routine = source.LoadHD(source, info).TryCast<GSD1.FieldBGManager._LoadHD_d__34>();
        if (routine is null) return false;
        var request = new Request(area, source, data, routine);
        _pending = request;
        try
        {
            host!.StartCoroutine(Watch(request).WrapToIl2Cpp());
            if (routine.MoveNext() && request.Loader is not null) return true;
        }
        catch (Exception error) { Warn(error); }
        Discard();
        return false;
    }

    internal static bool IsReadyFor(int area) => _pending is { Abandoned: false, Failed: false } request
        && request.Area == area && request.Source && request.Source == GSD1.FieldBGManager.m_instance
        && request.Manager && request.Root;

    internal static bool FailedFor(int area) => _pending is { Abandoned: false, Failed: true } request
        && request.Area == area && request.Source == GSD1.FieldBGManager.m_instance;

    private static void Stage(Request request, ResourceLoader loader)
    {
        try
        {
            if (request.Instantiation is null)
            {
                var prefab = loader.Asset?.TryCast<GameObject>();
                if (!prefab) throw new InvalidOperationException("The installed chart prefab is unavailable.");
                var root = new GameObject(request.Source.gameObject.name);
                request.Root = root;
                root.SetActive(false);
                var sourceRoot = request.Source.transform;
                root.transform.SetParent(sourceRoot.parent, false);
                root.transform.localPosition = sourceRoot.localPosition;
                root.transform.localRotation = sourceRoot.localRotation;
                root.transform.localScale = sourceRoot.localScale;
                // Let the engine schedule copying meshes, transforms and scripts
                // across frames instead of cloning an entire chart in one tick.
                // This is the non-generic call made by the player's InstantiateAsync
                // overload with one object, a parent and empty pose arrays.
                request.Instantiation = UnityEngine.Object.Internal_InstantiateAsyncWithParent(
                    prefab!, 1, root.transform, IntPtr.Zero, 0, IntPtr.Zero, 0);
            }
            if (!request.Instantiation.isDone) return;
            var copies = request.Instantiation.Result;
            var clone = copies is { Length: 1 } ? copies[0]?.TryCast<GameObject>() : null;
            if (!clone) throw new InvalidOperationException("The chart could not be instantiated.");
            var manager = request.Root!.AddComponent<GSD1.FieldBGManager>();
            manager.area_no = request.Area;
            manager.field_effect = request.Data.field_effect;
            manager.IsLoading = true;

            // Stock LoadHD parents an instantiated chart with worldPositionStays.
            // The supported prefab roots share one authored scale and rotation.
            // Preserve the native effective scale below the transformed field
            // canvas even though the async clone was born under a hidden parent.
            if (request.Source.mapInfoHD is not { } sourceMap)
                throw new InvalidOperationException("The active HD field transform is unavailable.");
            clone!.transform.localScale = sourceMap.transform.localScale;
            clone.transform.localRotation = sourceMap.transform.localRotation;
            clone.transform.localPosition = Vector3.zero;
            var map = clone.GetComponent<MapInfoHD>();
            if (!map) throw new InvalidOperationException("The installed chart has no HD field map.");
            manager.mapInfoHD = map;
            var systems = map.GetComponentsInChildren<ParticleSystem>(true);
            var particles = new Il2CppSystem.Collections.Generic.List<ParticleSystem>(systems.Length);
            foreach (var system in systems) particles.Add(system);
            manager.particleHD = particles;
            clone.SetActive(true); // Its inactive parent still suppresses Awake and OnEnable.
            manager.IsLoading = false;
            request.Manager = manager;
        }
        catch (Exception error)
        {
            request.Failed = true;
            ReleaseOwned(request);
            Warn(error);
        }
    }

    internal static GSD1.FieldBGManager? Take(int area)
    {
        if (!IsReadyFor(area)) return null;
        var request = _pending!;
        var manager = request.Manager!;
        // Activation can run prefab callbacks synchronously. Those callbacks
        // must never discard this lease or lose a subsequent pending request.
        _pending = null;
        try
        {
            request.Root!.SetActive(true); // FieldBGManager.Awake publishes this manager.
            if (GSD1.FieldBGManager.m_instance != manager)
                throw new InvalidOperationException("The new HD field could not activate.");
            // Never-active objects do not receive Unity OnDestroy. Transfer the
            // loader to native map destruction only after its first activation.
            ReleaseCheck.OnDesroyRelease(manager.mapInfoHD.gameObject, request.Loader!);
            return manager;
        }
        catch (Exception error)
        {
            if (GSD1.FieldBGManager.m_instance == manager)
                GSD1.FieldBGManager.m_instance = request.Source;
            ReleaseOwned(request);
            Warn(error);
            return null;
        }
    }

    internal static void Retire(GSD1.FieldBGManager manager)
    {
        // The active manager has already been chosen, on both commit and
        // rollback. A problem disposing the unused root cannot undo that.
        try
        {
            if (!manager || manager == GSD1.FieldBGManager.m_instance) return;
            manager.gameObject.SetActive(false);
            manager.DestroyBGManager();
        }
        catch (Exception error) { Warn(error); }
    }

    internal static void Discard()
    {
        _next = null;
        if (_pending is not { } request) return;
        request.Abandoned = true;
        ReleaseIfFinished(request);
    }

    private static IEnumerator Watch(Request request)
    {
        // This host survives field closure and campaign changes, even when the
        // pilot leaves while the addressable operation is still in progress.
        while (ReferenceEquals(_pending, request))
        {
            if (!request.Source || request.Source != GSD1.FieldBGManager.m_instance)
                request.Abandoned = true;
            if (!request.Abandoned && !request.Failed && !request.Manager && request.Loader is { IsLoading: false } loader)
                Stage(request, loader);
            if (request.Abandoned && ReleaseIfFinished(request) && _next is { } next)
            {
                _next = null;
                if (next.Source && next.Source == GSD1.FieldBGManager.m_instance) Begin(next.Area, next.Data);
            }
            yield return null;
        }
    }

    private static bool ReleaseIfFinished(Request request)
    {
        if (request.Loader is { IsLoading: true } || request.Instantiation is { isDone: false }) return false;
        _pending = null;
        ReleaseOwned(request);
        return true;
    }

    private static void ReleaseOwned(Request request)
    {
        if (request.Root)
        {
            request.Root!.SetActive(false);
            UnityEngine.Object.Destroy(request.Root);
            request.Root = null;
            request.Manager = null;
        }
        if (request.LeaseReleased) return;
        request.LeaseReleased = true;
        try { request.Loader?.Unload(); }
        catch (Exception error) { Warn(error); }
    }

    private static void Warn(Exception error) =>
        Unified.UnifiedPlugin.HostLog.LogWarning("Airship chart background unavailable. " + error.Message);
}
