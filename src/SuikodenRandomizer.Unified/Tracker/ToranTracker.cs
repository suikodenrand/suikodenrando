extern alias GSD1;

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// All Unity/IL2CPP state is sampled on the main thread. The optional listener
// only receives copies of primitive values and can never send game commands.
internal static class ToranTracker
{
    private static readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    private static ToranUatServer? _server;
    private static ToranCampaign? _owner, _victor;
    private static double _next;
    private static bool _reported;

    internal static void Stop()
    {
        _server?.Dispose();
        _server = null;
        _owner = _victor = null;
        Seen.Clear();
        _reported = false;
    }

    internal static void CheckFinalBattle()
    {
        if (!ToranOpenWorldConfiguration.Track || ToranCampaign.Current is not { Liberation: null, FinaleOpened: true } run) return;
        try
        {
            if (GSD1.OldSrcBase.game_work?.battle_data is { } battle &&
                ToranDiscoveryBattles.OriginalGround(battle)?.id == "vzv_map_00_battle_00" && LiberationEncounters.DefeatedAll())
                _victor = run;
        }
        catch (Exception ex) { Report(run, ex.Message); }
    }

    private static void Report(ToranCampaign run, string issue)
    {
        if (_reported) return;
        _reported = true;
        run.Runtime.Trace("Optional PopTracker connection: " + issue);
    }

    internal static void Tick()
    {
        if (!ToranOpenWorldConfiguration.Track) return;
        var run = ToranCampaign.Current;
        try
        {
            if (run is null || run.Liberation != null || !run.Runtime.IsActive || run.AwaitingStart)
            {
                if (_owner != null)
                {
                    _server?.Publish(new Dictionary<string, object> { ["active"] = false });
                    Seen.Clear();
                    _owner = _victor = null;
                }
                return;
            }
            if (!ReferenceEquals(_owner, run))
            {
                _owner = run;
                _victor = null;
                Seen.Clear();
                _next = 0;
                _reported = false;
                _server?.Publish(new Dictionary<string, object> { ["active"] = false });
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _next) return;
            _next = now + .5;
            if (GSD1.OldSrcBase.game_work is not { party_data: { } party, tmpEventFlagS: { Count: >= 198 } flags }) return;

            _server ??= new ToranUatServer();
            if (_server.Error is { } error)
            {
                Report(run, error);
                StopListener();
                _next = now + 15;
                return;
            }
            string here = party.field_village_flag == 0 ? GSD1.OldSrcBase.global_work?.village_c?.vil?.name ?? "" : "";
            if (here.Length is > 1 and <= 8 && here[0] == 'v') Seen.Add(here);
            string mode = ToranOpenWorldConfiguration.TrackerView;
            var data = ToranTrackerState.Create(run.SealMask, run.BossDefeated,
                run.FinaleOpened, run.FinaleOpened && (flags[25] & 8) != 0, ReferenceEquals(_victor, run), run.HasAirship, mode, here, Seen, run.HasBoat,
                run.HasTravelKey(SuikodenRandomizer.Core.Discovery.SealJourney.Pass), run.Seals.Travel);
            ToranTrackerChecks.Capture(run, data, mode == "developer");
            if (!data.ContainsKey("chest_count")) return;
            ToranTrackerState.LimitVisibility(data, Seen);
            _server.Publish(data);
        }
        catch (Exception ex)
        {
            if (run != null) Report(run, ex.Message);
            _next = Time.realtimeSinceStartupAsDouble + 5;
        }
    }

    private static void StopListener()
    {
        _server?.Dispose();
        _server = null;
    }
}
