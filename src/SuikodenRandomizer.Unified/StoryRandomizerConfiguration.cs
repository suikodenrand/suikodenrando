using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.Unified;

internal static class StoryRandomizerConfiguration
{
    internal static StoryRandomizerRules Read(ConfigFile config, bool shuffleChests = false)
    {
        const string section = StoryRandomizerRules.Section;
        var features = OpenWorldFeatures.None;
        foreach (var (key, feature) in StoryRandomizerRules.FeatureKeys)
            if (config.Bind(section, key, false, "Seeded rule for new character randomizer campaigns.").Value)
                features |= feature;
        bool roster = config.Bind(section, StoryRandomizerRules.PermanentLossesKey, false, "Permanent Death for new Shuffle campaigns. Keeps the protagonist in the original role and permanently loses fallen recruits.").Value;
        var range = new ConfigDescription("Reward multiplier for new story campaigns. At 1x Suikoden Fix can supply its own multiplier.",
            new AcceptableValueRange<int>(1, 4));
        int xp = config.Bind(section, "ExperienceMultiplier", 1, range).Value;
        int potch = config.Bind(section, "PotchMultiplier", 1, range).Value;
        var enemies = Difficulty(false);
        var bosses = Difficulty(true);
        return (features & (OpenWorldFeatures.EnemyStats | OpenWorldFeatures.BossStats)) != 0
            ? new(features, roster, xp, potch, shuffleChests, enemies, bosses)
            : new(features, roster, xp, potch, shuffleChests);

        EncounterDifficulty Difficulty(bool boss)
        {
            var standard = EncounterDifficulty.Default(boss, story: true);
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (key, value, minimum, maximum) in EncounterDifficulty.Settings(boss, standard))
                numbers.Add(key, config.Bind(section, key, value, new ConfigDescription(
                    "Difficulty bound for new Shuffle campaigns with level and stat variation enabled.",
                    new AcceptableValueRange<int>(minimum, maximum))).Value);
            bool adaptive = config.Bind(section, EncounterDifficulty.AdaptiveKey(boss), standard.Adaptive,
                "Constrain difficulty relative to the median level of the living active party.").Value;
            try { return EncounterDifficulty.Read(boss, adaptive, key => numbers[key]); }
            catch (ArgumentOutOfRangeException error)
            {
                UnifiedPlugin.HostLog?.LogWarning("Using Standard Shuffle difficulty for " + (boss ? "bosses. " : "ordinary enemies. ") + error.Message);
                return standard;
            }
        }
    }
}
