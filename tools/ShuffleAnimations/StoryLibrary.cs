using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using static StarsOfDestiny.ShuffleAnimations.Catalog;

namespace StarsOfDestiny.ShuffleAnimations;

// Only slots explicitly owned by one story role are replaced. The first is
// the new draw anchor. An optional last slot restores the hand in front
// of an intervening prop. All other owned slots are transparent.
internal sealed record StoryPart(int Role, int Number, byte[] Slots);
internal sealed record StoryFrame(int Game, int Group, Request Key, int CenterX, int CenterY,
    Part[] Layout, StoryPart[] Cast, StoryFrame? Alternate)
{
    // Normally the lead and the scene roles own disjoint native parts.
    // These three exact sequences bake both people into one layer.
    internal bool SharedCarry => Game == 2 && Cast.Length == 2 && (Cast[0].Role == 1 || Cast[1].Role == 1);
}

internal sealed class StoryLibrary
{
    private readonly record struct Block(int Start, int Size, int Raw, byte[] Digest);
    private readonly Dictionary<(int, int, int), Block> _blocks = new();
    private readonly Dictionary<(int, int), int> _counts = new();
    private readonly Dictionary<(int, Bank, int), StoryFrame> _frames = new();
    private readonly HashSet<Bank> _banks = new();
    private readonly record struct Drawing(Image Actor, Image? Foreground);
    private readonly Dictionary<(int, int, int), Drawing[]> _loaded = new();

    internal IEnumerable<StoryFrame> Frames => _frames.Values;
    internal IEnumerable<(int Game, int Role, int Actor)> Pairs => _blocks.Keys;
    internal int BlockCount => _blocks.Count;
    internal int FrameCount { get; }
    internal bool Contains(Bank bank) => _banks.Contains(bank);
    internal StoryFrame? Find(int game, Request key) => key.Motion == Movement.None
        && _frames.TryGetValue((game, key.Bank, key.Number), out var frame) ? frame : null;

    private static bool Large(int game, int role) => game == 2 && role is 49 or 50 or 72 or 74;
    private static bool Allowed(Catalog leads, int game, int id) =>
        leads.Supports(new Lead(game, id)) || Large(game, id) || (game == 2 && id == 1);

    internal StoryLibrary(Catalog leads)
    {
        using var stream = Open("StoryAtlas.index");
        using var reader = new BinaryReader(stream, Encoding.UTF8);
        Require(reader.ReadUInt32() == 0x34305453 &&
            reader.ReadString() == SuikodenRandomizer.Plugin.BuildCompatibility.GameAssemblySha256, "story build");
        int groups = reader.ReadUInt16();
        Require(groups is > 0 and <= 154, "story cast");
        for (int i = 0; i < groups; i++)
        {
            int game = reader.ReadByte(), role = reader.ReadByte(), count = reader.ReadUInt16();
            Require(Allowed(leads, game, role) && count is > 0 and < 8192, "story role");
            _counts.Add((game, role), count);
        }
        using var file = Open("StoryAtlas.bin");
        int blocks = reader.ReadInt32(), end = 0, expected = 0;
        foreach (var (game, role) in _counts.Keys)
            expected += Large(game, role) ? 3 : game == 1 || role == 1 ? 75 : 74;
        Require(blocks == expected, "story roster coverage");
        for (int i = 0; i < blocks; i++)
        {
            int game = reader.ReadByte(), role = reader.ReadByte(), donor = reader.ReadByte();
            var entry = new Block(end, reader.ReadInt32(), reader.ReadInt32(), reader.ReadBytes(32));
            Require(_counts.ContainsKey((game, role)) && (role != donor || (game == 2 && role == 1)) &&
                (Allowed(leads, game, donor) || donor == (game == 1 ? 8 : 1))
                && Large(game, role) == Large(game, donor) && entry.Digest.Length == 32 &&
                entry.Size is > 0 and <= 16777216 && entry.Raw is > 0 and <= 67108864, "story block");
            _blocks.Add((game, role, donor), entry);
            end = checked(end + entry.Size);
        }
        Require(end == file.Length, "story archive size");
        FrameCount = reader.ReadInt32();
        Require(FrameCount is > 0 and <= 32768, "story frame count");
        var seen = new HashSet<(int, int, int)>();
        for (int i = 0; i < FrameCount; i++)
        {
            int game = reader.ReadByte(), group = reader.ReadUInt16();
            var bank = ReadBank(reader);
            int number = reader.ReadUInt16(), x = reader.ReadInt16(), y = reader.ReadInt16();
            int length = reader.ReadByte();
            Require(length is > 0 and <= PoseLibrary.MaxParts && number < bank.Count, "story pattern");
            var layout = new Part[length];
            for (int j = 0; j < length; j++)
                layout[j] = new Part(reader.ReadString(), reader.ReadUInt32(), reader.ReadInt16(),
                    reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
            var cast = new StoryPart[reader.ReadByte()];
            Require(cast.Length is > 0 && cast.Length <= length, "story composition");
            uint occupied = 0;
            for (int j = 0; j < cast.Length; j++)
            {
                int role = reader.ReadByte(), ordinal = reader.ReadUInt16(), count = reader.ReadByte();
                Require(_counts.TryGetValue((game, role), out int total) && ordinal < total &&
                    seen.Add((game, role, ordinal)) && count > 0 && count <= length, "story assignment");
                var slots = reader.ReadBytes(count);
                Require(slots.Length == count, "story slots");
                foreach (byte index in slots)
                {
                    Require(index < length && (occupied & (1u << index)) == 0, "overlapping roles");
                    occupied |= 1u << index;
                }
                cast[j] = new StoryPart(role, ordinal, slots);
            }
            _banks.Add(bank);
            if (game == 2 && Array.Exists(cast, x => x.Role == 1))
            {
                bool contact = (group == 1561 && number is >= 18 and <= 22) ||
                    (group == 1562 && number <= 33) || (group == 1647 && number is >= 7 and <= 34);
                Require(contact && cast.Length == 2 && Array.Exists(cast, x => x.Role == 18)
                    && occupied == (length == 32 ? uint.MaxValue : (1u << length) - 1), "passenger roles");
            }
            var key = (game, bank, number);
            _frames.TryGetValue(key, out var alternate);
            _frames[key] = new StoryFrame(game, group, new Request(bank, Movement.None, number), x, y, layout, cast, alternate);
        }
        int totalRows = 0;
        foreach (int rows in _counts.Values) totalRows += rows;
        Require(seen.Count == totalRows && stream.Position == stream.Length, "story frame coverage");
    }

    internal Image? Get(int game, StoryPart part, int actor) => Get(game, part, actor, out _);

    internal Image? Get(int game, StoryPart part, int actor, out Image? foreground)
    {
        foreground = null;
        var key = (game, part.Role, actor);
        if (!_blocks.TryGetValue(key, out var block)) return null;
        if (!_loaded.TryGetValue(key, out var images))
        {
            // Each role/assignment is its own stream. A bad entry leaves this
            // actor native without repeatedly trying to decompress it.
            _loaded[key] = Array.Empty<Drawing>();
            images = Decode(block, game, part.Role, actor, _counts[(game, part.Role)]);
            _loaded[key] = images;
        }
        if ((uint)part.Number >= (uint)images.Length) return null;
        var drawing = images[part.Number];
        if (drawing.Foreground is not null)
        {
            Require(game == 2 && part.Slots.Length == 2 && part.Slots[1] > part.Slots[0] + 1, "story foreground slot");
            foreground = drawing.Foreground;
        }
        return drawing.Actor;
    }

    private static Drawing[] Decode(Block block, int game, int role, int donor, int count)
    {
        using var input = Open("StoryAtlas.bin");
        input.Position = block.Start;
        using var reader = new BinaryReader(input);
        var data = reader.ReadBytes(block.Size);
        Require(data.Length == block.Size && SHA256.HashData(data).AsSpan().SequenceEqual(block.Digest), "story checksum");
        var bytes = new byte[block.Raw];
        using (var zip = new DeflateStream(new MemoryStream(data, false), CompressionMode.Decompress))
        {
            for (int pos = 0; pos < bytes.Length;)
            {
                int amount = zip.Read(bytes, pos, bytes.Length - pos);
                if (amount == 0) throw new EndOfStreamException("Incomplete story block.");
                pos += amount;
            }
            Require(zip.ReadByte() == -1, "story overflow");
        }
        using var raw = new MemoryStream(bytes, false);
        using var r = new BinaryReader(raw);
        Require(r.ReadUInt32() == 0x34434153 && r.ReadByte() == game && r.ReadByte() == role &&
            r.ReadByte() == donor && r.ReadUInt16() == count, "story identity");
        int cells = r.ReadUInt16();
        Require(cells > 0 && cells <= count, "story cell count");
        Image ReadImage()
        {
            int w = r.ReadUInt16(), h = r.ReadUInt16();
            long size = 4L * w * h;
            Require(w is > 0 and <= 512 && h is > 0 and <= 512 && ((w | h) & 1) == 0 &&
                size <= raw.Length - raw.Position, "story image size");
            var picture = new Image(w, h, bytes, (int)raw.Position);
            raw.Position += size;
            return picture;
        }
        var pictures = new Image[cells];
        for (int i = 0; i < cells; i++) pictures[i] = ReadImage();
        var result = new Drawing[count];
        for (int i = 0; i < count; i++)
        {
            int id = r.ReadUInt16();
            Require(id < cells, "story index");
            result[i] = new Drawing(pictures[id], null);
        }
        int fronts = r.ReadUInt16();
        Require(fronts <= count, "story foreground count");
        for (int i = 0; i < fronts; i++)
        {
            int number = r.ReadUInt16();
            Require(number < count && result[number].Foreground is null, "story foreground index");
            result[number] = new Drawing(result[number].Actor, ReadImage());
        }
        Require(raw.Position == raw.Length, "story block length");
        return result;
    }

    internal void Release()
    {
        foreach (var frames in _loaded.Values)
            foreach (var drawing in frames)
            {
                drawing.Actor.Release();
                drawing.Foreground?.Release();
            }
        _loaded.Clear();
    }
}
