extern alias GSD1;

using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightMinimap
{
    private static AsyncOperationHandle<Sprite>? _chart;
    private static Image? _map;
    private static Sprite? _originalOverride;
    private static GSD1.Fmain_c? _field;
    private static bool _applied;
    private static bool _mapEnabled, _playerEnabled, _pinsOnly;
    private static readonly List<(Image Dot, bool Enabled)> OriginalDots = new();
    private static Texture2D? _pin;
    private static ToranFlightBorders? _borders;
    private static Texture2D? _borderInk;
    private static GUIStyle? _boarding;

    internal static void ChartChanged(GSD1.Fmain_c field, int area)
    {
        try
        {
            Clear();
            var map = field.smap;
            var data = field.f_work?.fdata?.smap;
            if (map == null || map.sprite == null || field.player_marker == null || field.marker_list is null || data is null) return;
            string name = data.sprite_name;
            if (string.IsNullOrEmpty(name) || map.sprite.name == name) return;
            // Each chart in the installed player has a 128 x 96 minimap sprite.
            // Keep the game's original sprite lease intact until native field exit.
            _field = field;
            _map = map;
            _originalOverride = map.m_OverrideSprite;
            _mapEnabled = map.enabled;
            _playerEnabled = field.player_marker.enabled;
            var markers = field.marker_list;
            for (int i = 0; i < markers.Count; i++)
            {
                var dot = markers[i];
                if (dot == null) continue;
                OriginalDots.Add((dot, dot.enabled));
                dot.enabled = false;
            }
            markers.Clear();
            SetVisible(false);
            _chart = Addressables.LoadAssetAsync<Sprite>((Il2CppSystem.String)("gsd1-classic-field-" + name));
        }
        catch (Exception error)
        {
            ToranCampaign.Current?.Runtime.Trace($"TORAN DISCOVERY minimap for field {area}: {error.Message}");
            if (_field is not null) ApplyMap(false);
        }
    }

    private static void SetVisible(bool visible)
    {
        if (_map != null) _map.enabled = visible;
        if (_field?.player_marker is { } player && player != null) player.enabled = visible;
        if (_field?.marker_list is not { } markers) return;
        for (int i = 0; i < markers.Count; i++)
            if (markers[i] is { } marker && marker != null) marker.enabled = visible;
    }

    private static void ApplyMap(bool terrainReady)
    {
        _applied = true;
        _pinsOnly = !terrainReady;
        if (_field is not { } field || _map == null) return;
        try
        {
            if (field.player_marker != null && field.marker_list is not null && field.f_work?.fdata?.smap?.smap_zahyou is { } locations)
                field.SetLandmarkMarker(locations);
        }
        catch (Exception error) { ToranCampaign.Current?.Runtime.Trace("TORAN DISCOVERY minimap town markers: " + error.Message); }
        SetVisible(_mapEnabled);
        _map.enabled = terrainReady && _mapEnabled;
        if (field.player_marker != null) field.player_marker.enabled = _playerEnabled;
    }

    internal static void Update()
    {
        // The flight overlay also runs on the starting chart, where we never
        // lease a replacement map. Landing keeps the chart but drops its ink.
        if (_borders is not null && (ToranCampaign.Current is not { } run || !ToranDiscoveryAirship.IsFlying(run)))
            ReleaseOverlay();
        if (_field is null) return;
        // The party keeps using the same destination chart on foot after touchdown.
        // DestroySmap releases our override before the native field UI is destroyed.
        if (_map == null || ToranCampaign.Current is null || GSD1.OldSrcBase.global_work?.fmain_c?.Pointer != _field.Pointer)
        {
            Clear();
            return;
        }
        if (_applied || _chart is not { } chart) return;
        bool valid = chart.IsValid();
        if (valid && !chart.IsDone) return;
        bool ready = valid && chart.Status == AsyncOperationStatus.Succeeded && chart.Result != null;
        if (ready) _map.overrideSprite = chart.Result;
        ApplyMap(ready);
    }

    private static void ReleaseOverlay()
    {
        if (_pin != null) UnityEngine.Object.Destroy(_pin);
        if (_borderInk != null) UnityEngine.Object.Destroy(_borderInk);
        _pin = null;
        _borderInk = null;
        _borders = null;
    }

    internal static void Clear()
    {
        ReleaseOverlay();
        if (_map != null)
        {
            _map.overrideSprite = _originalOverride;
            _map.enabled = _mapEnabled;
            if (_field?.player_marker is { } player && player != null) player.enabled = _playerEnabled;
            if (_field?.marker_list is { } markers)
            {
                for (int i = 0; i < markers.Count; i++)
                    if (markers[i] is { } temporary && temporary != null) UnityEngine.Object.Destroy(temporary.gameObject);
                markers.Clear();
                foreach (var (dot, enabled) in OriginalDots)
                {
                    if (dot == null) continue;
                    dot.enabled = enabled;
                    markers.Add(dot);
                }
            }
        }
        OriginalDots.Clear();
        _originalOverride = null;
        _map = null;
        _field = null;
        _applied = false;
        _pinsOnly = false;
        var old = _chart;
        _chart = null;
        if (old is not null && old.IsValid()) Addressables.Release<Sprite>(old);
    }

    internal static void Draw(ToranCampaign run)
    {
        if (!ToranDiscoveryAirship.IsFlying(run))
        {
            if (GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 1 } party &&
                GSD1.OldSrcBase.global_work?.fmain_c is { } road && ToranAirshipInput.InField(road) &&
                run.ParkedAirship is { } parked &&
                ToranAirshipGround.TryRoadBoarding(run, road, parked, party.area_no, out _, out _))
                DrawBoardingHint();
            return;
        }
        if (GSD1.OldSrcBase.global_work?.fmain_c is not { } field
            || field.field_exit_flg != 0 || field.field_win is not null || field.f_work is not { isLoaded: true }) return;
        int area = GSD1.OldSrcBase.game_work.party_data.area_no, x = field.map_offsetX, y = field.map_offsetY;
        if (_borders?.Area != area)
        {
            _borders = new ToranFlightBorders(area);
            if (_borderInk != null) UnityEngine.Object.Destroy(_borderInk);
            _borderInk = null;
        }
        if (field.smap is not { } map || map == null || !map.gameObject.activeInHierarchy
            || (!map.enabled && !(_pinsOnly && _map == map && _mapEnabled))
            || field.player_marker is not { } player || player == null || !player.isActiveAndEnabled
            || player.rectTransform.parent is not { } parent || map.canvas is not { } canvas) return;
        // Unity can unload these generated textures while IL2CPP still has
        // a managed wrapper. Unity's equality operator checks both lifetimes.
        if (_pin == null) _pin = MakePin();
        if (_borderInk == null) _borderInk = MakeBorderInk(_borders);
        if (_pin == null || _borderInk == null) return;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var origin = player.rectTransform.localPosition;
        Vector2 ToScreen(int tileX, int tileY)
        {
            // Native _fdraw maps field tiles to integer minimap pixels. Using
            // its player dot as the origin includes the stock HUD pivot and scale.
            int dx = ((tileX + 10) * 128 / 160) - ((x + 10) * 128 / 160);
            int dy = ((tileY + 8) * 96 / 120) - ((y + 8) * 96 / 120);
            var point = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(origin + new Vector3(dx * 4, -dy * 4, 0)));
            return new Vector2(point.x, Screen.height - point.y);
        }
        float size = Math.Clamp(Screen.height / 165f, 4f, 12f);
        var before = GUI.color;
        try
        {
            var topLeft = ToScreen(0, 0);
            var bottomRight = ToScreen(ToranFlightRoutes.MaxX, ToranFlightRoutes.MaxY);
            var tileW = (bottomRight.x - topLeft.x) / ToranFlightRoutes.MaxX;
            var tileH = (bottomRight.y - topLeft.y) / ToranFlightRoutes.MaxY;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(topLeft.x - tileW / 2, topLeft.y - tileH / 2,
                bottomRight.x - topLeft.x + tileW, bottomRight.y - topLeft.y + tileH), _borderInk);
            // Settlement pins are navigation landmarks. The mark at the aircraft's
            // shadow indicates whether the surface under it can take a landing.
            GUI.color = new Color(.50f, .90f, .85f);
            foreach (var site in ToranAirshipBerths.Projected(area))
            {
                var point = ToScreen(site.X, site.Y);
                GUI.DrawTexture(new Rect(point.x - size / 2, point.y - size / 2, size, size), _pin);
            }
        }
        finally { GUI.color = before; }
    }

    // The ship itself is hidden on this chart. The cue follows the actual
    // boarding input range and does not open a window or claim an action.
    private static void DrawBoardingHint()
    {
        _boarding ??= new GUIStyle { alignment = TextAnchor.MiddleCenter };
        _boarding.fontSize = Math.Clamp(Screen.height / 48, 15, 28);
        _boarding.normal.textColor = Color.white;
        string text = $"Board airship   {ToranAirshipInput.Label}";
        float width = Math.Min(Screen.width - 24, _boarding.CalcSize(GUIContent.Temp(text)).x + 32);
        float height = _boarding.fontSize + 18;
        var rect = new Rect((Screen.width - width) * .5f, Screen.height - height - 32, width, height);
        var before = GUI.color;
        try
        {
            GUI.color = new Color(.04f, .09f, .12f, .9f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(rect, text, _boarding);
        }
        finally { GUI.color = before; }
    }

    private static Texture2D MakeBorderInk(ToranFlightBorders borders)
    {
        const int width = ToranFlightRoutes.MaxX + 1, height = ToranFlightRoutes.MaxY + 1;
        var pixels = new Il2CppStructArray<Color32>(width * height);
        // Dashed pale blue is a region crossing. Solid amber is the outside of
        // the navigable atlas. Store north at the top of Unity's bottom-up pixels.
        foreach (var span in borders.Sides)
        {
            var ink = span.Destination < 0 ? new Color32(252, 157, 84, 240) : new Color32(176, 226, 255, 245);
            for (int i = span.Start; i <= span.End; i++)
            {
                if (span.Destination >= 0 && (i - span.Start) % 6 >= 4) continue;
                var (x, y) = ToranFlightBorders.EdgeTile(span.Direction, i);
                pixels[(height - 1 - y) * width + x] = ink;
            }
        }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Toran flight borders",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    internal static void BeforeMapDestroy(GSD1.Fmain_c field)
    {
        if (_field is null || _field.Pointer == field.Pointer) Clear();
    }

    private static Texture2D MakePin()
    {
        var pin = new Texture2D(7, 7, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
            {
                int d = Math.Abs(x - 3) + Math.Abs(y - 3);
                pin.SetPixel(x, y, d == 2 ? Color.white : d == 3 ? new Color(.10f, .17f, .21f) : Color.clear);
            }
        pin.Apply(false, true);
        return pin;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.DestroySmap))]
internal static class ToranDiscoveryMinimapExitPatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Fmain_c __instance) => ToranFlightMinimap.BeforeMapDestroy(__instance);
}
