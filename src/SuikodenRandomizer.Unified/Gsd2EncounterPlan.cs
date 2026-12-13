using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2EncounterPlan
{
    internal readonly record struct Formation(string Bank, int Row);
    internal static readonly string[] BossBanks = { "boss_dor", "boss_gol", "boss_hap1", "boss_rat", "boss_ryo" };
    private static readonly Dictionary<string, string[]> Shapes;
    static Gsd2EncounterPlan() => Shapes = RegularBanks.ToDictionary(
        entry => entry.Bank, entry => entry.Shapes.Split(' '), StringComparer.Ordinal);

    internal static bool IsRegularBank(string bank) => Shapes.ContainsKey(bank);
    internal static bool MatchesRegularRow(string bank, int row, string shape) =>
        Shapes.TryGetValue(bank, out var rows) && (uint)row < rows.Length && rows[row] == shape;
    internal static bool IsShuffleBoss(string bank) => Array.IndexOf(BossBanks, bank) >= 0;
    internal static bool IsStatBoss(string bank) => IsShuffleBoss(bank) || bank is
        "boss_gor" or "boss_ki1" or "boss_nik" or "boss_las";

    // The reviewed solo rows retain their native entrance, main and victory callbacks.
    // Phase changes, custom commands and multi-actor bosses keep their native difficulty.
    internal static (int Start, int End, int Main) StoryBossCallbacks(string bank) => bank switch
    {
        "boss_dor" => (1262, 1263, 1264),
        "boss_gol" => (1269, 1270, 1271),
        "boss_hap1" => (1295, 1296, 0),
        "boss_rat" => (1467, 1468, 0),
        _ => default
    };

    private static byte[] Digest(string seed, string domain, string identity) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("s2-story-encounters-v1\n" + seed + "\n" + domain + "\n" + identity));

    internal static byte[] Stats(string seed, string actor) => Digest(seed, "stats", actor);

    internal static Formation Boss(string seed, string bank)
    {
        var donors = (string[])BossBanks.Clone();
        var bytes = Digest(seed, "bosses", "");
        for (int i = donors.Length - 1; i > 0; i--)
        {
            int j = bytes[i] % i;
            (donors[i], donors[j]) = (donors[j], donors[i]);
        }
        return new(donors[Array.IndexOf(BossBanks, bank)], 0);
    }

    internal static Formation? Regular(string seed, string bank, string firstMonster, int row, string shape)
    {
        if (!MatchesRegularRow(bank, row, shape)) return null;
        var choices = new List<Formation>();
        foreach (var entry in RegularBanks)
        {
            if (entry.Bank == bank || entry.FirstMonster == firstMonster) continue;
            var candidates = Shapes[entry.Bank];
            for (int index = 0; index < candidates.Length; index++)
                if (candidates[index] == shape) choices.Add(new(entry.Bank, index));
        }
        if (choices.Count == 0) return null;
        var hash = Digest(seed, "encounters", bank + "/" + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return choices[(int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)choices.Count)];
    }
}
