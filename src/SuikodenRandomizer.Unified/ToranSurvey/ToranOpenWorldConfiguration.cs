using BepInEx;
using BepInEx.Configuration;
using SuikodenRandomizer.Core.Discovery;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal OpenWorldOptions Options { get; set; } = OpenWorldOptions.Legacy;
    internal bool SpoilerWritten { get; set; }
}

internal sealed partial class AvatarRuntime
{
    partial void WriteOpenWorldSpoiler()
    {
        if (Discovery is not { SpoilerWritten: false } run) return;
        try
        {
            var treasure = TreasureActive ? TreasureProfile : null;
            string path = run.Liberation is { } story
                ? OpenWorldSpoiler.Write(Paths.ConfigPath, Profile, run.Options, treasure, story.Data.Start, story.Data.Flight, story.PannuEnabled)
                : OpenWorldSpoiler.Write(Paths.ConfigPath, Profile, run.Options, treasure, run.Seals.OriginalChests,
                    run.Seals.Travel, run.Seals.ReusableTalisman, run.Seals.FortressLayout, run.Talisman?.WidePlacement == true);
            run.SpoilerWritten = true;
            Trace("OPEN WORLD SPOILER " + path);
        }
        catch (Exception error) { Trace("Optional Open World spoiler unavailable: " + error.Message); }
    }
}

internal static class ToranOpenWorldConfiguration
{
    internal static OpenWorldOptions NewGame { get; private set; } = OpenWorldOptions.Default;

    internal static bool Track { get; private set; }
    internal static string TrackerView { get; private set; } = "standard";
    internal static SealTravel Travel { get; private set; } = SealTravel.Progressive;
    internal static AirshipMap FlightMap { get; private set; } = OpenWorldOptions.DefaultFlightMap;
    internal static bool IsLiberation { get; private set; }
    internal static bool PannuEnabled { get; private set; }
    internal static string Opening { get; private set; } = "gregminster";
    internal static string Flight { get; private set; } = "earned";

    internal static void Configure(ConfigFile config)
    {
        Track = config.Bind("Tracker", "Enabled", true, "Share live progress with PopTracker on this computer.").Value;
        TrackerView = ToranTrackerState.Mode(config.Bind("Tracker", "Mode", "standard", "Tracker visibility: standard, blind or developer (spoilers).").Value);
        const string section = "OpenWorld";
        string objective = config.Bind(section, "Objective", "seals", "Open World goal for this build.").Value;
        IsLiberation = string.Equals(objective, "liberation", StringComparison.OrdinalIgnoreCase);
        Travel = config.Bind(section, "ProgressiveTravel", true, "Start on foot. Turn off for immediate sailing and flight.").Value
            ? SealTravel.Progressive : SealTravel.Free;
        FlightMap = config.Bind(section, "AirshipMap", OpenWorldOptions.DefaultFlightMap,
            "Continuous streams the sharper wrapping world map in HD. Original uses the game's regional maps. Applies to existing campaigns.").Value;
        var defaults = OpenWorldOptions.Default;
        OpenWorldFeatures features = OpenWorldFeatures.None;
        void Toggle(string key, OpenWorldFeatures flag, bool initial, string description)
        {
            if (config.Bind(section, key, initial, description).Value) features |= flag;
        }
        Toggle(nameof(defaults.ShuffleItemShops), OpenWorldFeatures.ItemShops, defaults.ShuffleItemShops, "Shuffle item shop stock.");
        Toggle(nameof(defaults.ShuffleEquipmentShops), OpenWorldFeatures.EquipmentShops, defaults.ShuffleEquipmentShops, "Shuffle equipment shop stock.");
        Toggle(nameof(defaults.ShufflePrices), OpenWorldFeatures.Prices, defaults.ShufflePrices, "Randomize shop prices.");
        Toggle(nameof(defaults.ShuffleRecruits), OpenWorldFeatures.Recruits, defaults.ShuffleRecruits, "Shuffle the fighters met at recruitment locations.");
        Toggle(nameof(defaults.ShuffleRecruitRunes), OpenWorldFeatures.RecruitRunes, defaults.ShuffleRecruitRunes, "Randomize recruits' starting runes.");
        Toggle(nameof(defaults.ShuffleRecruitEquipment), OpenWorldFeatures.RecruitEquipment, defaults.ShuffleRecruitEquipment, "Randomize recruits' starting equipment.");
        Toggle(nameof(defaults.ShuffleRecruitItems), OpenWorldFeatures.RecruitItems, defaults.ShuffleRecruitItems, "Randomize the items recruits carry.");
        Toggle(nameof(defaults.ShuffleRecruitStats), OpenWorldFeatures.RecruitStats, defaults.ShuffleRecruitStats, "Randomize recruits' starting stats.");
        Toggle(nameof(defaults.ShuffleRecruitWeaponLevels), OpenWorldFeatures.RecruitWeaponLevels, defaults.ShuffleRecruitWeaponLevels, "Randomize recruits' starting weapon levels.");
        Toggle(nameof(defaults.ShuffleEnemies), OpenWorldFeatures.Enemies, defaults.ShuffleEnemies, "Shuffle regular battles.");
        Toggle(nameof(defaults.ShuffleBosses), OpenWorldFeatures.Bosses, defaults.ShuffleBosses, "Shuffle supported boss battles.");
        Toggle(nameof(defaults.ShuffleEnemyStats), OpenWorldFeatures.EnemyStats, defaults.ShuffleEnemyStats, "Vary regular enemy levels and stats.");
        Toggle(nameof(defaults.ShuffleBossStats), OpenWorldFeatures.BossStats, defaults.ShuffleBossStats, "Vary boss levels and stats.");
        Toggle(nameof(defaults.ShuffleEnemyDrops), OpenWorldFeatures.EnemyDrops, defaults.ShuffleEnemyDrops, "Randomize which items enemies drop.");
        Toggle(nameof(defaults.ShuffleDropRarity), OpenWorldFeatures.DropRarity, defaults.ShuffleDropRarity, "Randomize the chance of enemy item drops.");
        Toggle(nameof(defaults.GasparInKaku), OpenWorldFeatures.GasparInKaku, defaults.GasparInKaku, "Play Chinchirorin with Gaspar in Kaku.");
        var preferred = config.Bind(section, nameof(defaults.RecruitmentMode),
            IsLiberation ? defaults.RecruitmentMode : OpenWorldOptions.ForNewSevenSeals(defaults.RecruitmentMode),
            IsLiberation ? "FieldExchange, Roster or Nuzlocke. Applies to new runs."
                : "Roster or Nuzlocke (permanent losses). Applies to new Seven Seals runs.").Value;
        var party = IsLiberation ? preferred : OpenWorldOptions.ForNewSevenSeals(preferred);
        var xp = config.Bind(section, nameof(defaults.ExperienceMultiplier), IsLiberation ? defaults.ExperienceMultiplier : 1,
            new ConfigDescription("Battle XP multiplier for a new run.", new AcceptableValueRange<int>(1, 4))).Value;
        var potch = config.Bind(section, nameof(defaults.PotchMultiplier), defaults.PotchMultiplier,
            new ConfigDescription("Battle Potch multiplier for a new run.", new AcceptableValueRange<int>(1, 4))).Value;
        bool matchLevels = config.Bind(section, nameof(defaults.MatchRecruitLevelsToTir), defaults.MatchRecruitLevelsToTir,
            "New recruits join at Tir's current level. Turn off to recruit at level 1.").Value;
        EncounterDifficulty Difficulty(bool boss)
        {
            var standard = boss ? EncounterDifficulty.Bosses : EncounterDifficulty.Enemies;
            var values = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (key, value, minimum, maximum) in EncounterDifficulty.Settings(boss, standard))
                values.Add(key, config.Bind(section, key, value,
                    new ConfigDescription("Encounter difficulty bound for new Seven Seals games.", new AcceptableValueRange<int>(minimum, maximum))).Value);
            bool adaptive = config.Bind(section, EncounterDifficulty.AdaptiveKey(boss), standard.Adaptive,
                "Constrain encounter difficulty relative to the median living active party level at battle start.").Value;
            try { return EncounterDifficulty.Read(boss, adaptive, key => values[key]); }
            catch (ArgumentOutOfRangeException error)
            {
                Unified.UnifiedPlugin.HostLog?.LogWarning("Using Standard " + (boss ? "boss" : "enemy") + " difficulty: " + error.Message);
                return standard;
            }
        }
        EncounterVariety? variety = null;
        bool nearVanilla = false;
        var profile = SevenSealsDifficulty.Original;
        bool graduatedExperience = false;
        if (!IsLiberation)
        {
            profile = config.Bind(section, nameof(defaults.Difficulty), SevenSealsDifficulty.Original,
                "Original, Hard and Expert keep local enemy levels and scale guardians. " +
                $"Above party median level {OpenWorldOptions.EndgameLevel}, bosses and guardians can scale to 99. Custom uses the sliders.").Value;
            if (!Enum.IsDefined(typeof(SevenSealsDifficulty), profile))
            {
                Unified.UnifiedPlugin.HostLog?.LogWarning($"Unknown Seven Seals difficulty {profile}. Using Original for new runs.");
                profile = SevenSealsDifficulty.Original;
            }
            graduatedExperience = config.Bind(section, nameof(defaults.GraduatedExperience), true,
                "Limit early battle XP against higher-level foes before Fortune and the campaign multiplier. Ends at party median level 30.").Value;
            nearVanilla = config.Bind(section, nameof(defaults.NearVanilla), false,
                "Use the Near Vanilla curve with Custom difficulty.").Value;
            bool expandedBosses = config.Bind(section, nameof(defaults.ExpandedBossPool), true,
                "Seven Seals: seven distinct compatible seal wardens and a larger ordinary boss pool. Applies to new runs.").Value;
            variety = expandedBosses ? EncounterVariety.ExpandedBosses : EncounterVariety.None;
        }
        NewGame = new OpenWorldOptions(features, party, xp, potch, matchLevels, Difficulty(false), Difficulty(true), variety,
            nearVanilla: nearVanilla, difficulty: profile, graduatedExperience: graduatedExperience, sevenSealsV12: !IsLiberation,
            extras: IsLiberation ? CampaignExtras.None : OpenWorldOptions.ReadExtras(key => key != nameof(CampaignExtras.MoreBosses) &&
                config.Bind(section, key, OpenWorldOptions.ExtraDefault(key), "Optional variation for new Seven Seals campaigns.").Value));
    }
}
