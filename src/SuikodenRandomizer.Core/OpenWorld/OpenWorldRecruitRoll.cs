using System;

namespace SuikodenRandomizer.Core.OpenWorld;

/// <summary>Independent deterministic rolls for one fighter's starting gear, rune, weapon or supplies.</summary>
public sealed class OpenWorldRecruitRoll
{
    private readonly SeededShuffle _random;

    public OpenWorldRecruitRoll(string seed, int fighterId, string field)
    {
        _random = new SeededShuffle(FormattableString.Invariant($"s1.openworld.recruit.v1.{fighterId}.{field}"), seed);
    }

    public int Next(int exclusiveMaximum) => _random.Next(exclusiveMaximum);
}
