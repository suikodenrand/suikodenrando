using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranAirshipHeights
{
    // Both ends of the native 130 x 103 tile grid have a sample. Adjacent
    // samples are half a field tile apart in the native scroll coordinates.
    private const int Width = 259, Height = 205, SampleSpacing = 8;
    private static readonly Lazy<short[]>[] Charts = Enumerable.Range(0, 11)
        .Select(area => new Lazy<short[]>(() => ReadChart(area))).ToArray();

    private static short[] ReadChart(int area)
    {
        using var source = new MemoryStream(Convert.FromBase64String(PackedChart(area)));
        using var stream = new DeflateStream(source, CompressionMode.Decompress);
        var samples = new short[Width * Height];
        var remaining = MemoryMarshal.AsBytes(samples.AsSpan());
        while (!remaining.IsEmpty)
        {
            int count = stream.Read(remaining);
            if (count == 0) throw new InvalidDataException("Incomplete airship ground height table.");
            remaining = remaining.Slice(count);
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("Unexpected airship ground height table size.");
        if (!BitConverter.IsLittleEndian)
        {
            for (int i = 0; i < samples.Length; i++) samples[i] = BinaryPrimitives.ReverseEndianness(samples[i]);
        }
        return samples;
    }

    internal static bool TrySample(int area, float scrollX, float scrollY, out float depth)
    {
        depth = 0;
        if (area == 11) area = 0; // Late Gregminster uses the same terrain mesh.
        if ((uint)area >= Charts.Length || area == 8 || !float.IsFinite(scrollX) || !float.IsFinite(scrollY) ||
            scrollX < 0 || scrollX > (Width - 1) * SampleSpacing ||
            scrollY < 0 || scrollY > (Height - 1) * SampleSpacing) return false;

        var samples = Charts[area].Value;
        float x = scrollX / SampleSpacing, y = scrollY / SampleSpacing;
        int left = (int)x, top = (int)y;
        int right = Math.Min(left + 1, Width - 1), bottom = Math.Min(top + 1, Height - 1);
        float fx = x - left, fy = y - top;
        float sum = 0, weight = 0;

        // Renormalize over the available corners at a mesh boundary. An
        // exact missing sample remains missing even if its neighbors exist.
        void Add(int column, int row, float influence)
        {
            short value = samples[row * Width + column];
            if (value == short.MaxValue) return;
            sum += value * influence;
            weight += influence;
        }
        Add(left, top, (1 - fx) * (1 - fy));
        Add(right, top, fx * (1 - fy));
        Add(left, bottom, (1 - fx) * fy);
        Add(right, bottom, fx * fy);
        if (weight <= 0) return false;
        depth = .25f * sum / weight;
        return true;
    }
}
