using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SuikodenRandomizer.Core.Discovery;

public sealed class StoryRandomizerRules
{
    public const string Section = "StoryRandomizer";
    public const string PermanentLossesKey = "PermanentRosterLosses";
    private const string LegacyVersion = "story-rules-v1";
    private const string DifficultyVersion = "story-rules-v2";
    private const string PreviousProfile = "story-rules-v3";
    private const string ProfileVersion = "story-rules-v4";
    public static IReadOnlyList<(string Key, OpenWorldFeatures Feature)> FeatureKeys { get; } =
        Array.AsReadOnly(new (string, OpenWorldFeatures)[]
        {
            (nameof(OpenWorldOptions.ShuffleEnemies), OpenWorldFeatures.Enemies),
            (nameof(OpenWorldOptions.ShuffleEnemyStats), OpenWorldFeatures.EnemyStats),
            (nameof(OpenWorldOptions.ShuffleEnemyDrops), OpenWorldFeatures.EnemyDrops),
            (nameof(OpenWorldOptions.ShuffleBosses), OpenWorldFeatures.Bosses),
            (nameof(OpenWorldOptions.ShuffleBossStats), OpenWorldFeatures.BossStats),
            (nameof(OpenWorldOptions.ShuffleDropRarity), OpenWorldFeatures.DropRarity),
            (nameof(OpenWorldOptions.ShuffleItemShops), OpenWorldFeatures.ItemShops),
            (nameof(OpenWorldOptions.ShuffleEquipmentShops), OpenWorldFeatures.EquipmentShops),
            (nameof(OpenWorldOptions.ShufflePrices), OpenWorldFeatures.Prices),
            (nameof(OpenWorldOptions.ShuffleRecruitRunes), OpenWorldFeatures.RecruitRunes),
            (nameof(OpenWorldOptions.ShuffleRecruitItems), OpenWorldFeatures.RecruitItems),
            (nameof(OpenWorldOptions.ShuffleRecruitWeaponLevels), OpenWorldFeatures.RecruitWeaponLevels),
            (nameof(OpenWorldOptions.ShuffleRecruitEquipment), OpenWorldFeatures.RecruitEquipment),
            (nameof(OpenWorldOptions.ShuffleRecruitStats), OpenWorldFeatures.RecruitStats)
        });
    public static StoryRandomizerRules Original { get; } = new(OpenWorldFeatures.None, false, 1, 1, false);
    public OpenWorldOptions Options { get; }
    public bool ShuffleChests { get; }
    public bool UseHeroBaseStats { get; }
    public bool ShuffleHeroStats { get; }
    private const string HeroVersion = "story-rules-v5";
    private bool HasHeroRules => UseHeroBaseStats || ShuffleHeroStats;
    public bool PermanentLosses => Options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke;

    public bool IncludeHeroInNewShuffle(bool requested) => requested && !PermanentLosses;

    public StoryRandomizerRules(OpenWorldFeatures features, bool permanentLosses, int experience, int potch, bool shuffleChests)
        : this(features, permanentLosses, experience, potch, shuffleChests, null, null) { }

    public StoryRandomizerRules(OpenWorldFeatures features, bool permanentLosses, int experience, int potch, bool shuffleChests,
        EncounterDifficulty? enemies, EncounterDifficulty? bosses)
        : this(features, permanentLosses, experience, potch, shuffleChests, enemies, bosses, null) { }

    public StoryRandomizerRules(OpenWorldFeatures features, bool permanentLosses, int experience, int potch, bool shuffleChests,
        EncounterDifficulty? enemies, EncounterDifficulty? bosses, SevenSealsDifficulty? profile = null,
        bool graduatedExperience = false, CampaignExtras extras = CampaignExtras.None, bool endgameBossScaling = false,
        bool useHeroBaseStats = false, bool shuffleHeroStats = false)
    {
        if ((features & (OpenWorldFeatures.Recruits | OpenWorldFeatures.GasparInKaku)) != 0)
            throw new ArgumentOutOfRangeException(nameof(features));
        if ((enemies is null) != (bosses is null))
            throw new ArgumentException("Both encounter classes must have difficulty rules.");
        Options = OpenWorldOptions.ForStory(features, permanentLosses, experience, potch, enemies, bosses,
            profile, graduatedExperience, extras, endgameBossScaling);
        ShuffleChests = shuffleChests;
        UseHeroBaseStats = useHeroBaseStats;
        ShuffleHeroStats = shuffleHeroStats;
        if (HasHeroRules && !Options.StoryProfiles)
            throw new ArgumentException("Protagonist stats require a Shuffle profile.");
    }

    public StoryRandomizerRules ForParty(bool allowPermanentLosses) => ForParty(allowPermanentLosses, allowDifficulty: true);

    public StoryRandomizerRules ForParty(bool allowPermanentLosses, bool allowDifficulty) =>
        (!allowPermanentLosses && PermanentLosses) || (!allowDifficulty && Options.EnemyDifficulty is not null)
            ? new(Options.Features, allowPermanentLosses && PermanentLosses, Options.ExperienceMultiplier, Options.PotchMultiplier, ShuffleChests,
                allowDifficulty ? Options.EnemyDifficulty : null, allowDifficulty ? Options.BossDifficulty : null,
                allowDifficulty && Options.StoryProfiles ? Options.Difficulty : null,
                allowDifficulty && Options.GraduatedExperience, allowDifficulty ? Options.Extras : CampaignExtras.None,
                allowDifficulty && Options.EndgameBossScaling, allowDifficulty && UseHeroBaseStats, allowDifficulty && ShuffleHeroStats) : this;

    private string Version => HasHeroRules ? HeroVersion : Options.StoryProfiles ? ProfileVersion : Options.EnemyDifficulty is null ? LegacyVersion : DifficultyVersion;

    private string Values => string.Join("|", ((int)Options.Features).ToString(CultureInfo.InvariantCulture),
        PermanentLosses ? "1" : "0",
        Options.ExperienceMultiplier.ToString(CultureInfo.InvariantCulture), Options.PotchMultiplier.ToString(CultureInfo.InvariantCulture),
        ShuffleChests ? "1" : "0") + (Options.EnemyDifficulty is { } enemies && Options.BossDifficulty is { } bosses
            ? "|" + enemies.Serialize() + "|" + bosses.Serialize() : "") +
        (Options.StoryProfiles ? "|" + Options.Difficulty + "|" + (Options.GraduatedExperience ? "1" : "0")
            + "|" + ((int)Options.Extras).ToString(CultureInfo.InvariantCulture) + "|" + (Options.EndgameBossScaling ? "1" : "0") : "") +
        (HasHeroRules ? "|" + (UseHeroBaseStats ? "1" : "0") + "|" + (ShuffleHeroStats ? "1" : "0") : "");

    public static string BindingPath(string folder, string identity) => Path.Combine(folder, "story-rules-v1", identity + ".txt");

    private static bool HasRoster(string folder, string identity)
    {
        using var file = CampaignBindingFiles.OpenReadIfPresent(Path.Combine(folder, "story-rosters", identity + ".roster"),
            FileShare.Read | FileShare.Delete);
        return file != null;
    }

    public static void RequireUnbound(string folder, string identity, bool permanentDeath)
    {
        using var file = CampaignBindingFiles.OpenReadIfPresent(BindingPath(folder, identity), FileShare.Read | FileShare.Delete);
        if (permanentDeath || file != null || HasRoster(folder, identity))
            throw new InvalidDataException("The campaign record for this save is missing. Restore the save and its matching campaign files from the same backup.");
    }

    public static StoryRandomizerRules Load(string folder, string identity, string fingerprint, string seed, bool permanentDeath = false)
    {
        var rules = ReadRecord(folder, identity, fingerprint, seed);
        // Original Shuffle saves predate rule files. A surviving loss record or
        // a dedicated Permanent Death profile rules out that fallback.
        if (!rules.PermanentLosses && (permanentDeath || HasRoster(folder, identity)))
            throw new InvalidDataException("The Permanent Death rules for this save are missing or don’t match. Restore the save and its campaign files from the same backup.");
        return rules;
    }

    private static StoryRandomizerRules ReadRecord(string folder, string identity, string fingerprint, string seed)
    {
        // A simultaneous save can still hold delete access after publishing by rename.
        using var file = CampaignBindingFiles.OpenReadIfPresent(BindingPath(folder, identity), FileShare.Read | FileShare.Delete);
        if (file == null) return Original;
        using var reader = new StreamReader(file, Encoding.UTF8);
        var lines = new List<string>(5);
        while (lines.Count < 6 && reader.ReadLine() is string line) lines.Add(line);
        string[] record = lines.ToArray();
        if (record.Length == 5 && record[0] is LegacyVersion or DifficultyVersion or PreviousProfile or ProfileVersion or HeroVersion && record[1] == identity && record[2] == fingerprint
            && record[3] == Convert.ToBase64String(Encoding.UTF8.GetBytes(seed)))
        {
            var fields = record[4].Split('|');
            // v3 always scaled supported bosses on preset difficulties. Preserve those campaigns.
            bool hero = record[0] == HeroVersion;
            bool current = hero || record[0] == ProfileVersion;
            bool profile = current || record[0] == PreviousProfile;
            bool expanded = record[0] != LegacyVersion;
            SevenSealsDifficulty selection = default;
            ushort extras = 0;
            if (fields.Length == (hero ? 13 : current ? 11 : profile ? 10 : expanded ? 7 : 5)
                && (!hero || (fields[11] is "0" or "1" && fields[12] is "0" or "1" && (fields[11] == "1" || fields[12] == "1")))
                && (!current || fields[10] is "0" or "1")
                && (!profile || (Enum.TryParse(fields[7], out selection) && selection.ToString() == fields[7]
                    && fields[8] is "0" or "1" && ushort.TryParse(fields[9], NumberStyles.None, CultureInfo.InvariantCulture, out extras)))
                && ushort.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var flags)
                && fields[1] is "0" or "1" && fields[4] is "0" or "1"
                && int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int xp) && xp is >= 1 and <= 4
                && int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out int potch) && potch is >= 1 and <= 4
                && (((OpenWorldFeatures)flags) & (OpenWorldFeatures.Recruits | OpenWorldFeatures.GasparInKaku)) == 0)
            {
                try
                {
                    return new((OpenWorldFeatures)flags, fields[1] == "1", xp, potch, fields[4] == "1",
                        expanded ? EncounterDifficulty.Parse(fields[5]) : null, expanded ? EncounterDifficulty.Parse(fields[6]) : null,
                        profile ? selection : null, profile && fields[8] == "1", (CampaignExtras)extras,
                        current ? fields[10] == "1" : profile && selection != SevenSealsDifficulty.Custom,
                        hero && fields[11] == "1", hero && fields[12] == "1");
                }
                catch (Exception error) when (error is FormatException or ArgumentException)
                { throw new InvalidDataException("The story randomizer settings do not match this saved campaign.", error); }
            }
        }
        throw new InvalidDataException("The story randomizer settings do not match this saved campaign.");
    }

    public byte[] SerializeBinding(string identity, string fingerprint, string seed) =>
        Encoding.UTF8.GetBytes(string.Join("\n", Version, identity, fingerprint,
            Convert.ToBase64String(Encoding.UTF8.GetBytes(seed)), Values) + "\n");

    public void Store(string folder, string identity, string fingerprint, string seed)
    {
        string path = BindingPath(folder, identity);
        var previous = ReadRecord(folder, identity, fingerprint, seed);
        if (Values == previous.Values) return;
        if (File.Exists(path))
        {
            if (Load(folder, identity, fingerprint, seed).Values == Values) return;
            throw new InvalidDataException("This snapshot already has different story randomizer settings.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] contents = SerializeBinding(identity, fingerprint, seed);
                stream.Write(contents, 0, contents.Length);
                stream.Flush(true);
            }
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path))
            {
                if (Load(folder, identity, fingerprint, seed).Values != Values)
                    throw new InvalidDataException("This snapshot already has different story randomizer settings.");
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
