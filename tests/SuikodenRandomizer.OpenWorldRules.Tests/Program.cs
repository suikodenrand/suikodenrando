using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.IO;
using System.Linq;

static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}

string directory = Directory.CreateTempSubdirectory("open-world-rules-").FullName;
string identity = new('a', 64), build = new('b', 64);
try
{
    Check(OpenWorldOptions.Default.MatchRecruitLevelsToTir && !OpenWorldOptions.Legacy.MatchRecruitLevelsToTir &&
        !StoryRandomizerRules.Original.Options.MatchRecruitLevelsToTir, "Level matching must default on only for Open World.");
    for (int flags = 0; flags <= byte.MaxValue; flags++)
    {
        var mode = (OpenWorldRecruitmentMode)(flags % 3);
        int traits = flags % 32;
        int extras = flags / 32, potch = flags / 4 % 4 + 1;
        bool match = flags % 5 < 3;
        var options = new OpenWorldOptions((OpenWorldFeatures)(flags | traits << 8 | extras << 13), mode, flags % 4 + 1,
            potchMultiplier: potch, matchRecruitLevelsToTir: match);
        string seed = "gregminster-" + flags, save = flags.ToString("x64");
        var actors = AvatarShuffleProfile.CreateOpenWorld(seed, options.ShuffleRecruits);
        Check(actors.RoleIds.Count == 75 && actors.Assignments.Values.Distinct().Count() == 75 &&
            !actors.IncludesTir && actors.GetDonor(CombatCatalog.TirId) == CombatCatalog.TirId, "Open World excluded or duplicated a fighter.");
        Check(options.ShuffleRecruits == actors.RoleIds.Any(role => actors.GetDonor(role) != role),
            "The original-identity option or seeded shuffle changed.");
        Check(options.ScaleBattleExperience(0) == 0 && options.ScaleBattleExperience(73) == 73 * options.ExperienceMultiplier &&
            options.ScaleBattleExperience(int.MaxValue) == int.MaxValue, "XP scaling failed.");
        var state = AvatarShuffleCampaignState.CreateNew(actors);
        state.ApplyNewGame(() => true);
        var json = SuikodenRandomizer.Serialization.AvatarShuffleBindingJson.Serialize(actors, state, save, build);
        var restoredActors = SuikodenRandomizer.Serialization.AvatarShuffleBindingJson.Deserialize(json, save, build);
        Check(restoredActors.Profile?.Fingerprint == actors.Fingerprint, "Native avatar binding lost the Open World identity.");
        ToranOpenWorldRulesBinding.Store(directory, save, actors, options);
        ToranOpenWorldRulesBinding.Store(directory, save, actors, options);
        var restored = ToranOpenWorldRulesBinding.Load(directory, save, actors, !match);
        Check(restored.MatchRecruitLevelsToTir == match, "Loading replaced the saved recruit level choice.");
        Check(restored.LevelOneStart && restored.Features == options.Features && restored.RecruitmentMode == mode &&
            restored.ExperienceMultiplier == options.ExperienceMultiplier, "A saved rule changed after loading.");
        Check(restored.ShuffleRecruitRunes == ((traits & 1) != 0) && restored.ShuffleRecruitEquipment == ((traits & 2) != 0)
            && restored.ShuffleRecruitItems == ((traits & 4) != 0) && restored.ShuffleRecruitStats == ((traits & 8) != 0)
            && restored.ShuffleRecruitWeaponLevels == ((traits & 16) != 0), "Recruit settings overlapped.");
        Check(restored.ShuffleEnemyDrops == ((extras & 1) != 0) && restored.ShuffleDropRarity == ((extras & 2) != 0) &&
            restored.GasparInKaku == ((extras & 4) != 0) && restored.PotchMultiplier == potch, "Additional rules did not round-trip independently.");
    }
    var profile = AvatarShuffleProfile.CreateOpenWorld("toran", true);
    string fieldIdentity = new('8', 64);
    string fieldRules = string.Join("\n", "s1-open-world-rules-v1", fieldIdentity, profile.Fingerprint, "255", "FieldExchange", "2") + "\n";
    string fieldPath = Path.Combine(directory, "rules", fieldIdentity + ".txt");
    File.WriteAllText(fieldPath, fieldRules);
    var oldField = ToranOpenWorldRulesBinding.Load(directory, fieldIdentity, profile);
    Check(OpenWorldOptions.ForNewSevenSeals(oldField.RecruitmentMode) == OpenWorldRecruitmentMode.Roster &&
        oldField.RecruitmentMode == OpenWorldRecruitmentMode.FieldExchange &&
        OpenWorldOptions.ForNewSevenSeals(OpenWorldRecruitmentMode.Nuzlocke) == OpenWorldRecruitmentMode.Nuzlocke,
        "New Seven Seals recruitment normalization affected the saved rules or permanent-loss option.");
    ToranOpenWorldRulesBinding.Store(directory, fieldIdentity, profile, oldField);
    Check(File.ReadAllText(fieldPath) == fieldRules, "Loading and saving rewrote an existing Field Exchange binding.");
    ToranOpenWorldRulesBinding.Store(directory, identity, profile, OpenWorldOptions.Default);
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, identity, profile, OpenWorldOptions.Legacy));
    var original = AvatarShuffleProfile.CreateToranDiscovery("toran");
    var discovery = ToranOpenWorldRulesBinding.Load(directory, build, original);
    Check(!discovery.LevelOneStart && discovery.ExperienceMultiplier == 1 && !discovery.SevenSealsV7 &&
        !discovery.SevenSealsV8 && !discovery.NearVanilla, "Legacy save inherited new-run rules.");
    string previous = new('c', 64);
    string originalRules = string.Join("\n", "s1-open-world-rules-v1", previous, profile.Fingerprint, "255", "Roster", "4") + "\n";
    string path = Path.Combine(directory, "rules", previous + ".txt");
    File.WriteAllText(path, originalRules);
    var existing = ToranOpenWorldRulesBinding.Load(directory, previous, profile);
    Check(!existing.LevelOneStart && existing.Features == (OpenWorldFeatures)255 && existing.ExperienceMultiplier == 4 &&
        existing.RecruitmentMode == OpenWorldRecruitmentMode.Roster, "Pre-level-one campaign changed when loaded.");
    ToranOpenWorldRulesBinding.Store(directory, previous, profile, existing);
    Check(File.ReadAllText(path) == originalRules, "Loading and saving retroactively changed the starting party policy.");
    File.WriteAllText(path, originalRules.Replace("\n255\n", "\n256\n"));
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, previous, profile));
    var recruitRules = originalRules.Replace("rules-v1", "rules-v2").Replace("\n255\n", "\n8191\n");
    File.WriteAllText(path, recruitRules);
    var prior = ToranOpenWorldRulesBinding.Load(directory, previous, profile);
    Check(prior.LevelOneStart && prior.ShuffleRecruitWeaponLevels && !prior.GasparInKaku && !prior.ShuffleEnemyDrops &&
        !prior.ShuffleDropRarity && prior.PotchMultiplier == 1, "An existing recruit-rules save acquired the new opt-ins.");
    ToranOpenWorldRulesBinding.Store(directory, previous, profile, prior);
    Check(File.ReadAllText(path) == recruitRules, "An existing rules binding was replaced.");
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, previous, profile, new OpenWorldOptions(prior.Features, prior.RecruitmentMode, 4, potchMultiplier: 3)));
    File.WriteAllText(path, recruitRules.Replace("\n8191\n", "\n8192\n"));
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, previous, profile));
    File.WriteAllText(path, recruitRules.Replace("rules-v2", "rules-v3") + "0\n");
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, previous, profile));
    var v3 = recruitRules.Replace("rules-v2", "rules-v3") + "3\n";
    File.WriteAllText(path, v3);
    foreach (bool match in new[] { true, false })
    {
        var converted = ToranOpenWorldRulesBinding.Load(directory, previous, profile, match);
        Check(converted.MatchRecruitLevelsToTir == match && converted.PotchMultiplier == 3, "An older run lost its settings.");
        ToranOpenWorldRulesBinding.Store(directory, previous, profile, converted);
        Check(File.ReadAllText(path) == v3, "Re-saving a legacy snapshot changed its binding.");
        string next = new(match ? 'd' : 'e', 64);
        ToranOpenWorldRulesBinding.Store(directory, next, profile, converted);
        Check(ToranOpenWorldRulesBinding.Load(directory, next, profile, !match).MatchRecruitLevelsToTir == match,
            "A new snapshot forgot the adopted level rule.");
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, next, profile,
            new OpenWorldOptions(converted.Features, converted.RecruitmentMode, converted.ExperienceMultiplier,
                potchMultiplier: converted.PotchMultiplier, matchRecruitLevelsToTir: !match)));
    }
    foreach (var invalid in new[] { "", "Other\n", "Tir\nLevel1\n" })
    {
        File.WriteAllText(path, v3.Replace("rules-v3", "rules-v4") + invalid);
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, previous, profile));
    }
    string v4 = v3.Replace("rules-v3", "rules-v4") + "Tir\n";
    File.WriteAllText(path, v4);
    var old = ToranOpenWorldRulesBinding.Load(directory, previous, profile, false);
    Check(old.EnemyDifficulty is null && old.BossDifficulty is null && old.MatchRecruitLevelsToTir, "r45 gained expanded difficulty rules.");
    ToranOpenWorldRulesBinding.Store(directory, previous, profile, old);
    Check(File.ReadAllText(path) == v4, "Saving the old identity rewrote r45 rules.");
    string descendant = new('f', 64);
    ToranOpenWorldRulesBinding.Store(directory, descendant, profile, old);
    Check(ToranOpenWorldRulesBinding.Load(directory, descendant, profile).EnemyDifficulty is null, "An r45 descendant changed algorithms.");
    var enemy = new EncounterDifficulty(true, new(3, 41), new(70, 201), new(-10, 3), new(-15, 23));
    var boss = new EncounterDifficulty(false, new(1, 99), new(65, 255), new(0, 20), new(0, 55));
    var newRules = new OpenWorldOptions(old.Features, old.RecruitmentMode, old.ExperienceMultiplier, old.PotchMultiplier, false, enemy, boss);
    string expanded = new('9', 64);
    ToranOpenWorldRulesBinding.Store(directory, expanded, profile, newRules);
    ToranOpenWorldRulesBinding.Store(directory, expanded, profile, newRules);
    var reloaded = ToranOpenWorldRulesBinding.Load(directory, expanded, profile);
    Check(reloaded.EnemyDifficulty?.Serialize() == enemy.Serialize() && reloaded.BossDifficulty?.Serialize() == boss.Serialize() &&
        !reloaded.MatchRecruitLevelsToTir, "New difficulty rules did not round-trip.");
    var newerDefaults = new OpenWorldOptions(old.Features, old.RecruitmentMode, old.ExperienceMultiplier, old.PotchMultiplier,
        false, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses);
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, expanded, profile, newerDefaults));
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, expanded, profile, old));
    string expandedPath = Path.Combine(directory, "rules", expanded + ".txt");
    var v5 = File.ReadAllText(expandedPath);
    Check(v5.StartsWith("s1-open-world-rules-v5\n", StringComparison.Ordinal), "New rules were written with a legacy schema.");
    foreach (string invalid in new[] { "1,55,41,70,201,-10,3,-15,23", "1,3,41,64,201,-10,3,-15,23", "1,3,41,70,256,-10,3,-15,23", "2,3,41,70,201,-10,3,-15,23" })
    {
        File.WriteAllText(expandedPath, v5.Replace(enemy.Serialize(), invalid));
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, expanded, profile));
    }
    // v5 and older retain their original five-form guardian pool and attack policy.
    File.WriteAllText(expandedPath, v5);
    Check(ToranOpenWorldRulesBinding.Load(directory, expanded, profile).Variety is null, "v5 acquired new encounters.");
    foreach (var variety in new[] { EncounterVariety.None, EncounterVariety.ExpandedBosses, EncounterVariety.LegacyReserved, EncounterVariety.LegacyCombined })
    {
        string save = "6" + ((int)variety).ToString("x") + new string('0', 62);
        var rules = new OpenWorldOptions(old.Features, old.RecruitmentMode, 4, old.PotchMultiplier, true, enemy, boss, variety);
        ToranOpenWorldRulesBinding.Store(directory, save, profile, rules);
        ToranOpenWorldRulesBinding.Store(directory, save, profile, rules);
        var restored = ToranOpenWorldRulesBinding.Load(directory, save, profile);
        Check(restored.Variety == variety && restored.ExpandedBossPool == variety.HasFlag(EncounterVariety.ExpandedBosses) &&
            restored.Variety.Value.HasFlag(EncounterVariety.LegacyReserved) == variety.HasFlag(EncounterVariety.LegacyReserved), "v6 variety choices were not independent or bound.");
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, newerDefaults));
        string file = Path.Combine(directory, "rules", save + ".txt");
        var v6 = File.ReadAllText(file);
        ToranOpenWorldRulesBinding.Store(directory, save, profile, restored);
        Check(File.ReadAllText(file) == v6, "Legacy reserved flags must round-trip.");
        Check(v6.StartsWith("s1-open-world-rules-v6\n", StringComparison.Ordinal), "Variety rules used a legacy schema.");
        var revised = new OpenWorldOptions(old.Features, old.RecruitmentMode, 4, old.PotchMultiplier, true, enemy, boss, variety, sevenSealsV7: true);
        string revisedSave = "7" + save[1..];
        ToranOpenWorldRulesBinding.Store(directory, revisedSave, profile, revised);
        var fresh = ToranOpenWorldRulesBinding.Load(directory, revisedSave, profile);
        Check(!restored.SevenSealsV7 && fresh.SevenSealsV7 && !fresh.SevenSealsV8 && !fresh.NearVanilla && fresh.Variety == variety &&
            fresh.ExperienceMultiplier == 4 && fresh.MatchRecruitLevelsToTir &&
            fresh.EnemyDifficulty?.Serialize() == enemy.Serialize() && fresh.BossDifficulty?.Serialize() == boss.Serialize(),
            "Seven Seals rules changed on reload or leaked to an existing save.");
        ToranOpenWorldRulesBinding.Store(directory, revisedSave, profile, fresh);
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, fresh));
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, revisedSave, profile, restored));
        Check(File.ReadAllText(file) == v6, "A v7 collision rewrote the legacy save.");
        foreach (string invalid in new[] { "4", "-1", "03", "Standard", "" })
        {
            File.WriteAllText(file, v6[..^(2)] + invalid + "\n");
            Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
        }
    }
    var requested = OpenWorldFeatures.Recruits | OpenWorldFeatures.RecruitWeaponLevels | OpenWorldFeatures.RecruitStats;
    var challengeEnemies = EncounterDifficulty.ChallengeEnemies;
    var challengeBosses = EncounterDifficulty.ChallengeBosses;
    EncounterDifficulty Static(EncounterDifficulty d) => new(false, d.Level, d.Stat, d.AdaptiveLevel, d.AdaptiveStat);
    OpenWorldOptions Rules(EncounterDifficulty ordinary, EncounterDifficulty major, bool revised, bool near = false) =>
        new(requested, OpenWorldRecruitmentMode.Nuzlocke, 3, 4, true, ordinary, major, EncounterVariety.ExpandedBosses,
            sevenSealsV7: true, sevenSealsV8: revised, nearVanilla: near);
    foreach (var ordinary in new[] { challengeEnemies, Static(challengeEnemies) })
        foreach (var major in new[] { challengeBosses, Static(challengeBosses) })
        {
            Check(EncounterDifficulty.IsChallenge(ordinary, major), "Adaptive switches bypassed the Challenge restriction.");
            var locked = Rules(ordinary, major, true);
            Check(locked.Features == (requested & ~OpenWorldFeatures.RecruitWeaponLevels) && locked.MatchRecruitLevelsToTir &&
                locked.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke, "Challenge changed other recruit rules.");
            Check(Rules(ordinary, major, false).ShuffleRecruitWeaponLevels && Rules(ordinary, major, true, true).ShuffleRecruitWeaponLevels,
                "The Challenge restriction leaked to earlier campaigns or Near Vanilla.");
        }
    Check(Rules(EncounterDifficulty.Enemies, challengeBosses, true).ShuffleRecruitWeaponLevels &&
        Rules(challengeEnemies, EncounterDifficulty.Bosses, true).ShuffleRecruitWeaponLevels &&
        Rules(challengeEnemies, new(true, challengeBosses.Level, challengeBosses.Stat, challengeBosses.AdaptiveLevel, new(3, 14)), true).ShuffleRecruitWeaponLevels,
        "Mixed or custom difficulty locked weapons.");
    Reject<ArgumentException>(() => Rules(challengeEnemies, challengeBosses, false, true));
    Reject<ArgumentException>(() => new OpenWorldOptions(requested, OpenWorldRecruitmentMode.Roster, 1, 1, true,
        challengeEnemies, challengeBosses, null, sevenSealsV9: true));
    string previousChallenge = new('6', 64);
    var v7Challenge = Rules(challengeEnemies, challengeBosses, false);
    ToranOpenWorldRulesBinding.Store(directory, previousChallenge, profile, v7Challenge);
    Check(ToranOpenWorldRulesBinding.Load(directory, previousChallenge, profile).ShuffleRecruitWeaponLevels,
        "An existing Challenge save lost its original weapon policy.");
    foreach (var (key, settings) in new[]
    {
        ('1', Rules(EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, true)),
        ('2', Rules(EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, true, true)),
        ('3', Rules(Static(challengeEnemies), challengeBosses, true))
    })
    {
        string save = new(key, 64);
        ToranOpenWorldRulesBinding.Store(directory, save, profile, settings);
        string file = Path.Combine(directory, "rules", save + ".txt");
        string payload = File.ReadAllText(file);
        Check(payload.StartsWith("s1-open-world-rules-v8\n", StringComparison.Ordinal), "An existing v8 campaign changed schema.");
        var v8 = ToranOpenWorldRulesBinding.Load(directory, save, profile);
        Check(!v8.SevenSealsV9 && v8.SevenSealsV8 && v8.SevenSealsV7 && v8.NearVanilla == (key == '2') &&
            v8.ShuffleRecruitWeaponLevels == (key != '3') && v8.Features == settings.Features &&
            v8.ExperienceMultiplier == 3 && v8.PotchMultiplier == 4 &&
            v8.EnemyDifficulty?.Serialize() == settings.EnemyDifficulty?.Serialize() &&
            v8.BossDifficulty?.Serialize() == settings.BossDifficulty?.Serialize(), "v8 reload lost its profile or controls.");
        ToranOpenWorldRulesBinding.Store(directory, save, profile, v8);
        var opening = new OpenWorldOptions(requested, v8.RecruitmentMode, v8.ExperienceMultiplier, v8.PotchMultiplier,
            v8.MatchRecruitLevelsToTir, v8.EnemyDifficulty!, v8.BossDifficulty!, v8.Variety,
            nearVanilla: v8.NearVanilla, sevenSealsV9: true);
        string freshSave = "9" + save[1..];
        string freshFile = Path.Combine(directory, "rules", freshSave + ".txt");
        ToranOpenWorldRulesBinding.Store(directory, freshSave, profile, opening);
        var v9 = ToranOpenWorldRulesBinding.Load(directory, freshSave, profile);
        Check(!v9.SevenSealsV10 && !v9.GraduatedExperience && !v9.UsesProfileStats &&
            v9.SevenSealsV9 && v9.SevenSealsV8 && v9.SevenSealsV7 && v9.NearVanilla == v8.NearVanilla &&
            v9.Features == v8.Features && v9.ExperienceMultiplier == 3 && v9.PotchMultiplier == 4 &&
            v9.MatchRecruitLevelsToTir && v9.RecruitmentMode == v8.RecruitmentMode &&
            v9.EnemyDifficulty?.Serialize() == v8.EnemyDifficulty?.Serialize() &&
            v9.BossDifficulty?.Serialize() == v8.BossDifficulty?.Serialize(), "v9 reload lost its profile or controls.");
        ToranOpenWorldRulesBinding.Store(directory, freshSave, profile, v9);
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, freshSave, profile, v8));
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, v9));
        Check(File.ReadAllText(freshFile) == payload.Replace("rules-v8", "rules-v9").Replace(save, freshSave),
            "A v9 snapshot changed more than the rules version and save identity.");
        File.WriteAllLines(freshFile, File.ReadAllLines(freshFile)[..^1]);
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, freshSave, profile));
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, v7Challenge));
        Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile,
            Rules(EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, true, !settings.NearVanilla)));
        Check(File.ReadAllText(file) == payload, "A conflicting profile rewrote an existing save.");
        string[] rows = File.ReadAllLines(file);
        if (key == '3')
        {
            // A stale true bit must not unlock a Challenge campaign or poison future snapshots.
            var stale = rows.ToArray();
            stale[3] = ((int)requested).ToString(System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllLines(file, stale);
            var recovered = ToranOpenWorldRulesBinding.Load(directory, save, profile, matchUnspecifiedLevels: false);
            Check(!recovered.ShuffleRecruitWeaponLevels && recovered.MatchRecruitLevelsToTir &&
                recovered.Features == settings.Features, "Stored Challenge ignored its effective recruit policy.");
            string resumed = new('4', 64);
            ToranOpenWorldRulesBinding.Store(directory, resumed, profile, recovered);
            string[] resumedRules = File.ReadAllLines(Path.Combine(directory, "rules", resumed + ".txt"));
            Check(resumedRules[0] == rows[0] && resumedRules[3] == rows[3],
                "The next snapshot changed rules or resurrected a stale weapon flag.");
        }
        foreach (var (index, value) in new[]
        {
            (0, "s1-open-world-rules-v7"), (1, identity), (2, "another-profile"), (3, "65536"),
            (7, "Unknown"), (8, "not-a-bound"), (9, "1,0,99,65,100,0,1,0,2"),
            (10, "4"), (11, "unknown"), (11, "")
        })
        {
            var invalid = rows.ToArray();
            invalid[index] = value;
            File.WriteAllLines(file, invalid);
            Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
        }
        foreach (string[] invalid in new[] { rows[..^1], rows.Append("unexpected").ToArray(), Array.Empty<string>() })
        {
            File.WriteAllLines(file, invalid);
            Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
            Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, settings));
            Check(File.ReadAllLines(file).SequenceEqual(invalid), "A malformed sidecar was overwritten.");
        }
    }
    // Keep the v10 local levels, v11 endgame levels and v12 HP rules distinct across reloads.
    Check(EncounterDifficulty.EndgameBossHpLimit(SevenSealsDifficulty.Original) == 30000 &&
        EncounterDifficulty.EndgameBossHpLimit(SevenSealsDifficulty.Hard) == 35400 &&
        EncounterDifficulty.EndgameBossHpLimit(SevenSealsDifficulty.Expert) == 39000, "Unexpected endgame HP limits.");
    var defaults = new OpenWorldOptions(requested, OpenWorldRecruitmentMode.Roster, 1, 1, true,
        challengeEnemies, challengeBosses, EncounterVariety.None, sevenSealsV12: true);
    Check(defaults.SevenSealsV12 && defaults.ScalesEndgameBosses && defaults.UsesProfileStats &&
        defaults.Difficulty == SevenSealsDifficulty.Original &&
        defaults.GraduatedExperience && defaults.ShuffleRecruitWeaponLevels, "Fresh profile inherited stale Challenge settings.");
    int checks = 0;
    int[] versions = [10, 11, 12];
    foreach (var preset in Enum.GetValues<SevenSealsDifficulty>())
    {
        foreach (int version in versions)
            for (int mask = 0; mask < 16; mask++)
            {
                bool enemiesOn = (mask & 1) != 0, bossesOn = (mask & 2) != 0, ceiling = (mask & 4) != 0;
                var mode = (mask & 8) != 0 ? OpenWorldRecruitmentMode.Nuzlocke : OpenWorldRecruitmentMode.Roster;
                var flags = requested | (enemiesOn ? OpenWorldFeatures.Enemies : 0) | (bossesOn ? OpenWorldFeatures.Bosses : 0);
                OpenWorldOptions Profile(SevenSealsDifficulty selected, bool capped, int revision) =>
                    new(flags, mode, 2, 3, false, Static(challengeEnemies), challengeBosses, EncounterVariety.ExpandedBosses,
                        nearVanilla: true, sevenSealsV10: revision == 10, difficulty: selected, graduatedExperience: capped,
                        sevenSealsV11: revision == 11, sevenSealsV12: revision == 12);
                string save = (1024 + checks++).ToString("x64");
                var rules = Profile(preset, ceiling, version);
                ToranOpenWorldRulesBinding.Store(directory, save, profile, rules);
                var restored = ToranOpenWorldRulesBinding.Load(directory, save, profile);
                bool custom = preset == SevenSealsDifficulty.Custom;
                Check(restored.SevenSealsV12 == (version == 12) && restored.SevenSealsV11 == (version >= 11) &&
                    restored.ScalesEndgameBosses == (version >= 11 && !custom) &&
                    restored.SevenSealsV10 && restored.SevenSealsV9 && restored.Difficulty == preset &&
                    restored.UsesProfileStats != custom && restored.NearVanilla == custom && restored.GraduatedExperience == ceiling &&
                    restored.ShuffleEnemies == enemiesOn && restored.ShuffleBosses == bossesOn && restored.RecruitmentMode == mode &&
                    restored.ShuffleRecruitWeaponLevels && restored.ShuffleRecruitStats && restored.ExperienceMultiplier == 2 &&
                    restored.PotchMultiplier == 3 && !restored.MatchRecruitLevelsToTir && restored.ExpandedBossPool &&
                    restored.EnemyDifficulty?.Serialize() == (custom ? Static(challengeEnemies) : EncounterDifficulty.Enemies).Serialize() &&
                    restored.BossDifficulty?.Serialize() == (custom ? challengeBosses : EncounterDifficulty.Bosses).Serialize(),
                    "Restoring the campaign changed its scaling, profile, shuffles, roster or rewards.");
                ToranOpenWorldRulesBinding.Store(directory, save, profile, restored);
                foreach (int otherVersion in versions.Where(v => v != version))
                    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, Profile(preset, ceiling, otherVersion)));
                Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, Profile(preset, !ceiling, version)));
                var other = preset == SevenSealsDifficulty.Hard ? SevenSealsDifficulty.Expert : SevenSealsDifficulty.Hard;
                Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Store(directory, save, profile, Profile(other, ceiling, version)));
                string file = Path.Combine(directory, "rules", save + ".txt");
                var lines = File.ReadAllLines(file);
                Check(lines.Length == 14 && lines[0] == $"s1-open-world-rules-v{version}" &&
                    lines[12] == preset.ToString() && lines[13] == (ceiling ? "Graduated" : "Native"), "Profile sidecar identity changed.");
                if (mask != 0) continue;
                foreach (var (index, value) in new[] { (0, "s1-open-world-rules-v9"), (12, "1"), (12, "Unknown"), (12, "99"), (13, "On") })
                {
                    var invalid = lines.ToArray();
                    invalid[index] = value;
                    File.WriteAllLines(file, invalid);
                    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
                }
                File.WriteAllLines(file, lines[..^1]);
                Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
            }
    }
    Console.WriteLine($"Passed {checks} v10/v11/v12 profile, shuffle, roster, XP ceiling and endgame scaling combinations.");
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(old.Features, old.RecruitmentMode, 4, 1, true, enemy, boss, (EncounterVariety)4));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions((OpenWorldFeatures)65536));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(potchMultiplier: 5));
    Reject<FileNotFoundException>(() => ToranOpenWorldRulesBinding.Load(directory, build, profile));
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, identity, original));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(experienceMultiplier: 5));
    Console.WriteLine("Passed 256 campaign rules round trips, legacy and v7 bindings, v8 and v9 Challenge and Near Vanilla saves.");
}
finally { Directory.Delete(directory, true); }
