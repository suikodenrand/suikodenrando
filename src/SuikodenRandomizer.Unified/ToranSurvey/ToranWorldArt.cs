using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.AvatarPlugin;

// Sample one installed prefab at a time. Never instantiate its map manager,
// activate scripts, mutate materials, or release a texture owned by the game.
internal static partial class ToranWorldArt
{
    private const int Width = 130 * 16, Height = 103 * 16;
    private readonly record struct UV(float U, float V, float Du, float Dv);

    // Least-squares UV registration of the actual HD terrain vertices in
    // Scroll coordinates. U,V describe the centre of native field tile 0,0.
    private static readonly UV[] Projection =
    {
        new(.1491337f, .8692486f, .0055251f, .0076545f),
        new(.1625053f, .7667793f, .0052071f, .0052071f),
        new(.0886696f, .9290231f, .0059024f, .0083300f),
        new(.1336544f, .8739188f, .0056427f, .0078336f),
        new(.1673128f, .8553622f, .0063930f, .0076677f),
        new(.1232420f, 1.0810117f, .0082022f, .0131307f),
        new(-.0043114f, .9255057f, .0064730f, .0087062f),
        new(.1699750f, .8602345f, .0063010f, .0077105f),
        default,
        new(.1225737f, .8749740f, .0057429f, .0078243f),
        new(.1408415f, .8543479f, .0059133f, .0076858f)
    };

    // Relative to Rot/Scroll/Scaler. B reverses the mesh name and C
    // attaches the renderer to the model itself. Index 8 has no field.
    private static readonly string[] TerrainPaths =
    {
        "mdl_a_data/a_data", "mdl_b_data/data_b", "mdl_c_data", "mdl_d_data/d_data",
        "mdl_e_data/e_data", "mdl_f_data/f_data", "mdl_g_data/g_data", "mdl_h_data/h_data",
        "", "mdl_j_data/j_data", "mdl_k_data/k_data"
    };

    private sealed record Symbol(int Area, string Name, int Slot, byte[] Addresses);
    private static readonly Lazy<List<Symbol>> Symbols = new(ReadSymbols);

    private static List<Symbol> ReadSymbols()
    {
        using var input = new MemoryStream(Convert.FromBase64String(SymbolAddresses));
        using var stream = new DeflateStream(input, CompressionMode.Decompress);
        using var reader = new BinaryReader(stream);
        List<Symbol> result = new();
        int area;
        while ((area = stream.ReadByte()) >= 0)
        {
            int slot = reader.ReadByte();
            string name = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
            result.Add(new Symbol(area, name, slot, reader.ReadBytes(reader.ReadInt32())));
        }
        return result;
    }

    private sealed class Capture
    {
        internal readonly int Area;
        internal readonly AsyncOperationHandle<GameObject> Handle;

        internal readonly ToranMapRect? Fine;

        internal Capture(int area, ToranMapRect? fine = null)
        {
            Area = area;
            Fine = fine;
            string key = $"gsd1-hd-map-{(char)('a' + area)}_data";
            Handle = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)key);
        }
    }

    private sealed class Atlas
    {
        internal readonly byte[] Pixels;
        internal readonly List<Symbol> Layers = new();

        internal Atlas(Texture texture) => Pixels = Read(texture, null);
    }

    // The remaster's generated AsyncGPUReadback.ValidateFormat calls a
    // non-existent String.Format overload. Read the projected rectangle
    // through native Texture2D methods instead. Never read the full 8K atlas.
    private static byte[] Read(Texture source, UV? projection, bool probe = false, ToranMapRect? fine = null)
    {
        int w = fine?.Width ?? (probe ? 64 : projection.HasValue ? Width : 256);
        int h = fine?.Height ?? (probe ? 2 : projection.HasValue ? Height : 256);
        int count = 4 * w * h;
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D? copy = null;
        try
        {
            // Output row zero is at the bottom of a Unity texture. Copy
            // the north edge there, with sample centres 1/32 tile in.
            if (projection is { } p)
            {
                float scale = fine.HasValue ? ToranMapChunk.Scale : probe ? 1 : ToranWorldComposite.Scale;
                float x = (fine?.X ?? 0) / scale - .5f, y = (fine?.Y ?? 0) / scale - .5f;
                float tilesWide = fine.HasValue ? w / scale : 130;
                float tilesHigh = fine.HasValue ? h / scale : 103;
                Graphics.Blit(source, target, new Vector2(tilesWide * p.Du, -tilesHigh * p.Dv),
                    new Vector2(p.U + x * p.Du, p.V - y * p.Dv));
            }
            else Graphics.Blit(source, target);
            RenderTexture.active = target;
            copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            if (copy.GetRawImageDataSize() != (ulong)count)
                throw new InvalidDataException("unexpected RGBA image size");
            var pixels = new byte[count];
            var raw = copy.GetWritableImageData(0);
            if (raw == IntPtr.Zero) throw new InvalidDataException("missing RGBA image data");
            Marshal.Copy(raw, pixels, 0, count);
            return pixels;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            if (copy) UnityEngine.Object.Destroy(copy);
        }
    }

    private static Capture? _active;
    private static bool _calibrated, _flipTerrain, _flipSymbols;
    private static int _attempted, _readyArea;
    private static byte[]? _ready;
    internal static bool Busy => _active is not null;

    internal static void Request(int area)
    {
        if (Busy || _ready is not null || (uint)area >= Projection.Length || area == 8 || (_attempted & (1 << area)) != 0) return;
        _attempted |= 1 << area;
        try { _active = new Capture(area); }
        catch (Exception ex) { Trace(area, ex.Message); }
    }

    internal static void RequestFine(int area, ToranMapRect local)
    {
        if (Busy || _ready is not null) throw new InvalidOperationException("A chart capture is already queued.");
        _active = new Capture(area, local);
    }

    private static void Calibrate()
    {
        var probe = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            // Read a known two-row pattern through both GPU paths. A negative
            // V scale should put blue first, a straight copy should put red
            // first. This also checks the driver's readback row convention.
            probe.filterMode = FilterMode.Point;
            for (int x = 0; x < 2; x++)
            {
                probe.SetPixel(x, 0, Color.red);
                probe.SetPixel(x, 1, Color.blue);
            }
            probe.Apply(false, true);
            var invert = new UV(.5f / 130, 1 - .5f / 103, 1f / 130, 1f / 103);
            _flipTerrain = FirstRowRed(Read(probe, invert, true));
            _flipSymbols = !FirstRowRed(Read(probe, null, true));
            _calibrated = true;
        }
        finally { UnityEngine.Object.Destroy(probe); }
    }

    private static byte[] CaptureMap(Capture capture)
    {
        var root = capture.Handle.Result;
        var scaler = root.transform.Find("Rot/Scroll/Scaler");
        string path = TerrainPaths[capture.Area];
        var texture = scaler?.Find(path)?.GetComponent<MeshRenderer>()?.sharedMaterial?.mainTexture;
        if (!texture) throw new InvalidDataException($"missing HD terrain texture at {path}");
        if (!_calibrated)
        {
            Calibrate();
            Trace(capture.Area, $"GPU orientation verified, reverse terrain={_flipTerrain}, symbols={_flipSymbols}");
        }
        if (capture.Fine is { } fine)
        {
            var detail = Read(texture!, Projection[capture.Area], fine: fine);
            if (_flipTerrain) FlipRows(detail, fine.Width, fine.Height);
            return detail;
        }
        var rgba = Read(texture!, Projection[capture.Area]);
        var symbols = scaler!.Find("symbol");
        var atlases = new Dictionary<IntPtr, Atlas>();
        if (symbols) ReadSymbols(capture.Area, symbols!, atlases);
        Apply(capture.Area, atlases.Values, rgba);
        return rgba;
    }

    private static void ReadSymbols(int area, Transform symbols, Dictionary<IntPtr, Atlas> atlases)
    {
        foreach (var symbol in Symbols.Value)
        {
            if (symbol.Area != area) continue;
            try
            {
                var materials = symbols.Find(symbol.Name)?.GetComponent<MeshRenderer>()?.sharedMaterials;
                if (materials is null || symbol.Slot >= materials.Length) continue;
                var atlas = materials[symbol.Slot]?.mainTexture;
                if (!atlas) continue;
                if (!atlases.TryGetValue(atlas!.Pointer, out var sample))
                {
                    sample = new Atlas(atlas);
                    atlases.Add(atlas.Pointer, sample);
                }
                sample.Layers.Add(symbol);
            }
            catch (Exception ex) { Trace(area, symbol.Name + " " + ex.Message); }
        }
    }

    private static bool FirstRowRed(byte[] bytes)
    {
        if (bytes.Length == 64 * 2 * 4)
        {
            int first = bytes[0] - bytes[2];
            int last = bytes[^4] - bytes[^2];
            if (first > 128 && last < -128) return true;
            if (first < -128 && last > 128) return false;
        }
        throw new InvalidDataException("could not verify GPU row order");
    }

    private static void FlipRows(byte[] pixels, int width, int height)
    {
        int stride = width * 4;
        var row = new byte[stride];
        for (int y = 0; y < height / 2; y++)
        {
            int first = y * stride, last = (height - 1 - y) * stride;
            Buffer.BlockCopy(pixels, first, row, 0, stride);
            Buffer.BlockCopy(pixels, last, pixels, first, stride);
            Buffer.BlockCopy(row, 0, pixels, last, stride);
        }
    }

    private static void Apply(int area, Dictionary<IntPtr, Atlas>.ValueCollection samples, byte[] rgba)
    {
        if (_flipTerrain) FlipRows(rgba, Width, Height);
        // The F and G terrain does not cover the whole native rectangle.
        // Mask out-of-range UVs instead of repeating the opposite edge.
        var uv = Projection[area];
        if (uv.U - .5f * uv.Du < 0 || uv.U + 129.5f * uv.Du > 1 ||
            uv.V + .5f * uv.Dv > 1 || uv.V - 102.5f * uv.Dv < 0)
        {
            int left = Math.Clamp((int)Math.Ceiling((.5f - uv.U / uv.Du) * 16 - .5f), 0, Width);
            int right = Math.Clamp((int)Math.Ceiling((.5f + (1 - uv.U) / uv.Du) * 16 - .5f), 0, Width);
            for (int y = 0; y < Height; y++)
            {
                int start = y * Width * 4;
                float v = uv.V - ((y + .5f) / 16 - .5f) * uv.Dv;
                if (v < 0 || v > 1) Array.Clear(rgba, start, Width * 4);
                else
                {
                    Array.Clear(rgba, start, 4 * left);
                    Array.Clear(rgba, start + 4 * right, 4 * (Width - right));
                }
            }
        }
        foreach (var sample in samples)
        {
            var texture = sample.Pixels;
            foreach (var layer in sample.Layers)
            {
                var table = layer.Addresses;
                int offset = 0;
                for (int i = 0; i < table.Length; i += 6)
                {
                    offset += BitConverter.ToInt32(table, i) * 4;
                    // V occupies the high byte of a 256 by 256 atlas index.
                    int source = (BitConverter.ToUInt16(table, i + 4) ^ (_flipSymbols ? 0xff00 : 0)) * 4;
                    if (texture[source + 3] < 96) continue;
                    rgba[offset] = texture[source];
                    rgba[offset + 1] = texture[source + 1];
                    rgba[offset + 2] = texture[source + 2];
                    rgba[offset + 3] = 254;
                }
            }
        }
    }

    internal static void Update()
    {
        if (_active is not { } capture) return;
        try
        {
            if (!capture.Handle.IsValid()) throw new InvalidDataException("invalid map lease");
            if (!capture.Handle.IsDone) return;
            if (capture.Handle.Status != AsyncOperationStatus.Succeeded || !capture.Handle.Result)
                throw new InvalidDataException("map prefab unavailable");
            _ready = CaptureMap(capture);
            _readyArea = capture.Area;
        }
        catch (Exception ex) { Trace(capture.Area, ex.ToString()); }
        Retire(capture);
    }

    private static void Retire(Capture capture)
    {
        _active = null;
        try
        {
            if (capture.Handle.IsValid()) Addressables.Release<GameObject>(capture.Handle);
        }
        catch (Exception ex) { Trace(capture.Area, ex.Message); }
    }

    internal static bool TryTake(out int area, out byte[] rgba)
    {
        area = _readyArea;
        rgba = _ready ?? Array.Empty<byte>();
        _ready = null;
        return rgba.Length != 0;
    }

    internal static void Clear()
    {
        _ready = null;
        _attempted = 0;
        if (_active is not { } capture) return;
        Retire(capture);
    }

    private static void Trace(int area, string message) =>
        ToranCampaign.Current?.Runtime.Trace($"TORAN DISCOVERY world art for field {area}: {message.TrimEnd('.')}.");
}
