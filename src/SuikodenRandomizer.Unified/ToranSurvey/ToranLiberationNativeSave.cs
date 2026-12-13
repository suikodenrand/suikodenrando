extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using StarsOfDestiny.Liberation;
using SaveManager = GSD1::SaveDataManager;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranLiberationNativeSave
{
    // S1 loads over a coroutine. Keep the requested slot until the matching
    // native save has been deserialized, even if that takes multiple frames.
    private static string? _slot;
    private static string? _json;

    internal static void Loading(string path)
    {
        _slot = path;
        _json = null;
    }

    internal static void Decoded(string json) => _json = json;

    internal static Session Restore(string identity, string seed)
    {
        string slot = _slot ?? throw new InvalidDataException("Load this Liberation campaign from its original save slot.");
        string? json = _json;
        _slot = _json = null;
        if (string.IsNullOrEmpty(json))
        {
            // The Steam build also has a path that directly copies cached
            // save data. Use its inline reader to obtain the exact slot JSON.
            Il2CppSystem.Action<string> receive = (Action<string>)(value => json = value);
            SystemSave.Load(slot, receive, false);
        }
        if (string.IsNullOrEmpty(json)) throw new InvalidDataException("Missing native Liberation save revision.");
        return ToranLiberationBinding.Load(ToranCampaign.BindingDirectory, slot, json, identity, seed);
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.LoadGameWork))]
internal static class ToranDiscoveryLiberationLoad
{
    [HarmonyPrefix]
    private static void Prefix(string __0)
    {
        if (ToranOpenWorldConfiguration.IsLiberation) ToranLiberationNativeSave.Loading(__0);
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CoLoadGameWork))]
internal static class ToranDiscoveryLiberationLoadRoutine
{
    [HarmonyPrefix]
    private static void Prefix(string __0)
    {
        if (ToranOpenWorldConfiguration.IsLiberation) ToranLiberationNativeSave.Loading(__0);
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CoLoadGameWorkData))]
internal static class ToranDiscoveryLiberationLoadData
{
    [HarmonyPrefix]
    private static void Prefix(string __0)
    {
        if (ToranOpenWorldConfiguration.IsLiberation) ToranLiberationNativeSave.Decoded(__0);
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CopySaveDataToGameWork))]
internal static class ToranDiscoveryLiberationLoadGuard
{
    // AvatarSaveRestorePatch checks all bindings before this prefix runs.
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static bool Prefix(ref bool __result)
    {
        if (!ToranOpenWorldConfiguration.IsLiberation ||
            AvatarRuntime.Current is not { OwnsExecution: true, FaultReason: not null }) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Save),
    new Type[] { typeof(string), typeof(string), typeof(SystemSave.DataSize), typeof(Il2CppSystem.Action<bool>), typeof(bool) })]
internal static class ToranDiscoveryLiberationStorage
{
    // Run before AvatarStorageGuardPatch so the same failure callback and
    // mirror veto used by the roster apply to the Liberation ledger as well.
    [HarmonyPrefix, HarmonyPriority(Priority.High)]
    private static void Prefix(string __0, string __1)
    {
        var call = AvatarSaveCall.Current;
        if (call is null || call.NativePassthrough || call.BindingFailed || !call.Runtime.MatchesExecution(call.ExecutionEpoch)
            || call.Runtime.Discovery?.Liberation is not { } session) return;
        try
        {
            var identity = call.OpenWorldSnapshot ?? throw new InvalidOperationException("Missing Liberation snapshot.");
            ToranLiberationBinding.Store(ToranCampaign.BindingDirectory, __0, __1, identity, session);
        }
        catch (Exception error)
        {
            call.BindingFailed = true;
            call.Failure = "Liberation ledger write failed: " + error.Message;
        }
    }
}

internal static class ToranLiberationSaveQueue
{
    private sealed record Request(ToranCampaign Run, string Path, Il2CppSystem.Action<bool, SaveManager.SaveData>? Callback, bool Clear);
    private static readonly Queue<Request> Saves = new();

    internal static bool Defer(string path, Il2CppSystem.Action<bool, SaveManager.SaveData>? callback, bool clear)
    {
        if (ToranCampaign.Current is not { Liberation: { } session } run ||
            (!session.Pending && LiberationChests.Ready(run))) return false;
        Saves.Enqueue(new Request(run, path, callback, clear));
        run.Runtime.Trace("Liberation save queued until the current action resolves.");
        return true;
    }

    internal static void Update()
    {
        if (!Saves.TryPeek(out var next)) return;
        bool sameRun = ReferenceEquals(ToranCampaign.Current, next.Run);
        if (sameRun && (next.Run.Liberation is { Pending: true } || !LiberationChests.Ready(next.Run))) return;
        Saves.Dequeue();
        try
        {
            if (sameRun) SaveManager.SaveGameWork(next.Path, next.Callback!, next.Clear);
            else next.Callback?.Invoke(false, null!);
        }
        catch (Exception error) { next.Run.Runtime.Trace("Deferred Liberation save failed: " + error.Message); }
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveGameWork))]
internal static class ToranDiscoveryLiberationSaveQueuePatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(string __0, Il2CppSystem.Action<bool, SaveManager.SaveData>? __1, bool __2, ref bool __result)
    {
        if (!ToranLiberationSaveQueue.Defer(__0, __1, __2)) return true;
        __result = true;
        return false;
    }
}
