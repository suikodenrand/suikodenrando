using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.Suikoden2;

public sealed class Gsd2RecruitRoll
{
    private readonly SeededShuffle _random;

    public Gsd2RecruitRoll(string seed, int donor, string field)
    {
        _random = new SeededShuffle(FormattableString.Invariant($"s2.story.recruit.v1.{donor}.{field}"), seed);
    }

    public static int WeaponLevel(string seed, int donor) => 1 + new Gsd2RecruitRoll(seed, donor, "weapon").Next(16);

    // 1–5 are healing and status supplies. 6–20 are ordinary spell scrolls.
    // Higher rows include permanent stat boosts and event items. The high nibble
    // of a slot's use count identifies non-consumables and fixed accessories.
    public static byte Supply(string seed, int donor, int ordinal, bool expanded)
    {
        if ((uint)ordinal >= 3) throw new ArgumentOutOfRangeException(nameof(ordinal));
        var roll = new Gsd2RecruitRoll(seed, donor, expanded ? "items-expanded" : "items");
        int id = 0;
        for (int i = 0; i <= ordinal; i++) id = 1 + roll.Next(expanded ? 20 : 5);
        return (byte)id;
    }

    // Zero means keep the native slot untouched. Old campaigns retain their
    // original five-item pool, eligible pockets and order of random draws.
    public static byte[] SupplyPlan(string seed, int donor, byte[] items, byte[] uses, bool expanded, int fixedPockets)
    {
        if (items?.Length != 3 || uses?.Length != 3 || (uint)fixedPockets > 3)
            throw new ArgumentException("Invalid Suikoden II recruit pockets.");
        var result = new byte[3];
        int free = -1;
        int ordinal = 0;
        for (int slot = expanded ? fixedPockets : 0; slot < result.Length; slot++)
        {
            if (uses[slot] >= 0x10) continue;
            if (items[slot] >= 1 && items[slot] <= (expanded ? 20 : 5))
                result[slot] = Supply(seed, donor, ordinal++, expanded);
            else if (free < 0 && items[slot] == 0 && uses[slot] == 0)
                free = slot;
        }
        if (ordinal == 0 && free >= 0) result[free] = Supply(seed, donor, 0, expanded);
        return result;
    }

    public static Dictionary<int, int> StartingStats(string seed, Func<int, int> level)
    {
        // Native imports may already have leveled individual fighters. Swap complete
        // stat profiles (including native MP charges) only within the same level.
        var assignments = new Dictionary<int, int>();
        foreach (var group in Gsd2CharacterCatalog.NormalCombatIds.GroupBy(level))
        {
            var ids = group.ToArray();
            var shuffled = (int[])ids.Clone();
            var roll = new Gsd2RecruitRoll(seed, group.Key, "stat-profiles");
            for (int index = ids.Length - 1; index > 0; index--)
            {
                int other = roll.Next(index + 1);
                (shuffled[index], shuffled[other]) = (shuffled[other], shuffled[index]);
            }
            for (int index = 0; index < ids.Length; index++) assignments.Add(ids[index], shuffled[index]);
        }
        return assignments;
    }

    public int Next(int count) => _random.Next(count);
}
