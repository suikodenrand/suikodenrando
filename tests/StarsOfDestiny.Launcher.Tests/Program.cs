using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

int passed = 0;
string root = Path.Combine(Path.GetTempPath(), "stars-launcher-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
void Reject(Action action)
{
    try { action(); }
    catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException) { return; }
    throw new InvalidOperationException("Expected operation to be rejected.");
}
void Case(string name, Action run)
{
    run();
    passed++;
    Console.WriteLine("PASS " + name);
}
string NewGame()
{
    string game = Path.Combine(root, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(game, "BepInEx", "config"));
    string plugins = Path.Combine(game, "BepInEx", "plugins");
    Directory.CreateDirectory(plugins);
    // Metadata-only supported-host fixture; never executed or loaded as a game plugin.
    File.Copy(typeof(object).Assembly.Location, Path.Combine(plugins, "SuikodenRandomizer.dll"));
    return game;
}
string Config(string game, string name) => Path.Combine(game, "BepInEx", "config", name);

// The launcher always previews a new game. Invoke the shared save report
// writer to compare old and new saves without a game install.
static string SavedReport(SettingsWorkspace world, string seed, int version,
    OpenWorldRecruitmentMode mode = OpenWorldRecruitmentMode.Roster, EncounterDifficulty? enemies = null, bool near = false,
    EncounterDifficulty? bosses = null)
{
    var writer = typeof(SettingsWorkspace).Assembly.GetType("SuikodenRandomizer.AvatarPlugin.OpenWorldSpoiler")!
        .GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
        .Single(method => method.Name == "Write" && method.GetParameters().Length == 9);
    var profile = SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile.CreateOpenWorld(seed, true);
    var features = bosses is null ? OpenWorldOptions.DefaultFeatures : OpenWorldOptions.DefaultFeatures & ~OpenWorldFeatures.BossStats;
    // Keep the multiplier identical across versions so only the rules can distinguish their reports.
    var rules = new OpenWorldOptions(features, mode, 1, 1, true,
        enemies ?? EncounterDifficulty.Enemies, bosses ?? EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses,
        sevenSealsV7: version == 7, sevenSealsV8: version == 8, nearVanilla: near, sevenSealsV9: version == 9,
        sevenSealsV10: version == 10, difficulty: near ? SevenSealsDifficulty.Custom : SevenSealsDifficulty.Original,
        sevenSealsV11: version == 11, sevenSealsV12: version == 12);
    return (string)writer.Invoke(null, [world.ConfigDirectory, profile, rules, null, false, SealTravel.Progressive, true, true, true])!;
}

try
{
    Case("Disabled Shuffle, Permanent Death and legacy Nuzlocke cannot launch into campaign saves", () =>
    {
        void RequireBlocked(Action launch)
        {
            try { launch(); }
            catch (InvalidOperationException error) when (error.Message.Contains("Enable Stars of Destiny")) { return; }
            throw new InvalidOperationException("A disabled randomizer could open a campaign.");
        }
        foreach (int number in new[] { 1, 2 })
        {
            string game = NewGame();
            var ordinary = new CampaignProfile(game, number, PlayMode.Shuffle);
            var dedicated = ordinary.PermanentDeathProfile();
            var workspace = SettingsWorkspace.LoadProfile(ordinary, () => false);
            var plugins = new ProfilePlugins(ordinary);
            workspace.SetBoolean("shared.enabled", false);
            RequireBlocked(() => workspace.SaveForPlay(plugins));
            workspace.SetBoolean($"s{number}.story.PermanentRosterLosses", true);
            RequireBlocked(() => workspace.SaveForPlay(plugins));
            Check(!Directory.Exists(dedicated.Root) && !File.Exists(Path.Combine(ordinary.Config, SettingsCatalog.SharedFile)),
                "A blocked launch saved settings or created a new campaign.");
            foreach (var profile in new[] { ordinary, dedicated, new CampaignProfile(game, number, PlayMode.Nuzlocke) })
            {
                profile.Initialize();
                string shared = Path.Combine(profile.Config, SettingsCatalog.SharedFile);
                File.WriteAllText(shared, "[General]\nEnabled = false\n");
                string slot = Path.Combine(profile.Saves, "Data1");
                File.WriteAllText(slot, profile.Id);
                RequireBlocked(() => profile.Prepare(new ProfilePlugins(profile)));
                Check(File.ReadAllText(slot) == profile.Id && !File.Exists(Path.Combine(profile.Root, "plugins.json")),
                    "A blocked launch changed the profile.");
            }
            var staged = SettingsWorkspace.LoadProfile(ordinary, () => false);
            staged.Set($"s{number}.seed", "Later");
            staged.SaveForPlay(plugins, launch: false);
            Check(!staged.GetBoolean("shared.enabled") && !staged.IsDirty, "Apply settings forced the randomizer on.");
            staged.SetBoolean("shared.enabled", true);
            Check(staged.SaveForPlay(plugins).Profile.Root == ordinary.Root, "Re-enabling Shuffle did not restore the launch path.");
            var plain = new CampaignProfile(game, number, PlayMode.PluginsOnly);
            var regular = SettingsWorkspace.LoadProfile(plain, () => false);
            regular.SetBoolean("shared.enabled", false);
            Check(regular.SaveForPlay(new ProfilePlugins(plain)).Profile.Saves == Path.Combine(game, "Save"),
                "Plugins Only no longer uses regular saves.");
        }
    });
    Case("Save conversions respect mode, profile, Steam account and effective Fix slots", () => SaveConversionChecks.Run(NewGame()));
    foreach (int number in new[] { 1, 2 })
        Case($"S{number} rebuilds bind Shuffle presets and restore their full save bundles", () => RebuildPresetChecks.Run(NewGame(), number));
    Case("Shuffle cast previews protect saved rules and keep legacy rebuilds reversible", () => BindingSafetyChecks.Run(NewGame()));
    Case("Shuffle reports use the saved campaign and leave files untouched", ShuffleSourceChecks.Run);
    ShuffleNativeChecks.Run();
    Case("Shuffled Unites start on for both games and every built-in preset, with a persistent opt-out", () =>
    {
        foreach (int game in new[] { 1, 2 })
        {
            var profile = new CampaignProfile(NewGame(), game, PlayMode.Shuffle);
            string key = $"s{game}.unites";
            var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
            Check(workspace.GetBoolean(key) && !workspace.IsDirty, $"S{game} needs a saved setting to start with Unites.");
            var presets = new ShufflePresets(workspace);
            foreach (var preset in presets.Entries.Where(p => p.BuiltIn))
            {
                workspace.SetBoolean(key, false);
                presets.Stage(preset);
                Check(workspace.GetBoolean(key), $"S{game} {preset.Name} did not enable Unites.");
            }
            workspace.SetBoolean(key, false);
            presets.Save("No Unites");
            workspace.Save();
            workspace = SettingsWorkspace.LoadProfile(profile, () => false);
            Check(!workspace.GetBoolean(key), $"S{game} forgot the explicit opt-out.");
            presets = new ShufflePresets(workspace);
            workspace.SetBoolean(key, true);
            presets.Stage(presets.Entries.Single(p => !p.BuiltIn));
            Check(!workspace.GetBoolean(key), $"S{game} ignored the personal preset's opt-out.");
            var legacy = SettingsWorkspace.LoadProfile(new CampaignProfile(profile.GameFolder, game, PlayMode.Nuzlocke), () => false);
            Check(legacy.GetBoolean(key), $"S{game} legacy roster did not start with Unites.");
        }
        var world = SettingsWorkspace.LoadProfile(new CampaignProfile(NewGame(), 1, PlayMode.OpenWorld), () => false);
        Check(world.GetBoolean("s1.unites") && !world.GetBoolean("s1.talismanPreview"), "Seven Seals needs full Unites by default.");
    });
    Case("New campaign previews show only active variety rules and preserve previous reports", () =>
    {
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false);
        world.Set("s1.seed", "matched-416");
        world.Set("world.Difficulty", "Expert");
        world.SetBoolean("world.ShuffleEnemies", true);
        world.SetBoolean("world.ShuffleBosses", true);
        string oldPath = world.GenerateOpenWorldSpoiler();
        string old = File.ReadAllText(oldPath);
        foreach (string key in new[] { "MixedFormations", "WiderStats", "EnemyVariants", "BossVariants", "ShuffleRecruitGrowth" })
            world.SetBoolean("world." + key, true);
        string path = world.GenerateOpenWorldSpoiler();
        string updated = File.ReadAllText(path);
        Check(oldPath != path && old == File.ReadAllText(oldPath) && !old.Contains("Elite (violet)") &&
            updated.Contains("Elite (violet)") && updated.Contains("Veteran (amber)") && updated.Contains("100–140%") &&
            updated.Contains("105–145%") && updated.Contains("Possible opponents") &&
            updated.Contains("Mix formation types") && updated.Contains("Shuffle growth rates") &&
            path == world.GenerateOpenWorldSpoiler() && updated == File.ReadAllText(path), "Open World reused a legacy report or hid variant settings.");
        foreach (int game in new[] { 1, 2 })
        {
            var profile = new CampaignProfile(NewGame(), game, PlayMode.Shuffle);
            var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
            string id = game == 1 ? "s1." : "s2.";
            string prefix = id + "story.";
            Check(!ShuffleSpoilerSource.Read(workspace).Rules.Options.ScalesEndgameBosses, "Shuffle should start without scaling.");
            var presets = new ShufflePresets(workspace);
            Check(!workspace.GetBoolean(EquipmentLockOptions.UnrestrictedId), "An old profile opted into unrestricted gear.");
            Check(presets.Entries.Count == 5 && presets.Entries.All(e => e.BuiltIn), "Missing built-in Shuffle presets.");
            foreach (var preset in presets.Entries) presets.Stage(preset);
            Check(ShuffleSpoilerSource.Read(workspace).Rules.Options.ScalesEndgameBosses, "Expert challenge did not request scaling.");
            workspace.Set("fix.MonsterHealthMultiplier", "2");
            workspace.Set("fix.MonsterDamageMultiplier", "3");
            workspace.Set(prefix + "ExperienceMultiplier", "4");
            workspace.SetBoolean(EquipmentLockOptions.UnrestrictedId, true);
            var mine = presets.Save("My party");
            workspace.SetBoolean(EquipmentLockOptions.UnrestrictedId, false);
            try { presets.Save("my PARTY"); throw new Exception("Duplicate names accepted."); }
            catch (InvalidDataException) { }
            try { presets.Delete(presets.Entries.First()); throw new Exception("Built-in removed."); }
            catch (InvalidOperationException) { }
            workspace.Set(id + "seed", "matched-416");
            workspace.Set("fix.SaveSlots", "40");
            File.WriteAllText(Path.Combine(profile.Root, "Presets", Guid.NewGuid().ToString("N") + ".json"), "{");
            presets = new ShufflePresets(workspace);
            Check(presets.Skipped == 1 && presets.Entries.Last().Name == mine.Name, "Personal preset did not survive reopening.");
            presets.Stage(presets.Entries.First());
            var vanilla = ShuffleSpoilerSource.Read(workspace).Rules.Options;
            Check(!vanilla.ScalesEndgameBosses && vanilla.Features == OpenWorldFeatures.None && vanilla.Extras == CampaignExtras.None &&
                vanilla.ExperienceMultiplier == 1 && vanilla.PotchMultiplier == 1 && !vanilla.GraduatedExperience &&
                workspace.Get("fix.MonsterHealthMultiplier") == "1" && workspace.Get("fix.MonsterDamageMultiplier") == "1" &&
                workspace.Get(id + "seed") == "matched-416", "Characters only leaked combat changes or changed the seed.");
            presets.Stage(presets.Entries.Last());
            Check(workspace.GetBoolean(EquipmentLockOptions.UnrestrictedId), "Personal preset lost the all-gear option.");
            Check(workspace.Get("fix.MonsterHealthMultiplier") == "2" && workspace.Get("fix.SaveSlots") == "40" &&
                workspace.Get(id + "seed") == "matched-416" && workspace.GetBoolean(prefix + "EndgameBossScaling"),
                "Using a personal preset lost the scaling switch or overwrote unrelated settings.");
            presets.Stage(presets.Entries.First());
            mine = presets.Save(mine.Name, presets.Entries.Last());
            Check(!presets.Changes(mine).Any(), "Updated personal preset still contains changed settings.");
            presets.Delete(mine);
            Check(new ShufflePresets(workspace).Entries.Count == 5, "Deleted preset returned.");
            workspace.SetBoolean(prefix + "EndgameBossScaling", true);
            workspace.Set(prefix + "Difficulty", "Hard");
            foreach (string key in new[] { "ShuffleEnemies", "ShuffleBosses", "MixedFormations", "WiderStats", "EnemyVariants", "MoreBosses",
                "BossVariants", "ShuffleRecruitGrowth", "GraduatedExperience", "ShuffleEnemyDrops", "ShuffleDropRarity" })
                workspace.SetBoolean(prefix + key, true);
            var input = ShuffleSpoilerSource.Read(workspace);
            string folder = Environment.GetEnvironmentVariable("SOD_GAME_DIR") ?? profile.GameFolder;
            string html = ShuffleSpoiler.Render(input, folder);
            Check(input.Rules.Options is { StoryProfiles: true, UsesProfileStats: true, MoreBosses: true, GraduatedExperience: true } &&
                !html.Contains("Seven Seals") && html.Contains("90–130%") && html.Contains("93–133%") &&
                html.Contains("Enemy variants") && html.Contains("Boss variants") && html.Contains("Graduated XP ceiling"),
                "Shuffle report disagrees with the active profile.");
            if (game == 1 || Environment.GetEnvironmentVariable("SOD_S2_BATTLE_RECORDS") is { Length: > 0 })
                Check(html.Contains("Elite (violet)") && html.Contains("Veteran (amber)") && html.Contains("id=\"foes\"") &&
                    (game != 2 || html.Contains("Golden Wolf") && html.Contains("va11_00[9]") && html.Contains("Native") &&
                        html.Contains("boss_gwo1[0]") && html.Contains("Double Head")), "Matched Shuffle report omitted supported actors.");
            else Check(html.Contains("Unverified local battle data"), "Missing native assets were treated as verified.");
            if (game == 1)
            {
                string[] actors = html.Split("id=\"foes\"")[1].Split("</section>")[0].Split("</tr>");
                Check(actors.Count(s => s.Contains("vzv_map_00_battle_00_monster_data_") && s.Contains("75 → 75–99")) == 3 &&
                    actors.Count(s => s.Contains("vf2_map_09_battle_01_monster_data_") && s.Contains("60 → 60–99")) == 2 &&
                    actors.Count(s => s.Contains("ve3_map_20_battle_01_monster_data_") && s.Contains("55 → 55–99")) == 1,
                    "Scripted form stats were missing from the Shuffle preview.");
            }
            Check(html == ShuffleSpoiler.Render(input, folder), "Rendering the same preview rerolled it.");
            string exported = workspace.ExportPreset();
            workspace.Set(prefix + "Difficulty", "Custom");
            Check(!ShuffleSpoilerSource.Read(workspace).Rules.Options.UsesProfileStats, "Custom mode inherited the preset.");
            workspace.StagePreset(exported);
            Check(workspace.ExportPreset() == exported && ShuffleSpoilerSource.Read(workspace).Rules.Options.WiderStats,
                "An exported profile lost its extras.");
        }
    });
    Case("Partial variety presets leave difficulty alone and full v1.0.4 presets clear new opt-ins", () =>
    {
        foreach (int number in new[] { 1, 2, 0 })
        {
            bool world = number == 0;
            var workspace = world ? SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false) :
                SettingsWorkspace.LoadProfile(new CampaignProfile(NewGame(), number, PlayMode.Shuffle), () => false);
            string file = number == 2 ? SettingsCatalog.S2File : SettingsCatalog.S1File;
            string section = world ? "OpenWorld" : StoryRandomizerRules.Section;
            string prefix = world ? "world." : $"s{number}.story.";
            string Preset(string config) => System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = workspace.PresetSchema,
                configFiles = new Dictionary<string, string> { [file] = config }
            });
            var extras = Enum.GetNames<CampaignExtras>().Skip(1).Where(key => !world || key != "MoreBosses").ToArray();
            using var exported = System.Text.Json.JsonDocument.Parse(workspace.ExportPreset());
            var raw = IniDocument.Parse(exported.RootElement.GetProperty("configFiles").GetProperty(file).GetString()!);
            var old = IniDocument.Parse("");
            foreach (var entry in raw.Entries())
                if (entry.Section == section && !extras.Contains(entry.Key) && (world || entry.Key is not ("GraduatedExperience" or "Difficulty")))
                    old.Set(section, entry.Key, entry.Value);
            foreach (string key in extras) workspace.SetBoolean(prefix + key, true);
            workspace.Set(prefix + "Difficulty", "Expert");
            workspace.SetBoolean(prefix + "GraduatedExperience", !world);
            if (world) workspace.SetBoolean("world.NearVanilla", true);
            workspace.StagePreset(Preset($"[{section}]\nenemyvariants=false"));
            Check(workspace.Get(prefix + "Difficulty") == "Expert" && (!world || workspace.GetBoolean("world.NearVanilla")) &&
                !workspace.GetBoolean(prefix + "EnemyVariants") && workspace.GetBoolean(prefix + "BossVariants") &&
                workspace.GetBoolean(prefix + "GraduatedExperience") == !world, "Variant import edited difficulty or unrelated fields.");
            workspace.StagePreset(Preset($"[{section}]\nBossAdaptive=true"));
            Check(workspace.Get(prefix + "Difficulty") == "Custom" && (!world || !workspace.GetBoolean("world.NearVanilla")) &&
                workspace.GetBoolean(prefix + "BossVariants"), "Partial legacy ranges did not keep other settings.");
            workspace.StagePreset(Preset(old.Render()));
            Check(workspace.Get(prefix + "Difficulty") == "Original" && extras.All(key => workspace.GetBoolean(prefix + key) == (key == "VariantAbilities")) &&
                workspace.GetBoolean(prefix + "GraduatedExperience") == world, prefix + "retained unrelated options from a newer profile.");
            if (!world)
            {
                old.Set(section, "ShuffleEnemyStats", "true");
                workspace.StagePreset(Preset(old.Render()));
                Check(workspace.Get(prefix + "Difficulty") == "Custom" && workspace.GetBoolean(prefix + "ShuffleEnemyStats"),
                    "Legacy manual Shuffle rules were lost on import.");
            }
        }
    });
    Case("Shuffle previews and saved exports share the Open World navigation without modifying bindings", () =>
    {
        foreach (int game in new[] { 1, 2 })
        {
            var profile = new CampaignProfile(NewGame(), game, PlayMode.Shuffle);
            var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
            string prefix = game == 1 ? "s1." : "s2.";
            workspace.Set(prefix + "seed", "pending seed");
            workspace.SetBoolean(prefix + "chests", false);
            var path = ShuffleBindingFixture.WriteBinding(profile, new string('f', 64), true);
            var files = Directory.GetFiles(profile.Loader, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
            string preview = ShuffleSpoiler.Write(workspace);
            string saved = ShuffleSpoiler.Write(workspace, path);
            string html = File.ReadAllText(saved);
            Check(saved != preview && File.ReadAllText(preview).Contains("pending seed") && !html.Contains("pending seed") &&
                html.Contains("f9f93352a2") && html.Contains("Saved campaign") && html.Contains("4× Potch") && html.Contains("Changes only") &&
                !html.Contains("Seven Seals") && html.Contains("id=\"recruits\"") && html.Contains("id=\"shops\"") &&
                html.Contains("id=\"bosses\"") && html.Contains("id=\"drops\"") && html.Contains("id=\"treasure\"") &&
                html.Contains("id=\"kits\"") && html.Contains("id=\"rules\""), "Missing or incorrect saved report section.");
            Check(ShuffleSpoiler.Write(workspace, path) == saved && workspace.IsDirty &&
                files.All(f => File.ReadAllBytes(f.Key).SequenceEqual(f.Value)), "Export mutated a campaign or rerolled the report.");
            if (game == 2)
            {
                Check(html.Contains("Unverified"), "Absent retail inputs must be reported.");
                if (Environment.GetEnvironmentVariable("SOD_GAME_DIR") is { Length: > 0 } localGame)
                {
                    var input = ShuffleSpoilerSource.Read(workspace, path);
                    var matched = ShuffleSpoiler.Render(input, localGame);
                    Check(matched.Contains("Healing pond") && matched.Contains("Fire Wall [0/8]</td><td>Double-Edged Orb [32/82]") &&
                        matched.Contains("Silver Hat [16/8]") && matched.Contains("Viktor’s camp"), "The Suikoden II spoiler doesn't match the expected locations and items from the game files.");
                }
            }
        }
    });
    Case("The three current randomized campaigns isolate saves, settings and mode selection", () =>
    {
        string game = NewGame();
        File.WriteAllText(Path.Combine(game, GameInstallation.GameExeName), "Fixture");
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\nMode = FixedRandom\n");
        CampaignProfile.CreateFolders(game);
        var campaigns = (from number in new[] { 1, 2 }
                         from mode in Enum.GetValues<PlayMode>()
                         where CampaignProfile.Offered(number, mode)
                         let campaign = new CampaignProfile(game, number, mode)
                         where campaign.Randomized
                         select campaign).ToArray();
        Check(campaigns.Length == 3 && campaigns.Select(x => x.Saves).Distinct().Count() == 3 &&
              campaigns.Select(x => x.Config).Distinct().Count() == 3, "Campaigns share directories.");
        foreach (int number in new[] { 1, 2 })
            foreach (var mode in new[] { PlayMode.FixedRoster, PlayMode.RandomRoster, PlayMode.Nuzlocke })
            {
                var removed = new CampaignProfile(game, number, mode);
                Check(!CampaignProfile.Offered(number, mode) && !Directory.Exists(removed.Root), "Archived profile created.");
                Reject(() => removed.LaunchInfo("steam.exe"));
            }
        Reject(() => new CampaignProfile(game, 2, PlayMode.OpenWorld));
        Reject(() => new CampaignProfile(game, 2, PlayMode.Liberation));
        foreach (var campaign in campaigns)
        {
            Check(Directory.Exists(campaign.Config) && Directory.Exists(campaign.Saves), "Profile folders missing.");
            var workspace = SettingsWorkspace.LoadProfile(campaign);
            if (campaign.World != null) continue;
            var doc = workspace.Documents[campaign.Game == 1 ? SettingsCatalog.S1File : SettingsCatalog.S2File];
            Check(doc.Get("Shuffle", "Mode", "Shuffle") == "Shuffle", campaign.Id + " mode was not pinned.");
            Check(doc.Get("StoryRandomizer", "PermanentRosterLosses", "false") == "false", "New Shuffle defaulted to permanent losses.");
            File.WriteAllText(Path.Combine(campaign.Saves, "Data1"), campaign.Id);
            Check(campaign.LaunchInfo("steam.exe").ArgumentList.Last() == Path.Combine(campaign.Loader, "core", "BepInEx.Unity.IL2CPP.dll"), "Wrong loader selected.");
        }
        Check(campaigns.Where(c => c.World == null).All(c => File.ReadAllText(Path.Combine(c.Saves, "Data1")) == c.Id), "A campaign overwrote another save.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)) == "[Shuffle]\nMode = FixedRandom\n", "Changed legacy settings.");
    });
    Case("Permanent Death isolates manual and automatic slots, launch paths and campaign records in both games", () =>
    {
        string game = NewGame();
        string exe = Path.Combine(game, GameInstallation.GameExeName);
        File.WriteAllText(exe, "Fixture");
        foreach (int number in new[] { 1, 2 })
        {
            var ordinary = new CampaignProfile(game, number, PlayMode.Shuffle);
            var legacy = new CampaignProfile(game, number, PlayMode.Nuzlocke);
            var workspace = SettingsWorkspace.LoadProfile(ordinary, () => false);
            var plugins = new ProfilePlugins(ordinary);
            string key = $"s{number}.story.PermanentRosterLosses";
            string seed = $"s{number}.seed";
            string[] Slots(CampaignProfile profile) =>
            [
                Path.Combine(profile.Saves, "1234", $"gsd{number}", "Data1"),
                Path.Combine(profile.Saves, "1234", $"gsd{number}", "AutoSave"),
                Path.Combine(profile.Config, "SuikodenRandomizer", number == 1 ? "avatar-shuffle" : "gsd2-campaigns", "same-id.json")
            ];
            void Fill(CampaignProfile profile)
            {
                foreach (string path in Slots(profile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, profile.Id);
                }
            }
            Fill(ordinary);
            Fill(legacy);
            workspace.SetBoolean(key, true);
            workspace.Set(seed, "Castle1");
            var preview = workspace.PlayProfile!;
            Check(!Directory.Exists(preview.Root), "A checkbox edit started a campaign.");
            var selected = workspace.SaveForPlay(plugins);
            var dedicated = selected.Profile;
            Check(SettingsWorkspace.LoadProfile(dedicated, () => false).GetBoolean($"s{dedicated.Game}.unites"),
                "Permanent Death did not keep the default Unite setting.");
            Check(dedicated.Root == preview.Root && dedicated.PermanentDeath && Slots(dedicated).All(path => !File.Exists(path)) &&
                dedicated.Root == Path.Combine(game, "StarsOfDestiny", ordinary.GameName, "Permanent Death") &&
                dedicated.DirectLaunchInfo(exe).ArgumentList.Last() == dedicated.LaunchInfo("steam.exe").ArgumentList.Last() &&
                dedicated.LaunchInfo("steam.exe").ArgumentList.Last() == Path.Combine(dedicated.Loader, "core", "BepInEx.Unity.IL2CPP.dll"),
                "Launch selected another profile or imported another campaign.");
            Fill(dedicated);
            workspace.SetBoolean(key, false);
            Check(workspace.SaveForPlay(plugins).Profile.Root == ordinary.Root, "Turning the mode off lost normal Shuffle.");
            workspace.SetBoolean(key, true);
            workspace.Set(seed, "Castle2");
            workspace.SetBoolean($"s{dedicated.Game}.unites", false);
            workspace.SaveForPlay(plugins);
            Check(!SettingsWorkspace.LoadProfile(dedicated, () => false).GetBoolean($"s{dedicated.Game}.unites"),
                "Permanent Death did not receive the explicit Unite opt-out.");
            Check(SettingsWorkspace.LoadProfile(dedicated, () => false).Get(seed) == "Castle2", "Stale seed copied into Permanent Death.");
            foreach (var profile in new[] { dedicated, ordinary, legacy })
                Check(Slots(profile).All(path => File.ReadAllText(path) == profile.Id), "A saved run was moved or overwritten.");
        }
    });
    Case("Legacy Nuzlocke imports copy native saves with their bindings and sidecars in both games", () => SaveConversionChecks.CheckLegacyNuzlockeImport(NewGame()));
    Case("Seven Seals maps old recruitment preferences for new games and preserves Liberation", () =>
    {
        string game = NewGame();
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(game), () => false);
        var archive = SettingsWorkspace.LoadOpenWorld(new CampaignProfile(game, 1, PlayMode.Liberation).World!, () => false);
        Check(world.Get("world.RecruitmentMode") == "Roster" && archive.Get("world.RecruitmentMode") == "FieldExchange",
            "The new Seven Seals default changed Liberation.");
        string legacyPreset = world.ExportPreset().Replace("RecruitmentMode = Roster", "RecruitmentMode = FieldExchange", StringComparison.Ordinal);
        Check(legacyPreset.Contains("RecruitmentMode = FieldExchange", StringComparison.Ordinal), "Legacy preset fixture missing.");
        world.StagePreset(legacyPreset);
        Check(world.Get("world.RecruitmentMode") == "Roster" && world.Validate().Count == 0, "Old preferences did not resolve to Roster.");
        world.Save();
        Check(world.Documents[SettingsCatalog.S1File].Get("OpenWorld", "RecruitmentMode") == "Roster" &&
            !Directory.Exists(archive.ConfigDirectory), "Saving a new preference did not save Roster or touched the archive.");
    });
    Case("Profiles leave retired configs and saves alone and safely import legacy presets", () =>
    {
        string game = NewGame();
        var archived = new CampaignProfile(game, 1, PlayMode.RandomRoster);
        Directory.CreateDirectory(archived.Saves);
        string original = Path.Combine(archived.Saves, "Data1");
        File.WriteAllText(original, "archive");
        const string preview = "[Preview]\nEnabled=true\nActiveAtb=true\n[CTB]\nEnabled=true";
        File.WriteAllText(Config(game, SettingsCatalog.AtbFile), preview);
        var campaign = new CampaignProfile(game, 1, PlayMode.Shuffle);
        campaign.Initialize();
        string legacy = Path.Combine(campaign.Config, SettingsCatalog.AtbFile);
        Check(!File.Exists(legacy), "New profile copied the preview.");
        File.WriteAllText(legacy, preview);
        var profile = SettingsWorkspace.LoadProfile(campaign);
        var old = SettingsWorkspace.Load(game);
        old.Set("s1.mode", "FixedChosen");
        old.Set("s1.companions", "11,12,13,14,15");
        old.Set("s1.seed", "classic");
        profile.StagePreset(old.ExportConfiguration(), useSeed: true);
        profile.SetBoolean("s1.unites", true);
        Check(profile.Get("s1.seed") == "classic" && profile.Get("s1.mode") == "Shuffle"
            && !profile.ExportPreset().Contains("Companions") && !profile.ExportPreset().Contains(SettingsCatalog.AtbFile),
            "An archived preset changed the mode or exported hidden settings.");
        profile.Save();
        Check(File.ReadAllText(legacy) == preview && File.ReadAllText(original) == "archive", "Archived data was overwritten.");
    });
    Case("Open World imports prefixed saves once without adopting ordinary Steam slots", () =>
    {
        string game = NewGame();
        string old = Path.Combine(game, "StarsOfDestiny", "OpenWorld", "BepInEx", "config");
        string steam = Path.Combine(game, "Save", "1234", "gsd1");
        Directory.CreateDirectory(old);
        Directory.CreateDirectory(steam);
        File.WriteAllText(Path.Combine(old, "world.cfg"), "world");
        File.WriteAllText(Path.Combine(steam, "OpenWorld_v1_Data1"), "world save");
        File.WriteAllText(Path.Combine(steam, "Data1"), "normal save");
        File.WriteAllText(Path.Combine(steam, "Data2"), "unbound");
        var world = new CampaignProfile(game, 1, PlayMode.OpenWorld);
        var shuffle = new CampaignProfile(game, 1, PlayMode.Shuffle);
        world.Initialize();
        shuffle.Initialize();
        var liberation = new CampaignProfile(game, 1, PlayMode.Liberation);
        liberation.Initialize();
        Check(!Directory.EnumerateFiles(liberation.Saves, "*", SearchOption.AllDirectories).Any() &&
            !File.Exists(Path.Combine(liberation.Config, "world.cfg")), "Liberation adopted Seven Seals saves or settings.");
        string save = Path.Combine(world.Saves, "1234", "gsd1", "Data1");
        Check(File.ReadAllText(save) == "world save" && File.ReadAllText(Path.Combine(world.Config, "world.cfg")) == "world", "Lost legacy data.");
        Check(!File.Exists(Path.Combine(world.Saves, "1234", "gsd1", "Data2")) && !Directory.EnumerateFiles(shuffle.Saves, "*", SearchOption.AllDirectories).Any(), "Imported a vanilla slot.");
        File.WriteAllText(save, "progress");
        world.Initialize();
        Check(File.ReadAllText(save) == "progress" && File.ReadAllText(Path.Combine(steam, "Data1")) == "normal save" &&
            File.ReadAllText(Path.Combine(steam, "OpenWorld_v1_Data1")) == "world save", "Import rewrote an existing save.");
    });
    Case("PopTracker keeps live tracking and spoiler choices local to Seven Seals", () =>
    {
        string game = NewGame();
        var campaign = new CampaignProfile(game, 1, PlayMode.OpenWorld);
        var keys = SettingsWorkspace.LoadProfile(campaign);
        var archived = SettingsWorkspace.LoadProfile(new CampaignProfile(game, 1, PlayMode.Liberation));
        archived.SetBoolean("tracker.autoOpen", true);
        var story = SettingsWorkspace.LoadProfile(new CampaignProfile(game, 1, PlayMode.Shuffle));
        Check(keys.GetBoolean("tracker.enabled") && !PopTrackerLaunch.ShouldAutoOpen(keys) && keys.Get("tracker.mode") == "standard",
            "Tracking must be spoiler safe with automatic launch off on first use.");
        keys.Set("tracker.mode", "Developer");
        keys.SetBoolean("tracker.autoOpen", true);
        Check(PopTrackerLaunch.ShouldAutoOpen(keys) && !PopTrackerLaunch.ShouldAutoOpen(story), "Auto-opened a story profile.");
        Reject(() => story.Set("tracker.mode", "blind"));
        Reject(() => keys.Set("tracker.mode", "invalid"));
        keys.SaveChanges();
        var restored = SettingsWorkspace.LoadProfile(campaign);
        Check(restored.Get("tracker.mode") == "developer" && PopTrackerLaunch.ShouldAutoOpen(restored) &&
            archived.Get("tracker.mode") == "standard" && !PopTrackerLaunch.ShouldAutoOpen(archived), "Tracker preferences leaked between modes.");
        Check(!keys.ExportPreset().Contains("[Tracker]", StringComparison.Ordinal), "A shared seed preset included local tracker preferences.");
        Reject(() => restored.StagePreset(System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = restored.PresetSchema,
            configFiles = new System.Collections.Generic.Dictionary<string, string> { [SettingsCatalog.S1File] = "[Tracker]\nMode=developer\n" }
        })));
        restored.SetBoolean("tracker.enabled", false);
        Check(!PopTrackerLaunch.ShouldAutoOpen(restored), "Disabled tracking still started PopTracker.");
    });
    Case("PopTracker launches the selected variant from the bundled pack without overwriting user files", () =>
    {
        string project = Path.Combine(NewGame(), "My Project");
        string launcher = Path.Combine(project, "open-world-s1", "artifacts", "OpenWorldLauncher");
        string preferences = Path.Combine(project, "preferences");
        string exe = Path.Combine(project, "poptracker", "poptracker.exe");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "test only");
        Check(PopTrackerLaunch.Detect(launcher, preferences) == exe, "Missing development installation.");
        Reject(() => PopTrackerLaunch.OpenInfo(PlayMode.OpenWorld, launcher, preferences, null));
        Reject(() => PopTrackerLaunch.Remember(Path.Combine(launcher, "Other.exe"), preferences));
        string pack = Path.Combine(launcher, PopTrackerLaunch.PackName);
        File.WriteAllText(pack, "external pack");
        var external = PopTrackerLaunch.OpenInfo(PlayMode.OpenWorld, launcher, preferences, null);
        Check(!external.UseShellExecute && external.FileName == exe && external.ArgumentList.SequenceEqual(new[] { "--pack-variant", "seals", pack }),
            "The Seven Seals ZIP path was not a literal argument.");
        Reject(() => PopTrackerLaunch.OpenInfo(PlayMode.Shuffle, launcher, preferences, null));
        Reject(() => PopTrackerLaunch.OpenInfo(PlayMode.Liberation, launcher, preferences, null));
        PopTrackerLaunch.Remember(exe, preferences);
        using var payload = new MemoryStream(new byte[] { 1, 2, 3 });
        var bundled = PopTrackerLaunch.OpenInfo(PlayMode.OpenWorld, project, preferences, payload);
        string cache = bundled.ArgumentList[2];
        Check(bundled.FileName == exe && bundled.ArgumentList[1] == "seals" && File.ReadAllBytes(cache).SequenceEqual(payload.ToArray()),
            "Installed launcher lost the chosen executable or bundled variant.");
        File.WriteAllText(cache, "local edits");
        payload.Position = 0;
        Reject(() => PopTrackerLaunch.OpenInfo(PlayMode.OpenWorld, project, preferences, payload));
        Check(File.ReadAllText(cache) == "local edits" && File.ReadAllText(pack) == "external pack", "A modified pack was overwritten.");
    });
    Case("Liberation has its own objective, settings, presets, seeds and save folder", () =>
    {
        string game = NewGame();
        var seals = SettingsWorkspace.LoadProfile(new CampaignProfile(game, 1, PlayMode.OpenWorld));
        var mode = new CampaignProfile(game, 1, PlayMode.Liberation);
        var keys = SettingsWorkspace.LoadProfile(mode);
        Reject(() => keys.Set("world.Difficulty", "Hard"));
        Reject(() => keys.SetBoolean("world.GraduatedExperience", true));
        Check(mode.Id == "s1/Liberation" && mode.Root == Path.Combine(game, "StarsOfDestiny", "Suikoden I", "Liberation") &&
            File.ReadAllText(Path.Combine(mode.Loader, CampaignProfile.Marker)) == mode.Id, "Missing Liberation profile identity.");
        Check(keys.Get("world.LiberationStart") == "gregminster" && keys.Get("world.LiberationFlight") == "earned" &&
            keys.Get("world.ExperienceMultiplier") == "2" && seals.Get("world.ExperienceMultiplier") == "1",
            "The Seven Seals XP default affected Liberation or its starting rules.");
        keys.Set("s1.seed", "AGILEN");
        keys.Set("world.LiberationStart", "toran");
        keys.Set("world.LiberationFlight", "start");
        keys.Documents[SettingsCatalog.S1File].Set("OpenWorld", "Objective", "seals");
        keys.SaveChanges();
        seals.Set("s1.seed", "Independent seals seed");
        seals.SaveChanges();
        keys.Reload();
        Check(keys.Get("world.LiberationStart") == "toran" && keys.Get("world.LiberationFlight") == "start" &&
            keys.Get("world.ExperienceMultiplier") == "2" && seals.Get("world.ExperienceMultiplier") == "1" &&
            keys.Get("s1.seed") == "AGILEN" && keys.Documents[SettingsCatalog.S1File].Get("OpenWorld", "Objective") == "liberation" &&
            seals.Documents[SettingsCatalog.S1File].Get("OpenWorld", "Objective") == "seals",
            "The two campaigns did not save their own objective and rules.");
        string preview = keys.GenerateOpenWorldSpoiler();
        var report = System.Net.WebUtility.HtmlDecode(File.ReadAllText(preview));
        var story = StarsOfDestiny.Liberation.LiberationGenerator.Create("AGILEN", "toran", "start");
        Check(Path.GetDirectoryName(preview) == keys.OpenWorld!.SpoilerDirectory &&
            report.Contains("Liberation Campaign") && report.Contains("One possible route") && report.Contains("Golden Hydra") &&
            !report.Contains("Guardians only") && !report.Contains("Six equal shares") && !report.Contains("Native battle XP") &&
            !report.Contains("Seeded by checkpoint") &&
            story.KeyNames.Values.All(name => report.Contains(name, StringComparison.Ordinal)) &&
            !report.Contains("Collect all seven seals", StringComparison.OrdinalIgnoreCase) &&
            !report.Contains("After seven seals", StringComparison.OrdinalIgnoreCase), "Missing keys or incorrect Seven Seals guidance in Liberation spoiler.");
        Check(!keys.GetBoolean("world.PannuYakuta") && !report.Contains("Capture the gate or defeat the garrison"), "Tactics must be opt-in.");
        Reject(() => seals.SetBoolean("world.PannuYakuta", true));
        keys.SetBoolean("world.PannuYakuta", true);
        keys.SaveChanges();
        keys.Reload();
        var tactical = keys.GenerateOpenWorldSpoiler();
        string bridge = StarsOfDestiny.Liberation.PannuBattle.Label(StarsOfDestiny.Liberation.PannuBattle.SeedBridge(story.Seed));
        Check(keys.GetBoolean("world.PannuYakuta") && tactical != preview && File.ReadAllText(tactical).Contains("Advance to " + bridge) &&
            File.ReadAllText(tactical).Contains("Capture the gate or defeat the garrison"), "Pannu seed, route and profile must agree.");
        keys.SetBoolean("world.PannuYakuta", false);
        keys.Set("world.LiberationFlight", "earned");
        Check(keys.GenerateOpenWorldSpoiler() != preview, "Different flight rules overwrote the Liberation spoiler.");
        Reject(() => seals.StagePreset(keys.ExportPreset()));
        Reject(() => keys.StagePreset(seals.ExportPreset()));
        Reject(() => keys.Set("world.LiberationStart", "wrong"));
        Reject(() => new CampaignProfile(game, 1, PlayMode.Liberation, seals.OpenWorld!.Root));
    });

    Case("Plugins Only stages selected groups independently and Vanilla starts without a loader", () =>
    {
        string game = NewGame();
        foreach (string path in new[] { GameInstallation.GameExeName, "winhttp.dll", "dotnet/coreclr.dll", "BepInEx/core/BepInEx.Unity.IL2CPP.dll",
            "BepInEx/plugins/PKCore.dll", "BepInEx/plugins/Suikoden_Fix.dll", "BepInEx/plugins/StarsOfDestinyMusic/StarsOfDestiny.Music.Plugin.dll",
            "BepInEx/plugins/StarsOfDestinyMusic/support.dll" })
        {
            string file = Path.Combine(game, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "fixture");
        }
        var first = new CampaignProfile(game, 1, PlayMode.PluginsOnly);
        var second = new CampaignProfile(game, 2, PlayMode.PluginsOnly);
        var vanilla = new CampaignProfile(game, 1, PlayMode.Vanilla);
        const string preview = "SuikodenRandomizer.S1BattlePreview.dll";
        string shared = Path.Combine(game, "BepInEx", "plugins", preview);
        File.WriteAllText(shared, "old plugin");
        Directory.CreateDirectory(Path.Combine(first.Loader, "plugins"));
        File.Copy(shared, Path.Combine(first.Loader, "plugins", preview));
        var plugins = new ProfilePlugins(first);
        Check(!plugins.Enabled(preview), "The archived preview is enabled.");
        Check(plugins.Choices.Count == 3 && plugins.Choices.All(p => p.Installed && plugins.Enabled(p.Key)), "Extras should default on.");
        first.Prepare(plugins);
        string root = Path.Combine(first.Loader, "plugins");
        Check(Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories).Length == 4 &&
            !File.Exists(Path.Combine(root, "SuikodenRandomizer.dll")), "Plugins Only included the host or lost a dependency.");
        Check(File.ReadAllText(shared) == "old plugin" &&
            Directory.GetFiles(Path.Combine(first.Root, "Disabled plugins"), preview, SearchOption.AllDirectories).Length == 1,
            "The shared preview was changed or the profile copy was not archived.");
        var stale = new ProfilePlugins(first);
        plugins.Set("StarsOfDestinyMusic", false);
        first.Prepare(plugins);
        try { first.Prepare(stale); throw new InvalidOperationException("A stale launcher could re-enable a disabled plugin."); }
        catch (IOException error) when (error.Message.Contains("Reload", StringComparison.Ordinal)) { }
        first.Prepare(new ProfilePlugins(first));
        Check(!File.Exists(Path.Combine(root, "StarsOfDestinyMusic", "support.dll")), "Reload ignored the saved choices.");
        Check(!new ProfilePlugins(first).Enabled("StarsOfDestinyMusic") && new ProfilePlugins(second).Enabled("StarsOfDestinyMusic"), "Settings leaked between games.");
        Check(Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories).Length == 2, "Disabled dependencies left in load path.");
        plugins.Set("StarsOfDestinyMusic", true);
        first.Prepare(plugins);
        Check(File.Exists(Path.Combine(root, "StarsOfDestinyMusic", "support.dll")), "Couldn't re-enable plugin.");
        vanilla.Prepare(new ProfilePlugins(vanilla));
        Check(!Directory.Exists(vanilla.Root) && vanilla.Saves == first.Saves && first.Saves == Path.Combine(game, "Save") &&
            vanilla.LaunchInfo("Steam.exe").ArgumentList.SequenceEqual(new[] { "-applaunch", "1932640", "--doorstop-enabled", "false" }), "Vanilla must use Steam without a loader.");

        string exe = Path.Combine(game, GameInstallation.GameExeName);
        var vanillaDirect = vanilla.DirectLaunchInfo(exe);
        Check(vanillaDirect.FileName == exe && vanillaDirect.WorkingDirectory == game && !vanillaDirect.UseShellExecute &&
            vanillaDirect.ArgumentList.SequenceEqual(new[] { "--doorstop-enabled", "false" }),
            "Vanilla direct launch must start the game executable without Steam or a loader.");
        foreach (var modded in new[] { first, second, new CampaignProfile(game, 1, PlayMode.OpenWorld),
            new CampaignProfile(game, 2, PlayMode.Shuffle) })
        {
            var direct = modded.DirectLaunchInfo(exe);
            Check(direct.FileName == exe && direct.WorkingDirectory == game &&
                direct.ArgumentList.SequenceEqual(new[] { "--doorstop-target-assembly",
                    Path.Combine(modded.Loader, "core", "BepInEx.Unity.IL2CPP.dll") }),
                "Direct launch must use the selected campaign loader, with no Steam arguments.");
        }
        try { first.DirectLaunchInfo(Path.Combine(game, "Other.exe")); throw new InvalidOperationException("Wrong executable accepted."); }
        catch (FileNotFoundException) { }
        try { first.DirectLaunchInfo(Path.Combine(NewGame(), GameInstallation.GameExeName)); throw new InvalidOperationException("Wrong installation accepted."); }
        catch (FileNotFoundException) { }

        string installed = Path.Combine(game, "BepInEx", "plugins");
        string installedHost = Path.Combine(installed, "SuikodenRandomizer.dll");
        File.Copy(typeof(Program).Assembly.Location, installedHost, true);
        foreach (var library in new[] { "SuikodenRandomizer.Core.dll", "SuikodenRandomizer.Shared.dll", "SuikodenRandomizer.Suikoden2.Core.dll" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, library), Path.Combine(installed, library));
        var settings = SettingsWorkspace.LoadProfile(first, () => false);
        Check(settings.GetBoolean(EquipmentLockOptions.SettingId), "Plugins Only did not unlock equipment by default.");
        string stagedHost = Path.Combine(root, "SuikodenRandomizer", "SuikodenRandomizer.dll");
        first.Prepare(new ProfilePlugins(first));
        Check(settings.GetBoolean(S1ShopEquipmentOptions.SettingId) && File.Exists(stagedHost),
            "Plugins Only did not prepare the equipped-purchase runtime by default for Suikoden I.");
        second.Prepare(new ProfilePlugins(second));
        Check(File.Exists(Path.Combine(second.Loader, "plugins", "SuikodenRandomizer", "SuikodenRandomizer.dll")),
            "Suikoden II did not stage the default equipment and runes feature.");
        settings.SetBoolean(S1ShopEquipmentOptions.SettingId, false);
        settings.SetBoolean(EquipmentLockOptions.SettingId, true);
        settings.Save();
        first.Prepare(new ProfilePlugins(first));
        Check(File.Exists(stagedHost) && File.ReadAllText(Path.Combine(first.Loader, CampaignProfile.Marker)) == "s1/PluginsOnly"
            && !Directory.Exists(Path.Combine(first.Root, "Save")), "Plugins Only did not prepare the feature with the Steam save namespace.");
        Check(SettingsWorkspace.LoadProfile(second).GetBoolean(EquipmentLockOptions.SettingId), "The default was lost in another profile.");
        settings.SetBoolean(EquipmentLockOptions.SettingId, false);
        settings.Save();
        first.Prepare(new ProfilePlugins(first));
        Check(!SettingsWorkspace.LoadProfile(first).GetBoolean(EquipmentLockOptions.SettingId) &&
            !File.Exists(stagedHost) && File.Exists(installedHost), "The explicit opt-out kept its runtime active or changed the shared installation.");
    });
    Case("Open World spoilers reproduce a staged seed, cover the HD tables and keep separate rules for the same seed", () =>
    {
        string game = NewGame();
        Reject(() => SettingsWorkspace.Load(game, () => false).GenerateOpenWorldSpoiler());
        var profile = new OpenWorldProfile(game);
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        const string seed = "qa/seed & <script>";
        world.Set("s1.seed", seed);
        world.Set("world.RecruitmentMode", "Nuzlocke");
        world.Set("world.PotchMultiplier", "4");
        world.Set("world.Difficulty", "Custom");
        world.SetBoolean("world.EnemyAdaptive", false);
        world.SetBoolean("world.BossAdaptive", false);
        void ToggleAll(bool enabled)
        {
            foreach (var setting in SettingsCatalog.All.Where(s => s.Section == "OpenWorld" && s.Kind == SettingKind.Boolean &&
                SettingsCatalog.IsOpenWorldSetting(s.FileName, s.Section, s.Key) && s.Key is not ("EnemyAdaptive" or "BossAdaptive") &&
                !Enum.TryParse<CampaignExtras>(s.Key, out _))) // Retain the original v12 comparison. Extras have their own test.
                world.SetBoolean(setting.Id, enabled);
            world.SetBoolean("s1.chests", enabled);
        }
        static string Section(string page, string id) => page.Split("<section id=\"" + id + "\">")[1].Split("</section>")[0];
        static int Rows(string page, string id) => Section(page, id).Split("<tr").Length - 2;
        ToggleAll(true);
        string path = world.GenerateOpenWorldSpoiler();
        string page = File.ReadAllText(path);
        Check(Path.GetDirectoryName(path) == profile.SpoilerDirectory && Path.GetExtension(path) == ".html" &&
            page.Contains("qa/seed &amp; &lt;script&gt;") && page.Split("<script>").Length == 2, "Unsafe seed in report name or HTML.");
        Check(world.IsDirty && !File.Exists(Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File)),
            "Preview applied the staged game settings.");
        Check(page.Contains(SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile.CreateOpenWorld(seed, true).Fingerprint)
            && page.Contains(SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create(seed).Fingerprint)
            && page.Contains("Nuzlocke") && page.Contains("4× Potch"), "Report disagrees with the campaign profiles.");
        var sealPlan = new LiberationSealPlan(seed, false, SealTravel.Progressive, fortressLayout: true);
        int optionalBoss = sealPlan.FortressSeal == 0 ? 1 : 0;
        Check(Rows(page, "rules") == 25 && Section(page, "rules").Contains("Seven Seals") &&
            Section(page, "rules").Contains("Expanded boss pool") && !Section(page, "rules").Contains("Elemental attack mix") && Rows(page, "progression") == 12 + optionalBoss
            && Section(page, "progression").Split(" base HP").Length == 8 + optionalBoss && page.Contains("Kwaba Pass") &&
            page.Contains("Boat License") && page.Contains("Wind Rune Core") && Section(page, "progression").Contains("Escape Talisman")
            && !page.Contains("Forest Trail Pass") && !page.Contains("Ruins Key") && Section(page, "progression").Contains("east courtyard")
            && Section(page, "progression").Split("-Star Seal").Length == 8 && Section(page, "chests").Contains("10 arrows"),
            "Missing rules, seals or keepsake.");
        string progression = Section(page, "progression");
        Check(progression.Contains("Venus Shell (") && progression.Contains("Sonya (") &&
            !progression.Contains("May cast ") && !Section(page, "bosses").Contains("mixed attacks") &&
            !Section(page, "battles").Contains("mixed attacks"),
            "The seven-form pool must not disclose retired settings.");
        string courierArea = System.Net.WebUtility.HtmlEncode(sealPlan.CourierChest.AreaName);
        Check(progression.Contains("Open the seal chest at " + courierArea) &&
            progression.Split(", facing ").Length == 4 + optionalBoss && progression.Contains("old man at the Gregminster fountain"),
            "The spoiler omitted a keeper location or this seed's courier destination.");
        string fortress = System.Net.WebUtility.HtmlEncode(LiberationSealPlan.FortressName);
        string reward = optionalBoss == 1 ? "Optional boss" : LiberationSealPlan.Name(sealPlan.FortressSeal);
        Check(progression.Contains($"<td>{reward}</td><td>{fortress} / Interior</td>") &&
            Section(page, "recruits").Contains(fortress), "The fortress boss or native recruit locations are missing from the seed preview.");
        string target = progression.Split("Open the seal chest at ")[1].Split(", then talk")[0];
        Check(progression.Contains("<td>" + target + "</td><td>Open the chest. Defeat the "),
            "The courier pointed at a room or tile without a seal.");
        Check(Section(page, "chests").Split("-Star Seal").Length == 4 && Section(page, "chests").Contains("Seed reward") &&
            !Section(page, "chests").Contains("Extras") && !Section(page, "chests").Contains("stack with"),
            "Key chests must show their actual reward instead of an additional item.");
        Check(Rows(page, "recruits") == 75 && Section(page, "recruits").Split(">Starting party<").Length == 3
            && Section(page, "recruits").Split(", facing ").Length == 74
            && !Section(page, "recruits").Split("<tbody>")[1].Contains("Gregminster")
            && !Section(page, "recruits").Contains("Original story encounter") && Rows(page, "starter-stats") == 75
            && Rows(page, "kits") == 75, "Missing recruit location, starting companion or base roll.");
        Check(Rows(page, "chests") == 145 && Rows(page, "shops") == 148 && Rows(page, "bosses") == 10
            && Rows(page, "battles") == 407 && Rows(page, "foes") >= 136 && Rows(page, "drops") == 165,
            "The HD catalog preview omitted a chest, shop, formation or loot slot.");
        Check(world.GenerateOpenWorldSpoiler() == path && File.ReadAllText(path) == page, "Repeated previews should agree.");
        Check(page.Contains("Training formation") && !Section(page, "foes").Contains(" (adaptive)"), "Static preview missed the training exception or assumed a party.");
        world.Set("world.AirshipMap", "Original");
        Check(world.GenerateOpenWorldSpoiler() == path && File.ReadAllText(path) == page, "A flight view changed the seed or spoiler.");
        world.SetBoolean("world.MatchRecruitLevelsToTir", false);
        string challenge = world.GenerateOpenWorldSpoiler();
        Check(challenge != path && System.Net.WebUtility.HtmlDecode(page).Contains("Tir's level when the fighter joins the roster") &&
            File.ReadAllText(challenge).Contains("<td>New recruit level</td><td>1</td>"), "The recruit level choice was lost in spoiler previews.");
        world.SetBoolean("world.MatchRecruitLevelsToTir", true);
        world.Set("world.PotchMultiplier", "1");
        string other = world.GenerateOpenWorldSpoiler();
        Check(other != path && File.ReadAllText(other).Contains("1× Potch"), "Changed rules overwrote another run.");
        ToggleAll(false);
        string plain = File.ReadAllText(world.GenerateOpenWorldSpoiler());
        Check(Rows(plain, "chests") == 145 && !Section(page, "chests").Contains("(protected)")
            && Section(plain, "chests").Contains("Blinking Mirror (#81)</td><td>Mega Medicine (#72)")
            && !Section(plain, "chests").Contains("Escape Talisman (#73)</td><td>Inventory")
            && Section(plain, "chests").Contains("Escape Talisman</td><td>Party Items")
            && Section(plain, "chests").Contains("Flowing Water Cane (#86)</td><td>Flowing Orb (#166)"),
            "The preview omitted an Open World replacement or displayed a stock quest reward.");
        foreach (var payout in OpenWorldPayoutChest.All)
        {
            string from = $"{payout.FlagIndex} / 0x{payout.FlagMask:X2}</td><td>{payout.OriginalAmount} Potch</td><td>";
            string kind = payout.IsExperience(seed) ? " XP</td><td>Each living active fighter" : " Potch</td><td>Party funds";
            Check(Section(page, "chests").Contains(from + payout.Reward(seed) + kind)
                && Section(plain, "chests").Contains(from + payout.OriginalAmount + " Potch</td><td>Party funds"),
                "Payout chest amount, currency or recipient disagreed with the seed.");
        }
        foreach (string id in new[] { "starter-stats", "bosses", "battles", "foes" })
            Check(!Section(plain, id).Contains("class=\"changed\""), "Disabled rolls still changed " + id);
        foreach (string id in new[] { "kits", "shops", "drops" })
            Check(Section(plain, id).Contains("class=\"changed\""), "Talisman removal did not apply with disabled " + id + " shuffling.");
        Check(Rows(plain, "progression") == 8 + optionalBoss && !plain.Contains("10 arrows") && !plain.Contains("Shuffled")
            && Section(plain, "recruits").Split("class=\"changed\"").Length == 3 && File.ReadAllText(path) == page,
            "Disabling shuffles lost the two opening companions, retained bonus loot or replaced the first report.");
        world.StageValue(SettingsCatalog.Find("s1.seed"), "");
        Reject(() => world.GenerateOpenWorldSpoiler());
    });

    Case("Seven Seals profiles share the graduated ceiling and preserve independent randomization", () =>
    {
        var profile = new OpenWorldProfile(NewGame());
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(world.Get("world.Difficulty") == "Original" && world.GetBoolean("world.GraduatedExperience") &&
            world.Get("world.ExperienceMultiplier") == "1", "Fresh Seven Seals defaults changed.");
        Reject(() => world.Set("world.Difficulty", "Challenge"));
        world.Set("s1.seed", "fe563cf1fd");
        world.SetBoolean("world.ShuffleRecruitWeaponLevels", true);
        world.SetBoolean("world.ShuffleEnemyStats", false);
        world.SetBoolean("world.ShuffleBossStats", false);
        world.SetBoolean("world.NearVanilla", true);
        var reports = new HashSet<string>();
        foreach (string name in new[] { "Hard", "Expert", "Original" })
        {
            world.Set("world.Difficulty", name);
            string path = world.GenerateOpenWorldSpoiler();
            string text = System.Net.WebUtility.HtmlDecode(File.ReadAllText(path));
            Check(reports.Add(path) && text.Contains("Encounter curve</td><td>" + name) && text.Contains("Graduated battle XP") &&
                !text.Contains("Encounter curve</td><td>Near Vanilla") && !world.CustomDifficulty &&
                !world.ChallengeWeaponLock && world.GetBoolean("world.ShuffleRecruitWeaponLevels"),
                name + " retained the custom curve or lost its own report.");
            string progression = text.Split("<section id=\"progression\">")[1].Split("</section>")[0];
            string foes = text.Split("<section id=\"foes\">")[1].Split("</section>")[0];
            string cap = name switch { "Hard" => "35,400", "Expert" => "39,000", _ => "30,000" };
            Check(text.Contains("Above party median 60, up to " + cap + " base HP per actor") &&
                (name == "Original" || System.Text.RegularExpressions.Regex.IsMatch(progression, @"–3[1-9]\d{3} base HP")),
                "Missing endgame HP bonus or incorrect cap in " + name + " preview.");
            Check(text.Contains("Both cap at level 99") && progression.Split("–99,").Length >= 8 &&
                foes.Split("</tr>").Count(r => r.Contains("vzv_map_00_battle_00_monster_data_") && r.Contains("75 → 75–99")) == 3 &&
                foes.Split("</tr>").Any(r => r.Contains("vac_map_28_battle_01_monster_data_00") && r.Contains("60 → 60–99")) &&
                (name != "Original" || foes.Contains("10000 → 10000–18356")),
                "Missing endgame level or HP range for " + name + " guardians, bridge boss or Hydra.");
            world.SetBoolean("world.GraduatedExperience", false);
            string uncapped = world.GenerateOpenWorldSpoiler();
            Check(reports.Add(uncapped) && File.ReadAllText(uncapped).Contains("Native battle XP"),
                "The XP toggle did not change the " + name + " preview.");
            string preset = world.ExportPreset();
            world.Set("world.Difficulty", "Custom");
            world.SetBoolean("world.GraduatedExperience", true);
            world.StagePreset(preset);
            world.SaveChanges();
            world.Reload();
            Check(world.Get("world.Difficulty") == name && !world.GetBoolean("world.GraduatedExperience") &&
                world.GenerateOpenWorldSpoiler() == uncapped && world.GetBoolean("world.NearVanilla"),
                "Preset import or reload lost " + name + " or its stored Custom preferences.");
            world.SetBoolean("world.GraduatedExperience", true);
        }
    });

    Case("Seven Seals persists independent difficulty ranges and previews adaptive bounds", () =>
    {
        var profile = new OpenWorldProfile(NewGame());
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        world.Set("s1.seed", "difficulty-preview");
        world.Set("world.Difficulty", "Custom");
        Check(world.GetBoolean("world.EnemyAdaptive") && world.GetBoolean("world.BossAdaptive") &&
            EncounterDifficulty.Settings(false).Concat(EncounterDifficulty.Settings(true))
                .All(setting => world.Get("world." + setting.Key) == setting.Default.ToString()),
            "New campaigns did not pick up Standard difficulty.");
        string standard = world.GenerateOpenWorldSpoiler();
        Check(File.ReadAllText(standard).Contains("HP, adaptive"), "The Standard guardian preview did not show adaptive bounds.");
        world.Set("world.EnemyLevelMax", "72");
        world.Set("world.BossLevelMin", "1");
        world.Set("world.BossStatMax", "223");
        world.SetBoolean("world.EnemyAdaptive", false);
        world.Set("world.BossAdaptiveLevelMin", "-11");
        world.Set("world.BossAdaptiveStatMax", "42");
        Check(world.Get("world.EnemyLevelMin") == "1" && world.Get("world.EnemyStatMax") == EncounterDifficulty.Enemies.Stat.Maximum.ToString() &&
            !world.GetBoolean("world.EnemyAdaptive") && world.GetBoolean("world.BossAdaptive") &&
            world.Get("world.BossLevelMax") == EncounterDifficulty.Bosses.Level.Maximum.ToString(),
            "Editing one encounter class changed the other.");
        string adaptive = world.GenerateOpenWorldSpoiler();
        Check(adaptive != standard && File.ReadAllText(adaptive).Contains("HP, adaptive"), "Custom rules did not produce a distinct adaptive guardian preview.");
        string preset = world.ExportPreset();
        world.Save();
        var loaded = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(loaded.GenerateOpenWorldSpoiler() == adaptive && loaded.Get("world.BossAdaptiveLevelMin") == "-11" &&
            loaded.Get("world.EnemyLevelMax") == "72", "Difficulty ranges did not persist after reopening.");
        loaded.Set("world.EnemyLevelMin", "80");
        Check(loaded.Validate().Count > 0, "Launcher accepted an inverted range.");
        Reject(() => loaded.GenerateOpenWorldSpoiler());
        Reject(() => loaded.Set("world.BossStatMax", "256"));
        loaded.StagePreset(preset);
        Check(loaded.GenerateOpenWorldSpoiler() == adaptive && loaded.Validate().Count == 0 &&
            loaded.Get("world.BossAdaptiveStatMax") == "42", "Difficulty preset did not restore the staged rules.");
    });

    Case("Challenge disables random weapon levels and restores the previous setting when you leave it", () =>
    {
        const string weapon = "world.ShuffleRecruitWeaponLevels";
        var profile = new OpenWorldProfile(NewGame());
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        world.Set("s1.seed", "130");
        world.Set("world.Difficulty", "Custom");
        world.SetBoolean(weapon, true);
        world.Set("world.ExperienceMultiplier", "3");
        world.SetBoolean("world.ShuffleRecruitStats", true);
        world.SetBoolean("world.ShuffleBossStats", false);
        foreach (var bound in EncounterDifficulty.Settings(false, EncounterDifficulty.ChallengeEnemies)
            .Concat(EncounterDifficulty.Settings(true, EncounterDifficulty.ChallengeBosses)))
            world.Set("world." + bound.Key, bound.Value.ToString());
        world.SetBoolean("world.EnemyAdaptive", false);
        world.SetBoolean("world.BossAdaptive", false);
        world.SetBoolean(weapon, true);
        Check(world.ChallengeWeaponLock && !world.GetBoolean(weapon), "An unchecked adaptive or variation switch bypassed the lock.");
        using var preset = System.Text.Json.JsonDocument.Parse(world.ExportPreset());
        string exported = preset.RootElement.GetProperty("configFiles").GetProperty(SettingsCatalog.S1File).GetString()!;
        Check(IniDocument.Parse(exported).Get("OpenWorld", "ShuffleRecruitWeaponLevels") == "false",
            "Export disclosed an inactive weapon roll.");
        world.SaveChanges();
        string file = Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File);
        Check(IniDocument.Parse(File.ReadAllText(file)).Get("OpenWorld", "ShuffleRecruitWeaponLevels") == "false",
            "Challenge saved the previous weapon preference in the game config.");
        world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(world.ChallengeWeaponLock && !world.GetBoolean(weapon) && !world.IsDirty &&
            world.Get("world.ExperienceMultiplier") == "3" && world.GetBoolean("world.ShuffleRecruitStats"),
            "Challenge changed unrelated settings or lost its effective lock after reload.");
        world.Set("world.EnemyLevelMax", "82");
        Check(!world.ChallengeWeaponLock && world.GetBoolean(weapon), "Custom limits did not recover the local preference.");
        world.SaveChanges();
        world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(!world.ChallengeWeaponLock && world.GetBoolean(weapon), "Leaving Challenge did not persist the restored weapon roll.");
        world.SetBoolean("world.NearVanilla", true);
        var old = IniDocument.Parse(string.Join("\n", exported.Split('\n').Where(line =>
            !line.StartsWith("NearVanilla", StringComparison.Ordinal) && !line.StartsWith("Difficulty", StringComparison.Ordinal) &&
            !line.StartsWith("GraduatedExperience", StringComparison.Ordinal))));
        world.Set("world.Difficulty", "Expert");
        Check(!world.ChallengeWeaponLock && world.GetBoolean(weapon), "Custom Challenge lock leaked into Expert.");
        old.Set("OpenWorld", "ShuffleRecruitWeaponLevels", "true");
        world.StagePreset(System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = world.PresetSchema,
            configFiles = new Dictionary<string, string> { [SettingsCatalog.S1File] = old.Render() }
        }));
        Check(world.CustomDifficulty && world.ChallengeWeaponLock && !world.GetBoolean(weapon) && !world.GetBoolean("world.NearVanilla"),
            "Importing an older Challenge preset retained Near Vanilla or a forbidden weapon roll.");
        world.SetBoolean("world.NearVanilla", true);
        Check(!world.ChallengeWeaponLock && world.GetBoolean(weapon), "A customized Near Vanilla campaign inherited Challenge's lock.");
    });

    Case("Near Vanilla keeps its own preview through custom limits, export and reload", () =>
    {
        var profile = new OpenWorldProfile(NewGame());
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        world.Set("s1.seed", "130");
        world.SetBoolean("s1.chests", false);
        world.Set("world.Difficulty", "Custom");
        Check(!world.GetBoolean("world.NearVanilla"), "New campaigns silently switched to Near Vanilla.");
        string standard = world.GenerateOpenWorldSpoiler();
        world.SetBoolean("world.NearVanilla", true);
        string near = world.GenerateOpenWorldSpoiler();
        Check(near != standard && near != SavedReport(world, "130", 8, near: true) &&
            near != SavedReport(world, "130", 9, near: true) && near != SavedReport(world, "130", 10, near: true) &&
            near != SavedReport(world, "130", 11, near: true) && near == SavedReport(world, "130", 12, near: true) &&
            !File.ReadAllText(near).Contains("Both cap at level 99") &&
            File.ReadAllText(near).Contains("Encounter curve</td><td>Near Vanilla"), "Near Vanilla collided with Standard.");
        world.SetBoolean("world.EnemyAdaptive", false);
        world.Set("world.BossLevelMax", "70");
        string customized = world.GenerateOpenWorldSpoiler();
        string preset = world.ExportPreset();
        world.SaveChanges();
        var reopened = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(reopened.GetBoolean("world.NearVanilla") && reopened.GenerateOpenWorldSpoiler() == customized,
            "Reload changed the selected curve.");
        reopened.SetBoolean("world.NearVanilla", false);
        reopened.StagePreset(preset);
        Check(reopened.GetBoolean("world.NearVanilla") && !reopened.GetBoolean("world.EnemyAdaptive") &&
            reopened.Get("world.BossLevelMax") == "70" && reopened.GenerateOpenWorldSpoiler() == customized,
            "Preset import lost the curve or manual edits.");
    });

    Case("Seven Seals defaults to native XP and retains explicit campaign multipliers", () =>
    {
        const string xp = "world.ExperienceMultiplier";
        var profile = new OpenWorldProfile(NewGame());
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        string file = Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File);
        Check(world.Get(xp) == "1" && !File.Exists(file), "A fresh Seven Seals profile changed disk or started above 1×.");
        world.Set("s1.seed", "fe563cf1fd");
        world.SaveChanges();
        Check(IniDocument.Parse(File.ReadAllText(file)).Get("OpenWorld", "ExperienceMultiplier") == "1",
            "The saved runtime config disagrees with the native XP default.");
        foreach (string value in new[] { "2", "3", "4" })
        {
            File.WriteAllText(file, $"[OpenWorld]\nExperienceMultiplier = {value}\n");
            world.Reload();
            Check(world.Get(xp) == value, "The native XP default replaced a configured multiplier.");
            string preset = world.ExportPreset();
            world.Set(xp, "1");
            world.StagePreset(preset);
            world.SaveChanges();
            world.Reload();
            Check(world.Get(xp) == value, "A saved preset or campaign setting lost its explicit XP multiplier.");
        }
    });

    Case("Shuffled attackers keep their own STR and MAG in the Seven Seals preview", () =>
    {
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false);
        world.Set("s1.seed", "fe563cf1fd");
        world.Set("world.Difficulty", "Custom");
        foreach (var bound in EncounterDifficulty.Settings(false, EncounterDifficulty.ChallengeEnemies))
            world.Set("world." + bound.Key, bound.Value.ToString());
        world.SetBoolean("world.EnemyAdaptive", false);
        string[] Rows() => System.Net.WebUtility.HtmlDecode(File.ReadAllText(world.GenerateOpenWorldSpoiler())).Split("</tr>");
        foreach (bool vary in new[] { false, true })
        {
            world.SetBoolean("world.ShuffleEnemyStats", vary);
            world.SetBoolean("world.ShuffleEnemies", true);
            var shuffled = Rows();
            Check(shuffled.Any(row => row.Contains("M001 · Mosquito") && row.Contains("Elite Soldier") &&
                row.Contains("30 → 340") && row.Contains("0 → 190")) &&
                shuffled.Any(row => row.Contains("M004 · Red Soldier Ant") && row.Contains("Magus") &&
                row.Contains("48 → 270") && row.Contains("0 → 290")), "The preview normalized a shuffled attack.");
            world.SetBoolean("world.ShuffleEnemies", false);
            Check(Rows().Any(row => row.Contains("M001 · Mosquito") && row.Contains("a_data_battle_00_monster_data_01") &&
                row.Contains(">30</td>") && !row.Contains("30 → 340")), "The original lineup kept a donor's offense.");
        }
    });

    Case("Seven Seals previews distinguish guardian rules, base stats, guard formations and staged XP", () =>
    {
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false);
        world.Set("s1.seed", "TEO");
        world.Set("world.Difficulty", "Custom");
        world.SetBoolean("world.GraduatedExperience", false);
        world.SetBoolean("world.ShuffleBossStats", false);
        world.SetBoolean("world.ShuffleEnemyStats", false);
        world.SetBoolean("world.BossAdaptive", false);
        world.Set("world.BossLevelMin", "30");
        world.Set("world.BossLevelMax", "30");
        world.Set("world.BossStatMin", "100");
        world.Set("world.BossStatMax", "100");
        world.Set("world.ExperienceMultiplier", "4");
        string Report() => System.Net.WebUtility.HtmlDecode(File.ReadAllText(world.GenerateOpenWorldSpoiler()));
        string report = Report();
        Check(report.Contains("Regular enemy stats</td><td>Inactive") &&
            report.Contains("Boss stats</td><td>Guardians only · Lv. 30 · 100% of normalized stats\nAdaptive Off") &&
            report.Contains("Crimson Sonya (Lv. 30, ") && report.Contains("base HP, scales with seals collected") &&
            report.Contains("HD difficulty and Suikoden Fix's Enemy HP multiplier") &&
            report.Contains("4× · Native battle XP") && !report.Contains("Six equal shares") &&
            !report.Contains("Training formation · varied stats"),
            "Disabled variation hid the guardian roll, varied training stats, or changed the XP setting.");
        Check(report.Contains("Palace formation · 4 fighters") && report.Contains("Palace formation · 5 fighters") &&
            !report.Contains("Seeded by checkpoint · varied stats"), "Palace guard shuffling ignored the enemy stats switch.");
        world.SetBoolean("world.ShuffleEnemies", false);
        world.SetBoolean("world.ShuffleEnemyStats", true);
        world.SetBoolean("world.EnemyAdaptive", false);
        world.Set("world.EnemyLevelMin", "5");
        world.Set("world.EnemyLevelMax", "5");
        world.Set("world.EnemyStatMin", "100");
        world.Set("world.EnemyStatMax", "100");
        report = Report();
        Check(report.Contains("Regular enemy stats</td><td>Active · Lv. 5 · 100% of normalized stats") &&
            report.Contains("Training formation") && !report.Contains("Seeded by checkpoint") &&
            report.Contains("Scripted · varied stats</td><td>vad_map_01_battle_01[0]") &&
            report.Contains("<td>Furball</td><td>5</td><td>18 → "),
            "The normalized 100% roll, training exception or independent guard stats were lost.");
        var pinned = new EncounterDifficulty(false, new(5, 5), new(100, 100), new(0, 0), new(0, 0));
        var guardian = new EncounterDifficulty(false, new(30, 30), new(100, 100), new(0, 0), new(0, 0));
        string legacy = System.Net.WebUtility.HtmlDecode(File.ReadAllText(SavedReport(world, "TEO", 6, enemies: pinned, bosses: guardian)));
        Check(legacy.Split("</tr>").Any(row => row.Contains("M000 · Furball") && row.Contains("18 → 27")) &&
            legacy.Contains("Crimson Sonya (Lv. 30, 2439 base HP)"),
            "The earlier saved difficulty rules lost their level-normalized 100% roll.");
    });

    Case("Seed 32 shows Wooden Shield on a normal shelf and keeps the previous report separate", () =>
    {
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false);
        world.Set("s1.seed", "32");
        world.SetBoolean("s1.chests", false);
        string preview = world.GenerateOpenWorldSpoiler();
        string[] Shields(string report) => System.Net.WebUtility.HtmlDecode(report)
            .Split("<section id=\"shops\">")[1].Split("</section>")[0].Split("</tr>").Skip(1)
            .Where(row => row.Split("<td>").ElementAtOrDefault(5)?.StartsWith("Wooden Shield (#", StringComparison.Ordinal) == true)
            .ToArray();
        string staged = File.ReadAllText(preview);
        string previous = SavedReport(world, "32", 6);
        string v7 = SavedReport(world, "32", 7);
        string v8 = SavedReport(world, "32", 8);
        string v9 = SavedReport(world, "32", 9);
        string v10 = SavedReport(world, "32", 10);
        string v11 = SavedReport(world, "32", 11);
        string legacy = File.ReadAllText(previous);
        Check(new[] { previous, v7, v8, v9, v10, v11, preview }.Distinct().Count() == 7 && SavedReport(world, "32", 12) == preview &&
            !File.ReadAllText(v11).Contains("Above party median 60, up to") && staged.Contains("Above party median 60, up to") &&
            !File.ReadAllText(v10).Contains("Both cap at level 99") && staged.Contains("Both cap at level 99") &&
            File.ReadAllText(preview) == staged && !File.ReadAllText(v7).Contains("Encounter curve") &&
            File.ReadAllText(v7).Contains("Six equal shares") && staged.Contains("Encounter curve") &&
            File.ReadAllText(v8).Contains("Six equal shares") && !File.ReadAllText(v8).Contains("Native battle XP") &&
            System.Net.WebUtility.HtmlDecode(File.ReadAllText(v9)).Contains("1× · Native battle XP") &&
            System.Net.WebUtility.HtmlDecode(staged).Contains("1× · Graduated battle XP") && !staged.Contains("Six equal shares") &&
            !File.ReadAllText(v8).Contains("Original physical attack") && File.ReadAllText(v9).Contains("Original physical attack") &&
            !legacy.Contains("Six equal shares") && !legacy.Contains("Seeded by checkpoint"),
            "The saved v6–v11 rules and staged v12 rules collided or changed legacy rewards.");
        Check(Shields(legacy).Single().Contains("vac/6 (alternate)") && Shields(staged).Any(row => !row.Contains("(alternate)")),
            "Seed 32 must keep the old alternate-only stock for saves and offer the shield normally in new games.");
    });

    Case("Seven Seals reports viable field invitations for local self-dependencies and cycles", () =>
    {
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(NewGame()), () => false);
        string Recruit(string report, int role) => report.Split("<section id=\"recruits\">")[1].Split("</section>")[0]
            .Split("</tr>").Single(row => row.Split("</td>")[0].Contains("<td>" + role + "/"));
        string Report() => System.Net.WebUtility.HtmlDecode(File.ReadAllText(world.GenerateOpenWorldSpoiler()));
        world.Set("s1.seed", "3");
        string report = Report();
        string mace = Recruit(report, 71);
        Check(mace.Contains("5/Mose") && mace.Contains("vs1 · map 2 (11, 41), facing left") &&
            mace.Contains("requires this fighter in the active party") && mace.Contains("field invitation after seven seals") &&
            !mace.Contains("Seek Valley") && !mace.Contains("Local encounter or alternate invitation"),
            "Seed 3 still directs Mose to recruit himself or loses his field invitation.");
        string oldRoster = File.ReadAllText(SavedReport(world, "3", 6));
        string oldExchange = File.ReadAllText(SavedReport(world, "3", 6, OpenWorldRecruitmentMode.FieldExchange));
        Check(Recruit(oldRoster, 71).Contains("field invitation after seven seals") &&
            !oldExchange.Contains("field invitation after seven seals") && Recruit(oldExchange, 71).Contains("Seek Valley"),
            "Saved Roster or Field Exchange recruitment guidance changed modes.");
        world.SetBoolean("world.ProgressiveTravel", false);
        world.Set("s1.seed", "200794a39a");
        report = Report();
        string maas = Recruit(report, 71);
        Check(maas.Contains("70/Maas") && maas.Contains("Only after all seven seals · Garan · vb4 · map 0 (4, 36), facing down") &&
            Recruit(report, 69).Contains("Only after all seven seals") && Recruit(report, 72).Contains("Only after all seven seals"),
            "A blocked smith quest looks like an immediate field meeting.");
        world.Set("s1.seed", "644804");
        report = Report();
        string meese = Recruit(report, 16);
        Check(meese.Contains("69/Meese") && meese.Contains("<td>Warriors' Village · ve1 · map 4 (33, 11), facing left</td>") &&
            meese.Contains(">Field invitation<") && Recruit(report, 72).Contains("39/Juppo"),
            "The early smithy invitation or the local smith replacement changed.");
        world.Set("s1.seed", "66");
        world.Set("world.RecruitmentMode", "Nuzlocke");
        report = Report();
        Check(Recruit(report, 71).Contains("cycle blocks the route through Meese") &&
            Recruit(report, 74).Contains("cycle blocks the route through Humphrey") &&
            Recruit(report, 71).Contains("vs1 · map 2 (11, 34)") && Recruit(report, 74).Contains("vf3 · map 0 (57, 21)") &&
            Recruit(report, 72).Contains("field invitation after seven seals") && report.Contains("never revive permanent losses"),
            "Seed 66 did not resolve both sides of the cycle and its downstream requirement.");
        world.Set("s1.seed", "513");
        Check(Recruit(Report(), 71).Contains("Already recruited"), "A starter was sent to a late alternate.");
        world.Set("s1.seed", "211");
        Check(Recruit(Report(), 51).Contains(">Field invitation<"), "An early invitation was delayed.");
        world.Set("s1.seed", "3160");
        report = Report();
        Check(Recruit(report, 71).Contains("Seek Valley") && Recruit(report, 72).Contains("Already recruited"),
            "A starter did not break the local smith dependency.");
        world.Set("s1.seed", "66");
        world.SetBoolean("world.ShuffleRecruits", false);
        report = Report();
        Check(Recruit(report, 71).Contains("Seek Valley") && !report.Contains("field invitation after seven seals"),
            "A viable unshuffled smith chain was suppressed.");
    });

    Case("Existing Open World profiles inherit compatible settings, preserve overrides, and apply each reward multiplier once", () =>
    {
        string game = NewGame();
        string ordinaryS1 = "[QualityOfLife]\nSharedBattleItems=false\nOptimizeEquipment=true\n[Inventory]\nOptimizeSources=Warehouse\n"
            + "[Battle]\nShuffledUnitesPreview=true\n[Shuffle]\nSeed=story\n[Start]\nPoint=BeforeViktor\n";
        File.WriteAllText(Config(game, SettingsCatalog.S1File), ordinaryS1);
        File.WriteAllText(Config(game, SettingsCatalog.SharedFile), "[General]\nEnabled=false\n[Interface]\nViewMode=Full\n");
        string fix = "[Misc]\nSaveSlots=48\n[Visual]\nCustomFontUI=regular-font\n[Cheat]\nExperienceMultiplier=3\nMoneyMultiplier=4\n[Movement]\nToggleDash=false\n";
        File.WriteAllText(Config(game, SettingsCatalog.FixFile), fix);
        var profile = new OpenWorldProfile(game);
        Directory.CreateDirectory(profile.ConfigDirectory);
        string worldS1 = Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File);
        string legacy = "[QualityOfLife]\nSharedBattleItems=True\nOptimizeEquipment=false\n[OpenWorld]\nPotchMultiplier=2\n[Shuffle]\nSeed=world\n";
        File.WriteAllText(worldS1, legacy);
        string privateFix = Path.Combine(profile.ConfigDirectory, SettingsCatalog.FixFile);
        File.WriteAllText(privateFix, "[Visual]\n# Default value: \nCustomFontUI=\n[Movement]\n# Default value: false\nToggleDash=true\n");
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(!world.IsDirty && File.ReadAllText(worldS1) == legacy, "Opening the profile caused edits or a disk write.");
        Check(!world.GetBoolean("s1.SharedBattleItems") && !world.GetBoolean("s1.OptimizeEquipment") && world.GetBoolean("s1.unites")
            && world.Get("s1.OptimizeSources") == "Warehouse" && world.Get("shared.view") == "Full", "Legacy defaults or custom overrides migrated incorrectly.");
        Check(world.Get("fix.SaveSlots") == "48" && world.Get("s1.seed") == "world" && world.Get("world.PotchMultiplier") == "2",
            "Shared options failed to load or ordinary settings replaced campaign rules.");
        world.Set("fix.SaveSlots", "32");
        world.Save();
        var actual = IniDocument.Parse(File.ReadAllText(privateFix));
        Check(actual.Get("Cheat", "ExperienceMultiplier") == "1" && actual.Get("Cheat", "MoneyMultiplier") == "1"
            && actual.Get("Visual", "CustomFontUI") == "regular-font" && world.GetBoolean("fix.ToggleDash") && world.GetBoolean("shared.enabled"),
            "Fix rewards stacked, native Fix defaults/overrides were mishandled or private host disabled.");
        File.WriteAllText(Config(game, SettingsCatalog.S1File), ordinaryS1.Replace("SharedBattleItems=false", "SharedBattleItems=true"));
        File.WriteAllText(Config(game, SettingsCatalog.FixFile), fix.Replace("48", "64").Replace("regular-font", "new-font"));
        world.SaveChanges();
        actual = IniDocument.Parse(File.ReadAllText(privateFix));
        Check(actual.Get("Visual", "CustomFontUI") == "new-font" && actual.Get("Misc", "SaveSlots") == "32" && world.GetBoolean("s1.SharedBattleItems"),
            "Launch failed to pick up ordinary changes or overwrote a local override.");
        Check(world.SaveChanges().ChangedFiles.Count == 0 && !world.IsDirty, "Applying unchanged shared preferences rewrote files.");
        string preset = world.ExportPreset();
        world.Set("fix.SaveSlots", "24");
        world.Set("s1.OptimizeSources", "Personal");
        world.StagePreset(preset);
        Check(world.Get("fix.SaveSlots") == "32" && world.Get("s1.OptimizeSources") == "Warehouse" && !world.IsDirty,
            "Shared settings did not round-trip through an Open World preset.");
        string invalid = System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = world.PresetSchema,
            configFiles = new System.Collections.Generic.Dictionary<string, string> { [SettingsCatalog.FixFile] = "[Cheat]\nMoneyMultiplier=2" }
        });
        Reject(() => world.StagePreset(invalid));
        Check(File.ReadAllText(Config(game, SettingsCatalog.FixFile)).Contains("MoneyMultiplier=4", StringComparison.Ordinal)
            && File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("Seed=story", StringComparison.Ordinal), "An Open World edit changed the ordinary game.");
    });

    Case("Airship maps use one sharp Continuous default and preserve explicit regional maps and old presets", () =>
    {
        Check(OpenWorldOptions.DefaultFlightMap == AirshipMap.Continuous &&
            SettingsCatalog.All.All(setting => setting.Key != "SharpContinuousMap"), "The old detail choice is still active.");
        foreach (var (oldValue, expected) in new (string?, string)[]
        {
            (null, "Continuous"), ("", "Continuous"), ("AirshipMap =   ", "Continuous"),
            ("AirshipMap = Original", "Original"), ("AirshipMap = Continuous", "Continuous"),
            ("AirshipMap = original", "Original"), ("AirshipMap = 0", "Original"), ("AirshipMap = 1", "Continuous")
        })
        {
            foreach (string detail in new[] { "", "SharpContinuousMap = false", "SharpContinuousMap = true" })
            {
                var profile = new OpenWorldProfile(NewGame());
                Directory.CreateDirectory(profile.ConfigDirectory);
                string config = Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File);
                string input = $"[OpenWorld]\n{oldValue}\n{detail}\n";
                if (oldValue != null) File.WriteAllText(config, input);
                var settings = SettingsWorkspace.LoadOpenWorld(profile, () => false);
                Check(settings.Get("world.AirshipMap") == expected && settings.Validate().Count == 0 &&
                    (oldValue == null ? !File.Exists(config) : File.ReadAllText(config) == input),
                    "Loading changed an old airship choice or wrote the profile prematurely.");
                settings.Save();
                settings.Reload();
                Check(settings.Get("world.AirshipMap") == expected &&
                    !settings.ExportPreset().Contains("SharpContinuousMap", StringComparison.OrdinalIgnoreCase),
                    "Save or export changed a map or included the retired switch.");
                settings.Set("world.AirshipMap", expected == "Continuous" ? "Original" : "Continuous");
                string presetInput = string.IsNullOrEmpty(oldValue) ? $"[OpenWorld]\nAirshipMap = {expected}\n{detail}\n" : input;
                string preset = System.Text.Json.JsonSerializer.Serialize(new
                {
                    schema = settings.PresetSchema,
                    configFiles = new Dictionary<string, string> { [SettingsCatalog.S1File] = presetInput }
                });
                settings.StagePreset(preset);
                Check(settings.Get("world.AirshipMap") == expected && settings.Validate().Count == 0,
                    "Import lost the selected map or rejected an old detail switch.");
            }
        }
    });

    Case("Open World saves and shares independent shop, recruitment, battle, treasure, reward and Kaku settings", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Start]\nPoint=BeforeViktor\n[Shuffle]\nSeed=ordinary");
        string ordinary = File.ReadAllText(Config(game, SettingsCatalog.S1File));
        var profile = new OpenWorldProfile(game);
        Directory.CreateDirectory(profile.ConfigDirectory);
        File.WriteAllText(Path.Combine(profile.ConfigDirectory, SettingsCatalog.S1File), "[OpenWorld]\nShuffleBosses = true\nVaryEnemyAttacks = true\n");
        var world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        string[] recruitOptions = { "ShuffleRecruitRunes", "ShuffleRecruitEquipment", "ShuffleRecruitItems", "ShuffleRecruitStats", "ShuffleRecruitWeaponLevels" };
        Check(recruitOptions.All(key => !world.GetBoolean("world." + key)), "Missing recruit randomization settings must default to off.");
        Check(world.GetBoolean("world.MatchRecruitLevelsToTir"), "Existing launcher configs must default to matching Tir.");
        Check(world.GetBoolean("world.ExpandedBossPool") && !SettingsCatalog.All.Any(s => s.Id == "world.VaryEnemyAttacks"), "New Seven Seals variety defaults are not enabled.");
        world.SetBoolean("world.ExpandedBossPool", false);
        Check(world.Get("world.AirshipMap") == "Continuous", "An unset profile must use the same map as a new one.");
        Reject(() => world.Set("world.AirshipMap", "Unknown"));
        Reject(() => world.Set("world.AirshipMap", "2"));
        Reject(() => world.Set("world.AirshipMap", "Original, Continuous"));
        world.Set("world.AirshipMap", "continuous");
        world.SetBoolean("world.MatchRecruitLevelsToTir", false);
        Check(world.GetBoolean("world.ShuffleBosses") && world.GetBoolean("world.ShuffleBossStats") &&
            world.Get("world.RecruitmentMode") == "Roster" && world.Get("world.ExperienceMultiplier") == "1", "Open World defaults differ.");
        world.Set("s1.seed", "fountain");
        world.Set("world.RecruitmentMode", "Nuzlocke");
        world.Set("world.ExperienceMultiplier", "4");
        var added = new[] { "world.ShuffleEnemyDrops", "world.ShuffleDropRarity", "world.GasparInKaku", "s1.chests" };
        Check(added.All(id => !world.GetBoolean(id)) && world.Get("world.PotchMultiplier") == "1", "Unexpected optional world defaults.");
        foreach (var id in added) world.SetBoolean(id, true);
        world.Set("world.PotchMultiplier", "3");
        Reject(() => world.Set("world.PotchMultiplier", "5"));
        foreach (string key in new[] { "ShufflePrices", "ShuffleItemShops", "ShuffleEnemies", "ShuffleBosses", "ShuffleRecruits" })
            world.SetBoolean("world." + key, false);
        world.SetBoolean("world.ShuffleBossStats", true);
        foreach (string key in recruitOptions) world.SetBoolean("world." + key, true);
        Reject(() => world.Set("world.RecruitmentMode", "FixedChosen"));
        Reject(() => world.Set("world.ExperienceMultiplier", "5"));
        world.Save();
        world = SettingsWorkspace.LoadOpenWorld(profile, () => false);
        Check(world.Get("s1.start") == "ToranDiscovery" && world.Get("s1.seed") == "fountain" &&
            world.Get("world.ExperienceMultiplier") == "4" && world.Get("world.RecruitmentMode") == "Nuzlocke" &&
            world.GetBoolean("world.ShuffleEquipmentShops") && !world.GetBoolean("world.ShuffleItemShops") &&
            world.GetBoolean("world.ShuffleBossStats") && !world.GetBoolean("world.ShuffleBosses"), "Settings failed to round-trip.");
        Check(!world.GetBoolean("world.ExpandedBossPool"), "Variety options did not round-trip.");
        var preset = world.ExportPreset();
        Check(!preset.Contains("VaryEnemyAttacks", StringComparison.OrdinalIgnoreCase), "Retired option leaked into a preset.");
        var oldPreset = System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = world.PresetSchema,
            configFiles = new Dictionary<string, string> { [SettingsCatalog.S1File] = "[OpenWorld]\nVaryEnemyAttacks = false\n" }
        });
        Reject(() => world.StagePreset(oldPreset));
        Check(!world.ExportPreset().Contains("VaryEnemyAttacks", StringComparison.OrdinalIgnoreCase) &&
            world.Documents[SettingsCatalog.S1File].Get("OpenWorld", "VaryEnemyAttacks", "") == "true",
            "Import changed or exposed a retired setting.");
        Check(added.All(world.GetBoolean) && world.Get("world.PotchMultiplier") == "3", "Reward, dice or treasure option lost on reload.");
        Check(!world.GetBoolean("world.MatchRecruitLevelsToTir"), "Level-one challenge mode was lost on reload.");
        Check(world.Get("world.AirshipMap") == "Continuous", "Continuous flight was lost on reload.");
        world.Set("world.AirshipMap", "Original");
        world.SetBoolean("world.MatchRecruitLevelsToTir", true);
        foreach (var id in added) world.SetBoolean(id, false);
        world.Set("world.PotchMultiplier", "2");
        foreach (string key in recruitOptions)
        {
            Check(world.GetBoolean("world." + key), "Config lost recruit option " + key);
            world.SetBoolean("world." + key, false);
        }
        world.Set("world.RecruitmentMode", "Roster");
        world.StagePreset(preset);
        Check(added.All(world.GetBoolean) && world.Get("world.PotchMultiplier") == "3", "Open World preset lost reward, dice or treasure settings.");
        Check(world.Get("world.AirshipMap") == "Continuous", "Preset lost the airship map.");
        Check(recruitOptions.All(key => world.GetBoolean("world." + key)) && !world.GetBoolean("world.MatchRecruitLevelsToTir"),
            "Preset lost a recruit option.");
        Check(world.Get("world.RecruitmentMode") == "Nuzlocke" && world.Validate().Count == 0 && world.Save().ChangedFiles.Count == 0, "Open World preset did not round-trip.");
        var standard = SettingsWorkspace.Load(game, () => false);
        Reject(() => standard.StagePreset(preset));
        Reject(() => world.StagePreset(standard.ExportPreset()));
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)) == ordinary && !standard.IsDirty, "Open World changed the ordinary campaign.");
    });

    Case("Open World provisions a private loader, retries interrupted copies, and passes its own chainloader to Steam", () =>
    {
        string game = NewGame();
        string normal = Path.Combine(game, "BepInEx");
        string fixture = typeof(SuikodenRandomizer.AvatarPlugin.ToranRecruitLoadout).Assembly.Location;
        foreach (string name in new[] { GameInstallation.GameExeName, "winhttp.dll", Path.Combine("dotnet", "coreclr.dll"),
            Path.Combine("BepInEx", "core", "BepInEx.Unity.IL2CPP.dll"), Path.Combine("BepInEx", "interop", "cache.txt") })
        {
            string path = Path.Combine(game, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name);
        }
        File.Copy(fixture, Path.Combine(normal, "plugins", "SuikodenRandomizer.dll"), true);
        foreach (var assembly in new[] { typeof(OpenWorldOptions).Assembly, typeof(SuikodenRandomizer.Shared.ActiveGame).Assembly,
            typeof(SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile).Assembly })
            File.Copy(assembly.Location, Path.Combine(normal, "plugins", Path.GetFileName(assembly.Location)), true);
        var profile = new OpenWorldProfile(game);
        profile.Prepare();
        Check(File.Exists(Path.Combine(profile.Root, OpenWorldProfile.Marker)) && File.Exists(Path.Combine(profile.Root, OpenWorldSaveSlots.LauncherMarker)) &&
            !File.Exists(Path.Combine(normal, OpenWorldProfile.Marker)),
            "The marker is missing or was written into the ordinary installation.");
        string privatePlugin = Path.Combine(profile.Root, "plugins", "SuikodenRandomizer", "SuikodenRandomizer.dll");
        File.WriteAllText(privatePlugin, "an interrupted build");
        profile.Prepare();
        Check(File.ReadAllBytes(privatePlugin).SequenceEqual(File.ReadAllBytes(fixture)), "A retry failed to restore the private runtime.");
        var existing = new OpenWorldProfile(game, profile.Root);
        existing.Prepare();
        string steam = Path.Combine(game, "steam.exe");
        File.WriteAllText(steam, "unused");
        var start = existing.SteamLaunchInfo(steam);
        Check(start.ArgumentList.SequenceEqual(new[] { "-applaunch", "1932640", "--doorstop-target-assembly",
            Path.Combine(profile.Root, "core", "BepInEx.Unity.IL2CPP.dll") }), "Steam would load the wrong profile.");
        Reject(() => new OpenWorldProfile(game, normal));
        File.WriteAllText(Path.Combine(profile.Root, "ToranDiscovery.ready"), "outdated receipt");
        existing.Prepare();
        Check(File.ReadAllText(Path.Combine(profile.Root, "ToranDiscovery.ready")) != "outdated receipt",
            "A verified common runtime failed to repair the explicit profile receipt.");
        var liberation = new CampaignProfile(game, 1, PlayMode.Liberation);
        liberation.Initialize();
        liberation.World!.Prepare();
        Check(File.Exists(Path.Combine(liberation.Loader, OpenWorldProfile.Marker)) &&
            File.ReadAllBytes(Path.Combine(liberation.Loader, "plugins", "SuikodenRandomizer", "SuikodenRandomizer.dll")).SequenceEqual(File.ReadAllBytes(fixture)),
            "The Liberation loader was not staged in its own directory.");
        Reject(() => new OpenWorldProfile(game, liberation.Loader));
        OpenWorldUpgradeChecks.Run(game, profile, Check, Reject);
    });

    Case("Native slots keep the managed launcher, existing Discovery playtests, Survey and ordinary campaigns separate", () =>
    {
        foreach (string directory in new[] { "", "gsd1/", @"gsd2\" })
        {
            string slot = directory + "001.sav";
            Check(OpenWorldSaveSlots.FileKey(slot, false, false, false) == slot &&
                OpenWorldSaveSlots.FileKey(slot, false, true, false) == slot, "The ordinary filename changed.");
            foreach (var (discovery, launcher, survey, prefix) in new[] { (true, true, false, "OpenWorld_v1_"),
                (true, false, false, "ToranDiscovery_v2_"), (false, false, true, "ToranSurvey_v1_") })
            {
                string key = OpenWorldSaveSlots.FileKey(slot, discovery, launcher, survey);
                Check(key == directory + prefix + "001.sav" && OpenWorldSaveSlots.FileKey(key, discovery, launcher, survey) == key,
                    "A native save callback changed namespace or applied its prefix twice.");
            }
        }
    });

    Case("INI read and render retain exact comments, unknown values, mixed newlines and no final newline", () =>
    {
        string text = "# settings\r\n[Shuffle]\r\nSeed = test\nUnknown = literal # text\r\n; trailing";
        var ini = IniDocument.Parse(text);
        Check(ini.Render() == text, "Read changed the original INI.");
        Check(ini.Get("Shuffle", "Seed") == "test" && ini.Get("shuffle", "seed") == "", "INI key lookup must match BepInEx casing.");
    });

    Case("Updating a setting retains original spacing, case, comments and section boundaries", () =>
    {
        var ini = IniDocument.Parse("# untouched\r\n[Shuffle]\r\n  Seed  =   old  \r\nOther = keep\r\n\r\n[Start]\r\nPoint = Opening\r\n");
        ini.Set("Shuffle", "Seed", "new");
        Check(ini.Render() == "# untouched\r\n[Shuffle]\r\n  Seed  =   new  \r\nOther = keep\r\n\r\n[Start]\r\nPoint = Opening\r\n", "Setting update changed unrelated bytes.");
        ini.Set("Shuffle", "Mode", "Shuffle");
        Check(ini.Render().Contains("Other = keep\r\nMode = Shuffle\r\n\r\n[Start]", StringComparison.Ordinal), "Missing key was inserted into the wrong section.");
        ini.Set("Treasure", "Enabled", "false");
        Check(ini.Get("Treasure", "Enabled") == "false", "New section value is missing.");
    });

    Case("INI rejects duplicate settings and value injection", () =>
    {
        var duplicate = IniDocument.Parse("[Shuffle]\nSeed=a\nSeed=b\n");
        Reject(() => duplicate.Get("Shuffle", "Seed"));
        Reject(() => duplicate.Set("Shuffle", "Seed", "one"));
        Reject(() => IniDocument.Parse("").Set("Shuffle", "Seed", "a\n[Cheat]\nMoneyMultiplier=100"));
        Reject(() => IniDocument.Parse("").Set("Bad]", "Key", "x"));
    });

    Case("Repeated sections and case-sensitive keys match the game's lookup", () =>
    {
        var ini = IniDocument.Parse("[Shuffle]\nseed=unused\n[Start]\nPoint=Opening\n[Shuffle]\nSeed=old\n");
        ini.Set("Shuffle", "Seed", "new");
        Check(ini.Render().EndsWith("[Shuffle]\nSeed=new\n", StringComparison.Ordinal)
            && ini.Get("Shuffle", "seed") == "unused" && ini.Get("Shuffle", "Seed") == "new",
            "An edit created a duplicate in an earlier section or changed a different key.");
    });

    foreach (var (number, mode) in new[] { (1, PlayMode.Shuffle), (2, PlayMode.Shuffle), (1, PlayMode.OpenWorld) })
        Case($"S{number} {mode} shares only selected settings and imports seeds by consent",
            () => PresetSharingChecks.Run(NewGame(), number, mode));

    Case("Known preset keys are canonicalized and unknown keys retain their exact case", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        string Preset(string text) => System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = "stars-of-destiny-settings-v1",
            configFiles = new System.Collections.Generic.Dictionary<string, string> { [SettingsCatalog.S1File] = text }
        });
        workspace.StagePreset(Preset("[shuffle]\nseed=literal\n[Custom]\nX=1\nx=2"), useSeed: true);
        var doc = workspace.Documents[SettingsCatalog.S1File];
        Check(workspace.Get("s1.seed") == "literal" && doc.Get("shuffle", "seed") == ""
            && doc.Get("Custom", "X") == "1" && doc.Get("Custom", "x") == "2", "Incorrect preset casing.");
        try { workspace.StagePreset(Preset("[Shuffle]\nSeed=a\nseed=b")); throw new Exception("Duplicate aliases accepted."); }
        catch (InvalidDataException) { }
        Check(workspace.Get("s1.seed") == "literal", "Rejected preset changed a staged seed.");
    });

    Case("Launcher seeds match the BepInEx string reader and survive its next config save", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        foreach (string seed in new[] { @"a\question", @"C:\test", "Viktor's \"rune\"", @"end\" })
        {
            workspace.Set("s1.seed", seed);
            workspace.Save();
            Check(workspace.Get("s1.seed") == seed, "Raw escape spelling changed the effective seed.");
        }
        foreach (string seed in new[] { @"a\nb", @"a\\b", @"a\t", "tab\t" })
            Reject(() => workspace.Set("s1.seed", seed));
        Reject(() => workspace.Set("s2.seed", @"star\moon"));
        var def = SettingsCatalog.Find("s1.seed");
        workspace.StageValue(def, @"literal\n");
        Reject(() => workspace.Save());
        Check(workspace.Get("s1.seed") == @"literal\n" && workspace.IsDirty, "Rejected seed edit was lost.");
        workspace.Reload();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\nSeed = Viktor\\'s rune\n");
        workspace.Reload();
        Check(workspace.Get("s1.seed") == "Viktor's rune" && workspace.Validate().Count == 0,
            "An existing BepInEx-serialized seed did not retain its meaning.");
    });

    Case("Two launcher windows validate disjoint changes against the committed settings", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Battle]\nShuffledUnitesPreview=false\n");
        using var staging = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        int checks = 0;
        var first = SettingsWorkspace.Load(game, () =>
        {
            if (++checks == 2)
            {
                staging.Set();
                if (!finish.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
            }
            return false;
        });
        var second = SettingsWorkspace.Load(game, () => false);
        first.SetBoolean("s1.unites", true);
        second.SetBoolean("atb.Enabled", true);
        second.SetBoolean("atb.ActiveAtb", true);
        var saving = Task.Run(() => first.Save());
        try
        {
            Check(staging.Wait(TimeSpan.FromSeconds(15)), "First window failed to stage its change.");
            Reject(() => second.Save());
        }
        finally { finish.Set(); saving.GetAwaiter().GetResult(); }
        Reject(() => second.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.AtbFile)) && second.IsDirty && second.GetBoolean("atb.ActiveAtb")
            && second.GetBoolean("s1.unites"), "Concurrent saves committed a conflict or discarded staged edits.");
        second.SetBoolean("s1.unites", false);
        second.Save();
        Check(second.Validate().Count == 0 && !second.GetBoolean("s1.unites") && second.GetBoolean("atb.ActiveAtb"),
            "The user could not resolve the conflict and retry.");
    });

    Case("Workspace load and no-op save never create default configuration files", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s1.seed") == "stars-of-destiny" && workspace.Get("s2.seed") == "stars-of-destiny" &&
            !workspace.IsDirty, "Missing seed settings did not use the packaged defaults.");
        var world = SettingsWorkspace.LoadOpenWorld(new OpenWorldProfile(game), () => false);
        Check(world.Get("s1.seed") == "stars-of-destiny" && !world.IsDirty, "Seven Seals used a different starting seed.");
        var saved = workspace.Save();
        Check(saved.ChangedFiles.Count == 0 && saved.BackupDirectory is null, "No-op save made a backup.");
        Check(Directory.GetFiles(Path.Combine(game, "BepInEx", "config"), "*", SearchOption.AllDirectories).Length == 0,
            "No-op save created a file.");
    });

    Case("Existing seeds survive the change to the starting seed", () =>
    {
        string game = NewGame();
        foreach (string file in new[] { SettingsCatalog.S1File, SettingsCatalog.S2File })
            File.WriteAllText(Config(game, file), "[Shuffle]\nSeed = agilen-080\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s1.seed") == "agilen-080" && workspace.Get("s2.seed") == "agilen-080" &&
            workspace.Save().ChangedFiles.Count == 0, "An explicit seed was treated as an empty setting.");
    });

    Case("Treasure apply resumes legacy pauses without changing new-campaign choices or saved policies", () =>
    {
        foreach (bool shuffle in new[] { false, true })
        {
            string game = NewGame();
            string text = "# legacy treasure settings\r\n[Treasure]\r\nEnabled = false\r\nShuffleChests = "
                + (shuffle ? "true" : "false") + "\r\nUnknown = retained\r\n";
            byte[] original = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
            File.WriteAllBytes(Config(game, SettingsCatalog.S1File), original);
            string save = Path.Combine(game, "Save", "slot18.sav");
            string sidecar = Path.Combine(game, "BepInEx", "config", "avatar-shuffle", "treasure-save-bindings", "snapshot.json");
            Directory.CreateDirectory(Path.GetDirectoryName(save)!);
            Directory.CreateDirectory(Path.GetDirectoryName(sidecar)!);
            byte[] nativeBytes = { 1, 2, 3, 255 };
            byte[] policyBytes = Encoding.UTF8.GetBytes("{\"enabled\":true,\"policy\":\"retained\"}\n");
            File.WriteAllBytes(save, nativeBytes);
            File.WriteAllBytes(sidecar, policyBytes);
            var workspace = SettingsWorkspace.Load(game, () => false);
            Check(!workspace.IsDirty && !workspace.GetBoolean("s1.treasureEnabled"), "Loading changed the legacy pause.");
            workspace.PrepareTreasureSettingsForApply();
            Check(workspace.GetBoolean("s1.treasureEnabled") && workspace.GetBoolean("s1.chests") == shuffle,
                "Preparation changed the new-campaign choice or left the global pause active.");
            var saved = workspace.SaveChanges();
            Check(saved.ChangedFiles.SequenceEqual(new[] { SettingsCatalog.S1File }) && saved.BackupDirectory is not null,
                "Treasure migration did not save exactly the S1 config.");
            Check(File.ReadAllBytes(Path.Combine(saved.BackupDirectory!, SettingsCatalog.S1File)).SequenceEqual(original),
                "The original paused config was not backed up exactly.");
            byte[] expected = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(
                text.Replace("Enabled = false", "Enabled = true", StringComparison.Ordinal))).ToArray();
            Check(File.ReadAllBytes(Config(game, SettingsCatalog.S1File)).SequenceEqual(expected),
                "Migration changed comments, encoding or unrelated configuration.");
            Check(File.ReadAllBytes(save).SequenceEqual(nativeBytes) && File.ReadAllBytes(sidecar).SequenceEqual(policyBytes),
                "Applying the launcher default rewrote a save or its stored chest policy.");
            Check(!workspace.IsDirty, "Successful migration left the workspace dirty.");
        }
    });

    Case("Treasure apply preparation does not create a missing S1 config on no-op or S2-only saves", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.PrepareTreasureSettingsForApply();
        Check(!workspace.IsDirty && workspace.SaveChanges().ChangedFiles.Count == 0,
            "A missing treasure gate staged default configuration.");
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)), "No-op preparation created S1 settings.");
        workspace.Set("s2.seed", "s2-only-edit");
        workspace.PrepareTreasureSettingsForApply();
        var saved = workspace.SaveChanges();
        Check(saved.ChangedFiles.SequenceEqual(new[] { SettingsCatalog.S2File })
            && !File.Exists(Config(game, SettingsCatalog.S1File)), "An S2-only edit created S1 settings.");
    });

    Case("Treasure apply handles a paused gate staged through presets or the advanced document editor", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Documents[SettingsCatalog.S1File].Set("Treasure", "Enabled", "false");
        workspace.Documents[SettingsCatalog.S1File].Set("Treasure", "ShuffleChests", "true");
        workspace.PrepareTreasureSettingsForApply();
        workspace.SaveChanges();
        var reloaded = SettingsWorkspace.Load(game, () => false);
        Check(reloaded.GetBoolean("s1.treasureEnabled") && reloaded.GetBoolean("s1.chests"),
            "A staged legacy preset silently kept chest replacement paused.");
    });

    Case("Treasure preparation leaves invalid gate values for validation rejection", () =>
    {
        string game = NewGame();
        string original = "[Treasure]\nEnabled = invalid\nShuffleChests = true\n";
        File.WriteAllText(Config(game, SettingsCatalog.S1File), original);
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.PrepareTreasureSettingsForApply();
        Check(!workspace.IsDirty && workspace.Validate().Any(error => error.StartsWith("s1.treasureEnabled:", StringComparison.Ordinal)),
            "Preparation masked an invalid setting.");
        Reject(() => workspace.SaveChanges());
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)) == original, "Invalid configuration was overwritten.");
    });

    Case("Raw workspace saves retain their existing no-op semantics for legacy treasure pauses", () =>
    {
        string game = NewGame();
        string original = "[Treasure]\nEnabled=false\nShuffleChests=false\n";
        File.WriteAllText(Config(game, SettingsCatalog.S1File), original);
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.SaveChanges().ChangedFiles.Count == 0 && File.ReadAllText(Config(game, SettingsCatalog.S1File)) == original,
            "Raw SaveChanges normalized configuration without explicit apply preparation.");
    });

    Case("Save commits only changed documents and backs up exact original UTF-8 BOM bytes", () =>
    {
        string game = NewGame();
        byte[] original = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("# keep\r\n[Shuffle]\r\nSeed = old\r\nUnrelated = ✓\r\n")).ToArray();
        File.WriteAllBytes(Config(game, SettingsCatalog.S1File), original);
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "new");
        workspace.SetBoolean("shared.enabled", false);
        var saved = workspace.Save();
        Check(saved.ChangedFiles.Count == 2 && saved.BackupDirectory is not null, "Wrong set of changed files.");
        Check(File.ReadAllBytes(Path.Combine(saved.BackupDirectory!, SettingsCatalog.S1File)).SequenceEqual(original), "Backup differs from original bytes.");
        byte[] current = File.ReadAllBytes(Config(game, SettingsCatalog.S1File));
        Check(current.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }), "UTF-8 BOM was lost.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("Unrelated = ✓\r\n", StringComparison.Ordinal), "Unknown value was lost.");
        Check(!workspace.IsDirty && !File.Exists(Config(game, SettingsCatalog.S2File)), "Save created an untouched file.");
    });

    Case("An external edit rejects the entire transaction before overwriting another file", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\nSeed=before\n");
        File.WriteAllText(Config(game, SettingsCatalog.SharedFile), "[General]\nEnabled=true\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "after");
        workspace.SetBoolean("shared.enabled", false);
        File.AppendAllText(Config(game, SettingsCatalog.SharedFile), "# external\n");
        Reject(() => workspace.Save());
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("Seed=before", StringComparison.Ordinal), "First config was overwritten before conflict rejection.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.SharedFile)).Contains("# external", StringComparison.Ordinal), "External edit was lost.");
    });

    Case("Creating launcher settings needs no backup and edits keep one previous copy per file", () =>
    {
        string game = NewGame();
        string s1 = Config(game, SettingsCatalog.S1File);
        string shared = Config(game, SettingsCatalog.SharedFile);
        string backups = Path.Combine(Path.GetDirectoryName(s1)!, "StarsOfDestiny.Launcher", "backups");
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "first");
        workspace.Set("shared.view", "Full");
        Check(workspace.Save().BackupDirectory is null && !Directory.Exists(backups), "First-time config creation made a backup.");
        string legacy = Path.Combine(Directory.CreateDirectory(Path.Combine(backups, "existing-history")).FullName, "keep.txt");
        File.WriteAllText(legacy, "saved before update");
        byte[] initialShared = File.ReadAllBytes(shared);
        workspace.Set("s1.seed", "second");
        workspace.Set("shared.view", "Compact");
        string previous = workspace.Save().BackupDirectory!;
        byte[] second = File.ReadAllBytes(s1);
        workspace.Set("s1.seed", "third");
        Check(workspace.Save().BackupDirectory == previous && Directory.GetDirectories(backups).Length == 2,
            "Another edit created a new backup directory.");
        Check(File.ReadAllBytes(Path.Combine(previous, SettingsCatalog.S1File)).SequenceEqual(second)
            && File.ReadAllBytes(Path.Combine(previous, SettingsCatalog.SharedFile)).SequenceEqual(initialShared)
            && File.ReadAllText(legacy) == "saved before update", "A rolling or legacy backup has incorrect contents.");
        Check(workspace.Save().BackupDirectory is null, "No-op after a successful edit made a backup.");
    });

    Case("A newly created config conflicts with a missing-file snapshot", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.SetBoolean("s1.chests", true);
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "# created elsewhere");
        Reject(() => workspace.Save());
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)) == "# created elsewhere", "New external file was overwritten.");
    });

    Case("Running-game guard blocks both initial apply and a game starting during staging", () =>
    {
        string game = NewGame();
        var blocked = SettingsWorkspace.Load(game, () => true);
        blocked.SetBoolean("s1.chests", true);
        Reject(() => blocked.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)), "Running-game guard wrote config.");
        int checks = 0;
        var racing = SettingsWorkspace.Load(game, () => ++checks >= 2);
        racing.SetBoolean("s1.chests", true);
        Reject(() => racing.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)), "Staging race changed config.");
        Check(Directory.GetFiles(Path.Combine(game, "BepInEx", "config"), "*.tmp", SearchOption.TopDirectoryOnly).Length == 0,
            "Staging failure left a temporary file.");
    });

    Case("Partial multi-file commit failure restores already-published files", () =>
    {
        if (!OperatingSystem.IsWindows()) return;
        string game = NewGame();
        string first = Config(game, SettingsCatalog.S1File);
        string second = Config(game, SettingsCatalog.S2File);
        File.WriteAllText(first, "[Shuffle]\nSeed=first-old\n");
        File.WriteAllText(second, "[Shuffle]\nSeed=second-old\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "first-new");
        workspace.Set("s2.seed", "second-new");
        using (var locked = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.Read)) Reject(() => workspace.Save());
        Check(File.ReadAllText(first).Contains("first-old", StringComparison.Ordinal), "First commit was not rolled back.");
        Check(File.ReadAllText(second).Contains("second-old", StringComparison.Ordinal), "Locked original was changed.");
        Check(workspace.IsDirty, "Failed transaction discarded staged settings.");
        workspace.Save();
        Check(File.ReadAllText(first).Contains("first-new", StringComparison.Ordinal), "Retry did not commit.");
    });

    Case("Seed normalization and fixed roster validation use the actual game contracts", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "  Cafe\u0301  ");
        Check(workspace.Get("s1.seed") == "Café", "Seed was not normalized.");
        Reject(() => workspace.Set("s1.seed", " "));
        Reject(() => workspace.Set("s2.seed", new string('x', 129)));
        Reject(() => workspace.Set("s1.seed", "seed\0"));
        Reject(() => workspace.Set("s1.companions", "11,11,12,13,14"));
        Reject(() => workspace.Set("s2.companions", "251,252,253,254,255"));
        workspace.Set("s1.mode", "FixedChosen");
        Reject(() => workspace.Save());
        workspace.Set("s1.companions", "11,12,13,14,15");
        workspace.Save();
    });

    Case("Direct generic document edits still undergo known-setting validation", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Documents[SettingsCatalog.S1File].Set("Shuffle", "Seed", "");
        Reject(() => workspace.Save());
        workspace.Documents[SettingsCatalog.S1File].Set("Shuffle", "Seed", "okay");
        workspace.Documents[SettingsCatalog.FixFile].Set("Misc", "SaveSlots", "3");
        Reject(() => workspace.Save());
        workspace.Set("fix.SaveSlots", "18");
        Reject(() => workspace.Set("fix.ExperienceMultiplier", "NaN"));
        workspace.Save();
    });

    Case("Joining weapon policies default safely and save independently for both games", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "# keep this comment\n[Shuffle]\nSeed = first\nUnknown = retain\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s1.joiningWeaponLevel") == "TirVariance" && workspace.Get("s2.joiningWeaponLevel") == "RiouVariance",
            "The launcher defaults do not match each game's native joining weapon policy.");
        Check(!workspace.IsDirty, "Reading the policy defaults changed configuration.");
        workspace.Set("s1.joiningWeaponLevel", "Level1");
        workspace.Set("s2.joiningWeaponLevel", "matchrole");
        Reject(() => workspace.Set("s1.joiningWeaponLevel", "13"));
        workspace.Save();
        var restored = SettingsWorkspace.Load(game, () => false);
        Check(restored.Get("s1.joiningWeaponLevel") == "Level1" && restored.Get("s2.joiningWeaponLevel") == "MatchRole",
            "The per-game policies did not persist.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("# keep this comment\n", StringComparison.Ordinal)
            && File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("Unknown = retain\n", StringComparison.Ordinal),
            "Adding a joining weapon policy lost unrelated configuration.");
        restored.Documents[SettingsCatalog.S2File].Set("Shuffle", "JoiningWeaponLevel", "Unsupported");
        Reject(() => restored.Save());
    });

    Case("Published S1 TirVariance configs remain editable while S2 rejects that policy", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\nJoiningWeaponLevel = TirVariance\nSeed = published\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "next-campaign");
        workspace.Save();
        Check(workspace.Get("s1.joiningWeaponLevel") == "TirVariance", "Saving another field changed the existing S1 weapon policy.");
        Reject(() => workspace.Set("s2.joiningWeaponLevel", "TirVariance"));
        Reject(() => workspace.Set("s1.joiningWeaponLevel", "RiouVariance"));
        Check(workspace.Get("shared.view") == "Hidden" && !workspace.GetBoolean("atb.Enabled"), "Preview defaults exposed the overlay or enabled ATB.");
    });

    Case("Recruitment equipment defaults do not materialize missing settings or migrate legacy choices", () =>
    {
        string game = NewGame();
        string original = "# legacy equipment choice\n[Shuffle]\nJoiningEquipment = Donor\nUnknown = retain\n";
        File.WriteAllText(Config(game, SettingsCatalog.S1File), original);
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s1.joiningEquipment") == "Donor" && workspace.Get("s2.joiningEquipment") == "MatchRole",
            "Explicit legacy equipment or the new-campaign default was lost.");
        Check(!workspace.IsDirty, "Reading equipment defaults staged a config write.");
        workspace.Set("s1.seed", "keep-donor-equipment");
        workspace.Save();
        Check(workspace.Get("s1.joiningEquipment") == "Donor" && !File.Exists(Config(game, SettingsCatalog.S2File)),
            "An unrelated edit migrated an equipment choice or wrote the other game's defaults.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)).StartsWith(original, StringComparison.Ordinal),
            "The explicit legacy policy or unknown configuration was altered.");
        Reject(() => workspace.Set("s1.joiningEquipment", "Level1"));
        Reject(() => workspace.Set("s2.joiningEquipment", "UseOverpoweredGear"));
    });

    Case("Both recruitment equipment choices roundtrip independently in all three modes", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.companions", "11,12,13,14,15");
        workspace.Set("s2.companions", string.Join(",", SuikodenRandomizer.Core.Suikoden2.Gsd2CharacterCatalog.FixedCompanionIds.Take(5)));
        foreach (string mode in new[] { "Shuffle", "FixedChosen", "FixedRandom" })
        {
            workspace.Set("s1.mode", mode);
            workspace.Set("s2.mode", mode);
            foreach (string policy in new[] { "matchrole", "Donor" })
            {
                workspace.Set("s1.joiningEquipment", policy);
                workspace.Set("s2.joiningEquipment", policy == "Donor" ? "MatchRole" : "Donor");
                workspace.Save();
                workspace.Reload();
                Check(workspace.Get("s1.mode") == mode && workspace.Get("s2.mode") == mode, "An equipment edit changed the character mode.");
                Check(workspace.Get("s1.joiningEquipment") == (policy == "Donor" ? "Donor" : "MatchRole")
                    && workspace.Get("s2.joiningEquipment") == (policy == "Donor" ? "MatchRole" : "Donor"),
                    "Equipment choices did not persist independently across modes and reloads.");
                Check(workspace.Get("s1.joiningWeaponLevel") == "TirVariance" && workspace.Get("s2.joiningWeaponLevel") == "RiouVariance",
                    "Recruitment equipment changed the separate joining-weapon defaults.");
            }
        }
    });

    Case("Advanced and imported original-role equipment requests reject older hosts before backups or writes", () =>
    {
        string game = NewGame();
        string host = Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.dll");
        File.Copy(typeof(Program).Assembly.Location, host, true);
        Check(Version.Parse(GameInstallation.Inspect(game).HostVersion!) < GameInstallation.JoiningEquipmentMinimumVersion,
            "Unsupported host fixture must be older than recruitment equipment support.");
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\nSeed = original\n");
        File.WriteAllText(Config(game, SettingsCatalog.S2File), "[Shuffle]\nSeed = original-s2\nJoiningWeaponLevel = MatchRole\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "legacy-unrelated-edit");
        workspace.Save();
        Check(!File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("JoiningEquipment", StringComparison.Ordinal),
            "An older host's unrelated edit materialized the unsupported equipment option.");
        string[] before = SettingsCatalog.FileNames.Select(name => File.Exists(Config(game, name)) ? File.ReadAllText(Config(game, name)) : "<missing>").ToArray();
        int backups = Directory.GetDirectories(Path.Combine(game, "BepInEx", "config", "StarsOfDestiny.Launcher", "backups")).Length;
        foreach (string id in new[] { "s1.joiningEquipment", "s2.joiningEquipment" })
        {
            var setting = SettingsCatalog.Find(id);
            workspace.Documents[setting.FileName].Set(setting.Section, setting.Key, "MatchRole");
            Reject(() => workspace.Save());
            Check(SettingsCatalog.FileNames.Select(name => File.Exists(Config(game, name)) ? File.ReadAllText(Config(game, name)) : "<missing>").SequenceEqual(before),
                "Unsupported Advanced/preset equipment partially committed configuration.");
            Check(Directory.GetDirectories(Path.Combine(game, "BepInEx", "config", "StarsOfDestiny.Launcher", "backups")).Length == backups,
                "Unsupported equipment created a backup before compatibility rejection.");
            workspace.Reload();
        }
        workspace.Set("s1.joiningEquipment", "Donor");
        workspace.Set("s2.joiningEquipment", "Donor");
        workspace.Save();
        Check(workspace.Get("s1.joiningEquipment") == "Donor" && workspace.Get("s2.joiningEquipment") == "Donor",
            "The legacy-compatible equipment option was blocked.");
    });

    Case("Equipment presets retain both choices and unknown config while applying through the normal transaction", () =>
    {
        string source = NewGame();
        var workspace = SettingsWorkspace.Load(source, () => false);
        workspace.Set("s1.joiningEquipment", "Donor");
        workspace.Set("s2.joiningEquipment", "MatchRole");
        workspace.Documents[SettingsCatalog.S1File].Set("Custom", "Unrelated", "preserved");
        string preset = workspace.ExportConfiguration();
        string target = NewGame();
        var imported = SettingsWorkspace.Load(target, () => false);
        imported.StagePreset(preset);
        imported.Save();
        Check(imported.Get("s1.joiningEquipment") == "Donor" && imported.Get("s2.joiningEquipment") == "MatchRole",
            "Preset serialization or generic document application discarded recruitment gear choices.");
        Check(imported.Documents[SettingsCatalog.S1File].Get("Custom", "Unrelated") == "preserved",
            "Import discarded an unknown config field.");
    });

    Case("Partial presets validate the combined settings and stage every file together", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "unsaved-edit");
        workspace.SetBoolean("s1.unites", false);
        workspace.SetBoolean("atb.Enabled", true);
        workspace.SetBoolean("ctb.Enabled", true);
        string Preset(string battleText) => System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = "stars-of-destiny-settings-v1",
            configFiles = new System.Collections.Generic.Dictionary<string, string>
            {
                [SettingsCatalog.S1File] = "[Shuffle]\nSeed=preset-edit",
                [SettingsCatalog.AtbFile] = battleText
            }
        });
        var before = SettingsCatalog.FileNames.Select(name => workspace.Documents[name].Render()).ToArray();
        try
        {
            workspace.StagePreset(Preset("[Preview]\nEnabled=false"), useSeed: true);
            throw new Exception("Preset would leave CTB enabled with the preview disabled.");
        }
        catch (InvalidDataException error) when (error.Message.Contains("CTB requires", StringComparison.Ordinal)) { }
        Check(SettingsCatalog.FileNames.Select(name => workspace.Documents[name].Render()).SequenceEqual(before),
            "Rejected preset lost a pending edit or partially imported an earlier file.");
        workspace.StagePreset(Preset("[CTB]\rEnabled=true\rBreak=false"), useSeed: true);
        Check(workspace.Get("s1.seed") == "preset-edit" && workspace.GetBoolean("atb.Enabled")
            && workspace.GetBoolean("ctb.Enabled") && !workspace.GetBoolean("ctb.Break"),
            "Partial import lost an inherited setting or missed an imported value.");
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)) && !File.Exists(Config(game, SettingsCatalog.AtbFile)),
            "Staging a preset wrote a config before Apply.");
    });

    Case("Host changes during staging reject original-role equipment before committing", () =>
    {
        string game = NewGame();
        int runningChecks = 0;
        var workspace = SettingsWorkspace.Load(game, () =>
        {
            if (++runningChecks == 2)
                File.Copy(typeof(Program).Assembly.Location, Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.dll"), true);
            return false;
        });
        workspace.Set("s1.joiningEquipment", "MatchRole");
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)), "Equipment committed after the host became unsupported.");
        Check(!Directory.EnumerateFiles(Path.Combine(game, "BepInEx", "config"), "*.tmp").Any(), "Rejected equipment left a pending config.");
    });

    Case("S2 RiouVariance and legacy weapon choices roundtrip independently without migrating existing choices", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S2File), "# old choice\n[Shuffle]\nJoiningWeaponLevel = MatchRole\n");
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s2.joiningWeaponLevel") == "MatchRole" && !workspace.IsDirty, "Loading changed the existing weapon policy.");
        workspace.Set("s2.seed", "legacy-weapon-choice");
        workspace.Save();
        Check(workspace.Get("s2.joiningWeaponLevel") == "MatchRole", "An unrelated edit migrated an existing weapon policy.");
        foreach (string policy in new[] { "riouvariance", "Level1", "MatchRole" })
        {
            workspace.Set("s2.joiningWeaponLevel", policy);
            workspace.Save();
            workspace.Reload();
            Check(workspace.Get("s2.joiningWeaponLevel") == (policy == "riouvariance" ? "RiouVariance" : policy), "S2 weapon choice did not roundtrip.");
            Check(workspace.Get("s1.joiningWeaponLevel") == "TirVariance", "S2 choice changed S1's default.");
        }
        Check(File.ReadAllText(Config(game, SettingsCatalog.S2File)).StartsWith("# old choice\n", StringComparison.Ordinal), "Weapon choice removed comments.");
    });

    Case("Advanced or preset RiouVariance cannot commit to an unsupported host, while legacy choices still work", () =>
    {
        string game = NewGame();
        string host = Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.dll");
        File.Copy(typeof(Program).Assembly.Location, host, true);
        Check(Version.Parse(GameInstallation.Inspect(game).HostVersion!) < GameInstallation.RiouJoiningWeaponMinimumVersion,
            "Unsupported-host fixture unexpectedly supports RiouVariance.");
        string original = "[Shuffle]\nSeed = old\nJoiningWeaponLevel = MatchRole\n";
        File.WriteAllText(Config(game, SettingsCatalog.S2File), original);
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "first-must-not-commit");
        workspace.Documents[SettingsCatalog.S2File].Set("Shuffle", "JoiningWeaponLevel", "RiouVariance");
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S1File)) && File.ReadAllText(Config(game, SettingsCatalog.S2File)) == original,
            "Unsupported RiouVariance partially committed a preset or Advanced edit.");
        Check(!Directory.Exists(Path.Combine(game, "BepInEx", "config", "StarsOfDestiny.Launcher")), "Unsupported policy created a settings backup before rejection.");
        foreach (string policy in new[] { "Level1", "MatchRole" })
        {
            workspace.Set("s2.joiningWeaponLevel", policy);
            workspace.Save();
            Check(SettingsWorkspace.Load(game, () => false).Get("s2.joiningWeaponLevel") == policy, "A supported legacy policy was blocked on the older host.");
        }
    });

    Case("Missing S2 policy on an older host does not block no-op or S1-only edits", () =>
    {
        string game = NewGame();
        string host = Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.dll");
        File.Copy(typeof(Program).Assembly.Location, host, true);
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.Get("s2.joiningWeaponLevel") == "RiouVariance", "The new S2 default is missing.");
        workspace.Save();
        workspace.Set("s1.seed", "only-s1");
        workspace.Save();
        Check(!File.Exists(Config(game, SettingsCatalog.S2File)), "S1-only edit materialized unsupported S2 defaults.");
        workspace.Set("s2.seed", "s2-needs-new-host");
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S2File)), "S2 edit silently relied on an unsupported native default.");
    });

    Case("A host downgrade during settings staging rejects before committing RiouVariance", () =>
    {
        string game = NewGame();
        int runningChecks = 0;
        var workspace = SettingsWorkspace.Load(game, () =>
        {
            if (++runningChecks == 2)
                File.Copy(typeof(Program).Assembly.Location, Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.dll"), true);
            return false;
        });
        workspace.Set("s2.joiningWeaponLevel", "RiouVariance");
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.S2File)), "RiouVariance committed after the host became unsupported.");
        Check(!Directory.EnumerateFiles(Path.Combine(game, "BepInEx", "config"), "*.tmp").Any(), "Compatibility rejection left a pending config.");
    });

    Case("ATB and legacy one-shot conflicts reject before changing any files, without blocking S2 Unites", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        Check(workspace.GetBoolean("s1.unites"), "Missing Unite setting should use the enabled default.");
        workspace.SetBoolean("atb.Enabled", true);
        workspace.SetBoolean("atb.ActiveAtb", true);
        Reject(() => workspace.Save());
        Check(!Directory.EnumerateFiles(Path.Combine(game, "BepInEx", "config")).Any(), "Incompatible ATB settings were written.");
        workspace.SetBoolean("atb.Enabled", false);
        Check(workspace.Validate().Count == 0, "Disabled ATB should allow S1 Unites.");
        workspace.SetBoolean("atb.Enabled", true);
        workspace.SetBoolean("s1.unites", false);
        workspace.SetBoolean("s2.unites", true);
        Check(workspace.Validate().Count == 0, "S2 Unite settings incorrectly block S1 ATB.");
        workspace.SetBoolean("atb.ActiveAtb", false);
        workspace.SetBoolean("atb.OneShotAttack", true);
        workspace.SetBoolean("s1.talismanPreview", true);
        Reject(() => workspace.Save());
        workspace.SetBoolean("s1.talismanPreview", false);
        workspace.Save();
        var restored = SettingsWorkspace.Load(game, () => false);
        Check(restored.GetBoolean("s2.unites") && restored.GetBoolean("atb.Enabled") && !restored.GetBoolean("s1.unites"), "Valid per-game settings did not persist.");
    });

    Case("UTF-16 config encoding survives editing", () =>
    {
        string game = NewGame();
        File.WriteAllText(Config(game, SettingsCatalog.S1File), "[Shuffle]\r\nSeed = old\r\n", new UnicodeEncoding(false, true));
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Set("s1.seed", "new");
        workspace.Save();
        Check(File.ReadAllBytes(Config(game, SettingsCatalog.S1File)).AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }), "UTF-16 BOM was lost.");
        Check(File.ReadAllText(Config(game, SettingsCatalog.S1File)).Contains("Seed = new", StringComparison.Ordinal), "UTF-16 value did not update.");
    });

    Case("Unused partial companions do not block another mode and native speed remains integral", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.Documents[SettingsCatalog.S1File].Set("Shuffle", "Companions", "11,12");
        workspace.Set("s1.mode", "Shuffle");
        workspace.Save();
        workspace.Set("s1.mode", "FixedChosen");
        Reject(() => workspace.Save());
        workspace.Set("s1.mode", "FixedRandom");
        workspace.Set("fix.SpeedHackFactor", "2");
        Reject(() => workspace.Set("fix.SpeedHackFactor", "1.5"));
        workspace.Save();
    });

    Case("CTB settings have safe defaults and reserve IDs are bounded and normalized", () =>
    {
        var workspace = SettingsWorkspace.Load(NewGame(), () => false);
        Check(!workspace.GetBoolean("ctb.Enabled") && workspace.GetBoolean("ctb.Break")
            && workspace.GetBoolean("ctb.ReserveSupport") && workspace.Get("ctb.ReserveRoleIds") == "", "CTB defaults changed.");
        workspace.Set("ctb.ReserveRoleIds", " 35, 17 ");
        Check(workspace.Get("ctb.ReserveRoleIds") == "35,17", "Reserve IDs did not normalize.");
        foreach (string invalid in new[] { "35,35", "-1", "108", "1,2,3", "35,", "Kai" })
            Reject(() => workspace.Set("ctb.ReserveRoleIds", invalid));
    });

    Case("CTB rejects Unite conflicts and requires the battle preview master switch", () =>
    {
        var workspace = SettingsWorkspace.Load(NewGame(), () => false);
        workspace.SetBoolean("ctb.Enabled", true);
        Check(workspace.Validate().Count != 0, "A disabled preview cannot provide CTB.");
        workspace.SetBoolean("atb.Enabled", true);
        workspace.SetBoolean("s1.unites", true);
        Check(workspace.Validate().Any(message => message.Contains("Unite", StringComparison.Ordinal)), "CTB incorrectly allowed shuffled Unites.");
        workspace.SetBoolean("s1.unites", false);
        workspace.SetBoolean("s2.unites", true);
        Check(workspace.Validate().Count == 0, "S2 Unites should remain independent of S1 CTB.");
    });

    Case("CTB cannot be applied to a missing or older native preview", () =>
    {
        string game = NewGame();
        var workspace = SettingsWorkspace.Load(game, () => false);
        workspace.SetBoolean("s1.unites", false);
        workspace.SetBoolean("atb.Enabled", true);
        workspace.SetBoolean("ctb.Enabled", true);
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.AtbFile)), "Unsupported CTB settings were written.");
        File.Copy(typeof(Program).Assembly.Location,
            Path.Combine(game, "BepInEx", "plugins", "SuikodenRandomizer.S1BattlePreview.dll"));
        Reject(() => workspace.Save());
        Check(!File.Exists(Config(game, SettingsCatalog.AtbFile)), "Older preview accepted CTB settings.");
    });

    Console.WriteLine(passed + " launcher settings checks passed.");
}
finally { Directory.Delete(root, true); }
