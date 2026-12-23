using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SuikodenRandomizer.AvatarPlugin;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2EncounterPlan
{
    internal readonly record struct Formation(string Bank, int Row);
    internal static readonly string[] BossBanks = { "boss_dor", "boss_gol", "boss_hap1", "boss_rat", "boss_ryo" };
    internal const string AdditionalBoss = "boss_gwo1";
    internal static readonly string[] ExpandedBossBanks = [.. BossBanks, AdditionalBoss];
    private static readonly Dictionary<string, string[]> Shapes;
    static Gsd2EncounterPlan() => Shapes = RegularBanks.ToDictionary(
        entry => entry.Bank, entry => entry.Shapes.Split(' '), StringComparer.Ordinal);

    internal static bool IsRegularBank(string bank) => Shapes.ContainsKey(bank);
    internal static bool MatchesRegularRow(string bank, int row, string shape) =>
        Shapes.TryGetValue(bank, out var rows) && (uint)row < rows.Length && rows[row] == shape;
    internal static bool IsShuffleBoss(string bank, bool more = false) => Array.IndexOf(more ? ExpandedBossBanks : BossBanks, bank) >= 0;
    internal static bool IsStatBoss(string bank) => IsShuffleBoss(bank) || bank is
        "boss_gor" or "boss_ki1" or "boss_nik" or "boss_las";

    // The reviewed solo rows retain their native entrance, main and victory callbacks.
    // Phase changes, custom commands and multi-actor bosses keep their native difficulty.
    internal static (int Start, int End, int Main) StoryBossCallbacks(string bank, bool more = false) => bank switch
    {
        "boss_dor" => (1262, 1263, 1264),
        "boss_gol" => (1269, 1270, 1271),
        "boss_hap1" => (1295, 1296, 0),
        AdditionalBoss when more => (1283, 1284, 0),
        "boss_rat" => (1467, 1468, 0),
        _ => default
    };

    private static byte[] Digest(string seed, string domain, string identity) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("s2-story-encounters-v1\n" + seed + "\n" + domain + "\n" + identity));

    internal static byte[] Stats(string seed, string actor) => Digest(seed, "stats", actor);

    // Native S2 uses one cumulative draw in [0,254). Only completely
    // empty solo boss tables are eligible. A forced orb always wins.
    internal static (byte Item, byte Usage, byte Rate) BossOrb(string seed, string localId,
        ToranEncounterPlan.Tier tier)
    {
        if (tier == ToranEncounterPlan.Tier.Ordinary || localId is not
            ("boss_dor_00" or "boss_gol_00" or "boss_hap1_00" or "boss_gwo1_00")) return default;
        ReadOnlySpan<byte> orbs = [2, 4, 6, 8, 10];
        byte orb = orbs[Digest(seed, "boss-orb-v1", localId)[0] % orbs.Length];
        return (orb, 0x20, (byte)(5 * (int)tier));
    }

    internal static Formation Boss(string seed, string bank, bool more = false)
    {
        var pool = BossBanks;
        var donors = (string[])pool.Clone();
        var bytes = Digest(seed, "bosses", "");
        for (int i = donors.Length - 1; i > 0; i--)
        {
            int j = bytes[i] % i;
            (donors[i], donors[j]) = (donors[j], donors[i]);
        }
        if (more)
        {
            // Both neighbors of Golden Wolf must be simple solo opponents.
            // Dragon and Golem need their own main animation controllers and
            // Double Head owns phase callbacks. Keep the five-cycle intact
            // where an eligible edge exists. Otherwise move one eligible
            // opponent to a reciprocal swap, closing the remaining four-cycle.
            static bool Simple(string id) => id is "boss_hap1" or "boss_rat";
            int after = Array.FindIndex(pool, id => Simple(id) && Simple(donors[Array.IndexOf(pool, id)]));
            if (after < 0)
            {
                string partner = (Digest(seed, "bosses-extra-v1", "")[0] & 1) == 0 ? "boss_hap1" : "boss_rat";
                after = Array.IndexOf(pool, partner);
                donors[Array.IndexOf(donors, partner)] = donors[after];
                donors[after] = partner;
            }
            if (bank == AdditionalBoss) return new(donors[after], 0);
            if (bank == pool[after]) return new(AdditionalBoss, 0);
        }
        return new(donors[Array.IndexOf(pool, bank)], 0);
    }

    internal static Formation? Regular(string seed, string bank, string firstMonster, int row, string shape, bool mixed = false) =>
        ChooseRegular(seed, bank, firstMonster, row, shape, mixed, null);

    private static Formation? ChooseRegular(string seed, string bank, string firstMonster, int row, string shape,
        bool mixed, Func<string, bool>? accept)
    {
        if (!MatchesRegularRow(bank, row, shape)) return null;
        var choices = new List<Formation>();
        foreach (var entry in RegularBanks)
        {
            if (entry.Bank == bank || entry.FirstMonster == firstMonster) continue;
            var candidates = Shapes[entry.Bank];
            for (int index = 0; index < candidates.Length; index++)
                if (ToranEncounterPlan.CompatibleShape(shape, candidates[index], mixed) && (accept is null || accept(candidates[index])))
                    choices.Add(new(entry.Bank, index));
        }
        if (choices.Count == 0) return null;
        var hash = Digest(seed, "encounters", bank + "/" + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return choices[(int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)choices.Count)];
    }

    // A species shares one monster definition. If five weak enemies and one
    // strong enemy merge into six copies, the midpoint can lose the strong
    // slot entirely. Keep the existing seed choice whenever its levels fit.
    internal static Formation? BalancedRegular(string seed, string bank, string firstMonster, int row,
        ToranEncounterPlan.Lineup local, Func<byte, byte> level)
    {
        var selected = Regular(seed, bank, firstMonster, row, local.Shape, true);
        if (selected is not { } pick || local.Members.Length <= 1) return selected;
        string shape = Shapes[pick.Bank][pick.Row];
        if (shape == local.Shape || KeepsLevels(local, shape, level)) return pick;
        // A rare layout can be unique to its bank. Try a different mix
        // with the same levels if no exact match exists.
        return Regular(seed, bank, firstMonster, row, local.Shape) ??
            ChooseRegular(seed, bank, firstMonster, row, local.Shape, true, candidate => KeepsLevels(local, candidate, level));
    }

    internal static bool KeepsLevels(ToranEncounterPlan.Lineup local, string shape, Func<byte, byte> level)
    {
        if (!ToranEncounterPlan.CompatibleShape(local.Shape, shape, true)) return false;
        // The native IDs are immaterial here. SourceSlot uses the sorted
        // multiplicities, including its tie rule, just as it will at load.
        var donor = new ToranEncounterPlan.Lineup(shape, new byte[shape.Length]);
        Span<byte> expected = stackalloc byte[6];
        Span<byte> actual = stackalloc byte[6];
        int total = 0;
        for (int i = 0; i < local.Members.Length; i++)
        {
            int count = local.Shape[i] - '0';
            expected.Slice(total, count).Fill(level(local.Members[i]));
            total += count;
        }
        int next = 0;
        for (int i = 0; i < shape.Length; i++)
        {
            donor.Members[i] = (byte)(i + 1);
            int count = shape[i] - '0';
            byte code = (byte)(ToranEncounterPlan.SourceSlot(local, donor, i) + 1);
            actual.Slice(next, count).Fill(level(code));
            next += count;
        }
        expected[..total].Sort();
        actual[..total].Sort();
        return expected[..total].SequenceEqual(actual[..total]);
    }
}
