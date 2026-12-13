extern alias GSD1;

using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranWorldHull
{
    private readonly record struct Frame(Texture2D Texture, Rect UV, float Aspect);
    private static readonly Frame[] Frames = new Frame[24];
    private static readonly Texture2D?[] StandIns = new Texture2D?[8];
    private static Texture2D? _shadow;
    private static IntPtr _owner;
    private static double _retry;

    // Borrow the live vehicle's atlas, including the game's direction mapping,
    // animation timing and mirrored patterns. Never release a game-owned texture.
    private static Frame Native(int heading, double now)
    {
        if (now < _retry) return default;
        try
        {
            var actor = GSD1.OldSrcBase.global_work?.fmain_c?.f_work?.anime;
            if (actor?.opd_data is not { } data || data.anime_kazu != 8 || data.pattern_kazu != Frames.Length)
                return default;
            if (_owner != data.Pointer)
            {
                _owner = data.Pointer;
                Array.Clear(Frames);
            }
            int direction = GSD1.Fmain_c.ani_dir[heading];
            var timers = data.anime_table[direction].timer_table;
            // Each of the eight ship animations uses a four-beat loop with
            // equal native frame durations (six or nine ticks per beat).
            int beat = (int)(now * 60 / Math.Max(1, (int)timers[0].timer)) & 3;
            int pattern = timers[beat].pattern_no;
            ref var frame = ref Frames[pattern];
            if (Alive(frame.Texture)) return frame;

            var part = data.pattern_table[pattern].obj_table[0];
            var sprite = data.GetSprite(part.sprite_name);
            if (!sprite || !sprite.texture) return default;
            // Unity can report tight packing for these rectangular sprites.
            // Use the quad UVs directly instead of asking for textureRect.
            var uv = sprite.uv;
            if (uv is not { Length: 4 }) return default;
            float left = 1, bottom = 1, right = 0, top = 0;
            for (int i = 0; i < 4; i++)
            {
                var p = uv[i];
                left = Math.Min(left, p.x);
                right = Math.Max(right, p.x);
                bottom = Math.Min(bottom, p.y);
                top = Math.Max(top, p.y);
            }
            if (right <= left || top <= bottom || part.size_y <= 0) return default;
            if ((part.flag & 2) != 0) (left, right) = (right, left);
            frame = new(sprite.texture, new Rect(left, bottom, right - left, top - bottom), (float)part.size_x / part.size_y);
            return frame;
        }
        catch (Exception)
        {
            // A loader may be replacing the actor or the backing atlas.
            _retry = now + 1;
            return default;
        }
    }

    private static bool Alive(Texture2D? texture) => texture is { WasCollected: false } && texture;

    // The generated DrawTextureWithTexCoords stub uses a boxed IL2CPP draw
    // argument as an inline struct. Use the native two-argument DrawTexture
    // instead. The viewport clips the translated world, with another copy
    // across each visible seam. UVs start at the bottom, GUI at the top.
    internal static void DrawRegion(Rect rect, Texture texture, Rect uv)
    {
        if (uv.width <= 0 || uv.height <= 0 || rect.width <= 0 || rect.height <= 0) return;
        float w = rect.width / uv.width, h = rect.height / uv.height;
        float left = uv.x - MathF.Floor(uv.x);
        float top = 1 - (uv.y + uv.height);
        top -= MathF.Floor(top);
        for (int row = 0; row < top + uv.height; row++)
            for (int col = 0; col < left + uv.width; col++)
                GUI.DrawTexture(new Rect(rect.x + (col - left) * w, rect.y + (row - top) * h, w, h), texture);
    }

    private static void DrawSprite(Rect rect, Frame frame)
    {
        var uv = frame.UV;
        float w = rect.width / Math.Abs(uv.width), h = rect.height / uv.height;
        float left = Math.Min(uv.x, uv.x + uv.width);
        var saved = GUI.matrix;
        GUI.BeginClip(rect);
        try
        {
            if (uv.width < 0)
                GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), new Vector2(rect.width / 2, rect.height / 2));
            GUI.DrawTexture(new Rect(-left * w, (uv.y + uv.height - 1) * h, w, h), frame.Texture);
        }
        finally
        {
            if (uv.width < 0) GUI.matrix = saved;
            GUI.EndClip();
        }
    }

    internal static void Draw(float cx, float cy, float tile, int heading, float lift)
    {
        if (Event.current.type != EventType.Repaint || tile <= 0) return;
        if ((uint)heading >= 8) heading = 2;
        lift = Math.Clamp(lift, 0f, 1f);
        double now = Time.realtimeSinceStartupAsDouble;
        var frame = Native(heading, now);
        if (!Alive(frame.Texture))
        {
            if (!Alive(StandIns[heading])) StandIns[heading] = CreateMarker(heading);
            frame = new(StandIns[heading]!, new Rect(0, 0, 1, 1), 1);
        }
        if (!Alive(_shadow)) _shadow = CreateShadow();
        float height = 1.5f * tile, width = frame.Aspect * height;
        float shade = width * (.91f - .15f * lift);
        float flight = tile * lift * (ToranAirshipPose.CruiseHeight / 16f + .045f * (float)Math.Sin(now * 3.8));
        var color = GUI.color;
        try
        {
            GUI.color = new Color(1, 1, 1, color.a);
            GUI.DrawTexture(new Rect(cx - shade / 2, cy - .22f * tile, shade, .44f * tile), _shadow);
            DrawSprite(new Rect(cx - width / 2, cy - height / 2 - flight, width, height), frame);
        }
        finally { GUI.color = color; }
    }

    private static Texture2D CreateShadow()
    {
        const int side = 32;
        var pixels = new Color32[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float u = (2 * x + 1f) / side - 1, v = (2 * y + 1f) / side - 1;
                float alpha = Math.Clamp((1 - u * u - v * v) * 2, 0, 1);
                pixels[y * side + x] = new Color32(12, 20, 33, (byte)(148 * alpha));
            }
        return MakeTexture(side, pixels, FilterMode.Bilinear);
    }

    // A heading marker keeps the ship visible while the native sprite loads.
    private static Texture2D CreateMarker(int heading)
    {
        const int side = 25;
        var pixels = new Color32[side * side];
        var (dx, dy) = ToranFlightRoutes.Delta(heading);
        float scale = dx * dy == 0 ? 1 : .707107f;
        for (int y = -12; y <= 12; y++)
            for (int x = -12; x <= 12; x++)
            {
                float forward = (x * dx - y * dy) * scale;
                float across = Math.Abs(x * dy + y * dx) * scale;
                if (forward + 1.85f * across > 11 || forward < -4 - .54f * across) continue;
                bool edge = forward + 1.85f * across > 8 || forward < -2 - .54f * across;
                pixels[(y + 12) * side + x + 12] = edge ? new Color32(9, 27, 52, 255)
                    : across < 1.5f ? new Color32(255, 253, 204, 255) : new Color32(255, 195, 48, 255);
            }
        return MakeTexture(side, pixels, FilterMode.Point);
    }

    private static Texture2D MakeTexture(int side, Color32[] pixels, FilterMode filter)
    {
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.DontUnloadUnusedAsset,
            filterMode = filter,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    internal static void Clear()
    {
        if (Alive(_shadow)) Object.Destroy(_shadow);
        _shadow = null;
        foreach (var marker in StandIns)
            if (Alive(marker)) Object.Destroy(marker);
        Array.Clear(StandIns);
        Array.Clear(Frames);
        _owner = IntPtr.Zero;
        _retry = 0;
    }
}
