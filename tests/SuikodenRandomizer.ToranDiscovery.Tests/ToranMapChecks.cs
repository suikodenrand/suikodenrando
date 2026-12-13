using System;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranMapChecks
{
    internal static void Run()
    {
        int covered = 0;
        for (int y = 0; y < ToranMapChunk.Rows; y++)
        {
            for (int x = 0; x < ToranMapChunk.Columns; x++)
            {
                var chunk = new ToranMapChunk(x, y);
                var tiles = chunk.TilesRect;
                var pixels = chunk.Pixels;
                covered += tiles.Width * tiles.Height;
                Check(pixels.Width == tiles.Width * 32 + 2 && pixels.Height == tiles.Height * 32 + 2 &&
                    pixels.X == tiles.X * 32 - 1 && pixels.Y == tiles.Y * 32 - 1, "Incorrect chunk registration");
                Check(pixels.Width <= ToranMapChunk.TextureLimit && pixels.Height <= ToranMapChunk.TextureLimit,
                    "Chunk exceeded the texture dimension cap");
                if (x > 0)
                    Check((chunk with { X = x - 1 }).Pixels.Right == pixels.X + 2, "Horizontal gutters do not overlap");
                if (y > 0)
                    Check((chunk with { Y = y - 1 }).Pixels.Bottom == pixels.Y + 2, "Vertical gutters do not overlap");
            }
        }
        Check(covered == ToranFlightWorld.Width * ToranFlightWorld.Height, "Incomplete chunk coverage");
        Check(ToranMapChunk.Capacity * ToranMapChunk.TextureLimit * ToranMapChunk.TextureLimit * 4 < 33 * 1024 * 1024,
            "Chunk cache exceeded 33 MiB in RGBA32");

        int width = ToranFlightWorld.Width * 6, height = ToranFlightWorld.Height * 6;
        var relief = new byte[width * height * 4];
        relief[0] = 91;
        relief[^4] = 173;
        var composite = new ToranWorldComposite(Array.Empty<byte[]>(), relief);
        var corner = composite.BuildFine(new ToranMapRect(-1, -1, 2, 2), new ToranFineArt?[11]);
        Check(corner[0] == 0 && corner[4] == 91 && corner[8] == 173 && corner[12] == 0,
            "The corner gutters did not wrap in north-first coordinates or upload south-first");
        Console.WriteLine("Flight map chunk coverage, memory bounds and wrapped corner gutters passed.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
