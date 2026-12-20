using System;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    internal enum Tier : byte { Ordinary, Veteran, Elite }

    // Use the original location and the incoming species. The same opponent
    // can have several forms in one campaign without a new roll on retry.
    internal static Tier Variant(string seed, bool secondGame, string bank, int row, string species)
    {
        var roll = Digest(seed, secondGame ? "s2-variants-v1" : "s1-variants-v1",
            FormattableString.Invariant($"{bank}/{row}/{species}"));
        return roll[0] switch { < 179 => Tier.Ordinary, < 236 => Tier.Veteran, _ => Tier.Elite };
    }

    internal static int VariantColor(Tier tier) => tier switch
    {
        Tier.Veteran => 0xffb345,
        Tier.Elite => 0xc078ff,
        _ => 0xffffff
    };

    internal static ushort VariantStat(ushort value, Tier tier, bool hp, int limit)
    {
        if (tier == Tier.Ordinary || value == 0) return value;
        int percent = 100 + (int)tier * (hp ? 25 : 10);
        return ScaleStat(value, percent, Math.Max(limit, value));
    }

    internal static int VariantPotch(int potch, Tier tier, int maximum) =>
        potch <= 0 || tier == Tier.Ordinary ? potch :
            Math.Min(maximum, potch + (potch * (int)tier + 1) / 2);

    // S1 get_monster_okane reads even values literally and odd values in
    // hundreds (raw / 10 * 100). Scaling the encoded short can swap formats.
    internal static short FirstVariantPotch(int raw, Tier tier)
    {
        if (raw <= 0 || tier == Tier.Ordinary) return (short)raw;
        int original = (raw & 1) == 0 ? raw : raw / 10 * 100;
        if (original == 0) return (short)raw;
        int amount = VariantPotch(original, tier, 327600);
        // Round up to a representable amount. All large retail awards are
        // already exact hundreds, and small ones round by at most one potch.
        return (short)(amount < short.MaxValue ? (amount + 1) & ~1 : (amount + 99) / 100 * 10 + 1);
    }

    // Adjust rare chance slots only, after the campaign's original rolls.
    internal static byte VariantRate(byte rate, Tier tier) =>
        rate is > 0 and <= 5 ? (byte)(rate + (rate * (int)tier + 1) / 2) : rate;

    // S1 chooses one of three slots before the percent roll. The reviewed
    // solo bosses have no rare slot by default. Where the rolled table
    // still has none, use one empty slot for a 2% / 4% overall orb chance.
    internal static void FirstVariantDrops(string seed, string monster, byte[] pairs, Tier tier, bool canAdd)
    {
        if (tier == Tier.Ordinary || pairs.Length != 6) return;
        int vacant = -1;
        for (int j = 0; j < pairs.Length; j += 2)
        {
            if (pairs[j] == 0)
            {
                if (vacant < 0 && pairs[j + 1] == 0) vacant = j;
                continue;
            }
            byte rate = pairs[j + 1];
            if (rate is <= 5 or >= 100) canAdd = false;
            pairs[j + 1] = VariantRate(rate, tier);
        }
        if (!canAdd || vacant < 0 || !IsCompatibleBoss(MonsterBank(monster), true)) return;
        // Existing chance drops only. Never borrow a quest reward.
        ReadOnlySpan<byte> orbs = [66, 135, 153, 164];
        int first = Digest(seed, "s1-boss-orb-v1", monster)[0] % orbs.Length;
        for (int n = 0; n < orbs.Length; n++)
        {
            byte item = orbs[(first + n) % orbs.Length];
            if (item == pairs[0] || item == pairs[2] || item == pairs[4]) continue;
            pairs[vacant] = item;
            pairs[vacant + 1] = (byte)(6 * (int)tier);
            break;
        }
    }

    // These are battle-local changes. Do not add a new save rule, tier roll or seed domain.
    internal static bool RegionalShuffle(OpenWorldOptions rules) =>
        rules.StoryProfiles && rules.UsesProfileStats && rules.RecruitmentMode != OpenWorldRecruitmentMode.Nuzlocke;

    // Protect only credited regular variants. Fade from full protection at +5
    // to the native table at +10, leaving stronger enemies and ordinary XP alone.
    internal static int ProtectedContribution(int amount, int floor, int gap, Tier tier)
    {
        if (tier == Tier.Ordinary || gap is < 1 or >= 10 || floor <= amount) return amount;
        return amount + (int)(((long)floor - amount) * Math.Min(5, 10 - gap) / 5);
    }

    internal static int ProtectedAward(int award, int participants, long total, long weight,
        long adjusted, long adjustedWeight, int ceiling, int maxFortune)
    {
        if (adjusted > total && adjusted <= int.MaxValue && total is > 0 and <= int.MaxValue &&
            participants is >= 1 and <= 6 && award > 0)
        {
            int basis = Math.Max(5, (int)total / participants);
            int fortune = award / basis;
            // Rebuild the game's integer split only for recognized native awards.
            if (award % basis == 0 && fortune is 1 or 2 or 4 or 8 && fortune <= maxFortune)
            {
                award = (int)Math.Min(ceiling, (long)Math.Max(5, (int)adjusted / participants) * fortune);
                total = adjusted;
                weight = adjustedWeight;
            }
        }
        return VariantExperience(award, total, weight);
    }

    internal static int TableIndex(int targetLevel, int fighterLevel) =>
        Math.Clamp(targetLevel - fighterLevel, -14, 15) + 14;

    internal static int VariantExperience(int award, long total, long bonusWeight)
    {
        if (award <= 0 || total is <= 0 or > int.MaxValue || bonusWeight <= 0 || bonusWeight > total * 2) return award;
        // 25% / 50% of the native XP contribution of credited variants only.
        long extra = ((long)award * bonusWeight + total * 2) / (total * 4);
        return (int)Math.Min(int.MaxValue, award + Math.Max(1L, extra));
    }

    internal static int Ceiling(int highest, int median, int fighter)
    {
        if (median is < 1 or >= 30 || highest <= median) return int.MaxValue;
        return 1000 + 250 * Math.Min(4, highest - median) + 500 * Math.Max(0, median - 20)
            + 1000 * Math.Max(0, median - fighter);
    }

    internal static int HpLimit(OpenWorldOptions rules, bool boss, int? median, bool secondGame)
    {
        int cap = boss && rules.ScalesEndgameBosses && median is > OpenWorldOptions.EndgameLevel
            ? EncounterDifficulty.EndgameBossHpLimit(rules.Difficulty) : EncounterDifficulty.BaseHpLimit;
        // S2 stores combat HP in PM_DATA.hp (signed short), despite the
        // unsigned asset field. Never pass an out-of-range value to battle.
        return secondGame ? Math.Min(short.MaxValue, cap) : cap;
    }

    internal static Strength SecondProfile(OpenWorldOptions rules, string seed, string monster, byte level,
        ushort hp, ushort[] values, bool boss, int? median)
    {
        if (!rules.UsesProfileStats || values.Length != 7) throw new ArgumentException("Invalid S2 profile or attributes.");
        ushort[] stats = [hp, .. values];
        var rolls = Digest(seed, "s2-profile-v1", monster);
        var range = EncounterDifficulty.ProfilePercent(rules.Difficulty, boss, rules.WiderStats);
        int target = boss && rules.ScalesEndgameBosses && median is > OpenWorldOptions.EndgameLevel
            ? Math.Min(99, median.Value + Math.Max(0, level - OpenWorldOptions.EndgameLevel)) : level;
        // S2 native order is POW, MAG, DEF, MDEF, AGI, SPD, LUK. Map defensive
        // and speed growth to their S1 equivalents. Leave both attacks alone.
        ReadOnlySpan<int> equivalent = [0, 1, 5, 3, 3, 2, 4, 6];
        for (int i = 0; i < stats.Length; i++)
        {
            if (i is 1 or 2 || stats[i] == 0) continue;
            int cap = i == 0 ? HpLimit(rules, boss, median, true) : 999;
            int growth = StatBase(equivalent[i], target, true) - StatBase(equivalent[i], level, true);
            ushort baseline = (ushort)Math.Min(i == 0 ? EncounterDifficulty.BaseHpLimit : 999, stats[i] + growth);
            stats[i] = ScaleStat(baseline, TraitPercent(rolls, i, range), cap);
        }
        return new((byte)target, stats);
    }
}
