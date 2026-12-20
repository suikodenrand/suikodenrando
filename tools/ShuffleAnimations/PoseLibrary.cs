using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace StarsOfDestiny.ShuffleAnimations;

internal readonly record struct Lead(int Game, int Actor)
{
    public override string ToString() => FormattableString.Invariant($"S{Game}-{Actor:000}");
}

internal enum Movement : byte { None, Walk, Dash }
internal enum Change : byte { Keep, Replace, Hide, Shift }
internal readonly record struct Bank(string Path, string Id, int Rows, int Count);
internal readonly record struct Request(Bank Bank, Movement Motion, int Number);
internal readonly record struct Part(string Name, uint Flags, int X, int Y, int Width, int Height);
internal readonly record struct Layer(Part Expected, Change Change, int Dx, int Dy);
internal sealed record Pose(int Group, int Source, Request Key, int CenterX, int CenterY, int Anchor,
    Image Image, Layer[] Layers, Pose? Alternate);

internal sealed class Image
{
    internal readonly int Width, Height, Offset;
    internal readonly byte[] Pixels;
    internal Sprite? Cached;
    internal Texture2D? Texture;

    internal Image(int width, int height, byte[] pixels, int offset)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
        Offset = offset;
    }

    internal void Release()
    {
        if (Cached) UnityEngine.Object.Destroy(Cached);
        if (Texture) UnityEngine.Object.Destroy(Texture);
        Cached = null;
        Texture = null;
    }
}

// Only the small index is read at bootstrap. Each character has a separately
// hashed and compressed resource, including their own validated movement layouts.
internal sealed class Catalog
{
    private readonly record struct Resource(int Raw, int Compressed, byte[] Digest);
    private readonly Dictionary<Lead, Resource> _entries = new();
    private readonly HashSet<Bank> _candidates = new();

    internal IEnumerable<Lead> Leads => _entries.Keys;
    internal bool Contains(Bank bank) => _candidates.Contains(bank);
    internal bool Supports(Lead lead) => _entries.ContainsKey(lead);

    internal static Stream Open(string name) => typeof(Catalog).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidDataException("Missing embedded " + name);

    internal static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidDataException("Invalid Hero Atlas " + reason);
    }

    internal static Bank ReadBank(BinaryReader reader)
    {
        var bank = new Bank(reader.ReadString(), reader.ReadString(), reader.ReadUInt16(), reader.ReadUInt16());
        Require(bank.Path is "person" or "machi" or "honprg" or "system" or "vil" or "field" or "opd_res"
            && bank.Id.Length is > 0 and < 128 && bank.Rows > 0 && bank.Count > 0, "bank");
        return bank;
    }

    internal Catalog()
    {
        using var index = Open("HeroAtlas.index");
        using var r = new BinaryReader(index, Encoding.UTF8);
        Require(r.ReadUInt32() == 0x32304148 &&
            r.ReadString() == SuikodenRandomizer.Plugin.BuildCompatibility.GameAssemblySha256, "build");
        int count = r.ReadUInt16(), first = 0;
        Require(count == 149, "roster count");
        var names = new HashSet<string>(typeof(Catalog).Assembly.GetManifestResourceNames());
        for (int i = 0; i < count; i++)
        {
            var lead = new Lead(r.ReadByte(), r.ReadByte());
            var entry = new Resource(r.ReadInt32(), r.ReadInt32(), r.ReadBytes(32));
            Require((lead.Game == 1 && lead.Actor is <= 107 and not 8 || lead.Game == 2 && lead.Actor is >= 2 and <= 79)
                && entry.Raw is > 0 and <= 33554432 && entry.Compressed is > 0 and <= 8388608
                && entry.Digest.Length == 32 && names.Contains(lead + ".lead"), "actor " + lead);
            _entries.Add(lead, entry);
            if (lead.Game == 1) first++;
        }
        Require(first == 75, "roster split");
        int banks = r.ReadUInt16();
        Require(banks == 320, "bank count");
        for (int i = 0; i < banks; i++) Require(_candidates.Add(ReadBank(r)), "duplicate bank");
        Require(index.Position == index.Length, "trailing index data");
    }

    internal PoseLibrary Load(Lead lead)
    {
        var entry = _entries[lead];
        using var file = Open(lead + ".lead");
        Require(file.Length == entry.Compressed, "resource size");
        using var buffer = new MemoryStream(entry.Compressed);
        file.CopyTo(buffer);
        Require(SHA256.HashData(buffer.GetBuffer().AsSpan(0, entry.Compressed)).AsSpan().SequenceEqual(entry.Digest),
            "checksum for " + lead);
        buffer.Position = 0;
        var bytes = new byte[entry.Raw];
        using var inflater = new DeflateStream(buffer, CompressionMode.Decompress);
        for (int offset = 0; offset < bytes.Length;)
        {
            int read = inflater.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new EndOfStreamException("Short animation resource " + lead);
            offset += read;
        }
        Require(inflater.ReadByte() < 0, "trailing actor data");
        return new PoseLibrary(this, lead, bytes);
    }
}

internal sealed class PoseLibrary
{
    internal const int MaxParts = 32;
    private readonly Dictionary<Request, Pose> _poses = new();
    private readonly Image[] _images;
    internal IEnumerable<Pose> Entries => _poses.Values;

    internal PoseLibrary(Catalog index, Lead lead, byte[] bytes)
    {
        using var input = new MemoryStream(bytes, false);
        using var r = new BinaryReader(input, Encoding.UTF8);
        Catalog.Require(r.ReadUInt32() == 0x32434148 && lead == new Lead(r.ReadByte(), r.ReadByte()), "actor");
        int images = r.ReadUInt16();
        Catalog.Require(images is > 0 and <= 2048, "image count");
        _images = new Image[images];
        for (int i = 0; i < images; i++)
        {
            int w = r.ReadUInt16(), h = r.ReadUInt16();
            long size = 4L * w * h;
            Catalog.Require(w is > 0 and <= 512 && h is > 0 and <= 512 && ((w | h) & 1) == 0 &&
                size <= input.Length - input.Position, "cell bounds");
            _images[i] = new Image(w, h, bytes, (int)input.Position);
            input.Position += size;
        }
        var groups = new HashSet<int>();
        int count = r.ReadUInt16(), total = 0;
        Catalog.Require(count == (lead.Game == 1 ? 16 : 85), "action count");
        for (int g = 0; g < count; g++)
        {
            int id = r.ReadUInt16();
            var motion = (Movement)r.ReadByte();
            var bank = Catalog.ReadBank(r);
            int rules = r.ReadUInt16();
            Catalog.Require(groups.Add(id) && index.Contains(bank) && rules > 0 && rules <= bank.Count &&
                motion == (id is 192 or 964 ? Movement.Walk : id is 569 or 965 ? Movement.Dash : Movement.None), "routing");
            for (int i = 0; i < rules; i++)
            {
                int source = r.ReadUInt16(), number = r.ReadUInt16(), x = r.ReadInt16(), y = r.ReadInt16();
                int slots = r.ReadByte(), anchor = r.ReadByte(), cell = r.ReadUInt16();
                Catalog.Require(number < bank.Count && slots is > 0 and <= MaxParts &&
                    anchor < slots && cell < images, "pattern");
                var key = new Request(bank, motion, number);
                var layers = new Layer[slots];
                for (int j = 0; j < slots; j++)
                {
                    var part = new Part(r.ReadString(), r.ReadUInt32(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
                    var action = (Change)r.ReadByte();
                    int dx = r.ReadInt16(), dy = r.ReadInt16();
                    Catalog.Require(action <= Change.Shift && (j == anchor) == (action == Change.Replace)
                        && (action == Change.Shift ? Math.Abs(dx) <= 32 && Math.Abs(dy) <= 32 : dx == 0 && dy == 0), "layer");
                    layers[j] = new Layer(part, action, dx, dy);
                }
                // Classic and HD bath programs share an ID. Keep both native
                // shapes, including their different numbers of bubbles.
                if (_poses.TryGetValue(key, out var prior))
                    Catalog.Require(id is 697 or 1816 && prior.Group is 697 or 1816 && prior.Group != id
                        && prior.Alternate is null, "ambiguous layout");
                _poses[key] = new Pose(id, source, key, x, y, anchor, _images[cell], layers, prior);
                total++;
            }
        }
        int expected = lead.Game == 1 ? 216 : lead.Actor is 26 or 42 ? 1958 : 1954;
        Catalog.Require(total == expected && input.Position == input.Length, "coverage");
    }

    internal Pose? Find(Request key) => _poses.TryGetValue(key, out var pose) ? pose : null;
    internal void Release()
    {
        foreach (var image in _images) image.Release();
    }
}
