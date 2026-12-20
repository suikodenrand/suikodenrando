using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace StarsOfDestiny.Launcher.Core;

// Only parse layouts from the supported retail build. Each independently
// verified set covers all the bytes the corresponding reader will consume.
internal sealed class ShuffleBundleCatalog
{
    private const string CatalogHash = "58050334a4a236ae06e97a5d6b6f1c715ba5171bb03a4fe8c6890c55cca9d7ec";
    private readonly string _folder;
    private readonly byte[] _entries;
    private readonly int[] _first;
    private readonly string[] _paths;

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("The installed Suikoden II data does not match this launcher.");
    }

    private static byte[] Read(string path, int maximum)
    {
        using var file = File.OpenRead(path);
        Require(file.Length > 0 && file.Length <= maximum);
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static int Int(ReadOnlySpan<byte> raw, int offset) => BinaryPrimitives.ReadInt32LittleEndian(raw[offset..]);

    internal ShuffleBundleCatalog(string gameFolder)
    {
        string folder = Path.Combine(gameFolder, "Suikoden I and II HD Remaster_Data", "StreamingAssets", "aa");
        _folder = Path.Combine(folder, "StandaloneWindows64");
        byte[] catalog = Read(Path.Combine(folder, "catalog.json"), 14360654);
        Require(SHA256.HashData(catalog).AsSpan().SequenceEqual(Convert.FromHexString(CatalogHash)));
        using var document = JsonDocument.Parse(catalog);
        var root = document.RootElement;
        _entries = root.GetProperty("m_EntryDataString").GetBytesFromBase64();
        byte[] buckets = root.GetProperty("m_BucketDataString").GetBytesFromBase64();
        _paths = root.GetProperty("m_InternalIds").EnumerateArray().Select(s => s.GetString()!).ToArray();
        _first = new int[Int(buckets, 0)];
        int cursor = 4;
        // In this catalog each selected record's first dependency is its own
        // bundle. The other dependencies include shared scripts and art.
        for (int i = 0; i < _first.Length; i++)
        {
            int count = Int(buckets, cursor + 4);
            _first[i] = count == 0 ? -1 : Int(buckets, cursor + 8);
            cursor += 8 + count * 4;
        }
    }

    internal List<(int Entry, int Type, byte[] Bytes)> ReadBundles(
        Func<int, int, bool> select, int count, int maximum, string digest)
    {
        var files = new List<(int Entry, int Type, byte[] Bytes)>(count);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int i = 0; i < Int(_entries, 0); i++)
        {
            int pos = 4 + 28 * i;
            int type = Int(_entries, pos + 24);
            if (!select(i, type)) continue;
            int dependency = _first[Int(_entries, pos + 8)];
            string path = _paths[Int(_entries, 4 + 28 * dependency)];
            string name = Path.GetFileName(path.Replace('\\', '/'));
            Require(name.Length == 39 && name.EndsWith(".bundle", StringComparison.Ordinal) &&
                name.AsSpan(0, 32).IndexOfAnyExcept("0123456789abcdef") == -1);
            byte[] bytes = Read(Path.Combine(_folder, name), maximum);
            hash.AppendData(SHA256.HashData(bytes));
            files.Add((i, type, bytes));
        }
        Require(files.Count == count && hash.GetHashAndReset().AsSpan().SequenceEqual(Convert.FromHexString(digest)));
        return files;
    }
}
