using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace StarsOfDestiny.FlikPreview;

internal sealed class FieldMap
{
    internal const int Count = 388;
    internal const int RunCount = 96;
    internal const int RunBytes = 64 * 64 * 4;
    internal const int FieldBytes = 96 * 96 * 4;
    internal const int TotalBytes = RunCount * RunBytes + (Count - RunCount) * FieldBytes;
    private const string FrameHash = "2AA95D5ECEE59ED8235FD29B52E4575D815452EB55A8523E438156DA7B0565FC";
    private const string RuleHash = "604C7CCD016C0B19279ECBFAA2962E778C6F9B930B3A274C8E5AA0CA5C4CF804";
    private readonly Dictionary<(string, string, int, int, int), Pattern> _rules = new();

    internal readonly record struct Part(string Name, uint Flags, int X, int Y, int Width, int Height);
    internal sealed record Pattern(int Slot, int Game, int Anchor, Part[] Parts);
    internal static int Side(int slot) => slot < RunCount ? 64 : 96;
    internal static int Offset(int slot) => slot < RunCount ? slot * RunBytes :
        RunCount * RunBytes + (slot - RunCount) * FieldBytes;

    internal FieldMap(byte[] pixels, byte[] map)
    {
        if (pixels.Length != TotalBytes || Convert.ToHexString(SHA256.HashData(pixels)) != FrameHash ||
            Convert.ToHexString(SHA256.HashData(map)) != RuleHash)
            throw new InvalidDataException("Unexpected preview artwork or layout.");

        foreach (string line in Encoding.UTF8.GetString(map).Split('\n'))
        {
            string[] fields = line.Split(',');
            int Number(int at) => int.Parse(fields[at], CultureInfo.InvariantCulture);
            int game = Number(0), pattern = Number(1), anchor = Number(11);
            var parts = new Part[(fields.Length - 12) / 6];
            for (int i = 0; i < parts.Length; i++)
            {
                int start = 12 + 6 * i;
                parts[i] = new Part(fields[start], (uint)Number(start + 1), Number(start + 2),
                    Number(start + 3), Number(start + 4), Number(start + 5));
            }
            int slot = _rules.Count;
            if (parts.Length is < 1 or > 4 || (uint)anchor >= parts.Length ||
                (slot < RunCount && RunMap.Identify(game, pattern, parts[anchor].Name, parts[anchor].Flags) != slot))
                throw new InvalidDataException("Invalid field pattern.");
            _rules.Add((fields[2], fields[9], Number(3), Number(10), pattern), new Pattern(slot, game, anchor, parts));
        }
        if (_rules.Count != Count) throw new InvalidDataException("Missing field patterns.");
    }

    internal Pattern? Find(string? id, string? path, int rows, int patterns, int number) =>
        id is not null && path is not null && _rules.TryGetValue((id, path, rows, patterns, number), out var match)
            ? match : null;
}
