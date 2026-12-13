using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    internal readonly record struct Encounter(string Bank, int Row);
    internal readonly record struct Lineup(string Shape, byte[] Members);

    internal static Lineup Layout(byte[] positions)
    {
        // monster_code has six spatial positions. Empty positions can occur
        // anywhere, including before the first actor. Pair equally frequent
        // species so shared definitions preserve each slot's stats and rewards.
        var groups = positions.Where(code => code != 0).GroupBy(code => code).OrderBy(group => group.Count()).ToArray();
        return new(string.Concat(groups.Select(group => (char)('0' + group.Count()))), groups.Select(group => group.Key).ToArray());
    }

    internal static bool IsShuffleBoss(string bank) => Array.IndexOf(BossBanks, bank) >= 0;

    internal static bool VaryStats(OpenWorldOptions rules, bool regular, string bank) =>
        regular ? rules.ShuffleEnemyStats : rules.ShuffleBossStats && IsStatBoss(bank);

    internal static Encounter? SelectBoss(OpenWorldOptions rules, string seed, string bank, bool modern = true) =>
        rules.ShuffleBosses && IsCompatibleBoss(bank, modern && rules.ExpandedBossPool)
            ? modern && rules.ExpandedBossPool ? ExpandedBoss(seed, bank) : Boss(seed, bank)
            : null;

    // Match species by multiplicity. A secondary actor outside the initial
    // formation keeps its own definition when the donor transforms or summons.
    internal static int SourceSlot(Lineup original, Lineup donor, int donorIndex)
    {
        int slot = Array.IndexOf(donor.Members, (byte)(donorIndex + 1));
        return slot < 0 ? -1 : original.Members[slot] - 1;
    }

    // Other winnable bosses have bespoke formations. Their stats may vary,
    // but the identities driving their phases, victory scripts and endings stay intact.
    internal static bool IsStatBoss(string bank) => IsShuffleBoss(bank) || bank is
        "ve3_map_20_battle_01" or "vf2_map_09_battle_01" or
        "vs1_map_02_battle_01" or "vs1_map_06_battle_01" or "vzv_map_00_battle_00";

    private static byte[] Digest(string seed, string domain, string identity) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("s1-world-encounters-v1\n" + seed + "\n" + domain + "\n" + identity));

    internal static Encounter Boss(string seed, string bank)
    {
        var donors = (string[])BossBanks.Clone();
        var roll = Digest(seed, "bosses", "");
        // A single seeded cycle uses every compatible boss exactly once.
        for (int i = donors.Length - 1; i > 0; i--)
        {
            int j = roll[i] % i;
            (donors[i], donors[j]) = (donors[j], donors[i]);
        }
        return new(donors[Array.IndexOf(BossBanks, bank)], 0);
    }

    internal static Encounter? Regular(string seed, string bankId, string firstMonster, string formation, string shape)
    {
        var pool = new List<Encounter>();
        foreach (var (bank, shapes) in RegularBanks)
        {
            if (bank == bankId || firstMonster.StartsWith(bank + "_monster_data_", StringComparison.Ordinal)) continue;
            var rows = shapes.Split(' ');
            for (int row = 0; row < rows.Length; row++)
                if (rows[row] == shape) pool.Add(new(bank, row));
        }
        if (pool.Count == 0) return null;
        var hash = Digest(seed, "encounters", firstMonster + "/" + formation);
        return pool[(int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)pool.Count)];
    }

    internal readonly record struct Warden(string Bank, string Color, int Rgb);
    private static readonly (string Name, int Rgb)[] Colors =
    {
        ("Crimson", 0xff526d), ("Azure", 0x549eff), ("Viridian", 0x4fffa4),
        ("Amber", 0xffae40), ("Violet", 0xbf70ff), ("Glacial", 0x63f6ff), ("Rose", 0xff76cd)
    };

    // A separate stream keeps each monster's look stable even when it moves
    // between formations. Leave about three in ten in their original colors.
    private static readonly int[] EnemyColors =
    {
        0xffac91, 0x90d2ff, 0x94ffd0, 0xffdb87, 0xd59aff,
        0x90f6ff, 0xffa6dc, 0xc2ff8a, 0xa1aaff, 0xff939c
    };

    internal static int EnemyColor(string seed, string monster)
    {
        var roll = Digest(seed, "field-palette-v1", monster);
        return roll[0] < 77 ? 0xffffff : EnemyColors[roll[1] % EnemyColors.Length];
    }

    internal static Warden Guardian(string seed, int stars, bool expanded = false)
    {
        if (stars is < 1 or > 7) throw new ArgumentOutOfRangeException(nameof(stars));
        if (expanded) return ExpandedGuardian(seed, stars);
        var order = (string[])BossBanks.Clone();
        var roll = Digest(seed, "seal-guardians", "");
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = roll[i] % (i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        var color = Colors[stars - 1];
        return new(order[(stars - 1) % order.Length], color.Name, color.Rgb);
    }

    internal static int FortressStyle(string seed, int seal) =>
        seal == 0 ? 1 + Digest(seed, "pirate-fortress-v1", "")[0] % Colors.Length : seal;

    internal readonly record struct Strength(byte Level, ushort[] Stats);

    // Roll a common level band per monster bank, then distinguish species within it.
    // Normalize each trait against its old level before moving it to the new band.
    // The narrow local training route is the one exception to the global pool.
    internal static Strength WorldStrength(string seed, string monster, int oldLevel, ushort[] values, int stars = 0,
        EncounterDifficulty? difficulty = null, int? partyLevel = null, bool training = false)
    {
        int split = monster.IndexOf("_monster_data_", StringComparison.Ordinal);
        string bank = split > 0 ? monster[..split] : monster;
        bool boss = stars != 0 || IsStatBoss(bank);
        var area = Digest(seed, "world-level-" + stars, bank);
        var roll = Digest(seed, "world-traits-" + stars, monster);
        int level = stars != 0 ? 16 + area[0] * 40 / 256
            : bank == "vzv_map_00_battle_00" ? 54 + area[0] * 19 / 256
            : boss ? 18 + area[0] * 45 / 256
            : bank == "a_data_battle_00" ? 2 + roll[0] * 7 / 256
            : bank is "va7_map_00_battle_00" or "va8_map_00_battle_00" ? 7 + roll[0] * 11 / 256
            : 9 + area[0] * 46 / 256 + roll[0] * 13 / 256 - 6;
        var stats = default(EncounterRange);
        if (difficulty is not null)
        {
            (level, stats) = training
                ? (2 + roll[0] * 3 / 256, new EncounterRange(65, 100))
                : (LevelRoll(seed, monster, bank, stars, boss, difficulty.LevelsFor(partyLevel)), difficulty.StatsFor(partyLevel));
        }
        var result = new ushort[values.Length];
        var statsRoll = difficulty is not null && !training ? Digest(seed, "balance-v5-traits-" + stars, monster) : null;
        for (int i = 0; i < values.Length; i++)
        {
            int percent = 65 + roll[i + 1] * 81 / 256;
            if (statsRoll is not null)
            {
                int index = 2 * i;
                int rank = statsRoll[14 + i] < 230 ? Between(statsRoll, index, 0, 500) : Between(statsRoll, index, 500, 1000);
                percent = InRange(stats, rank);
            }
            else if (difficulty is not null) percent = 65 + roll[i + 1] * 36 / 256;
            result[i] = ScaledStat(i, values[i], oldLevel, level, percent, boss);
        }
        return new((byte)level, result);
    }

    // Preserve the original solo Furball formation's AI as well as its low stats.
    internal static bool IsTraining(string bank, int row) => bank == "a_data_battle_00" && row == 0;

    private static int LevelRoll(string seed, string monster, string bank, int stars, bool boss, EncounterRange limits)
    {
        var area = Digest(seed, "balance-v5-level-" + stars, bank);
        var species = Digest(seed, "balance-v5-species-" + stars, monster);
        int tier = area[0] * 100 / 256;
        int rank = stars != 0 ? Band(0, 60, 80)
            : bank == "vzv_map_00_battle_00" ? Band(45, 77, 75)
            : boss ? Band(0, 66, 85)
            : bank == "a_data_battle_00" ? TrainingBand(0, 12, 40, 80, 97)
            : bank is "va7_map_00_battle_00" or "va8_map_00_battle_00" ? TrainingBand(3, 21, 55, 75, 95)
            : Band(0, 61, 85);
        return InRange(limits, rank);

        int Band(int start, int split, int weight) =>
            tier < weight ? Sample(start, split) : Sample(split, 100);

        int TrainingBand(int start, int split, int tail, int commonWeight, int middleCutoff) =>
            tier < commonWeight ? Sample(start, split) : tier < middleCutoff ? Sample(split, tail) : Sample(tail, 100);

        int Sample(int start, int end)
        {
            int first = start * 10, last = end * 10;
            int center = Between(area, 1, first, last);
            return boss ? center : Between(species, 0, Math.Max(first, center - 100), Math.Min(last, center + 101));
        }
    }

    private static int Between(byte[] roll, int start, int first, int end) =>
        first + BinaryPrimitives.ReadUInt16LittleEndian(roll.AsSpan(start)) * (end - first) / 65536;

    private static int InRange(EncounterRange range, int rank) =>
        range.Minimum + (range.Maximum - range.Minimum + 1) * rank / 1000;

    internal static ushort ScaledStat(int index, ushort value, int oldLevel, int level, int percent, bool boss)
    {
        if (index > 0 && value == 0) return 0;
        int trait = Math.Clamp(100 * value / Math.Max(1, Base(index, oldLevel)), 50, 150);
        long scaled = (long)Base(index, level) * (200 + trait) * percent;
        return (ushort)Math.Clamp((scaled + 15000) / 30000, 1, index == 0 ? 30000 : 999);

        int Base(int i, int lv) => i switch
        {
            0 => boss ? 35 * lv + 18 * lv * lv / 10 : 5 * lv + lv * lv / 4,
            1 => 7 * lv,
            2 => 10 + 3 * lv / 2,
            3 => 3 * lv / 2,
            4 => 12 + 8 * lv / 5,
            5 => 5 * lv,
            _ => 5 + 3 * lv / 2
        };
    }

    internal static byte[] StatRoll(string seed, string originalMonster) => Digest(seed, "stats", originalMonster);

    internal static byte[] StoryRoll(string seed, string originalMonster, bool secondGame) =>
        Digest(seed, secondGame ? "s2-shuffle-difficulty-v2" : "s1-shuffle-difficulty-v2", originalMonster);

    internal static byte StoryLevel(EncounterDifficulty difficulty, int? partyLevel, int original, bool boss, byte roll)
    {
        // Story XP uses this level. Keep ordinary progression tied to the original slot
        // within the user limits. Adaptive play additionally constrains those limits.
        int radius = boss ? 2 : 3;
        var band = difficulty.LevelsFor(partyLevel).Limit(original - radius, original + radius);
        return (byte)RollRange(band, roll);
    }

    internal static int MedianPartyLevel(List<int> living, int fallback)
    {
        if (living.Count == 0) return fallback;
        living.Sort();
        return (living[(living.Count - 1) / 2] + living[living.Count / 2]) / 2;
    }

    internal static ushort StoryStat(ushort original, EncounterRange range, byte roll, bool hp = false) =>
        ScaleStat(original, RollRange(range, roll), hp ? 30000 : 999);

    private static int RollRange(EncounterRange range, byte roll) =>
        range.Minimum + roll * (range.Maximum - range.Minimum + 1) / 256;

    internal static ushort Stat(ushort original, byte roll) =>
        ScaleStat(original, 80 + roll * 41 / 256, ushort.MaxValue);

    private static ushort ScaleStat(ushort original, int percent, int maximum)
    {
        if (original == 0) return 0;
        return (ushort)Math.Clamp((original * percent + 50) / 100, 1, maximum);
    }
}
