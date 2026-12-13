extern alias GSD1;

using System;
using HarmonyLib;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightAlignment
{
    private sealed class Registration
    {
        internal readonly Transform Art;
        internal readonly IntPtr Field;
        internal readonly int Area;
        internal readonly Vector3 Native;
        internal Vector3 Initial, Displayed;
        internal int X, Y, Distance;
        internal double? Descent;

        internal Registration(GSD1.Fmain_c field, Transform art, int area, Vector3 offset)
        {
            Art = art;
            Field = field.Pointer;
            Area = area;
            Native = art.localPosition;
            Initial = Displayed = offset;
            var scroll = field.f_work.Fsrn.bg;
            X = scroll.scrollx;
            Y = scroll.scrolly;
            art.localPosition = Native + offset;
        }
    }

    private static Registration? _current;

    internal static Vector3 CurrentOffset(GSD1.Fmain_c field) =>
        _current is { } chart && chart.Field == field.Pointer && chart.Art ? chart.Displayed : Vector3.zero;

    // Leave the displayed source exactly where it was until the destination
    // has successfully drawn. No transform repair is needed on rollback.
    internal static Action CaptureRollback()
    {
        var previous = _current;
        return () => _current = previous;
    }

    // Translation of shared HD terrain vertices after the logical tile change.
    // Values are in the installed prefab's Scroll axes (64 units per field tile).
    // Sheets use different meshes and elevations, even at the same world tile.
    private static Vector3 Offset(int from, int to)
    {
        if (from > to) return -1f * Offset(to, from);
        return (from, to) switch
        {
            (0, 1) => new(16.8f, -13.9f, -10.9f),
            (0, 6) => new(136.3f, -66.8f, -4.2f),
            (0, 9) => new(74.8f, -59.1f, 38.1f),
            (1, 2) => new(-23.6f, 33.3f, 4.2f),
            (1, 3) => new(35.1f, 25.3f, 7.5f),
            (1, 9) => new(58f, -45.2f, 49f),
            (1, 10) => new(3f, -12.2f, 40.4f),
            (3, 4) => new(-53f, 8f, 36.5f),
            (3, 5) => new(-1.6f, -6.6f, 35.1f),
            (3, 7) => new(-5.1f, -15.6f, 37.9f),
            (3, 9) => new(-75f, -1.3f, 41.5f),
            (3, 10) => new(-32f, -37.5f, 32.9f),
            (4, 5) => new(97.5f, -83.9f, -1.4f),
            (4, 10) => new(-26.6f, -45.5f, -3.6f),
            (5, 7) => new(-3.4f, -8.9f, 2.8f),
            (5, 10) => new(8.7f, 123.6f, -2.2f),
            (6, 7) => new(8.5f, -6.7f, 38.7f),
            (6, 9) => new(-61.5f, 7.6f, 42.3f),
            (7, 9) => new(-70f, 14.3f, 3.6f),
            _ => Vector3.zero
        };
    }

    internal static void Enter(GSD1.Fmain_c field, int sourceArea, int targetArea)
    {
        var carry = _current?.Area == sourceArea ? CurrentOffset(field) : Vector3.zero;
        var art = field.f_work.bg_manager?.mapInfoHD?.commonSetting?.mainScrollTarget?.Find("Scaler");
        if (!art) throw new InvalidOperationException("The HD field is missing its terrain transform.");
        // The late-story Gregminster prefab reuses all three original terrain meshes.
        var residual = Offset(sourceArea == 11 ? 0 : sourceArea, targetArea == 11 ? 0 : targetArea);
        _current = new Registration(field, art!, targetArea, carry + residual);
    }

    internal static void Descend(GSD1.Fmain_c field, double now)
    {
        if (_current is not { } chart || chart.Field != field.Pointer) return;
        chart.Initial = chart.Displayed;
        chart.Descent = now;
    }

    internal static void CancelDescent(GSD1.Fmain_c field)
    {
        if (_current is not { Descent: not null } chart || chart.Field != field.Pointer) return;
        chart.Descent = null;
        chart.Initial = chart.Displayed;
        chart.Distance = 0;
        if (field.f_work?.Fsrn?.bg is { } scroll)
        {
            chart.X = scroll.scrollx;
            chart.Y = scroll.scrolly;
        }
    }

    internal static void Clear(GSD1.Fmain_c field)
    {
        if (_current is not { } chart || chart.Field != field.Pointer) return;
        _current = null;
        if (chart.Art) chart.Art.localPosition = chart.Native;
    }

    // Match shared terrain on the first draw. Ease back to the native grid in
    // proportion to actual sub-tile scrolling, never elapsed time in a hover.
    // A native pixel is four Scroll units. The smoothstep's maximum derivative
    // of 1.5 keeps each axis below 10% of the ship's scrolling speed.
    internal static void Update(GSD1.Fmain_c field)
    {
        if (_current is not { } chart || chart.Field != field.Pointer || !chart.Art) return;
        float t;
        if (chart.Descent is { } start)
        {
            // Touchdown must finish exactly over the native walking tile.
            t = (float)Math.Clamp((Time.realtimeSinceStartupAsDouble - start) / ToranAirshipPose.TravelSeconds, 0, 1);
        }
        else
        {
            var scroll = field.f_work.Fsrn.bg;
            int x = scroll.scrollx, y = scroll.scrolly;
            int delta = Math.Max(Math.Abs(x - chart.X), Math.Abs(y - chart.Y));
            if (delta == 0) return;
            chart.X = x;
            chart.Y = y;
            chart.Distance += delta;
            float extent = Math.Max(Math.Abs(chart.Initial.x), Math.Abs(chart.Initial.y));
            t = chart.Distance / Math.Max(12 * 16, 4f * extent);
        }
        if (t >= 1f) { Clear(field); return; }
        chart.Displayed = (1f - t * t * (3f - 2f * t)) * chart.Initial;
        chart.Art.localPosition = chart.Native + chart.Displayed;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.DispFieldBG))]
internal static class ToranDiscoveryFlightAlignmentPatch
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Fmain_c __instance) => ToranFlightAlignment.Update(__instance);
}
