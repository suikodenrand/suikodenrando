extern alias GSD1;

using System;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipSurface
{
    // One native field pixel spans four Scroll units in the HD prefab. Leave a
    // pixel between a grounded sprite and opaque terrain to avoid depth flicker.
    private const float ScrollUnitsPerPixel = 4f;

    internal static Vector3 InFrontOfGround(GSD1.Fmain_c field, Vector3 worldPoint, float scrollX, float scrollY,
        Vector3 lowerEdgeOffset = default)
    {
        if (GSD1.OldSrcBase.global_work?.is_hd_mode != true ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party ||
            field.f_work?.bg_manager?.mapInfoHD?.commonSetting?.mainScrollTarget is not { } terrain || !terrain)
            return worldPoint;

        // During the border blend the artwork moves inside Scroll. Sample the
        // point actually on screen, then apply the same depth translation.
        var blend = ToranFlightAlignment.CurrentOffset(field);
        float sampleX = Math.Clamp(scrollX - blend.x / ScrollUnitsPerPixel, 0, ToranFlightRoutes.MaxX * 16);
        float sampleY = Math.Clamp(scrollY + blend.y / ScrollUnitsPerPixel, 0, ToranFlightRoutes.MaxY * 16);
        if (!ToranAirshipHeights.TrySample(party.area_no, sampleX, sampleY, out float surfaceZ)) return worldPoint;

        float targetZ = surfaceZ + blend.z - ScrollUnitsPerPixel;
        float pointZ = terrain.InverseTransformPoint(worldPoint).z;
        // A billboard's lower edge can be under the tilted mesh even when its
        // center is visible. Keep the entire footprint clear along the center ray.
        float edgeZ = terrain.InverseTransformPoint(worldPoint + lowerEdgeOffset).z;
        targetZ -= Math.Max(0f, edgeZ - pointZ);
        if (pointZ <= targetZ || !CameraManager.IsInstantiated) return worldPoint;
        var camera = CameraManager.Instance?.ActiveCamera;
        if (!camera) return worldPoint;

        // Intersect the viewing ray with the terrain depth plane. Moving along
        // world Z would shift the ship on screen under the pitched HD camera.
        bool orthographic = camera!.orthographic;
        var sightline = orthographic ? -1f * camera.transform.forward : camera.transform.position - worldPoint;
        float towardCameraZ = terrain.InverseTransformPoint(worldPoint + sightline).z - pointZ;
        if (towardCameraZ >= -0.0001f) return worldPoint;
        float fraction = (targetZ - pointZ) / towardCameraZ;
        if (!orthographic && fraction >= 1f) return worldPoint;
        return worldPoint + fraction * sightline;
    }
}
