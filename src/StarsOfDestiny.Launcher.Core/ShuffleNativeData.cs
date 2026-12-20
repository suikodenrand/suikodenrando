using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace StarsOfDestiny.Launcher.Core;

// Read the three original Windows S2 assets locally. The layout offsets apply only
// to these hashes. Fail before decoding on a different game build or a partial copy.
internal sealed class ShuffleNativeData
{
    private readonly List<int[]> _rows = new();
    private readonly List<(int Area, int Map)> _places = new();
    private readonly List<int[]> _nameIds = new();
    private readonly Dictionary<uint, string> _text = new();
    private readonly Dictionary<(int Kind, int No), (int Name, int Value)> _items = new();
    private readonly int[] _levels = new int[85];
    private readonly int?[] _weapons = new int?[85];
    private readonly (byte[] Items, byte[] Uses, int Fixed)[] _pockets = new (byte[], byte[], int)[85];
    private readonly byte[] _charges = new byte[92];

    public IReadOnlyList<int[]> Rows => _rows;
    public IReadOnlyList<(int Area, int Map)> Places => _places;
    public string? Text(int id) => _text.GetValueOrDefault(unchecked((uint)id));
    public int Level(int donor) => (uint)donor < _levels.Length ? _levels[donor] : 0;
    public int? WeaponLevel(int donor) => (uint)donor < _weapons.Length ? _weapons[donor] : null;
    public byte SupplyUses(byte id) => _charges[id];
    public (byte[] Items, byte[] Uses, int Fixed) StartingPockets(int donor)
    {
        var original = _pockets[donor];
        return ((byte[])original.Items.Clone(), (byte[])original.Uses.Clone(), original.Fixed);
    }
    public string? NameAt(int row, int index) =>
        (uint)row < _nameIds.Count && (uint)index < _nameIds[row].Length ? Text(_nameIds[row][index]) : null;
    public string? ItemName(int kind, int no) => _items.TryGetValue((kind, no), out var item) ? Text(item.Name) : null;
    // The raw OVIT value, before any vendor-specific conversion or override.
    public int? ItemValue(int kind, int no) => _items.TryGetValue((kind, no), out var item) ? item.Value : null;

    public static ShuffleNativeData Load(string gameFolder)
    {
        string folder = Path.Combine(gameFolder, "Suikoden I and II HD Remaster_Data", "StreamingAssets", "aa", "StandaloneWindows64");
        var game = Asset(folder, "767d62e1d6c5928ae3e13393a2b63b91", 23384,
            "cfefe39679d4125608b046272f420d75432725e6a73df2fda874252bcd8826b0", 174532, 19888, 154384,
            "8ee93e82e4df0617bf491466263270998889ad37eae50cc60ce73be2f7137266");
        var english = Asset(folder, "0573e2f60d0cda7892d60f38dfd7282c", 680918,
            "560b8b2c883e3dae824ef9d23891e4ad7527ed55681f051cbbf35b2dd378d0ab", 1859312, 2800, 1856512,
            "1fad9bb2378890420c018a9ebc1a1f9efbd201d935e8a51aa8f0f35b1deb156c");
        var redirects = Asset(folder, "a1b7de0c86cf91433cb1d7c6f2d3f785", 435096,
            "48cacee1e01180e5232b5253bfd8a02e9a8f2392deb064012f3f5718fe39aef5", 2459612, 2800, 2456812,
            "bb201ee4d0d449da29f381b6e5edaba6dc5b8e481aed15b9f7c52469ba22f22a");
        return new ShuffleNativeData(game.Span, english, redirects);
    }

    private ShuffleNativeData(ReadOnlySpan<byte> game, ReadOnlyMemory<byte> english, ReadOnlyMemory<byte> redirects)
    {
        using (var texts = ReadTextAsset(english))
            foreach (var t in texts.RootElement.GetProperty("textList").EnumerateArray())
                if (t.GetProperty("text").GetString() is { } name && !string.IsNullOrWhiteSpace(name))
                    _text.Add(t.GetProperty("id").GetUInt32(), name);
        using (var ids = ReadTextAsset(redirects))
            foreach (var t in ids.RootElement.GetProperty("tableList").EnumerateArray())
                if (_text.TryGetValue(t.GetProperty("dstId").GetUInt32(), out var name))
                    _text.Add(t.GetProperty("srcId").GetUInt32(), name);

        // IMPORT_GAME_DATA.all_data_table. Native IDs index all three arrays directly.
        Require(Int(game, 40) == 128 && Int(game, 1068) == _levels.Length && Int(game, 4944) == _levels.Length);
        for (int i = 0; i < _levels.Length; i++)
        {
            int variation = 4948 + 92 * i;
            _levels[i] = game[variation];
            int weapon = game[variation + 36];
            if ((game[49 + 8 * i] & 15) != 6 && weapon is >= 1 and <= 16) _weapons[i] = weapon;
            Require(Int(game, variation + 60) == 3);
            int fixedCount = game[1072 + 44 * i + 24] >> 6; // C_KOTEI_DAT.soubi_henkou
            _pockets[i] = ([game[variation + 64], game[variation + 72], game[variation + 80]],
                [game[variation + 68], game[variation + 76], game[variation + 84]], fixedCount);
        }

        // ovit_data stores whole categories in a different order from HAVE2_DATA.
        // The first int of each record is the name ID and the last aligned ushort is botch.
        ReadCategory(game, 19032, 92, 48, 0x00); // dogu
        for (int i = 0; i < _charges.Length; i++) _charges[i] = game[19036 + 48 * i + 24];
        ReadCategory(game, 23452, 105, 60, 0x10); // bogu
        ReadCategory(game, 29756, 52, 16, 0x40); // trade
        ReadCategory(game, 30592, 79, 16, 0x50); // extra
        ReadCategory(game, 31860, 13, 12, 0x30); // food
        ReadCategory(game, 32020, 112, 32, 0x20); // emblem
        ReadCategory(game, 35608, 241, 48, 0x60); // dish

        // g_takara_item_tbl. Match the runtime's area/map traversal, including
        // partial layouts, repeated slots and the terminator. A chest may embed a
        // variant of a catalog entry, so resolve its actual payload's name ID.
        ReadOnlySpan<int> payload = [8, 56, 116, 148, 160, 176, 192];
        Require(Int(game, 75804) == 12);
        int pos = 75808;
        for (int area = 0; area < 12; area++)
        {
            Require(Int(game, pos) == 36);
            pos += 4;
            for (int map = 0; map < 36; map++)
            {
                int count = Int(game, pos);
                pos += 4;
                if (count == 0) continue;
                Require(count > 0 && count <= (game.Length - pos) / 240);
                var row = new int[count];
                var names = new int[count];
                for (int i = 0; i < count; i++, pos += 240)
                {
                    int kind = game[pos], id = game[pos + 4];
                    row[i] = kind << 8 | id;
                    if (i == count - 1) Require(row[i] == 0xffff);
                    else
                    {
                        Require((kind >> 4) < payload.Length && id != 255);
                        names[i] = Int(game, pos + payload[kind >> 4]);
                        Require(Text(names[i]) is not null);
                    }
                }
                _places.Add((area, map));
                _rows.Add(row);
                _nameIds.Add(names);
            }
        }
        Require(pos == game.Length && _rows.Count == 68);
    }

    private void ReadCategory(ReadOnlySpan<byte> game, int offset, int count, int stride, int kind)
    {
        Require(Int(game, offset) == count);
        for (int i = 0, pos = offset + 4; i < count; i++, pos += stride)
            _items.Add((kind, i), (Int(game, pos), BinaryPrimitives.ReadUInt16LittleEndian(game[(pos + stride - 4)..])));
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    private static JsonDocument ReadTextAsset(ReadOnlyMemory<byte> asset)
    {
        // Unity TextAsset is an aligned UTF-8 name followed by a length-prefixed script.
        int pos = (Int(asset.Span, 0) + 7) & ~3;
        return JsonDocument.Parse(asset.Slice(pos + 4, Int(asset.Span, pos)));
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Suikoden II game data is incomplete or differs from the supported Windows build.");
    }

    private static ReadOnlyMemory<byte> Asset(string folder, string bundle, int size, string hash,
        int serializedSize, int start, int length, string objectHash)
    {
        using var file = File.OpenRead(Path.Combine(folder, bundle + ".bundle"));
        Require(file.Length == size);
        var bytes = new byte[size];
        file.ReadExactly(bytes);
        Require(SHA256.HashData(bytes).AsSpan().SequenceEqual(Convert.FromHexString(hash)));

        var serialized = Serialized(bytes, serializedSize);
        var asset = serialized.AsMemory(start, length);
        Require(SHA256.HashData(asset.Span).AsSpan().SequenceEqual(Convert.FromHexString(objectHash)));
        return asset;
    }

    // Call only after validating the entire input against the supported Windows hashes.
    internal static byte[] Serialized(byte[] bytes, int serializedSize = 0)
    {
        int size = bytes.Length;
        // These UnityFS v8 files use aligned LZ4HC metadata and independent
        // LZ4HC blocks. Only town bundles have a trailing resource file.
        Require(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(40)) == 0x243);
        int packed = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(32));
        int unpacked = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(36));
        Require(unpacked is >= 20 and <= 4096 && packed > 0 && packed <= size - 48);
        var header = new byte[unpacked];
        Decode(bytes.AsSpan(48, packed), header);
        int blocks = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16));
        Require(blocks > 0 && blocks <= (header.Length - 20) / 10);
        if (serializedSize == 0)
        {
            Require(blocks == 1);
            serializedSize = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20));
            Require(serializedSize is >= 1024 and <= 16384);
        }
        var directory = header.AsSpan(20 + blocks * 10);
        int entries = BinaryPrimitives.ReadInt32BigEndian(directory);
        Require(entries is 1 or 2 && BinaryPrimitives.ReadInt64BigEndian(directory[4..]) == 0 &&
            BinaryPrimitives.ReadInt64BigEndian(directory[12..]) == serializedSize);
        int pos = (48 + packed + 15) & ~15;
        var serialized = new byte[serializedSize];
        int written = 0;
        for (int i = 0; i < blocks; i++)
        {
            var block = header.AsSpan(20 + i * 10, 10);
            unpacked = BinaryPrimitives.ReadInt32BigEndian(block);
            packed = BinaryPrimitives.ReadInt32BigEndian(block[4..]);
            Require(BinaryPrimitives.ReadUInt16BigEndian(block[8..]) == 3 && packed > 0 && packed <= size - pos &&
                unpacked is > 0 and <= 131072);
            int copy = Math.Min(unpacked, serialized.Length - written);
            if (copy == unpacked)
                Decode(bytes.AsSpan(pos, packed), serialized.AsSpan(written, unpacked));
            else
            {
                Require(entries == 2);
                if (copy > 0)
                {
                    // Decode the shared boundary block once. Later blocks are
                    // exclusively resources and stay compressed.
                    var tail = new byte[unpacked];
                    Decode(bytes.AsSpan(pos, packed), tail);
                    tail.AsSpan(0, copy).CopyTo(serialized.AsSpan(written));
                }
            }
            pos += packed;
            written += copy;
        }
        Require(pos == size && written == serialized.Length);
        return serialized;
    }

    private static int RunLength(ReadOnlySpan<byte> data, ref int pos, int value)
    {
        if (value < 15) return value;
        byte extension;
        do
        {
            Require(pos < data.Length);
            extension = data[pos++];
            value += extension;
        } while (extension == 255);
        return value;
    }

    private static void Decode(ReadOnlySpan<byte> data, Span<byte> output)
    {
        int input = 0, written = 0;
        while (input < data.Length)
        {
            int token = data[input++];
            int literals = RunLength(data, ref input, token >> 4);
            Require(literals <= data.Length - input && literals <= output.Length - written);
            data.Slice(input, literals).CopyTo(output[written..]);
            written += literals;
            input += literals;
            if (input == data.Length) break;
            Require(data.Length - input >= 2);
            int distance = BinaryPrimitives.ReadUInt16LittleEndian(data[input..]);
            input += 2;
            int match = RunLength(data, ref input, token & 15) + 4;
            Require(distance > 0 && distance <= written && match <= output.Length - written);
            // Forward copying permits overlapping matches in a single LZ4 block.
            for (int i = 0; i < match; i++) output[written + i] = output[written - distance + i];
            written += match;
        }
        Require(written == output.Length);
    }
}
