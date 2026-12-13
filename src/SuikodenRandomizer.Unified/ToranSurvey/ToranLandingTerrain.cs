using System;
using System.IO;
using System.IO.Compression;

namespace SuikodenRandomizer.AvatarPlugin;

// An SRN tile number is meaningful only within its own regional tileset. The
// coordinate masks also account for the visible HD geometry and town entrances.
internal static partial class ToranLandingTerrain
{
    private const int Width = 130;
    private const int Height = 103;
    private const int TilesPerChart = 320;
    private const int ChartCount = 12;
    private const int CellBytes = (Width * Height + 7) / 8;
    private const int TileBytes = TilesPerChart / 8;
    // Each chart stores its 320 surface-ID bits, native walking threshold,
    // visible-surface cells and walkable-ground cells. Bit planes are row-major
    // with the first tile in the least significant bit of each byte.
    private const int ChartBytes = TileBytes + sizeof(ushort) + 2 * CellBytes;
    private static readonly byte[] Maps = ReadMaps();

    private static byte[] ReadMaps()
    {
        using var source = new MemoryStream(Convert.FromBase64String(PackedMaps));
        using var decoder = new DeflateStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream(ChartCount * ChartBytes);
        decoder.CopyTo(result);
        if (result.Length != ChartCount * ChartBytes)
            throw new InvalidDataException("Unexpected airship terrain table size.");
        return result.ToArray();
    }

    private static bool HasBit(int offset, int bit) =>
        (Maps[offset + (bit >> 3)] & (1 << (bit & 7))) != 0;

    // The source chart can depict open land that a different chart owns for
    // walking. Check its visible surface before projecting to the owner.
    internal static bool IsOpenSurface(int area, int tileId) =>
        (uint)area < ChartCount && (uint)tileId < TilesPerChart && HasBit(area * ChartBytes, tileId);

    internal static bool IsOpenGround(int area, int tileId)
    {
        if (!IsOpenSurface(area, tileId)) return false;
        int offset = area * ChartBytes + TileBytes;
        return tileId >= (Maps[offset] | Maps[offset + 1] << 8) ||
            (area is 0 or 11 && tileId is 76 or 161);
    }

    internal static bool IsOpenSurfaceAt(int area, int x, int y) => At(area, x, y, 0);
    internal static bool IsOpenAt(int area, int x, int y) => At(area, x, y, CellBytes);

    private static bool At(int area, int x, int y, int plane) =>
        (uint)area < ChartCount && (uint)x < Width && (uint)y < Height &&
        HasBit(area * ChartBytes + TileBytes + sizeof(ushort) + plane, y * Width + x);
}
