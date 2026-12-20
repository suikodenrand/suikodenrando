using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace StarsOfDestiny.FlikPreview;

internal sealed class SceneMap
{
    private const string Digest = "28841EEA813DACBC8A8D669125527E90A434B7D80602981BCE504A17523EEC3D";
    internal readonly record struct Cell(int Width, int Height, int Offset);
    internal sealed record Pattern(FieldMap.Part[] Parts, int[] Slots, bool Resize);
    private readonly Dictionary<(string, string, int, int, int), Pattern> _rules = new();
    internal readonly Cell[] Cells;
    internal readonly byte[] Pixels;

    internal SceneMap(byte[] data)
    {
        if (Convert.ToHexString(SHA256.HashData(data)) != Digest)
            throw new InvalidDataException("Unexpected scene artwork or layout.");
        Pixels = data;
        int size = BinaryPrimitives.ReadInt32LittleEndian(data);
        int offset = 4 + size;
        var sections = Encoding.UTF8.GetString(data, 4, size).Split("\n\n");
        var lines = sections[0].Split('\n');
        Cells = new Cell[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            var dims = lines[i].Split(',');
            int w = int.Parse(dims[0], CultureInfo.InvariantCulture);
            int h = int.Parse(dims[1], CultureInfo.InvariantCulture);
            Cells[i] = new Cell(w, h, offset);
            offset = checked(offset + 4 * w * h);
        }
        foreach (var line in sections[1].Split('\n'))
        {
            var fields = line.Split(',');
            int Number(int at) => int.Parse(fields[at], CultureInfo.InvariantCulture);
            bool resize = Number(5) == 1;
            int count = (fields.Length - 6) / 7;
            if (count is < 1 or > 8 || (resize && count != 1) || fields[1] is not ("person" or "machi"))
                throw new InvalidDataException("Unexpected scene layer count or path.");
            var parts = new FieldMap.Part[count];
            var slots = new int[count];
            for (int i = 0; i < count; i++)
            {
                int at = 6 + 7 * i;
                var part = parts[i] = new FieldMap.Part(fields[at], (uint)Number(at + 1),
                    Number(at + 2), Number(at + 3), Number(at + 4), Number(at + 5));
                int slot = slots[i] = Number(at + 6);
                if (slot == -1) continue; // Original actor, prop or effect.
                var cell = Cells[slot];
                if (!resize && (cell.Width != part.Width + 1 || cell.Height != part.Height + 1))
                    throw new InvalidDataException("Scene layer size mismatch.");
            }
            _rules.Add((fields[0], fields[1], Number(2), Number(3), Number(4)), new Pattern(parts, slots, resize));
        }
        if (Cells.Length != 478 || offset != data.Length || _rules.Count != 868)
            throw new InvalidDataException("Incomplete scene map.");
    }

    internal Pattern? Find(string? id, string? path, int rows, int count, int pattern) =>
        id is not null && path is not null && _rules.TryGetValue((id, path, rows, count, pattern), out var rule)
            ? rule : null;
}
