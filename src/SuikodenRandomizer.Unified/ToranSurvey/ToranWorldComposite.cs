using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

// Worker-thread only. Resolve the ten overlapping regional textures once,
// independent of the direction in which the pilot approaches a landmark.
internal sealed class ToranWorldComposite
{
    internal const int Scale = 16, ReliefScale = 6;
    private const int MapW = (ToranFlightRoutes.MaxX + 1) * Scale;
    private const int MapH = (ToranFlightRoutes.MaxY + 1) * Scale;
    private const int Width = ToranFlightWorld.Width * Scale, Height = ToranFlightWorld.Height * Scale;
    private const int ReliefW = ToranFlightWorld.Width * ReliefScale, ReliefH = ToranFlightWorld.Height * ReliefScale;
    private const int Grid = Scale / 2, Stride = MapW / Grid + 1;

    // Measured flat-ground depth per prefab, matching preview_wrapped_flight.py.
    // The texture includes the lake bed. Its surface is a separate native mesh.
    private static readonly float[] Plains = { 33.5f, 44.25f, 40.25f, 36.75f, .25f, 1.75f, 37.75f, -1, 0, -4.75f, 3.75f };

    private readonly record struct Sample(float Preference, float Land, float Clearing);

    private sealed class Sheet
    {
        internal readonly int X, Y, Area;
        internal readonly int Left, Right = MapW - 1, Top, Bottom = MapH - 1;
        internal readonly byte[] Art;
        internal readonly Sample[] GridPoints = new Sample[Stride * (MapH / Grid + 1)];

        internal Sheet(ToranFlightRoutes.Chart chart, byte[] art)
        {
            X = (chart.X + ToranFlightWorld.OffsetX) * Scale;
            Y = (chart.Y + ToranFlightWorld.OffsetY) * Scale;
            Art = art;
            // Some prefab UVs stop inside the movement bounds. Fade at the
            // actual rectangular texture limits rather than cutting it off.
            bool HasTerrain(int u, int v) => art[4 * (v * MapW + u) + 3] == 255;
            while (Left < Right && !HasTerrain(Left, MapH / 2)) Left++;
            while (Right > Left && !HasTerrain(Right, MapH / 2)) Right--;
            while (Top < Bottom && !HasTerrain(MapW / 2, Top)) Top++;
            while (Bottom > Top && !HasTerrain(MapW / 2, Bottom)) Bottom--;
            int area = Area = chart.Area;
            for (int j = 0; j <= MapH / Grid; j++)
            {
                int y = Math.Clamp(j - 1, 0, 2 * ToranFlightRoutes.MaxY);
                for (int i = 0; i <= MapW / Grid; i++)
                {
                    int x = Math.Clamp(i - 1, 0, 2 * ToranFlightRoutes.MaxX);
                    // Sample at half-tile intervals. Small differences in score
                    // feather together; an omitted village is a large penalty.
                    int tx = x / 2, ty = y / 2;
                    int score = ToranFlightScenery.ApproachScore(chart, tx, ty, 0, 0);
                    float bias = MathF.Pow(2, score / 3f) * (area is 9 or 10 ? .45f : 1f);
                    bool land = ToranAirshipHeights.TrySample(area, x * Grid, y * Grid, out float depth)
                        && depth < Plains[area] + 16;
                    // Share the landing resolver's preferred region. Where an
                    // open shore narrowly overlaps water, protect the centre
                    // of the clearing without extending it into the next tile.
                    bool owner = ToranFlightWorld.TryRegion(X / Scale + tx, Y / Scale + ty, out var region)
                        && region.Area == area;
                    bool clearing = owner && x % 2 == 0 && y % 2 == 0 && ToranLandingTerrain.IsOpenSurfaceAt(area, tx, ty);
                    if (owner) bias = Math.Max(600, bias);
                    GridPoints[j * Stride + i] = new Sample(bias, land || clearing ? 1 : 0, clearing ? 1 : 0);
                }
            }
        }
    }

    private struct Pixel
    {
        internal float R, G, B, Weight, Land, Coverage;
        internal bool Landmark;
    }

    private readonly List<Sheet> _sheets = new();
    private readonly byte[] _relief;

    internal ToranWorldComposite(byte[]?[] charts, byte[] relief)
    {
        if (relief.Length != ReliefW * ReliefH * 4)
            throw new ArgumentException("Unexpected world relief dimensions.", nameof(relief));
        _relief = relief;
        foreach (var chart in ToranFlightRoutes.Regions)
        {
            if (chart.Area >= charts.Length || charts[chart.Area] is not { } rgba) continue;
            if (rgba.Length != MapW * MapH * 4)
                throw new ArgumentException("Unexpected regional texture dimensions.", nameof(charts));
            _sheets.Add(new Sheet(chart, rgba));
        }

    }

    internal ToranMapRect FineRegion(int area, ToranMapRect bounds)
    {
        foreach (var sheet in _sheets)
            if (sheet.Area == area)
                return bounds.Intersect(new ToranMapRect(sheet.X * 2, sheet.Y * 2, MapW * 2, MapH * 2));
        return default;
    }

    internal byte[] Build() => Build(new ToranMapRect(0, 0, Width, Height), 1, null);

    internal byte[] BuildFine(ToranMapRect bounds, ToranFineArt?[] art) => Build(bounds, 2, art);

    private byte[] Build(ToranMapRect bounds, int ratio, ToranFineArt?[]? art)
    {
        var row = new Pixel[bounds.Width];
        var result = new byte[bounds.Width * bounds.Height * 4];
        for (int y = bounds.Y; y < bounds.Bottom; y++)
        {
            Array.Clear(row, 0, row.Length);
            foreach (var sheet in _sheets)
                if ((uint)(y - sheet.Y * ratio) < MapH * ratio)
                    Accumulate(sheet, y, bounds, ratio, row, art?[sheet.Area]);
            WriteRow(y, bounds, ratio, row, _relief, result);
        }
        return result;
    }

    private static float Ramp(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void Accumulate(Sheet sheet, int worldY, ToranMapRect bounds, int ratio, Pixel[] row, ToranFineArt? fine)
    {
        int y = worldY - sheet.Y * ratio;
        int start = Math.Max(0, bounds.X - sheet.X * ratio);
        int end = Math.Min(MapW * ratio, bounds.Right - sheet.X * ratio);
        int grid = Grid * ratio;
        var points = sheet.GridPoints;
        int top = y / grid * Stride;
        float fy = (y % grid + .5f) / grid;
        int py = Math.Min(y - sheet.Top * ratio, (sheet.Bottom + 1) * ratio - 1 - y);
        var pixels = sheet.Art;
        for (int col = start / grid * grid; col < end; col += grid)
        {
            int index = top + col / grid;
            var a = points[index];
            var b = points[index + 1];
            var c = points[index + Stride];
            var d = points[index + Stride + 1];
            float left = a.Preference + fy * (c.Preference - a.Preference);
            float right = b.Preference + fy * (d.Preference - b.Preference);
            float leftLand = a.Land + fy * (c.Land - a.Land);
            float rightLand = b.Land + fy * (d.Land - b.Land);
            float leftClear = a.Clearing + fy * (c.Clearing - a.Clearing);
            float rightClear = b.Clearing + fy * (d.Clearing - b.Clearing);

            for (int x = Math.Max(col, start); x < Math.Min(col + grid, end); x++)
            {
                int src = (y / ratio * MapW + x / ratio) * 4;
                byte alpha = pixels[src + 3];
                int worldX = sheet.X * ratio + x;
                ref var pixel = ref row[worldX - bounds.X];
                if (alpha == 0 || pixel.Landmark) continue;
                // Native symbols use the registered 16px atlas addresses.
                if (alpha == 254)
                {
                    pixel = new Pixel { Landmark = true, R = pixels[src], G = pixels[src + 1], B = pixels[src + 2] };
                    continue;
                }
                float fx = (x - col + .5f) / grid;
                float edge = (Math.Min(py, Math.Min(x - sheet.Left * ratio, (sheet.Right + 1) * ratio - 1 - x)) + .5f) / ratio;
                float coverage = Ramp(edge / (Scale * 5));
                if (edge >= Scale / 3f)
                    coverage = Math.Max(coverage, .63f * (leftClear + fx * (rightClear - leftClear)));
                float weight = (left + fx * (right - left)) * coverage;
                float land = leftLand + fx * (rightLand - leftLand);
                pixel.Coverage = Math.Max(pixel.Coverage, coverage);
                pixel.Weight += weight;
                pixel.Land += weight * land;
                float contribution = weight * land;
                var color = pixels;
                if (fine is not null)
                {
                    color = fine.Pixels;
                    src = ((worldY - fine.Bounds.Y) * fine.Bounds.Width + worldX - fine.Bounds.X) * 4;
                }
                pixel.R += contribution * color[src];
                pixel.G += contribution * color[src + 1];
                pixel.B += contribution * color[src + 2];
            }
        }
    }

    private static byte Blend(float background, float foreground, float opacity) =>
        (byte)Math.Clamp(background + (foreground - background) * opacity + .5f, 0, 255);

    private static void WriteRow(int y, ToranMapRect bounds, int ratio, Pixel[] row, byte[] relief, byte[] result)
    {
        // Both inputs use top-left coordinates. Unity texture uploads start
        // in the bottom left. The generated coast continues into the ocean.
        int dst = (bounds.Bottom - 1 - y) * bounds.Width * 4;
        int scale = Scale * ratio;
        int wrappedY = ToranFlightWorld.Wrap(y, Height * ratio);
        int baseRow = ((2 * wrappedY + 1) * ReliefScale / (2 * scale)) * ReliefW;
        for (int x = bounds.X; x < bounds.Right; x++, dst += 4)
        {
            ref var pixel = ref row[x - bounds.X];
            result[dst + 3] = 255;
            if (pixel.Landmark)
            {
                result[dst] = (byte)pixel.R;
                result[dst + 1] = (byte)pixel.G;
                result[dst + 2] = (byte)pixel.B;
                continue;
            }
            int wrappedX = (uint)x < Width * ratio ? x : ToranFlightWorld.Wrap(x, Width * ratio);
            int index = (baseRow + (2 * wrappedX + 1) * ReliefScale / (2 * scale)) * 4;
            int r = relief[index], g = relief[index + 1], b = relief[index + 2];
            float visibility = pixel.Coverage;
            if (visibility > 0)
            {
                float land = Ramp((pixel.Land / pixel.Weight - .38f) / .24f);
                // Water near shore can sample the original sand or grass
                // half a tile away. Limit it to the survey's ocean palette.
                if (land < 1)
                {
                    float shoal = Math.Max(Ramp((g - 61) / 87f), Math.Min(1, 3 * pixel.Land / pixel.Weight));
                    r = Blend(r, 19 + shoal * 30, visibility);
                    g = Blend(g, 61 + shoal * 87, visibility);
                    b = Blend(b, 86 + shoal * 71, visibility);
                }
                visibility *= land;
            }
            if (visibility == 0)
            {
                result[dst] = (byte)r;
                result[dst + 1] = (byte)g;
                result[dst + 2] = (byte)b;
                continue;
            }
            float inverse = 1 / pixel.Land;
            result[dst] = Blend(r, pixel.R * inverse, visibility);
            result[dst + 1] = Blend(g, pixel.G * inverse, visibility);
            result[dst + 2] = Blend(b, pixel.B * inverse, visibility);
        }
    }
}
