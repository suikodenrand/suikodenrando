extern alias GSD1;

using System;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryAirship
{
    private static ToranWorldMotion? _world;
    private static ToranAirshipBerth? _approach;
    private static double _lastWorldDraw;
    internal static bool UsingWorld => _world is not null;

    private static void BeginWorld(ToranCampaign campaign, GSD1.Fmain_c field, bool restoring)
    {
        var saved = restoring ? campaign.FlightPosition : null;
        _world = null;
        _approach = null;
        campaign.FlightPosition = null;
        if (!ToranFlightWorld.UseContinuousMap(ToranOpenWorldConfiguration.FlightMap, saved) ||
            !GSD1.OldSrcBase.global_work.is_hd_mode ||
            !ToranFlightWorld.TryWorld(GSD1.OldSrcBase.game_work.party_data.area_no,
                field.map_offsetX, field.map_offsetY, out int x, out int y)) return;
        try
        {
            ToranWorldRenderer.EnsureSurvey();
            if (saved.HasValue) (x, y) = saved.Value;
            _world = new ToranWorldMotion(x, y, field.f_work.move_dir);
            campaign.FlightPosition = (x, y);
            _lastWorldDraw = Time.realtimeSinceStartupAsDouble;
            campaign.Runtime.Trace($"TORAN DISCOVERY continuous HD flight at {x},{y}.");
        }
        catch (Exception ex) { ResumeRegionalFlight(campaign, field, ex.Message); }
    }

    private static void ResumeRegionalFlight(ToranCampaign run, GSD1.Fmain_c field, string reason)
    {
        _world = null;
        run.FlightPosition = null;
        _pendingAction = PendingAction.None;
        CancelLanding(field);
        ToranFlightTerrain.Discard();
        run.Runtime.Trace("TORAN DISCOVERY reverted to regional flight: " + reason);
    }

    // Only fieldMain owns input. The regional field continues running behind
    // the world view for native menus and saves, with movement held at rest.
    private static void PilotWorld(ToranCampaign run, GSD1.Fmain_c field, ToranWorldMotion flight, bool pressed)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (!Application.isFocused || GRInputManager.Pause || !GSD1.OldSrcBase.global_work.is_hd_mode)
        {
            _pendingAction = PendingAction.None;
            _lastWorldDraw = now;
            if (_approach.HasValue) CancelLanding(field);
            if (!GSD1.OldSrcBase.global_work.is_hd_mode) ResumeRegionalFlight(run, field, "graphics mode changed");
            return;
        }
        if (now - _lastWorldDraw > 2 && ToranAirshipInput.InField(field))
        {
            ResumeRegionalFlight(run, field, "world camera stopped rendering");
            return;
        }
        if (pressed)
        {
            if (_approach.HasValue)
            {
                CancelLanding(field);
                ToranFlightTerrain.Discard();
                return;
            }
            _pendingAction = _pendingAction == PendingAction.Land ? PendingAction.None : PendingAction.Land;
        }
        var work = field.f_work;
        if (work.mpad_flag == 0 || work.move_counter != 0 || flight.Moving(now)) return;
        if (_pendingAction == PendingAction.Land)
        {
            _pendingAction = PendingAction.None;
            if (!ToranFlightWorld.TryLanding(flight.X, flight.Y, out var site))
            {
                DeclineLanding();
                return;
            }
            _approach = site;
        }
        if (_approach is not { } destination)
        {
            int direction = FlightDirection();
            flight.Advance(direction, now, direction >= 0 && field.high_speed_chk());
            run.FlightPosition = (flight.X, flight.Y);
            return;
        }

        // The native coordinates are never set to ocean or a tile on the
        // wrong chart. A rejected or canceled approach keeps the global pilot.
        if (GSD1.OldSrcBase.game_work.party_data.area_no != destination.Area)
        {
            var entry = ToranFlightTerrain.TryEnter(field, destination.Area, destination.X, destination.Y,
                flight.Heading, ToranFlightHandoff.Kind.WorldLanding);
            if (entry == ToranFlightTerrain.Entry.Waiting) return;
            if (entry != ToranFlightTerrain.Entry.Ready)
            {
                _approach = null;
                DeclineLanding();
                return;
            }
            ToranFlightMinimap.ChartChanged(field, destination.Area);
        }
        else
        {
            work.move_dir = flight.Heading;
            work.moveEnd_flag = 0;
            CenterOn(field, destination.X, destination.Y);
        }
        _approach = null;
        ResetApproach();
        Land(run, field, destination);
    }

    internal static bool DrawWorld()
    {
        if (_world is not { } flight || ToranCampaign.Current is not { } run ||
            GSD1.OldSrcBase.global_work?.fmain_c is not { } field || !Flying(field)) return false;
        double now = Time.realtimeSinceStartupAsDouble;
        _lastWorldDraw = now;
        if (!ToranAirshipInput.InField(field)) return false;
        try
        {
            float lift = _lift.At(now) / (float)ToranAirshipPose.CruiseHeight;
            ToranWorldRenderer.Draw(flight, now, lift, field.smap != null && field.smap.gameObject.activeInHierarchy);
            return true;
        }
        catch (Exception error)
        {
            ResumeRegionalFlight(run, field, error.ToString());
            return false;
        }
    }
}
