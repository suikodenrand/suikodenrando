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
        bool roster = config.Bind(section, StoryRandomizerRules.PermanentLossesKey, false,
            "Permanent Death for new Shuffle campaigns. The hero keeps their original role. The Suikoden I Permanent Death profile starts at Toran Castle after naming it.").Value;
        var range = new ConfigDescription("Reward multiplier for new story campaigns. At 1x Suikoden Fix can supply its own multiplier.",
            new AcceptableValueRange<int>(1, 4));
        int xp = config.Bind(section, "ExperienceMultiplier", 1, range).Value;
        int potch = config.Bind(section, "PotchMultiplier", 1, range).Value;
        var enemies = Difficulty(false);
        var bosses = Difficulty(true);
        bool manual = (features & (OpenWorldFeatures.EnemyStats | OpenWorldFeatures.BossStats)) != 0;
        var profile = config.Bind(section, "Difficulty", manual ? SevenSealsDifficulty.Custom : SevenSealsDifficulty.Original,
            "Shuffle only. Original, Hard and Expert keep local levels and native attacks. Custom uses manual controls.").Value;
        if (!Enum.IsDefined(typeof(SevenSealsDifficulty), profile))
            profile = manual ? SevenSealsDifficulty.Custom : SevenSealsDifficulty.Original;
        bool graduated = config.Bind(section, "GraduatedExperience", false,
            "Optional early ceiling on XP from higher-level opponents. Ends at living party median 30.").Value;
        var extras = OpenWorldOptions.ReadExtras(key =>
            config.Bind(section, key, OpenWorldOptions.ExtraDefault(key), "Optional variation for new Shuffle campaigns.").Value);
        bool scale = config.Bind(section, "EndgameBossScaling", false,
            "Scale supported bosses above living party median level 60 on Original, Hard or Expert. New games only.").Value;
        return new(features, roster, xp, potch, shuffleChests, enemies, bosses, profile, graduated, extras, scale,
            config.Bind(section, "UseHeroBaseStats", false, "Use each replacement's base stats when rebuilding a hero swap. New games already use those bases.").Value,
            config.Bind(section, "ShuffleHeroStats", false, "Roll the protagonist's stats from the seed, including both sides of a swap. Takes priority over replacement bases.").Value);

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
