extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranWorldRenderer
{
    private const int Width = ToranFlightWorld.Width, Height = ToranFlightWorld.Height;
    private const int SurveyScale = 6, HDScale = 16;
    private static readonly int[] Order = { 0, 1, 9, 6, 3, 2, 4, 5, 7, 10 };
    private static ToranCampaign? _owner;
    private static Texture2D? _survey, _hd;
    private static byte[]? _relief;
    private static byte[]?[] _inputs = new byte[11][];
    private static int _next, _loaded;
    private static Task<(ToranWorldComposite Composite, byte[] Pixels)>? _build;
    private static Task? _retiredBuild;
    private static bool _failed;
    private static double _ready;
    private static GUIStyle? _style;
    private static readonly (int X, int Y, string Name)[] Places = GetPlaces();

    private static (int, int, string)[] GetPlaces()
    {
        var list = new List<(int, int, string)>();
        foreach (var (site, name) in ToranAirshipBerths.Landmarks)
            if (ToranFlightWorld.TryWorld(site.Area, site.X, site.Y, out int x, out int y))
                list.Add((x, y, name));
        // Additional native village entrances, in Lake Toran coordinates.
        foreach (var (x, y, name) in new[] {
            (167, -57, "Magician's Island"), (-136, 77, "Seek Valley"), (30, 56, "Pirates' Fortress"),
            (94, 72, "Toran Lake Castle"), (102, 17, "Shasarazade"), (37, 95, "Teien") })
            list.Add((x + ToranFlightWorld.OffsetX, y + ToranFlightWorld.OffsetY, name));
        return list.ToArray();
    }

    // The embedded survey contains a 256-entry RGB palette and north-first
    // indices. Unity reads pixels from the south edge. No game textures ship.
    private static byte[] ReadSurvey()
    {
        using var stream = typeof(ToranWorldRenderer).Assembly.GetManifestResourceStream("StarsOfDestiny.ToranFlightRelief")
            ?? throw new InvalidDataException("Missing flight survey.");
        using var decoder = new DeflateStream(stream, CompressionMode.Decompress);
        using var reader = new BinaryReader(decoder);
        const int size = Width * Height * SurveyScale * SurveyScale;
        var palette = reader.ReadBytes(768);
        var indices = reader.ReadBytes(size);
        if (palette.Length != 768 || indices.Length != size || decoder.ReadByte() != -1)
            throw new InvalidDataException("Invalid flight survey.");
        var data = new byte[size * 4];
        for (int i = 0; i < size; i++)
        {
            int source = indices[i] * 3;
            data[i * 4] = palette[source];
            data[i * 4 + 1] = palette[source + 1];
            data[i * 4 + 2] = palette[source + 2];
            data[i * 4 + 3] = 255;
        }
        return data;
    }

    internal static void EnsureSurvey()
    {
        if (_survey) return;
        var pixels = _relief ??= ReadSurvey();
        int stride = Width * SurveyScale * 4;
        var flipped = new byte[pixels.Length];
        for (int p = 0; p < pixels.Length; p += stride)
            Buffer.BlockCopy(pixels, p, flipped, pixels.Length - p - stride, stride);
        _survey = Upload(flipped, SurveyScale);
    }

    private static unsafe Texture2D Upload(byte[] pixels, int scale)
    {
        return Upload(pixels, Width * scale, Height * scale, TextureWrapMode.Repeat);
    }

    private static unsafe Texture2D Upload(byte[] pixels, int w, int h, TextureWrapMode wrap)
    {
        if (pixels.Length != w * h * 4 || SystemInfo.maxTextureSize < Math.Max(w, h))
            throw new InvalidOperationException("World texture size is unsupported.");
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        try
        {
            // The cache owns these textures across field unloads.
            texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = wrap;
            fixed (byte* p = pixels) texture.LoadRawTextureData((IntPtr)p, pixels.Length);
            texture.Apply(false, true);
            return texture;
        }
        catch
        {
            Object.Destroy(texture);
            throw;
        }
    }

    // Addressables and GPU work stay on the Unity thread. The CPU composite
    // only sees owned byte arrays. Publish one completed surface, never a
    // moving patchwork of partially loaded texture sheets.
    internal static void Update()
    {
        var run = ToranCampaign.Current;
        // Do not request the ten HD prefabs for regional travel. After landing
        // from a restored continuous flight, release the composite as at title.
        if (run is not null && !ToranFlightWorld.UseContinuousMap(ToranOpenWorldConfiguration.FlightMap, run.FlightPosition))
            run = null;
        if (run is null && _owner is null) return;
        try
        {
            if (!ReferenceEquals(_owner, run))
            {
                _owner = run;
                _failed = false;
                _next = _loaded = 0;
                _inputs = new byte[11][];
                _retiredBuild ??= _build;
                _build = null;
                ClearFine();
                _relief = null;
                if (_hd) Object.Destroy(_hd);
                if (_survey) Object.Destroy(_survey);
                _hd = _survey = null;
                ToranWorldHull.Clear();
                ToranWorldArt.Clear();
            }
            if (run is null || run.AwaitingStart || GSD1.OldSrcBase.global_work?.is_hd_mode != true) return;
            if (_retiredBuild is { } retired)
            {
                if (!retired.IsCompleted) return;
                _ = retired.Exception;
                _retiredBuild = null;
            }
            ToranWorldArt.Update();
            if (_failed) return;
            if (_hd)
            {
                UpdateFine(run);
                return;
            }
            if (_build is not null)
            {
                if (!_build.IsCompleted) return;
                var finished = _build;
                _build = null;
                var (composite, compositePixels) = finished.GetAwaiter().GetResult();
                _hd = Upload(compositePixels, HDScale);
                // All Continuous profiles now stream the existing 32 px tiles.
                // Keep the base surface behind chunks as they load or if a capture fails.
                if (SystemInfo.maxTextureSize >= ToranMapChunk.TextureLimit)
                    _fineComposite = composite;
                _ready = Time.realtimeSinceStartupAsDouble;
                _relief = null;
                run.Runtime.Trace($"TORAN DISCOVERY continuous HD world ready, {_loaded} native charts.");
                return;
            }
            if (ToranWorldArt.Busy) return;
            if (ToranWorldArt.TryTake(out int area, out var pixels))
            {
                _inputs[area] = pixels;
                _loaded++;
            }
            if (GSD1.OldSrcBase.game_work?.party_data is null) return;
            EnsureSurvey();
            if (_next < Order.Length)
            {
                ToranWorldArt.Request(Order[_next++]);
                return;
            }
            if (_loaded == 0) throw new InvalidOperationException("No regional texture could be read.");
            var inputs = _inputs;
            var relief = _relief ??= ReadSurvey();
            _inputs = new byte[11][];
            _build = Task.Run(() =>
            {
                var composite = new ToranWorldComposite(inputs, relief);
                return (composite, composite.Build());
            });
        }
        catch (Exception error)
        {
            if (_failed) return;
            _failed = true;
            _inputs = new byte[11][];
            run?.Runtime.Trace("TORAN DISCOVERY using the continuous survey map: " + error.Message);
        }
    }

    internal static void Draw(ToranWorldMotion flight, double now, float lift, bool minimap)
    {
        EnsureSurvey();
        int w = Screen.width, h = Screen.height;
        var (x, y) = flight.Position(now);
        // The native shadow is the ground reference. Both projections share
        // the same tile center during the takeoff and touchdown crossfade.
        float tile = h / (17f + lift * 7f);
        float cx = w * .5f, cy = h * .5f + lift * tile;
        float alpha = Math.Clamp(lift * 1.6f, 0, 1);
        var uv = new Rect((x + .5f - cx / tile) / Width,
            1f - (y + .5f + (h - cy) / tile) / Height, w / (tile * Width), h / (tile * Height));
        var rect = new Rect(0, 0, w, h);
        var saved = (GUI.color, GUI.matrix);
        try
        {
            GUI.matrix = Matrix4x4.identity;
            float detail = _hd ? (float)Math.Clamp((now - _ready) / .9, 0, 1) : 0;
            if (detail < 1)
            {
                GUI.color = new Color(1, 1, 1, alpha);
                ToranWorldHull.DrawRegion(rect, _survey!, uv);
            }
            if (detail > 0)
            {
                GUI.color = new Color(1, 1, 1, alpha * detail);
                ToranWorldHull.DrawRegion(rect, _hd!, uv);
                if (_fineComposite is not null && detail == 1 && alpha == 1)
                    DrawFine(x + .5f - cx / tile, y + .5f - cy / tile, tile, w, h);
            }
            GUI.color = new Color(1, 1, 1, alpha);
            DrawPlaces(x, y, cx, cy, tile, alpha, detail, minimap);
            GUI.color = new Color(1, 1, 1, alpha);
            ToranWorldHull.Draw(cx, cy, tile, flight.Heading, lift);
        }
        finally { (GUI.color, GUI.matrix) = saved; }
    }

    private static void DrawPlaces(float x, float y, float cx, float cy, float tile, float alpha, float detail, bool minimap)
    {
        float size = Math.Clamp(Screen.height * .245f, 140, 380);
        float right = Screen.width - size - 16, bottom = Screen.height - size * Height / Width - 16;
        if (minimap)
        {
            GUI.color = new Color(.015f, .045f, .10f, alpha);
            GUI.DrawTexture(new Rect(right - 3, bottom - 3, size + 6, size * Height / Width + 6), Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(new Rect(right, bottom, size, size * Height / Width), _survey!);
        }
        _style ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, richText = false };
        _style.fontSize = Math.Clamp(Screen.height / 60, 13, 30);
        _style.normal.textColor = Color.white;
        float dot = Math.Max(2, size / 90);
        float nearest = 81f;
        string? label = null;
        float labelX = 0, labelY = 0;
        foreach (var site in Places)
        {
            if (minimap)
            {
                GUI.color = new Color(.23f, 1, .93f, alpha);
                GUI.DrawTexture(new Rect(right + site.X * size / Width - dot / 2, bottom + site.Y * size / Width - dot / 2, dot, dot), Texture2D.whiteTexture);
            }
            float dx = site.X - x, dy = site.Y - y;
            dx -= Width * MathF.Round(dx / Width);
            dy -= Height * MathF.Round(dy / Height);
            float d = dx * dx + dy * dy;
            if (detail < 1 && d < 380)
            {
                GUI.color = new Color(1, .87f, .41f, alpha * (1 - detail));
                GUI.DrawTexture(new Rect(cx + dx * tile - dot, cy + dy * tile - dot, dot * 2, dot * 2), Texture2D.whiteTexture);
            }
            if (d >= nearest) continue;
            nearest = d;
            (label, labelX, labelY) = (site.Name, cx + dx * tile, cy + dy * tile);
        }
        if (minimap)
        {
            float px = right + (x + .5f) * size / Width, py = bottom + (y + .5f) * size / Width;
            GUI.color = new Color(.03f, .07f, .12f, alpha);
            GUI.DrawTexture(new Rect(px - dot * 2, py - dot * 2, dot * 4, dot * 4), Texture2D.whiteTexture);
            GUI.color = new Color(1, .82f, .14f, alpha);
            GUI.DrawTexture(new Rect(px - dot, py - dot, dot * 2, dot * 2), Texture2D.whiteTexture);
        }
        if (label is null) return;
        float width = _style.fontSize * (.65f * label.Length + 1.4f), height = _style.fontSize * 1.65f;
        var rect = new Rect(labelX - width / 2, labelY + tile, width, height);
        GUI.color = new Color(.02f, .06f, .13f, alpha * .82f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = new Color(1, 1, 1, alpha);
        GUI.Label(rect, label, _style);
    }
}
