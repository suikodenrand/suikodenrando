using System;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    // Use the actor's original data at its native level. Only the destination level
    // comes from the encounter. Never chain through a previously scaled definition.
    // Indices include HP at zero and then follow the game's own attribute layout.
    internal static ushort[] SpeciesStats(OpenWorldOptions rules, string seed, string actor,
        int nativeLevel, int target, ushort hp, ushort[] attributes, bool second, bool boss, int? median)
    {
        if (attributes.Length != (second ? 7 : 6) || nativeLevel is < 1 or > 99 || target is < 1 or > 99)
            throw new ArgumentException("Invalid Shuffle enemy definition.");
        ushort[] stats = [hp, .. attributes];
        var traits = Digest(seed, second ? "s2-profile-v1" : "balance-v5-traits-0", actor);
        var range = EncounterDifficulty.ProfilePercent(rules.Difficulty, boss, rules.WiderStats);
        for (int i = 0; i < stats.Length; i++)
        {
            bool magic = i == (second ? 2 : 5);
            bool attack = i == 1 || magic;
            int percent = attack ? 100 : TraitPercent(traits, i, range);
            int limit = i == 0 ? HpLimit(rules, boss, median, second) : 999;
            stats[i] = SpeciesValue(stats[i], nativeLevel, target, i, second, boss, percent, limit);
        }
        return stats;
    }

    // S2 physical damage subtracts DEF from the move's own power. Type 2 includes
    // physical specials as well as spells. The native damage branch uses flag 0x10.
    internal static ushort MovePower(ushort value, int nativeLevel, int target, bool boss, byte attackType, ushort flags)
    {
        ushort baseline = SpeciesValue(value, nativeLevel, target, attackType == 1 ? 1 : 2, true, boss, 100, 999);
        if (boss || value == 0 || target >= 14 || (flags & 0x10) == 0) return baseline;

        // The early game has a higher power per level. Scale the donor's own
        // move along that curve, without borrowing a local enemy's attributes.
        // The curve rejoins the ordinary 5-per-level reference at level 14.
        static int Reference(int level)
        {
            ReadOnlySpan<byte> early = [0, 10, 18, 21, 34, 38, 40, 42, 48, 54, 60, 62, 65, 67];
            return level < early.Length ? early[level] : 5 * level;
        }

        int linear = (value * target + nativeLevel / 2) / nativeLevel;
        int source = Reference(nativeLevel);
        int adjusted = target < nativeLevel ? (value * Reference(target) + source / 2) / source : linear;

        // Limit the increase to the early physical range. Leave one fifth of
        // the gap to the ceiling so strong attacks retain different powers.
        // The last ceiling meets the existing level 14 special limit of 57.
        ReadOnlySpan<byte> ceilings = [0, 10, 18, 25, 32, 39, 42, 45, 49, 52, 54, 55, 56, 57];
        int ceiling = ceilings[target];
        int bounded = Math.Min(ceiling, (4 * ceiling + linear + 2) / 5);
        return (ushort)Math.Max(baseline, Math.Min(adjusted, bounded));
    }

    private static ushort SpeciesValue(ushort value, int nativeLevel, int target, int stat,
        bool second, bool boss, int percent, int limit)
    {
        if (value == 0) return 0;
        long original = Growth(nativeLevel, stat, second, boss);
        long next = Growth(target, stat, second, boss);
        // Apply the profile once, before variants. Keep zeros and avoid double rounding.
        long denominator = original * 100;
        long scaled = ((long)value * next * percent + denominator / 2) / denominator;
        int cap = Math.Min(limit, SpeciesLimit(target, stat, second, boss));
        return (ushort)Math.Clamp(scaled, 1L, cap);
    }

    // The regular pools have roughly linear offense. Low-level speed, dexterity,
    // luck and S2 HP have a positive starting value. Boss HP and attack use
    // separate piecewise growth through the early, middle and late solo fights.
    private static int Growth(int level, int stat, bool second, bool boss)
    {
        if (boss && stat == 0)
            return second ? BossCurve(level, true, 2500, 5000, 8500) : BossCurve(level, false, 350, 3400, 8000);
        if (boss && stat == 1)
            return second ? BossCurve(level, true, 75, 165, 340) : BossCurve(level, false, 45, 165, 480);
        if (boss && stat == (second ? 2 : 5))
            return second ? BossCurve(level, true, 35, 65, 130) : BossCurve(level, false, 25, 110, 380);
        if (stat == 0) return level + (second ? 4 : 1);
        if (second ? stat is 5 or 6 or 7 : stat is 2 or 4 or 6) return level + 6;
        return level;
    }

    private static int BossCurve(int level, bool second, int early, int middle, int late)
    {
        int a = second ? 25 : 12, b = second ? 40 : 30, c = second ? 56 : 60;
        if (level <= a) return Math.Max(1, level * early / a);
        if (level <= b) return early + (level - a) * (middle - early) / (b - a);
        return middle + (level - b) * (late - middle) / (c - b);
    }

    // Limits depend only on the displayed level and combat class. In particular,
    // a caster's power is independent of the original occupant's magic stat.
    private static int SpeciesLimit(int level, int stat, bool second, bool boss)
    {
        if (stat == 0) return boss ? 65535 : 24 * level + 40;
        if (stat == 1)
            return boss ? (second ? BossCurve(level, true, 90, 215, 425) : BossCurve(level, false, 55, 185, 550))
                : (second ? 7 : 9) * level + 4;
        if (stat == (second ? 2 : 5))
            return boss ? (second ? BossCurve(level, true, 50, 95, 180) : BossCurve(level, false, 35, 130, 440))
                : (second ? 4 : 5) * level + 1;
        if (stat == 3) return boss && !second ? BossCurve(level, false, 12, 40, 130) : 3 * level + 4;
        return 4 * level + 18;
    }
}
