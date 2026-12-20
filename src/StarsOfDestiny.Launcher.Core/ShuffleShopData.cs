using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StarsOfDestiny.Launcher.Core;

// The positions describe the MACHIDAT object and etc_shop_dougu array in
// each stocked map on the supported build. No stock or map data is embedded.
internal sealed class ShuffleShopData
{
    private const string BundleHash = "63ed584c18a1fe27b5ca9b52706908037268793bdd88133794f5956b51dfd00f";
    // Only aligned ECShopOverlayGo sites are included. Duplicate event
    // references are intentional. Some lists have no verified shop opener.
    private readonly record struct Layout(int FileSize, int Start, int Size, int ShopOffset, params int[] Openers);
    private static readonly Dictionary<int, Layout> Locations = new()
    {
        [9605] = new(994004, 27616, 963888, 963512, 11843),
        [10282] = new(2080688, 30424, 2048968, 2048656, 17500, 17544, 17588, 17628, 17716, 17760, 17804, 17844),
        [10400] = new(1008384, 31096, 977288, 976744, 11575, 11627, 11679, 11731, 12019, 12071),
        [10531] = new(716692, 27208, 687512, 686808, 6940, 6976, 7016, 7056),
        [10540] = new(948916, 29064, 919424, 918620),
        [11245] = new(1348416, 28872, 1319544, 1319044),
        [11565] = new(1465932, 27560, 1435460, 1435052, 11459, 11515, 11567, 11619),
        [12278] = new(2392704, 30640, 2362064, 2361448, 3728, 3776, 3820),
        [12572] = new(1236700, 32352, 1204348, 1204216),
        [13521] = new(1030700, 31264, 999436, 999056, 13660, 13700),
        [13820] = new(3345444, 27744, 3314556, 3314184, 2847),
        [13877] = new(1778948, 28104, 1748312, 1747928, 11711, 11759, 11807, 11855, 11903, 11951),
        [13883] = new(1739664, 26336, 1712000, 1711652, 1056, 2004),
        [15413] = new(606300, 28024, 577844, 577712),
        [16078] = new(1854948, 32800, 1821504, 1821044),
        [16380] = new(3340596, 29408, 3310956, 3310636),
        [16964] = new(1209004, 31056, 1177948, 1177488, 8959, 9007, 9040),
        [18046] = new(1678472, 29592, 1648660, 1647988, 13855, 13903, 13951),
        [19350] = new(1015072, 32656, 982416, 981872, 17439, 17491),
        [19532] = new(1803392, 31200, 1768864, 1768116, 12756, 12796),
        [19811] = new(820684, 28648, 791604, 791140, 12624, 12664),
        [20075] = new(1726616, 29952, 1696664, 1695968, 14259),
        [20226] = new(1440456, 29992, 1409816, 1408708, 9840, 9880, 9956, 9996, 10036, 10076),
        [20606] = new(958300, 29016, 929284, 928600, 2764, 2816, 2864, 2916, 2960, 3012),
        [20843] = new(1239824, 29216, 1206536, 1206404),
        [23584] = new(1224464, 31680, 1192784, 1190684, 8864, 8908, 8956, 9000, 9044, 9091, 9135, 9180, 9228, 9272, 9320, 9371, 9419, 9468, 9512, 9552, 9736, 9787, 9907, 9952),
        [23620] = new(1225000, 29504, 1192692, 1190928, 5811, 5863, 5915, 5967, 6019, 6071, 6123, 6175, 6227, 6279),
        [23784] = new(2363944, 28448, 2332572, 2331908, 12764, 12807),
        [23897] = new(1016592, 29016, 987576, 987092, 6691, 6743, 6867, 6927, 7094, 7162, 7226, 7286, 7354, 7418, 7654, 7850, 8050, 8246, 8292, 8344, 8392, 8440),
        [24230] = new(1871900, 30616, 1840640, 1840268, 6555, 6615),
        [25115] = new(1596448, 29536, 1566912, 1566712, 17215, 17263),
        [25386] = new(1476344, 30424, 1445700, 1445352, 7359, 7403),
        [26986] = new(1365956, 30784, 1334304, 1333628, 2943, 3095, 3140, 3199, 3244),
        [27300] = new(1258164, 31344, 1225508, 1225376),
        [27405] = new(1960628, 28600, 1928596, 1927580, 13951, 13984, 14035, 14068, 15815, 15848),
        [27557] = new(412804, 28288, 384516, 384228, 3056),
        [28871] = new(111784, 25760, 85092, 84960),
        [31483] = new(1503488, 29064, 1473536, 1473336),
    };

    internal readonly record struct Product(byte Type, byte Item);
    internal enum ShopKind : byte { Item, Equipment, Rune }
    internal readonly record struct Vendor(ShopKind Kind, byte Number)
    {
        public int Key => Kind == ShopKind.Rune ? throw new InvalidOperationException("Rune shops have no randomized price key.")
            : (int)Kind * 256 + Number;
    }
    internal sealed record Counter(string Town, int NameId, int Index, Product[] Regular, Product[] Rare, Vendor[] Vendors);
    internal List<Counter> Counters { get; } = new();

    private static int Int(ReadOnlySpan<byte> raw, int offset) => BinaryPrimitives.ReadInt32LittleEndian(raw[offset..]);

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("The Suikoden II town stock layout is unsupported.");
    }

    internal static ShuffleShopData Load(ShuffleBundleCatalog catalog)
    {
        var data = new ShuffleShopData();
        foreach (var (entry, _, bytes) in catalog.ReadBundles(
            (index, type) => type == 9 && Locations.ContainsKey(index), Locations.Count, 320000, BundleHash))
        {
            var layout = Locations[entry];
            var file = ShuffleNativeData.Serialized(bytes, layout.FileSize);
            var raw = file.AsSpan(layout.Start, layout.Size);
            string town = Encoding.ASCII.GetString(raw.Slice(32, Int(raw, 28)));
            int nameId = Int(raw, raw.Length - 4); // msdat.name
            var vendors = new Dictionary<int, HashSet<Vendor>>();
            foreach (int at in layout.Openers)
            {
                // Rune counters (overlay 13) have a distinct two-argument script
                // and save table. Their inventory can include equipment.
                var command = raw[at..];
                Require(command[0] == 96 && (command[1], command[7]) is (7, 3) or (13, 2));
                bool rune = command[1] == 13;
                int wrapper = command[rune ? 8 : 9];
                var vendor = rune ? new Vendor(ShopKind.Rune, command[9]) : new Vendor((ShopKind)command[8], command[10]);
                Require(rune ? vendor.Number < 17 : vendor is { Kind: ShopKind.Item, Number: < 33 } or { Kind: ShopKind.Equipment, Number: < 14 });
                if (!vendors.TryGetValue(wrapper, out var set)) vendors[wrapper] = set = new();
                set.Add(vendor);
            }
            int pos = layout.ShopOffset;
            int count = Int(raw, pos);
            Require(count is >= 1 and <= 12);
            pos += 4;
            for (int i = 0; i < count; i++)
            {
                int index = Int(raw, pos);
                int regularCount = raw[pos + 4], rareCount = raw[pos + 8];
                pos += 16; // wrapper index, dkaz, hkaz, kin
                var regular = ReadShelf(raw, ref pos, regularCount, 8);
                var rare = ReadShelf(raw, ref pos, rareCount, 36);
                pos += 4 + 4 * Int(raw, pos); // d_msg
                Require(pos < raw.Length);
                var sites = vendors.Remove(index, out var set) ? set.OrderBy(v => v.Kind).ThenBy(v => v.Number).ToArray() : [];
                data.Counters.Add(new(town, nameId, index, regular, rare, sites));
            }
            Require(vendors.Count == 0);
        }
        Require(data.Counters.Count == 112 && data.Counters.Sum(c => c.Regular.Length + c.Rare.Length) == 442 &&
            data.Counters.Count(c => c.Vendors.Length != 0) == 59 && data.Counters.Sum(c => c.Vendors.Length) == 61 &&
            data.Counters.Sum(c => c.Vendors.Count(v => v.Kind == ShopKind.Rune)) == 16);
        return data;
    }

    private static Product[] ReadShelf(ReadOnlySpan<byte> raw, ref int pos, int count, int stride)
    {
        Require(Int(raw, pos) == count);
        pos += 4;
        var shelf = new Product[count];
        for (int i = 0; i < count; i++, pos += stride)
            shelf[i] = new(raw[pos], raw[pos + 4]); // sno and dno, followed by untouched rare timers and limits
        return shelf;
    }
}
