using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SuikodenRandomizer.AvatarPlugin;

namespace StarsOfDestiny.Launcher.Core;

// Read-only view of the player's installed S2 battle assets. The launcher carries
// no asset records. The retail catalog commits to the dependency order, and a
// second digest covers the exact bytes consumed by the version-specific parser.
internal sealed class ShuffleBattleData
{
    private const string BundleHash = "9e620b3e62c00d4670362bade398440b43135487f537a641a418148f3fbd1463";
    private const int GroupType = 5, ActorType = 8, BankType = 24;
    internal sealed record Actor(string Id, int NameId, byte Level, ushort Hp, ushort[] Stats, ushort Potch, ushort Flags,
        byte[] Items, byte[] Usage, byte[] Rates, bool NormalAttack = true);
    internal sealed record Group(string Id, byte[] Codes, uint Flags, int Item, int[] Callbacks, int Commands);
    internal sealed record Bank(string Id, Group[] Rows, Actor?[] Actors)
    {
        internal Actor Monster(int code) => Actors[code] ?? throw new InvalidDataException("Empty monster slot.");
    }

    internal Dictionary<string, Bank> Banks { get; } = new(StringComparer.Ordinal);
    internal Dictionary<long, Actor> Actors { get; } = new();
    internal Dictionary<long, Group> Groups { get; } = new();

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("The installed Suikoden II battle data does not match this launcher.");
    }

    private static int Int(ReadOnlySpan<byte> raw, int offset) => BinaryPrimitives.ReadInt32LittleEndian(raw[offset..]);
    private static long Long(ReadOnlySpan<byte> raw, int offset) => BinaryPrimitives.ReadInt64LittleEndian(raw[offset..]);
    private static ushort Word(ReadOnlySpan<byte> raw, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(raw[offset..]);

    internal static ShuffleBattleData Load(ShuffleBundleCatalog catalog)
    {
        var data = new ShuffleBattleData();
        var banks = new List<(string Id, long[] Rows, long[] Actors)>();
        foreach (var (_, type, bytes) in catalog.ReadBundles(
            (_, type) => type is GroupType or ActorType or BankType, 1087, 4096, BundleHash))
        {
            var file = ShuffleNativeData.Serialized(bytes);
            // Each file has a Unity AssetBundle object (path ID 1) and a
            // MonoBehaviour. Locate the record in either serialization order.
            int index = type == GroupType ? 4200 : type == ActorType ? 5812 : 3484;
            if (Long(file, index) == 1) index += 24;
            long key = Long(file, index);
            int offset = checked((int)(BinaryPrimitives.ReadInt64BigEndian(file.AsSpan(32)) + Long(file, index + 8)));
            var raw = file.AsSpan(offset, Int(file, index + 16));
            int name = 32 + ((Int(raw, 28) + 3) & ~3);
            string id = Encoding.ASCII.GetString(raw.Slice(name + 4, Int(raw, name)));
            var fields = raw[(name + 4 + ((id.Length + 3) & ~3))..];
            switch (type)
            {
                case ActorType:
                    Require(Int(fields, 4) == 7 && Int(fields, 244) == 3 && Int(fields, 272) == 3);
                    // The pinned battle bundles store four 44-byte move records.
                    Require(Int(fields, 32) == 4);
                    bool normal = false;
                    for (int move = 36; move < 212; move += 44)
                        normal |= ToranEncounterPlan.NormalPhysical(fields[move], fields[move + 4],
                            Word(fields, move + 12), Word(fields, move + 28));
                    ushort[] stats = new ushort[7];
                    for (int j = 0; j < stats.Length; j++) stats[j] = Word(fields, 8 + j * 2);
                    data.Actors.Add(key, new(id, Int(fields, 0), fields[28], Word(fields, 24), stats, Word(fields, 240), Word(fields, 288),
                        [fields[248], fields[256], fields[264]], [fields[252], fields[260], fields[268]],
                        fields.Slice(276, 3).ToArray(), normal));
                    break;
                case GroupType:
                    Require(Int(fields, 16) == 6);
                    int[] callbacks = new int[6];
                    for (int j = 0; j < callbacks.Length; j++) callbacks[j] = Int(fields, 76 + j * 4);
                    data.Groups.Add(key, new(id, fields.Slice(20, 6).ToArray(), (uint)Int(fields, 28), fields[32],
                        callbacks, Int(fields, 100)));
                    break;
                case BankType:
                    int at = 16;
                    var rows = Links(fields, ref at);
                    banks.Add((id, rows, Links(fields, ref at)));
                    break;
            }
        }
        // Preserve native ordering, duplicate rows and null slot zero. A path ID
        // uniquely identifies each record within this hash-locked set.
        foreach (var (id, rows, actors) in banks)
            data.Banks.Add(id, new(id, rows.Select(k => data.Groups[k]).ToArray(),
                actors.Select(k => k == 0 ? null : data.Actors[k]).ToArray()));
        Require(data.Banks.Count == 133 && data.Actors.Count == 414 && data.Groups.Count == 540);
        return data;
    }

    private static long[] Links(ReadOnlySpan<byte> fields, ref int position)
    {
        var keys = new long[Int(fields, position)];
        position += 4;
        for (int i = 0; i < keys.Length; i++, position += 12) keys[i] = Long(fields, position + 4);
        return keys;
    }
}
