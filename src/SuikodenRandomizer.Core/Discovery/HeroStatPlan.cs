using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.Discovery;

// A separate stream keeps the ordinary recruit permutation and the character
// assignment identical when either hero option changes. Never copy a live kit.
public sealed class HeroStatPlan
{
    public int Growth { get; }
    public IReadOnlyList<int> Starts { get; }
    public bool Independent { get; }

    private HeroStatPlan(int[] starts, int growth, bool independent)
    {
        Starts = Array.AsReadOnly(starts);
        Growth = growth;
        Independent = independent;
    }

    public static int Hero(int game) => game switch
    {
        1 => CombatCatalog.TirId,
        2 => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(game))
    };

    public static HeroStatPlan? Create(StoryRandomizerRules rules, string seed, int game, int role, int donor, IReadOnlyList<int> ids)
    {
        int hero = Hero(game);
        if (role != hero && donor != hero) return null;
        int count = game == 1 ? 7 : 8;
        if (!rules.ShuffleHeroStats)
            return rules.UseHeroBaseStats && role != donor
                ? new HeroStatPlan(Enumerable.Repeat(donor, count).ToArray(), donor, false) : null;

        int Pick(int column)
        {
            // Keep S2's exceptional HP bands separate, including for whole rows.
            int[] pool = ids.Where(id => id != donor && (game != 2 || column != 0 ||
                RecruitVariation.HpGroup(id) == RecruitVariation.HpGroup(donor))).OrderBy(id => id).ToArray();
            if (pool.Length == 0) return donor;
            var random = new SeededShuffle(FormattableString.Invariant($"s{game}.hero.stats.v1.{donor}.{column}"), seed);
            return pool[random.Next(pool.Length)];
        }
        bool independent = (rules.Options.Extras & CampaignExtras.IndependentRecruitStats) != 0;
        var sources = Enumerable.Repeat(Pick(0), count).ToArray();
        if (independent)
            for (int i = 1; i < count; i++) sources[i] = Pick(i);
        return new HeroStatPlan(sources, rules.Options.ShuffleRecruitGrowth ? Pick(-1) : donor, independent);
    }
}
