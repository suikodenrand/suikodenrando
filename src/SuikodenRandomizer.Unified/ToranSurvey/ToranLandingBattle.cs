extern alias GSD1;

using BepInEx.Unity.IL2CPP.Utils.Collections;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranLandingBattle
{
    private sealed record Request(IntPtr Field, string Name, GSD1.Fmain_c Staging,
        Il2CppSystem.Collections.IEnumerator Routine)
    {
        internal bool Finished, Abandoned, Failed;
    }

    private static Request? _request;

    internal static void Warm(GSD1.Fmain_c field) => Prepare(field, false);

    internal static ToranFlightTerrain.Entry PrepareForLanding(GSD1.Fmain_c field) => Prepare(field, true);

    private static ToranFlightTerrain.Entry Prepare(GSD1.Fmain_c field, bool land)
    {
        var data = field.f_work.fdata;
        var name = data.hanyou_battle_data?.hd_scene_name;
        if (!GSD1.OldSrcBase.global_work.is_hd_mode || string.IsNullOrEmpty(name) ||
            (field.hd_battle_scene_name == name && field.battle_hd_scene is not null))
            return ToranFlightTerrain.Entry.Ready;

        var host = ToranFlightTerrain.Host;
        if (!host) return ToranFlightTerrain.Entry.Failed;
        if (_request is { } old && (old.Field != field.Pointer || old.Name != name))
        {
            Clear();
            if (_request is not null) return ToranFlightTerrain.Entry.Waiting;
        }
        if (_request is null)
        {
            // The native coroutine stores its new additive-scene lease on its owner.
            // A separate Fmain instance lets the live field keep its current lease
            // through a turn, canceled approach, or failed read.
            var staging = new GSD1.Fmain_c();
            staging.f_work.fdata = data;
            var request = new Request(field.Pointer, name, staging, staging.loadHDBattleScene(null));
            _request = request;
            try
            {
                if (!request.Routine.MoveNext() || staging.battle_hd_scene is null)
                    throw new InvalidOperationException("The native battle scene load did not start.");
                host!.StartCoroutine(Finish(request, ToranCampaign.Current).WrapToIl2Cpp());
            }
            catch (Exception error) { Fail(request, error); }
        }
        var current = _request!;
        current.Abandoned = false;
        if (current.Failed) return ToranFlightTerrain.Entry.Failed;
        if (!current.Finished) return ToranFlightTerrain.Entry.Waiting;
        if (land)
        {
            var previous = field.battle_hd_scene;
            field.battle_hd_scene = current.Staging.battle_hd_scene;
            if (!field.m_mainScene.IsValid()) field.m_mainScene = current.Staging.m_mainScene;
            field.hd_battle_scene_name = name;
            current.Staging.battle_hd_scene = previous;
            _request = null;
            Release(current.Staging);
        }
        return ToranFlightTerrain.Entry.Ready;
    }

    private static IEnumerator Finish(Request request, ToranCampaign? campaign)
    {
        while (Loading(request, campaign)) yield return null;
        if (request.Abandoned) Clear();
    }

    private static bool Loading(Request request, ToranCampaign? campaign)
    {
        if (!ReferenceEquals(campaign, ToranCampaign.Current)) request.Abandoned = true;
        try
        {
            if (request.Staging.battle_hd_scene.keepWaiting) return true;
            if (!request.Abandoned)
            {
                var scene = SceneManager.GetSceneByName(request.Name);
                // The last native MoveNext hides the battle roots just as on stock field entry.
                if (!scene.IsValid() || !scene.isLoaded || request.Routine.MoveNext())
                    throw new InvalidOperationException("The native battle scene did not finish.");
            }
            request.Finished = true;
        }
        catch (Exception error) { Fail(request, error); }
        return false;
    }

    private static void Fail(Request request, Exception error)
    {
        request.Finished = request.Failed = true;
        ToranCampaign.Current?.Runtime.Trace($"TORAN DISCOVERY battle backdrop {request.Name}: {error.Message}");
    }

    internal static void Clear()
    {
        if (_request is not { } request) return;
        request.Abandoned = true;
        if (!request.Finished) return;
        _request = null;
        Release(request.Staging);
    }

    private static void Release(GSD1.Fmain_c staging)
    {
        if (staging.battle_hd_scene is not { } scene) return;
        staging.battle_hd_scene = null;
        try { ToranFlightTerrain.Host?.StartCoroutine(scene.UnLoad()); }
        catch (Exception error) { ToranCampaign.Current?.Runtime.Trace("TORAN DISCOVERY retiring battle backdrop: " + error.Message); }
    }
}
