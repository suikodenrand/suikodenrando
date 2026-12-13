using System;

namespace SuikodenRandomizer.Core.Suikoden2;

public sealed class Gsd2RecruitRoll
{
    private readonly SeededShuffle _random;

    public Gsd2RecruitRoll(string seed, int donor, string field)
    {
        _random = new SeededShuffle(FormattableString.Invariant($"s2.story.recruit.v1.{donor}.{field}"), seed);
    }

    public int Next(int count) => _random.Next(count);
}
