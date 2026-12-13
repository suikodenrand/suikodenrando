using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranWorldRenderer
{
    private static ToranWorldComposite? _fineComposite;
    private static readonly Dictionary<ToranMapChunk, Texture2D> FineTextures = new();
    private static readonly HashSet<ToranMapChunk> RejectedChunks = new();
    private static readonly List<(ToranMapChunk Chunk, float Distance)> VisibleChunks = new();
    private static int _visibleFrame = -1;
    private static ToranMapChunk? _requestedChunk;
    private static ToranFineArt?[]? _fineArt;
    private static int _fineNext, _fineBytes;
    private static ToranMapRect _captureBounds;
    private static Task<byte[]>? _fineBuild;

    private static void ClearFine()
    {
        _retiredBuild ??= _fineBuild;
        _fineBuild = null;
        _requestedChunk = null;
        _fineArt = null;
        _fineComposite = null;
        _captureBounds = default;
        VisibleChunks.Clear();
        _visibleFrame = -1;
        RejectedChunks.Clear();
        foreach (var texture in FineTextures.Values)
            UnityEngine.Object.Destroy(texture);
        FineTextures.Clear();
    }

    private static void UpdateFine(ToranCampaign run)
    {
        if (_fineComposite is not { } composite) return;
        try
        {
            if (_requestedChunk is null)
            {
                if (Time.frameCount - _visibleFrame > 1) return;
                foreach (var item in VisibleChunks)
                {
                    if (FineTextures.ContainsKey(item.Chunk) || RejectedChunks.Contains(item.Chunk)) continue;
                    _requestedChunk = item.Chunk;
                    _fineArt = new ToranFineArt[11];
                    _fineNext = _fineBytes = 0;
                    break;
                }
            }
            if (_requestedChunk is not { } chunk) return;
            if (_fineBuild is { } task)
            {
                if (!task.IsCompleted) return;
                _fineBuild = null;
                var pixels = task.GetAwaiter().GetResult();
                if (!VisibleChunks.Exists(item => item.Chunk == chunk))
                {
                    _requestedChunk = null;
                    return;
                }
                if (FineTextures.Count == ToranMapChunk.Capacity)
                {
                    // Every requested chunk belongs to the eight nearest visible
                    // chunks, so a full cache always has an entry to retire.
                    ToranMapChunk victim = default;
                    foreach (var key in FineTextures.Keys)
                    {
                        if (VisibleChunks.Exists(item => item.Chunk == key)) continue;
                        victim = key;
                        break;
                    }
                    UnityEngine.Object.Destroy(FineTextures[victim]);
                    FineTextures.Remove(victim);
                }
                var bounds = chunk.Pixels;
                FineTextures.Add(chunk, Upload(pixels, bounds.Width, bounds.Height, TextureWrapMode.Clamp));
                if (FineTextures.Count == 1)
                    run.Runtime.Trace("TORAN DISCOVERY sharper Continuous flight detail active, 32 pixels per tile.");
                _requestedChunk = null;
                return;
            }
            if (ToranWorldArt.Busy) return;
            if (_captureBounds.Width > 0)
            {
                if (!ToranWorldArt.TryTake(out int area, out var pixels))
                {
                    RejectChunk(chunk);
                    return;
                }
                _fineArt![area] = new ToranFineArt(_captureBounds, pixels);
                _captureBounds = default;
            }
            while (_fineNext < Order.Length)
            {
                int area = Order[_fineNext++];
                var bounds = composite.FineRegion(area, chunk.Pixels);
                if (bounds.Empty) continue;
                _fineBytes += bounds.Width * bounds.Height * 4;
                if (_fineBytes > ToranMapChunk.CaptureBudget)
                {
                    RejectChunk(chunk);
                    return;
                }
                var chart = ToranFlightRoutes.Regions[0];
                foreach (var candidate in ToranFlightRoutes.Regions)
                    if (candidate.Area == area) { chart = candidate; break; }
                _captureBounds = bounds;
                var local = bounds with
                {
                    X = bounds.X - (chart.X + ToranFlightWorld.OffsetX) * ToranMapChunk.Scale,
                    Y = bounds.Y - (chart.Y + ToranFlightWorld.OffsetY) * ToranMapChunk.Scale
                };
                ToranWorldArt.RequestFine(area, local);
                return;
            }
            var art = _fineArt!;
            _fineArt = null;
            _fineBuild = Task.Run(() => composite.BuildFine(chunk.Pixels, art));
        }
        catch (Exception error)
        {
            ClearFine();
            ToranWorldArt.Clear();
            run.Runtime.Trace("TORAN DISCOVERY using the 16px continuous map: " + error.Message);
        }
    }

    private static void RejectChunk(ToranMapChunk chunk)
    {
        RejectedChunks.Add(chunk);
        _requestedChunk = null;
        _captureBounds = default;
        _fineArt = null;
    }

    private static void DrawFine(float left, float top, float tile, float width, float height)
    {
        _visibleFrame = Time.frameCount;
        VisibleChunks.Clear();
        float viewW = width / tile, viewH = height / tile;
        int worldLeft = (int)MathF.Floor(left / ToranFlightWorld.Width);
        int worldTop = (int)MathF.Floor(top / ToranFlightWorld.Height);
        for (int wy = worldTop; wy * ToranFlightWorld.Height < top + viewH; wy++)
        {
            for (int wx = worldLeft; wx * ToranFlightWorld.Width < left + viewW; wx++)
            {
                for (int y = 0; y < ToranMapChunk.Rows; y++)
                {
                    for (int x = 0; x < ToranMapChunk.Columns; x++)
                    {
                        var chunk = new ToranMapChunk(x, y);
                        var bounds = chunk.TilesRect;
                        float dx = bounds.X + wx * ToranFlightWorld.Width - left;
                        float dy = bounds.Y + wy * ToranFlightWorld.Height - top;
                        if (dx >= viewW || dx + bounds.Width <= 0 || dy >= viewH || dy + bounds.Height <= 0) continue;
                        var rect = new Rect(dx * tile, dy * tile, bounds.Width * tile, bounds.Height * tile);
                        float cx = dx + bounds.Width * .5f - viewW * .5f;
                        float cy = dy + bounds.Height * .5f - viewH * .5f;
                        AddVisible(chunk, cx * cx + cy * cy);
                        if (!FineTextures.TryGetValue(chunk, out var texture)) continue;
                        float border = tile / ToranMapChunk.Scale;
                        GUI.BeginClip(rect);
                        try { GUI.DrawTexture(new Rect(-border, -border, rect.width + 2 * border, rect.height + 2 * border), texture); }
                        finally { GUI.EndClip(); }
                    }
                }
            }
        }
    }

    private static void AddVisible(ToranMapChunk chunk, float distance)
    {
        int existing = VisibleChunks.FindIndex(item => item.Chunk == chunk);
        if (existing >= 0)
        {
            if (VisibleChunks[existing].Distance <= distance) return;
            VisibleChunks.RemoveAt(existing);
        }
        int index = VisibleChunks.FindIndex(item => item.Distance > distance);
        if (index < 0) index = VisibleChunks.Count;
        if (index == ToranMapChunk.Capacity) return;
        if (VisibleChunks.Count == ToranMapChunk.Capacity)
            VisibleChunks.RemoveAt(ToranMapChunk.Capacity - 1);
        VisibleChunks.Insert(index, (chunk, distance));
    }
}
