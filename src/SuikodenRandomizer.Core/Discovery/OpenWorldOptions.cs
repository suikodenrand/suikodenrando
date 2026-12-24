using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SuikodenRandomizer.Core.Discovery;

// A launcher preference. It does not change the seed or the rules bound to a save.
public enum AirshipMap { Original, Continuous }

public enum OpenWorldRecruitmentMode { FieldExchange, Roster, Nuzlocke }

// Stored separately from the original 16-bit features. A missing extension always
// means the old rolls, even when today's launcher has every option checked.
[Flags]
public enum CampaignExtras
{
    None = 0,
    ShuffleRecruitGrowth = 1,
    IndependentRecruitStats = 2,
    ExpandedRecruitItems = 4,
    MixedFormations = 8,
    WiderStats = 16,
    EnemyVariants = 32,
    BossVariants = 64,
    MoreBosses = 128,
    VariantAbilities = 256
}

public enum SevenSealsDifficulty { Original, Hard, Expert, Custom }

// Separate from the historical 16-bit feature mask. Null is the legacy
// encounter layout; an explicit None is a new campaign with both options off.
[Flags]
public enum EncounterVariety { None = 0, ExpandedBosses = 1, LegacyReserved = 2, LegacyCombined = ExpandedBosses | LegacyReserved }

public readonly struct EncounterRange(int minimum, int maximum)
{
    public int Minimum { get; } = minimum;
    public int Maximum { get; } = maximum;

    // When the two ranges do not overlap, use the closest permitted endpoint.
    public EncounterRange Limit(int minimum, int maximum) =>
        new(Math.Clamp(minimum, Minimum, Maximum), Math.Clamp(maximum, Minimum, Maximum));
}

public sealed class EncounterDifficulty
{
    public const int BaseHpLimit = 30000;
    public static int EndgameBossHpLimit(SevenSealsDifficulty profile) =>
        BaseHpLimit * ProfilePercent(profile, true).Maximum / 100;

    // These percentages apply to the local stats or to the v9 guardian roll.
    // Custom campaigns continue to read the explicit level and stat sliders.
    public static EncounterRange ProfilePercent(SevenSealsDifficulty profile, bool boss) => profile switch
    {
        SevenSealsDifficulty.Original => new(100, 100),
        SevenSealsDifficulty.Hard => boss ? new(108, 118) : new(105, 115),
        SevenSealsDifficulty.Expert => boss ? new(120, 130) : new(115, 125),
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    public static EncounterRange ProfilePercent(SevenSealsDifficulty profile, bool boss, bool wider)
    {
        var range = ProfilePercent(profile, boss);
        return wider ? new(range.Minimum - 15, range.Maximum + 15) : range;
    }

    // Regular Shuffle encounters in either game. Power uses the level-adjusted attack.
    // The other bonus applies to the existing profile roll before variant rank.
    public static (EncounterRange Physical, EncounterRange Magic, int Other) ShuffleEnemyBonuses(SevenSealsDifficulty profile) =>
        profile switch
        {
            SevenSealsDifficulty.Hard => (new(20, 30), new(15, 25), 10),
            SevenSealsDifficulty.Expert => (new(30, 40), new(25, 35), 20),
            _ => default
        };

    public static EncounterDifficulty RelaxedEnemies { get; } = new(true, new(1, 55), new(75, 105), new(-1, 1), new(-15, 0));
    public static EncounterDifficulty RelaxedBosses { get; } = new(true, new(5, 65), new(75, 110), new(-2, 2), new(-15, 0));
    public static EncounterDifficulty Enemies { get; } = new(true, new(1, 65), new(85, 125), new(0, 2), new(-5, 10));
    public static EncounterDifficulty Bosses { get; } = new(true, new(7, 75), new(85, 140), new(0, 4), new(-5, 12));
    public static EncounterDifficulty ChallengeEnemies { get; } = new(true, new(1, 85), new(95, 135), new(1, 3), new(2, 15));
    public static EncounterDifficulty ChallengeBosses { get; } = new(true, new(9, 90), new(95, 145), new(1, 5), new(3, 15));
    public static EncounterDifficulty StoryEnemies { get; } = new(false, new(1, 99), new(85, 115), new(-6, 6), new(-15, 15));
    public static EncounterDifficulty StoryBosses { get; } = new(false, new(1, 99), new(90, 115), new(-3, 8), new(-10, 15));
    public const int MinLevel = 1, MaxLevel = 99, MinStat = 65, MaxStat = 255;

    public bool Adaptive { get; }
    public EncounterRange Level { get; }
    public EncounterRange Stat { get; }
    public EncounterRange AdaptiveLevel { get; }
    public EncounterRange AdaptiveStat { get; }

    public EncounterDifficulty(bool adaptive, EncounterRange level, EncounterRange stat,
        EncounterRange adaptiveLevel, EncounterRange adaptiveStat)
    {
        Adaptive = adaptive;
        Level = Validate(level, MinLevel, MaxLevel, nameof(level));
        Stat = Validate(stat, MinStat, MaxStat, nameof(stat));
        AdaptiveLevel = Validate(adaptiveLevel, -98, 98, nameof(adaptiveLevel));
        AdaptiveStat = Validate(adaptiveStat, MinStat - 100, MaxStat - 100, nameof(adaptiveStat));
    }

    private static EncounterRange Validate(EncounterRange range, int minimum, int maximum, string parameter)
    {
        if (range.Minimum < minimum || range.Maximum > maximum || range.Minimum > range.Maximum)
            throw new ArgumentOutOfRangeException(parameter, "The minimum must be at or below the maximum and both must be within the permitted limits.");
        return range;
    }

    public EncounterRange LevelsFor(int? partyLevel) => Adaptive && partyLevel is int level
        ? Level.Limit(level + AdaptiveLevel.Minimum, level + AdaptiveLevel.Maximum) : Level;

    public EncounterRange StatsFor(int? partyLevel) => Adaptive && partyLevel.HasValue
        ? Stat.Limit(100 + AdaptiveStat.Minimum, 100 + AdaptiveStat.Maximum) : Stat;

    public static EncounterDifficulty Default(bool boss, bool story) =>
        story ? (boss ? StoryBosses : StoryEnemies) : (boss ? Bosses : Enemies);

    // Adaptive toggles select which bounds apply in battle. They do not change the preset.
    public static bool IsChallenge(EncounterDifficulty enemies, EncounterDifficulty bosses) =>
        enemies.SameBounds(ChallengeEnemies) && bosses.SameBounds(ChallengeBosses);

    private bool SameBounds(EncounterDifficulty other) =>
        Level.Equals(other.Level) && Stat.Equals(other.Stat) &&
        AdaptiveLevel.Equals(other.AdaptiveLevel) && AdaptiveStat.Equals(other.AdaptiveStat);

    public static string AdaptiveKey(bool boss) => (boss ? "Boss" : "Enemy") + "Adaptive";

    public static IEnumerable<(string Key, int Default, int Minimum, int Maximum)> Settings(bool boss) =>
        Settings(boss, boss ? Bosses : Enemies);

    public static IEnumerable<(string Key, int Value, int Minimum, int Maximum)> Settings(bool boss, EncounterDifficulty rules)
    {
        string prefix = boss ? "Boss" : "Enemy";
        foreach (var (suffix, defaults, minimum, maximum) in new[]
        {
            ("Level", rules.Level, MinLevel, MaxLevel),
            ("Stat", rules.Stat, MinStat, MaxStat),
            ("AdaptiveLevel", rules.AdaptiveLevel, -98, 98),
            ("AdaptiveStat", rules.AdaptiveStat, MinStat - 100, MaxStat - 100)
        })
        {
            yield return (prefix + suffix + "Min", defaults.Minimum, minimum, maximum);
            yield return (prefix + suffix + "Max", defaults.Maximum, minimum, maximum);
        }
    }

    public static EncounterDifficulty Read(bool boss, bool adaptive, Func<string, int> readNumber) =>
        FromValues(adaptive, Settings(boss).Select(setting => readNumber(setting.Key)).ToArray());

    private static EncounterDifficulty FromValues(bool adaptive, int[] values) =>
        new(adaptive, new(values[0], values[1]), new(values[2], values[3]), new(values[4], values[5]), new(values[6], values[7]));

    public string Serialize() => string.Join(",", new[]
    {
        Adaptive ? 1 : 0, Level.Minimum, Level.Maximum, Stat.Minimum, Stat.Maximum,
        AdaptiveLevel.Minimum, AdaptiveLevel.Maximum, AdaptiveStat.Minimum, AdaptiveStat.Maximum
    }.Select(value => value.ToString(CultureInfo.InvariantCulture)));

    public static EncounterDifficulty Parse(string text)
    {
        var fields = text.Split(',');
        var values = new int[8];
        if (fields.Length != 9 || fields[0] is not ("0" or "1")) throw new FormatException("Invalid encounter difficulty.");
        for (int index = 0; index < values.Length; index++)
            if (!int.TryParse(fields[index + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[index]))
                throw new FormatException("Invalid encounter difficulty.");
        return FromValues(fields[0] == "1", values);
    }
}

[Flags]
public enum OpenWorldFeatures
{
    None = 0,
    ItemShops = 1,
    EquipmentShops = 2,
    Prices = 4,
    Recruits = 8,
    Enemies = 16,
    Bosses = 32,
    EnemyStats = 64,
    BossStats = 128,
    RecruitRunes = 256,
    RecruitEquipment = 512,
    RecruitItems = 1024,
    RecruitStats = 2048,
    RecruitWeaponLevels = 4096,
    EnemyDrops = 8192,
    DropRarity = 16384,
    GasparInKaku = 32768
}

/// <summary>Rules chosen when starting an S1 Open World campaign.</summary>
public sealed class OpenWorldOptions
{
    // Keep Original at its historical numeric value. The preference is local
    // and does not belong to the seed, campaign flags or flight coordinates.
    public const AirshipMap DefaultFlightMap = AirshipMap.Continuous;
    public const int EndgameLevel = 60;
    public const OpenWorldFeatures DefaultFeatures = OpenWorldFeatures.ItemShops | OpenWorldFeatures.EquipmentShops |
        OpenWorldFeatures.Prices | OpenWorldFeatures.Recruits | OpenWorldFeatures.Enemies | OpenWorldFeatures.Bosses |
        OpenWorldFeatures.EnemyStats | OpenWorldFeatures.BossStats;
    public static OpenWorldOptions Default { get; } = new OpenWorldOptions();

    // Only normalize preferences for a new Seven Seals campaign. Saved rules use the stored mode.
    public static OpenWorldRecruitmentMode ForNewSevenSeals(OpenWorldRecruitmentMode preferred) =>
        preferred == OpenWorldRecruitmentMode.FieldExchange ? OpenWorldRecruitmentMode.Roster : preferred;
    private const OpenWorldFeatures OriginalFeatures = DefaultFeatures;
    private const OpenWorldFeatures RecruitTraits = OpenWorldFeatures.RecruitRunes | OpenWorldFeatures.RecruitEquipment |
        OpenWorldFeatures.RecruitItems | OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitWeaponLevels;
    private const OpenWorldFeatures AdditionalRules = OpenWorldFeatures.EnemyDrops | OpenWorldFeatures.DropRarity | OpenWorldFeatures.GasparInKaku;
    public static OpenWorldOptions Legacy { get; } = new OpenWorldOptions(OpenWorldFeatures.Recruits, experienceMultiplier: 1, levelOneStart: false);

    public OpenWorldFeatures Features { get; }
    public OpenWorldRecruitmentMode RecruitmentMode { get; }
    public int ExperienceMultiplier { get; }
    public int PotchMultiplier { get; }
    public bool LevelOneStart { get; }
    public bool MatchRecruitLevelsToTir { get; }
    public EncounterDifficulty? EnemyDifficulty { get; }
    public EncounterDifficulty? BossDifficulty { get; }
    public EncounterVariety? Variety { get; }
    public bool SevenSealsV7 { get; }
    public bool SevenSealsV8 { get; }
    public bool SevenSealsV9 { get; }
    public bool SevenSealsV10 { get; }
    public bool SevenSealsV11 { get; }
    public bool SevenSealsV12 { get; }
    public SevenSealsDifficulty Difficulty { get; }
    public bool GraduatedExperience { get; }
    public CampaignExtras Extras { get; }
    // Old bound runs have neither marker and keep their once-only Elite heal.
    // Explicitly disabling abilities on a new run means stats and rewards only.
    private const CampaignExtras StatsOnly = (CampaignExtras)512;
    private const CampaignExtras Parents = CampaignExtras.EnemyVariants | CampaignExtras.BossVariants;
    private static bool ValidExtras(CampaignExtras extras) =>
        (extras & ~(CampaignExtras)255) switch
        {
            CampaignExtras.None => true,
            CampaignExtras.VariantAbilities or StatsOnly => (extras & Parents) != 0,
            _ => false
        };
    public bool VariantAbilities => (Extras & CampaignExtras.VariantAbilities) != 0;
    public bool LegacyEliteRecovery => (Extras & (CampaignExtras.VariantAbilities | StatsOnly)) == 0 && Variants(false);
    public static bool ExtraDefault(string key) => key == nameof(CampaignExtras.VariantAbilities);

    public static CampaignExtras ReadExtras(Func<string, bool> enabled, bool legacyVariants = false)
    {
        var result = CampaignExtras.None;
        foreach (CampaignExtras option in Enum.GetValues(typeof(CampaignExtras)))
            if (option != CampaignExtras.None && enabled(option.ToString())) result |= option;
        if (legacyVariants || (result & Parents) == 0) return result & ~CampaignExtras.VariantAbilities;
        return (result & CampaignExtras.VariantAbilities) == 0 ? result | StatsOnly : result;
    }
    public bool StoryProfiles { get; }
    public bool UsesProfileStats => (SevenSealsV10 || StoryProfiles) && Difficulty != SevenSealsDifficulty.Custom;
    public bool EndgameBossScaling { get; }
    public bool ScalesEndgameBosses => (StoryProfiles ? EndgameBossScaling : SevenSealsV11) && UsesProfileStats;
    public bool ShuffleRecruitGrowth => (Extras & CampaignExtras.ShuffleRecruitGrowth) != 0;
    public bool IndependentRecruitStats => ShuffleRecruitStats && (Extras & CampaignExtras.IndependentRecruitStats) != 0;
    public bool ExpandedRecruitItems => ShuffleRecruitItems && (Extras & CampaignExtras.ExpandedRecruitItems) != 0;
    public bool MixedFormations => ShuffleEnemies && (Extras & CampaignExtras.MixedFormations) != 0;
    public bool MoreBosses => StoryProfiles && ShuffleBosses && (Extras & CampaignExtras.MoreBosses) != 0;
    public bool WiderStats => (Extras & CampaignExtras.WiderStats) != 0;
    public bool Variants(bool boss) => (Extras & (boss ? CampaignExtras.BossVariants : CampaignExtras.EnemyVariants)) != 0;
    public bool NearVanilla { get; }
    public bool ExpandedBossPool => Variety.HasValue && (Variety.Value & EncounterVariety.ExpandedBosses) != 0;
    public bool ShuffleItemShops => (Features & OpenWorldFeatures.ItemShops) != 0;
    public bool ShuffleEquipmentShops => (Features & OpenWorldFeatures.EquipmentShops) != 0;
    public bool ShufflePrices => (Features & OpenWorldFeatures.Prices) != 0;
    public bool ShuffleRecruits => (Features & OpenWorldFeatures.Recruits) != 0;
    public bool ShuffleEnemies => (Features & OpenWorldFeatures.Enemies) != 0;
    public bool ShuffleBosses => (Features & OpenWorldFeatures.Bosses) != 0;
    public bool ShuffleEnemyStats => (Features & OpenWorldFeatures.EnemyStats) != 0;
    public bool ShuffleBossStats => (Features & OpenWorldFeatures.BossStats) != 0;
    public bool ShuffleEnemyDrops => (Features & OpenWorldFeatures.EnemyDrops) != 0;
    public bool ShuffleDropRarity => (Features & OpenWorldFeatures.DropRarity) != 0;
    public bool GasparInKaku => (Features & OpenWorldFeatures.GasparInKaku) != 0;
    public bool ShuffleRecruitRunes => (Features & OpenWorldFeatures.RecruitRunes) != 0;
    public bool ShuffleRecruitEquipment => (Features & OpenWorldFeatures.RecruitEquipment) != 0;
    public bool ShuffleRecruitItems => (Features & OpenWorldFeatures.RecruitItems) != 0;
    public bool ShuffleRecruitStats => (Features & OpenWorldFeatures.RecruitStats) != 0;
    public bool ShuffleRecruitWeaponLevels => (Features & OpenWorldFeatures.RecruitWeaponLevels) != 0;

    public int ScaleBattleExperience(int award) =>
        award <= 0 ? award : (int)Math.Min(int.MaxValue, (long)award * ExperienceMultiplier);

    // Existing callers compiled against the original four-argument constructor.
    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier, bool levelOneStart)
        : this(features, recruitmentMode, experienceMultiplier, levelOneStart, potchMultiplier: 1) { }

    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        bool levelOneStart, int potchMultiplier)
        : this(features, recruitmentMode, experienceMultiplier, levelOneStart, potchMultiplier, matchRecruitLevelsToTir: true) { }

    public OpenWorldOptions(OpenWorldFeatures features = DefaultFeatures,
        OpenWorldRecruitmentMode recruitmentMode = OpenWorldRecruitmentMode.FieldExchange, int experienceMultiplier = 2,
        bool levelOneStart = true, int potchMultiplier = 1, bool matchRecruitLevelsToTir = true)
        : this(features, recruitmentMode, experienceMultiplier, levelOneStart, potchMultiplier, matchRecruitLevelsToTir, story: false, null, null) { }

    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir, enemyDifficulty, bossDifficulty, null) { }

    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir,
            enemyDifficulty, bossDifficulty, variety, sevenSealsV7: false)
    { }

    // Preserve the v9 constructor used by older tools and local battle replays.
    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety, bool sevenSealsV7, bool sevenSealsV8, bool nearVanilla, bool sevenSealsV9)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir, enemyDifficulty,
            bossDifficulty, variety, sevenSealsV7, sevenSealsV8, nearVanilla, sevenSealsV9, sevenSealsV10: false)
    { }

    // Preserve the v10 constructor for existing simulation tools.
    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety, bool sevenSealsV7, bool sevenSealsV8, bool nearVanilla, bool sevenSealsV9,
        bool sevenSealsV10, SevenSealsDifficulty difficulty, bool graduatedExperience)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir, enemyDifficulty,
            bossDifficulty, variety, sevenSealsV7, sevenSealsV8, nearVanilla, sevenSealsV9, sevenSealsV10, difficulty,
            graduatedExperience, sevenSealsV11: false)
    { }

    // Existing v11 replays use the original 30,000 HP ceiling.
    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety, bool sevenSealsV7, bool sevenSealsV8, bool nearVanilla, bool sevenSealsV9,
        bool sevenSealsV10, SevenSealsDifficulty difficulty, bool graduatedExperience, bool sevenSealsV11)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir, enemyDifficulty,
            bossDifficulty, variety, sevenSealsV7, sevenSealsV8, nearVanilla, sevenSealsV9, sevenSealsV10, difficulty,
            graduatedExperience, sevenSealsV11, sevenSealsV12: false)
    { }

    // Keep the exact v1.0.4 constructor for already-compiled companion tools.
    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety, bool sevenSealsV7, bool sevenSealsV8, bool nearVanilla,
        bool sevenSealsV9, bool sevenSealsV10, SevenSealsDifficulty difficulty,
        bool graduatedExperience, bool sevenSealsV11, bool sevenSealsV12)
        : this(features, recruitmentMode, experienceMultiplier, potchMultiplier, matchRecruitLevelsToTir, enemyDifficulty,
            bossDifficulty, variety, sevenSealsV7, sevenSealsV8, nearVanilla, sevenSealsV9, sevenSealsV10, difficulty,
            graduatedExperience, sevenSealsV11, sevenSealsV12, CampaignExtras.None)
    { }

    public OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        int potchMultiplier, bool matchRecruitLevelsToTir, EncounterDifficulty enemyDifficulty, EncounterDifficulty bossDifficulty,
        EncounterVariety? variety, bool sevenSealsV7 = false, bool sevenSealsV8 = false, bool nearVanilla = false,
        bool sevenSealsV9 = false, bool sevenSealsV10 = false, SevenSealsDifficulty difficulty = SevenSealsDifficulty.Original,
        bool graduatedExperience = true, bool sevenSealsV11 = false, bool sevenSealsV12 = false,
        CampaignExtras extras = CampaignExtras.None)
        : this(features, recruitmentMode, experienceMultiplier, true, potchMultiplier, matchRecruitLevelsToTir, false,
            enemyDifficulty ?? throw new ArgumentNullException(nameof(enemyDifficulty)),
            bossDifficulty ?? throw new ArgumentNullException(nameof(bossDifficulty)), variety)
    {
        if (difficulty is < SevenSealsDifficulty.Original or > SevenSealsDifficulty.Custom)
            throw new ArgumentOutOfRangeException(nameof(difficulty));
        if (!ValidExtras(extras) || (extras != CampaignExtras.None && !sevenSealsV12))
            throw new ArgumentOutOfRangeException(nameof(extras));
        Extras = extras;
        SevenSealsV12 = sevenSealsV12;
        SevenSealsV11 = sevenSealsV11 || SevenSealsV12;
        SevenSealsV10 = sevenSealsV10 || SevenSealsV11;
        SevenSealsV9 = sevenSealsV9 || SevenSealsV10;
        SevenSealsV8 = sevenSealsV8 || SevenSealsV9;
        SevenSealsV7 = sevenSealsV7 || SevenSealsV8;
        if (SevenSealsV7 && !variety.HasValue)
            throw new ArgumentException("Seven Seals requires an explicit encounter layout.", nameof(variety));
        if (nearVanilla && !SevenSealsV8)
            throw new ArgumentException("Near Vanilla requires Seven Seals v8 or later.", nameof(nearVanilla));
        Difficulty = SevenSealsV10 ? difficulty : SevenSealsDifficulty.Custom;
        GraduatedExperience = SevenSealsV10 && graduatedExperience;
        if (UsesProfileStats)
        {
            // Keep inactive sliders and the old weapon restriction out of built-in profiles.
            // Only the guardian uses the adaptive Standard bounds. Identity shuffles are independent.
            Features = features | OpenWorldFeatures.EnemyStats | OpenWorldFeatures.BossStats;
            EnemyDifficulty = EncounterDifficulty.Enemies;
            BossDifficulty = EncounterDifficulty.Bosses;
            return;
        }
        NearVanilla = nearVanilla;
        // Apply this before either the starter roll or recruitment, including
        // older launcher presets and hand-edited configs that still request it.
        if (SevenSealsV8 && !NearVanilla && EncounterDifficulty.IsChallenge(enemyDifficulty, bossDifficulty))
            Features = features & ~OpenWorldFeatures.RecruitWeaponLevels;
    }

    internal static OpenWorldOptions ForStory(OpenWorldFeatures features, bool permanentLosses, int experience, int potch,
        EncounterDifficulty? enemies, EncounterDifficulty? bosses, SevenSealsDifficulty? profile = null,
        bool graduatedExperience = false, CampaignExtras extras = CampaignExtras.None, bool endgameBossScaling = false) =>
        new(features, permanentLosses ? OpenWorldRecruitmentMode.Nuzlocke : OpenWorldRecruitmentMode.FieldExchange,
            experience, false, potch, matchRecruitLevelsToTir: false, story: true, enemies, bosses,
            profile: profile, graduatedExperience: graduatedExperience, extras: extras, endgameBossScaling: endgameBossScaling);

    private OpenWorldOptions(OpenWorldFeatures features, OpenWorldRecruitmentMode recruitmentMode, int experienceMultiplier,
        bool levelOneStart, int potchMultiplier, bool matchRecruitLevelsToTir, bool story,
        EncounterDifficulty? enemyDifficulty, EncounterDifficulty? bossDifficulty, EncounterVariety? variety = null,
        SevenSealsDifficulty? profile = null, bool graduatedExperience = false, CampaignExtras extras = CampaignExtras.None,
        bool endgameBossScaling = false)
    {
        if (profile is < SevenSealsDifficulty.Original or > SevenSealsDifficulty.Custom ||
            !ValidExtras(extras) || (!profile.HasValue && (graduatedExperience || endgameBossScaling || extras != CampaignExtras.None)))
            throw new ArgumentOutOfRangeException(nameof(profile));
        StoryProfiles = profile.HasValue;
        EndgameBossScaling = endgameBossScaling;
        if (profile.HasValue)
        {
            if (!story || enemyDifficulty is null || bossDifficulty is null)
                throw new ArgumentException("Shuffle profiles require both encounter classes.");
            Difficulty = profile.Value;
            GraduatedExperience = graduatedExperience;
            Extras = extras;
        }
        var supported = levelOneStart || story ? OriginalFeatures | RecruitTraits | AdditionalRules : OriginalFeatures;
        if ((features & ~supported) != 0)
            throw new ArgumentOutOfRangeException(nameof(features));
        if (!Enum.IsDefined(typeof(OpenWorldRecruitmentMode), recruitmentMode))
            throw new ArgumentOutOfRangeException(nameof(recruitmentMode));
        if (experienceMultiplier is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(experienceMultiplier));
        if (potchMultiplier is < 1 or > 4 || (!story && !levelOneStart && potchMultiplier != 1))
            throw new ArgumentOutOfRangeException(nameof(potchMultiplier));
        Features = features;
        RecruitmentMode = recruitmentMode;
        ExperienceMultiplier = experienceMultiplier;
        PotchMultiplier = potchMultiplier;
        LevelOneStart = levelOneStart;
        MatchRecruitLevelsToTir = levelOneStart && matchRecruitLevelsToTir;
        EnemyDifficulty = enemyDifficulty;
        BossDifficulty = bossDifficulty;
        if (variety is { } enabled && ((enabled & ~EncounterVariety.LegacyCombined) != 0 ||
            !levelOneStart || story || enemyDifficulty is null || bossDifficulty is null))
            throw new ArgumentOutOfRangeException(nameof(variety));
        Variety = variety;
    }
}
