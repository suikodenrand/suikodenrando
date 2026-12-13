using System;
using SuikodenRandomizer.AvatarPlugin;
using UnityEngine;

internal static class ToranMinimapTextureTests
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("Flight minimap: " + message);
    }

    internal static void Run()
    {
        var previous = (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work.fmain_c,
            ToranDiscoveryAirship.Flying, GUI.color);
        try
        {
            var run = ToranCampaign.Current = new() { OpenWorld = true, HasAirship = true };
            var game = OldSrcBase.game_work = new();
            var field = OldSrcBase.global_work.fmain_c = new()
            {
                map_offsetX = 70,
                map_offsetY = 62,
                smap = new() { sprite = new() },
                player_marker = new()
            };
            game.party_data.area_no = 6;
            ToranDiscoveryAirship.Flying = true;

            (Texture2D Border, Texture2D Pin) Paint()
            {
                GUI.Drawn.Clear();
                ToranFlightMinimap.Draw(run);
                int pins = ToranAirshipBerths.Projected(game.party_data.area_no).Length;
                Check(pins > 0 && GUI.Drawn.Count == pins + 1, "missing border or settlement pins.");
                var border = GUI.Drawn[0];
                var pin = GUI.Drawn[1];
                Check(pin != border && GUI.Drawn.LastIndexOf(border) == 0 && GUI.Drawn.TrueForAll(t => t == pin || t == border),
                    "settlements did not share a single pin texture.");
                return (border, pin);
            }

            var first = Paint();
            int allocations = Texture2D.Created;
            for (int i = 0; i < 120; i++) Check(Paint() == first, "replaced a live texture on repaint.");
            Check(Texture2D.Created == allocations, "repaint allocated extra textures.");

            UnityEngine.Object.Destroy(first.Pin);
            Check(first.Pin is not null && first.Pin == null, "unload did not leave a managed wrapper.");
            var next = Paint();
            Check(next.Border == first.Border && Texture2D.Created == allocations + 1, "pin recovery replaced the border.");
            UnityEngine.Object.Destroy(next.Border);
            var restored = Paint();
            Check(restored.Pin == next.Pin && Texture2D.Created == allocations + 2, "border recovery replaced the pin.");

            ToranDiscoveryAirship.Flying = false;
            ToranFlightMinimap.Update();
            Check(restored.Pin.Destroyed && restored.Border.Destroyed, "landing on the original chart leaked textures.");
            GUI.Drawn.Clear();
            ToranFlightMinimap.Draw(run);
            Check(GUI.Drawn.Count == 0, "the grounded party drew a flight overlay.");

            ToranDiscoveryAirship.Flying = true;
            var second = Paint();
            ToranFlightMinimap.BeforeMapDestroy(field);
            Check(second.Border.Destroyed && second.Pin.Destroyed, "field exit without a chart override leaked textures.");

            var source = Paint();
            game.party_data.area_no = 7;
            ToranFlightMinimap.ChartChanged(field, 7);
            ToranFlightMinimap.Update();
            var destination = Paint();
            var chart = field.smap.overrideSprite;
            Check(chart != null && source.Border.Destroyed && source.Pin.Destroyed, "region handoff kept the old overlay.");
            ToranDiscoveryAirship.Flying = false;
            ToranFlightMinimap.Update();
            Check(destination.Pin.Destroyed && destination.Border.Destroyed && field.smap.overrideSprite == chart,
                "landing did not release only the flight overlay.");
            ToranDiscoveryAirship.Flying = true;
            var last = Paint();
            ToranFlightMinimap.Clear();
            ToranFlightMinimap.Clear();
            Check(last.Pin.Destroyed && last.Border.Destroyed && field.smap.overrideSprite == null,
                "repeated cleanup failed to restore the native chart.");
            Console.WriteLine("Flight minimap texture reuse, stale Unity wrappers, reboarding, chart handoff and cleanup passed.");
        }
        finally
        {
            ToranFlightMinimap.Clear();
            GUI.Drawn.Clear();
            (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work.fmain_c,
                ToranDiscoveryAirship.Flying, GUI.color) = previous;
        }
    }
}
