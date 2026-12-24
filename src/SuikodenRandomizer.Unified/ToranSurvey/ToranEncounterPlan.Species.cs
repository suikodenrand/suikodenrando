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
        bool regional = second && !boss && RegionalShuffle(rules);
        for (int i = 0; i < stats.Length; i++)
        {
            bool magic = i == (second ? 2 : 5);
            bool attack = i == 1 || magic;
            int percent = attack ? 100 : TraitPercent(traits, i, range);
            int limit = i == 0 ? HpLimit(rules, boss, median, second) : 999;
            stats[i] = regional && i is 0 or 3 or 4
                ? SecondDurability(stats[i], nativeLevel, target, i, percent, limit)
                : SpeciesValue(stats[i], nativeLevel, target, i, second, boss, percent, limit);
        }
        return stats;
    }

    // Smooth the extremes of the replacement's own growth before assigning
    // difficulty and tier. These are broad trends in ordinary S2 encounters.
    // No original occupant, party level, equipment or story flag enters here.
    private static ushort SecondDurability(ushort value, int nativeLevel, int level, int stat, int percent, int limit)
    {
        if (value == 0) return 0;
        // HD regular encounters rise sharply at the last palace. Measure
        // species HP relative to the same curve at both ends of the move.
        static int TypicalHp(int at) => at switch
        {
            1 => 10,
            2 => 25,
            3 => 34,
            4 => 40,
            <= 10 => 10 * at - 2,
            <= 35 => 98 + 4 * (at - 10),
            <= 50 => 198 + 5 * (at - 35),
            <= 53 => 273 + 25 * (at - 50),
            <= 56 => 348 + 50 * (at - 53),
            <= 58 => 498 + 400 * (at - 56),
            _ => 1298 + 20 * (at - 58)
        };
        int typical = stat switch
        {
            3 => 4 + 8 * level / 5,
            4 => 2 + 2 * level,
            _ => TypicalHp(level)
        };
        long source = stat == 0 ? TypicalHp(nativeLevel) : Growth(nativeLevel, stat, true, false);
        long projected = 100L * value * (stat == 0 ? typical : Growth(level, stat, true, false));
        long reference = typical * source;
        // Keep 65–145% of typical HP untouched, then keep a quarter of
        // the excess. Allow a wider range for frail or armored species.
        long near = Math.Clamp(projected, (stat == 0 ? 65 : 50) * reference, 145 * reference);
        long adjusted = Math.Clamp(projected + 3 * near, (stat == 0 ? 200 : 100) * reference, 720 * reference);
        long divisor = 40000 * source;
        int cap = stat == 0 ? limit : Math.Min(limit, SpeciesLimit(level, stat, true, false));
        return (ushort)Math.Clamp((adjusted * percent + divisor / 2) / divisor, 1L, cap);
    }

    internal readonly record struct EnemyBoost(int Physical, int Magic, int Other)
    {
        // S1 uses STR and MAG directly. Index 0 is HP, followed by noryoku.
        // Do not also increase a move or multiply the resulting damage.
        internal ushort FirstStat(ushort value, int index, int level) => index switch
        {
            1 => Increase(value, level, true, firstGame: true),
            5 => Increase(value, level, false),
            _ => ScaleStat(value, 100 + Other, index == 0 ? EncounterDifficulty.BaseHpLimit : 999)
        };

        // S2 CalcMonsterDamage uses the physical move's own power, or the sum
        // of spell power and MAG. Apply each bonus once to each contributing term.
        internal ushort Apply(ushort hp, Span<ushort> attributes, int level)
        {
            if (this == default) return hp;
            attributes[0] = Increase(attributes[0], level, true);
            attributes[1] = Increase(attributes[1], level, false);
            for (int i = 2; i < attributes.Length; i++)
                attributes[i] = ScaleStat(attributes[i], 100 + Other, 999);
            return ScaleStat(hp, 100 + Other, EncounterDifficulty.BaseHpLimit);
        }

        internal ushort Increase(ushort value, int level, bool physical, bool special = false, bool firstGame = false)
        {
            int bonus = physical ? Physical : Magic;
            if (bonus == 0 || value == 0) return value;
            // Let ordinary early attacks and spells use their seeded bonuses.
            // Limit outliers and keep a tighter budget on physical specials.
            int budget = level * (physical ? special ? 3 : 4 : 2);
            budget += 3 * Math.Max(0, level - 10);
            int extra = Math.Min(budget, (value * bonus + 50) / 100);
            // Leave stronger native attacks alone. S1 STR follows the regular
            // species limit with two extra points of room. S2 move power has
            // a different scale and still tops out at 29 at level 3.
            if (physical && level < 20)
            {
                int ceiling = firstGame ? SpeciesLimit(level, 1, false, false) + 2 : 11 + 6 * level;
                ceiling += 6 * Math.Max(0, level - 10);
                int room = Math.Max(0, ceiling - value);
                // Allow 75–100% of the remaining room as the physical roll
                // rises from 20 to 40. Round up to avoid losing the last point.
                extra = Math.Min(extra, (room * (40 + Physical) + 79) / 80);
            }
            return (ushort)Math.Min(Math.Max(999, (int)value), value + extra);
        }

        internal ushort Move(ushort value, int level, byte type, ushort flags, bool limited)
        {
            bool physical = (flags & 0x10) != 0;
            if (!physical && (flags & 0x20) == 0) return value;
            return Increase(value, level, physical, type != 1 || limited);
        }
    }

    internal static EnemyBoost EnemyBonuses(OpenWorldOptions rules, string seed, string actor, bool boss, bool second)
    {
        if (boss || !RegionalShuffle(rules) || rules.Difficulty == SevenSealsDifficulty.Original) return default;
        var roll = Digest(seed, second ? "s2-regular-offense-v1" : "s1-regular-offense-v1", actor);
        var (physical, magic, other) = EncounterDifficulty.ShuffleEnemyBonuses(rules.Difficulty);
        return new(Between(roll, 0, physical.Minimum, physical.Maximum + 1),
            Between(roll, 2, magic.Minimum, magic.Maximum + 1), other);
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
