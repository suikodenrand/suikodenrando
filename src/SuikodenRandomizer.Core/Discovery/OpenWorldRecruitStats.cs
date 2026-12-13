using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.Core.Discovery;

public static class OpenWorldRecruitStats
{
    // The keys are displayed fighters. Shuffling their meeting locations or the
    // order in which the player meets them cannot change their starting stats.
    public static IReadOnlyDictionary<int, int> Assign(string seed, bool shuffle)
    {
        var fighters = CombatCatalog.NormalCombatIds;
        int[] profiles = fighters.ToArray();
        if (shuffle) new SeededShuffle("s1.openworld.recruit-starting-stats.v1", seed).Shuffle(profiles);
        var result = new Dictionary<int, int>(profiles.Length);
        for (int i = 0; i < profiles.Length; i++) result.Add(fighters[i], profiles[i]);
        return result;
    }
}
