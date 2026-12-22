using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranOpenWorldRulesBinding
{
    private const string EndgameHpVersion = "s1-open-world-rules-v12";
    private const string EndgameVersion = "s1-open-world-rules-v11";
    private const string ProfileVersion = "s1-open-world-rules-v10";
    private const string NativeCombatVersion = "s1-open-world-rules-v9";
    private const string CampaignVersion = "s1-open-world-rules-v8";
    private const string SharedXpVersion = "s1-open-world-rules-v7";
    private const string VarietyVersion = "s1-open-world-rules-v6";
    private const string DifficultyVersion = "s1-open-world-rules-v5";
    private const string LevelVersion = "s1-open-world-rules-v4";
    private const string PotchVersion = "s1-open-world-rules-v3";
    private const string RecruitVersion = "s1-open-world-rules-v2";
    private const string OriginalVersion = "s1-open-world-rules-v1";

    private const string ExtrasVersion = "s1-open-world-rules-v13";

    internal static OpenWorldOptions Load(string folder, string identity, AvatarShuffleProfile profile, bool matchUnspecifiedLevels = true)
    {
        string[] lines;
        try { lines = File.ReadAllLines(Path.Combine(folder, "rules", identity + ".txt")); }
        catch (FileNotFoundException) when (profile.ProfileId == AvatarShuffleProfile.ToranDiscoveryProfileId) { return OpenWorldOptions.Legacy; }
        catch (DirectoryNotFoundException) when (profile.ProfileId == AvatarShuffleProfile.ToranDiscoveryProfileId) { return OpenWorldOptions.Legacy; }
        int potch = 1;
        var difficulty = SevenSealsDifficulty.Custom;
        ushort extras = 0;
        if (lines.Length == 0 || lines.Length != (lines[0] switch
        {
            OriginalVersion or RecruitVersion => 6,
            PotchVersion => 7,
            LevelVersion => 8,
            DifficultyVersion => 10,
            VarietyVersion or SharedXpVersion => 11,
            CampaignVersion or NativeCombatVersion => 12,
            ProfileVersion or EndgameVersion or EndgameHpVersion => 14,
            ExtrasVersion => 15,
            _ => -1
        }) ||
            (lines.Length == 15 && (!ushort.TryParse(lines[14], NumberStyles.None, CultureInfo.InvariantCulture, out extras) || extras == 0)) ||
            lines[1] != identity || lines[2] != profile.Fingerprint ||
            !ushort.TryParse(lines[3], NumberStyles.None, CultureInfo.InvariantCulture, out ushort flags) ||
            (lines[0] == OriginalVersion && flags > byte.MaxValue) ||
            (lines[0] == RecruitVersion && flags >= (int)OpenWorldFeatures.EnemyDrops) ||
            !Enum.TryParse<OpenWorldRecruitmentMode>(lines[4], out var mode) || mode.ToString() != lines[4] ||
            !int.TryParse(lines[5], NumberStyles.None, CultureInfo.InvariantCulture, out int xp) || xp is < 1 or > 4 ||
            (lines.Length >= 7 && (!int.TryParse(lines[6], NumberStyles.None, CultureInfo.InvariantCulture, out potch) || potch is < 1 or > 4)) ||
            (lines.Length >= 8 && lines[7] is not ("Tir" or "Level1")) ||
            (lines.Length >= 12 && lines[11] is not ("NearVanilla" or "Configured")) ||
            (lines.Length >= 14 && (!Enum.TryParse(lines[12], out difficulty) ||
                difficulty.ToString() != lines[12] || lines[13] is not ("Graduated" or "Native"))))
            throw new InvalidDataException("Open World settings do not match this save.");
        // Older level-one runs have no saved preference. Adopt the launcher
        // choice for future joins only, then pin it on the next new snapshot.
        bool matchLevels = lines.Length >= 8 ? lines[7] == "Tir" : matchUnspecifiedLevels;
        OpenWorldOptions options;
        try
        {
            options = lines.Length >= 10
                ? new OpenWorldOptions((OpenWorldFeatures)flags, mode, xp, potch, matchLevels,
                    EncounterDifficulty.Parse(lines[8]), EncounterDifficulty.Parse(lines[9]),
                    lines[0] == DifficultyVersion ? null : ParseVariety(lines[10]),
                    sevenSealsV7: lines[0] == SharedXpVersion, sevenSealsV8: lines[0] == CampaignVersion,
                    nearVanilla: lines.Length >= 12 && lines[11] == "NearVanilla",
                    sevenSealsV9: lines[0] == NativeCombatVersion, sevenSealsV10: lines[0] == ProfileVersion,
                    difficulty: difficulty, graduatedExperience: lines.Length >= 14 && lines[13] == "Graduated",
                    sevenSealsV11: lines[0] == EndgameVersion, sevenSealsV12: lines[0] is EndgameHpVersion or ExtrasVersion,
                    extras: (CampaignExtras)extras)
                : new OpenWorldOptions((OpenWorldFeatures)flags, mode, xp, levelOneStart: lines[0] != OriginalVersion,
                    potchMultiplier: potch, matchRecruitLevelsToTir: matchLevels);
        }
        catch (Exception error) when (error is FormatException or ArgumentOutOfRangeException)
        { throw new InvalidDataException("Open World settings do not match this save.", error); }
        if (options.UsesProfileStats && ((ushort)options.Features != flags || lines[11] != "Configured" ||
            lines[8] != options.EnemyDifficulty!.Serialize() || lines[9] != options.BossDifficulty!.Serialize()))
            throw new InvalidDataException("The saved profile conflicts with its encounter rules.");
        if (options.ShuffleRecruits != (profile.ProfileId != AvatarShuffleProfile.OpenWorldOriginalProfileId))
            throw new InvalidDataException("Open World recruitment rules and character mapping disagree.");
        return options;
    }

    private static EncounterVariety ParseVariety(string value) => value switch
    {
        "0" => EncounterVariety.None,
        "1" => EncounterVariety.ExpandedBosses,
        "2" => EncounterVariety.LegacyReserved,
        "3" => EncounterVariety.LegacyCombined,
        _ => throw new FormatException("Invalid encounter variety.")
    };

    internal static void Store(string folder, string identity, AvatarShuffleProfile profile, OpenWorldOptions options)
    {
        string directory = Path.Combine(folder, "rules");
        Directory.CreateDirectory(directory);
        string filename = Path.Combine(directory, identity + ".txt");
        // Preserve the original rules on all descendants of a pre-level-one save.
        string version = options.Extras != CampaignExtras.None ? ExtrasVersion :
            options.SevenSealsV12 ? EndgameHpVersion : options.SevenSealsV11 ? EndgameVersion :
            options.SevenSealsV10 ? ProfileVersion : options.SevenSealsV9 ? NativeCombatVersion :
            options.SevenSealsV8 ? CampaignVersion : options.SevenSealsV7 ? SharedXpVersion :
            options.Variety.HasValue ? VarietyVersion :
            options.EnemyDifficulty is not null ? DifficultyVersion : options.LevelOneStart ? LevelVersion : OriginalVersion;
        string payload = string.Join("\n", version, identity, profile.Fingerprint,
            ((int)options.Features).ToString(CultureInfo.InvariantCulture), options.RecruitmentMode.ToString(),
            options.ExperienceMultiplier.ToString(CultureInfo.InvariantCulture)) + "\n";
        if (options.LevelOneStart)
            payload += options.PotchMultiplier.ToString(CultureInfo.InvariantCulture) + "\n" +
                (options.MatchRecruitLevelsToTir ? "Tir\n" : "Level1\n");
        if (options.EnemyDifficulty is { } enemies && options.BossDifficulty is { } bosses)
            payload += enemies.Serialize() + "\n" + bosses.Serialize() + "\n";
        if (options.Variety is { } variety) payload += ((int)variety).ToString(CultureInfo.InvariantCulture) + "\n";
        if (options.SevenSealsV8) payload += options.NearVanilla ? "NearVanilla\n" : "Configured\n";
        if (options.SevenSealsV10) payload += options.Difficulty + "\n" + (options.GraduatedExperience ? "Graduated\n" : "Native\n");
        if (options.Extras != CampaignExtras.None) payload += ((int)options.Extras).ToString(CultureInfo.InvariantCulture) + "\n";
        string temp = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(Encoding.UTF8.GetBytes(payload));
                file.Flush(true);
            }
            try { File.Move(temp, filename); }
            catch (IOException) when (File.Exists(filename))
            {
                // Never rewrite an older binding when the save identity is unchanged.
                var stored = Load(folder, identity, profile, options.MatchRecruitLevelsToTir);
                if (stored.Extras != options.Extras || stored.SevenSealsV12 != options.SevenSealsV12 || stored.SevenSealsV11 != options.SevenSealsV11 ||
                    stored.SevenSealsV10 != options.SevenSealsV10 || stored.Difficulty != options.Difficulty ||
                    stored.GraduatedExperience != options.GraduatedExperience || stored.SevenSealsV9 != options.SevenSealsV9 ||
                    stored.SevenSealsV8 != options.SevenSealsV8 || stored.NearVanilla != options.NearVanilla ||
                    stored.SevenSealsV7 != options.SevenSealsV7 || stored.Features != options.Features || stored.RecruitmentMode != options.RecruitmentMode ||
                    stored.ExperienceMultiplier != options.ExperienceMultiplier || stored.PotchMultiplier != options.PotchMultiplier ||
                    stored.LevelOneStart != options.LevelOneStart || stored.MatchRecruitLevelsToTir != options.MatchRecruitLevelsToTir ||
                    stored.EnemyDifficulty?.Serialize() != options.EnemyDifficulty?.Serialize() ||
                    stored.BossDifficulty?.Serialize() != options.BossDifficulty?.Serialize() || stored.Variety != options.Variety)
                    throw new InvalidDataException("This snapshot already belongs to another Open World configuration.");
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
