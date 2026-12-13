using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranOpenWorldRulesBinding
{
    private const string VarietyVersion = "s1-open-world-rules-v6";
    private const string DifficultyVersion = "s1-open-world-rules-v5";
    private const string LevelVersion = "s1-open-world-rules-v4";
    private const string PotchVersion = "s1-open-world-rules-v3";
    private const string RecruitVersion = "s1-open-world-rules-v2";
    private const string OriginalVersion = "s1-open-world-rules-v1";

    internal static OpenWorldOptions Load(string folder, string identity, AvatarShuffleProfile profile, bool matchUnspecifiedLevels = true)
    {
        string[] lines;
        try { lines = File.ReadAllLines(Path.Combine(folder, "rules", identity + ".txt")); }
        catch (FileNotFoundException) when (profile.ProfileId == AvatarShuffleProfile.ToranDiscoveryProfileId) { return OpenWorldOptions.Legacy; }
        catch (DirectoryNotFoundException) when (profile.ProfileId == AvatarShuffleProfile.ToranDiscoveryProfileId) { return OpenWorldOptions.Legacy; }
        int potch = 1;
        if (lines.Length == 0 || lines.Length != (lines[0] switch
        {
            OriginalVersion or RecruitVersion => 6,
            PotchVersion => 7,
            LevelVersion => 8,
            DifficultyVersion => 10,
            VarietyVersion => 11,
            _ => -1
        }) ||
            lines[1] != identity || lines[2] != profile.Fingerprint ||
            !ushort.TryParse(lines[3], NumberStyles.None, CultureInfo.InvariantCulture, out ushort flags) ||
            (lines[0] == OriginalVersion && flags > byte.MaxValue) ||
            (lines[0] == RecruitVersion && flags >= (int)OpenWorldFeatures.EnemyDrops) ||
            !Enum.TryParse<OpenWorldRecruitmentMode>(lines[4], out var mode) || mode.ToString() != lines[4] ||
            !int.TryParse(lines[5], NumberStyles.None, CultureInfo.InvariantCulture, out int xp) || xp is < 1 or > 4 ||
            (lines.Length >= 7 && (!int.TryParse(lines[6], NumberStyles.None, CultureInfo.InvariantCulture, out potch) || potch is < 1 or > 4)) ||
            (lines.Length >= 8 && lines[7] is not ("Tir" or "Level1")))
            throw new InvalidDataException("Open World settings do not match this save.");
        // Older level-one runs have no saved preference. Adopt the launcher
        // choice for future joins only, then pin it on the next new snapshot.
        bool matchLevels = lines.Length >= 8 ? lines[7] == "Tir" : matchUnspecifiedLevels;
        OpenWorldOptions options;
        try
        {
            options = lines[0] is DifficultyVersion or VarietyVersion
                ? new OpenWorldOptions((OpenWorldFeatures)flags, mode, xp, potch, matchLevels,
                    EncounterDifficulty.Parse(lines[8]), EncounterDifficulty.Parse(lines[9]),
                    lines[0] == VarietyVersion ? ParseVariety(lines[10]) : null)
                : new OpenWorldOptions((OpenWorldFeatures)flags, mode, xp, levelOneStart: lines[0] != OriginalVersion,
                    potchMultiplier: potch, matchRecruitLevelsToTir: matchLevels);
        }
        catch (Exception error) when (error is FormatException or ArgumentOutOfRangeException)
        { throw new InvalidDataException("Open World settings do not match this save.", error); }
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
        string version = options.Variety.HasValue ? VarietyVersion : options.EnemyDifficulty is not null ? DifficultyVersion : options.LevelOneStart ? LevelVersion : OriginalVersion;
        string payload = string.Join("\n", version, identity, profile.Fingerprint,
            ((int)options.Features).ToString(CultureInfo.InvariantCulture), options.RecruitmentMode.ToString(),
            options.ExperienceMultiplier.ToString(CultureInfo.InvariantCulture)) + "\n";
        if (options.LevelOneStart)
            payload += options.PotchMultiplier.ToString(CultureInfo.InvariantCulture) + "\n" +
                (options.MatchRecruitLevelsToTir ? "Tir\n" : "Level1\n");
        if (options.EnemyDifficulty is { } enemies && options.BossDifficulty is { } bosses)
            payload += enemies.Serialize() + "\n" + bosses.Serialize() + "\n";
        if (options.Variety is { } variety) payload += ((int)variety).ToString(CultureInfo.InvariantCulture) + "\n";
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
                if (stored.Features != options.Features || stored.RecruitmentMode != options.RecruitmentMode ||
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
