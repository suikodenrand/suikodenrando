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
    Check(!discovery.LevelOneStart && discovery.ExperienceMultiplier == 1, "Legacy save inherited new-run rules.");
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
        foreach (string invalid in new[] { "4", "-1", "03", "Standard", "" })
        {
            File.WriteAllText(file, v6[..^(2)] + invalid + "\n");
            Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, save, profile));
        }
    }
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(old.Features, old.RecruitmentMode, 4, 1, true, enemy, boss, (EncounterVariety)4));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions((OpenWorldFeatures)65536));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(potchMultiplier: 5));
    Reject<FileNotFoundException>(() => ToranOpenWorldRulesBinding.Load(directory, build, profile));
    Reject<InvalidDataException>(() => ToranOpenWorldRulesBinding.Load(directory, identity, original));
    Reject<ArgumentOutOfRangeException>(() => new OpenWorldOptions(experienceMultiplier: 5));
    Console.WriteLine("Passed 256 campaign rules round trips, expanded difficulty and legacy save bindings through r45.");
}
finally { Directory.Delete(directory, true); }
