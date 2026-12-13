using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal readonly record struct ToranMapRect(int X, int Y, int Width, int Height)
{
    internal int Right => X + Width;
    internal int Bottom => Y + Height;
    internal bool Empty => Width <= 0 || Height <= 0;

    internal ToranMapRect Intersect(ToranMapRect other)
    {
        int left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        return new ToranMapRect(left, top, Math.Min(Right, other.Right) - left, Math.Min(Bottom, other.Bottom) - top);
    }
}

internal readonly record struct ToranMapChunk(int X, int Y)
{
    internal const int Scale = 32, Tiles = 32, Capacity = 8;
    internal const int TextureLimit = Tiles * Scale + 2;
    internal const int CaptureBudget = 16 * 1024 * 1024;
    internal const int Columns = (ToranFlightWorld.Width + Tiles - 1) / Tiles;
    internal const int Rows = (ToranFlightWorld.Height + Tiles - 1) / Tiles;

    internal ToranMapRect TilesRect => new(X * Tiles, Y * Tiles,
        Math.Min(Tiles, ToranFlightWorld.Width - X * Tiles), Math.Min(Tiles, ToranFlightWorld.Height - Y * Tiles));

    // The extra pixel on each side gives bilinear filtering the neighboring
    // texel at chunk boundaries, including across the world seams.
    internal ToranMapRect Pixels
    {
        get
        {
            var tiles = TilesRect;
            return new(tiles.X * Scale - 1, tiles.Y * Scale - 1, tiles.Width * Scale + 2, tiles.Height * Scale + 2);
        }
    }
}

internal sealed record ToranFineArt(ToranMapRect Bounds, byte[] Pixels);
