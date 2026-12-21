using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.Discovery;

/// <summary>
/// Source fighter IDs for the optional recruit rules. Use normal combat IDs only,
/// indexed by the displayed fighter, independent of where or when they join.
/// </summary>
public static class RecruitVariation
{
    // Use whole native growth rows. S2 packs several growth codes into four bytes
    // and defines special level breakpoints. Leave those tables and formulas intact.
    public static IReadOnlyDictionary<int, int> Growth(string seed, int game, IReadOnlyList<int> fighterIds)
    {
        ValidateGame(game);
        int[] fighters = fighterIds.OrderBy(id => id).ToArray();
        int[] sources = (int[])fighters.Clone();
        new SeededShuffle(FormattableString.Invariant($"s{game}.recruit.growth.v1"), seed).Shuffle(sources);
        var plan = new Dictionary<int, int>(fighters.Length);
        for (int i = 0; i < fighters.Length; i++) plan.Add(fighters[i], sources[i]);
        return plan;
    }

    // HP first, then attributes in engine order. A separate permutation per
    // column preserves the actual range and frequency of every native value.
    // S1 supplies fresh level-one rows. S2 imports can already be leveled.
    public static IReadOnlyDictionary<int, int[]> Independent(string seed, int game, IReadOnlyList<int> fighterIds,
        Func<int, int>? level = null)
    {
        ValidateGame(game);
        int count = game == 1 ? 7 : 8;
        int[] fighters = fighterIds.OrderBy(id => id).ToArray();
        var plan = fighters.ToDictionary(id => id, _ => new int[count]);
        foreach (var tier in fighters.GroupBy(id => level?.Invoke(id) ?? 1))
        {
            for (int column = 0; column < count; column++)
            {
                foreach (var group in tier.GroupBy(id => game == 2 && column == 0 ? HpGroup(id) : 0))
                {
                    int[] ids = group.ToArray();
                    int[] sources = (int[])ids.Clone();
                    string domain = FormattableString.Invariant($"s{game}.recruit.attribute.v1.{tier.Key}.{column}.{group.Key}");
                    new SeededShuffle(domain, seed).Shuffle(sources);
                    for (int i = 0; i < ids.Length; i++) plan[ids[i]][column] = sources[i];
                }
            }
        }
        return plan;
    }

    // In the supported S2 table, large allies start at 50/70 HP, Wakaba and
    // Long Chan-Chan at 200/240. Keep each of those ranges in its own pool.
    internal static int HpGroup(int id) => id switch
    {
        49 or 50 or 72 or 74 => 1,
        68 or 69 => 2,
        _ => 0
    };

    private static void ValidateGame(int game)
    {
        if (game is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(game));
    }
}
