using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using static ShuffleBindingFixture;

internal static class ShuffleSourceChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("sod-shuffle-source-");
        try
        {
            foreach (int game in new[] { 1, 2 }) CheckGame(root.FullName, game);
            CheckFirstDifficulty();
            CheckSecondDifficulty();
        }
        finally { root.Delete(true); }
    }

    private static void CheckFirstDifficulty()
    {
        foreach (var (profile, ivyStr, ivyMag, sirenStr, sirenMag) in new[]
        {
            (SevenSealsDifficulty.Original, 53, 31, 73, 45),
            (SevenSealsDifficulty.Hard, 69, 36, 85, 53),
            (SevenSealsDifficulty.Expert, 74, 39, 87, 58)
        })
        {
            var rules = new StoryRandomizerRules(OpenWorldFeatures.Enemies, false, 1, 1, false,
                EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses, profile,
                extras: CampaignExtras.MixedFormations | CampaignExtras.WiderStats | CampaignExtras.EnemyVariants);
            var table = ShuffleWorldTables.Build(1, "179", rules.Options, null).Single(t => t.Id == "foes");
            foreach (var (name, str, mag) in new[] { ("Killer Ivy", ivyStr, ivyMag), ("Siren", sirenStr, sirenMag) })
            {
                var cells = table.Rows.Single(r => r.Cells[10] == "va8_map_00_battle_00_monster_data_01" &&
                    r.Cells[1].Contains(name)).Cells;
                Check(cells[2] == "9" && cells[4] == $"95 → {str}" && cells[8] == $"18 → {mag}",
                    $"S1 {profile} preview did not match the visiting {name} at level 9.");
            }
        }
    }

    private static void CheckSecondDifficulty()
    {
        var mixed = new StoryRandomizerRules(OpenWorldFeatures.Enemies, false, 1, 1, false,
            EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Expert,
            extras: CampaignExtras.MixedFormations);
        var report = ShuffleWorldTables.Build(2, "2", mixed.Options, null).Single(t => t.Id == "battles");
        var greenhill = report.Rows.Single(r => r.Cells[0] == "ve03_00[8]").Cells;
        if (!greenhill[1].Contains("we_01[4]") || !greenhill[1].Contains("wh_00[13]"))
            throw new InvalidDataException("Missing S2 game files hid the alternate level-preserving formation.");

        var data = new ShuffleBattleData();
        var actor = new ShuffleBattleData.Actor("vb17_00_00", 1, 3, 40, [18, 12, 6, 7, 8, 9, 10], 15, 0, [], [], []);
        data.Banks.Add("vb17_00", new("vb17_00", [new("row", [1, 0, 0, 0, 0, 0], 0, 0, [], 0)], [null, actor]));
        foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
        {
            var rules = new StoryRandomizerRules(OpenWorldFeatures.None, false, 1, 1, false,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, profile);
            var fallback = ShuffleWorldTables.Build(2, "pass-power", rules.Options, null).ToArray();
            foreach (string id in new[] { "battles", "bosses" })
            {
                var rows = fallback.Single(t => t.Id == id).Rows;
                Check(rows.Count > 0 && rows.Any(row => row.Changed) == (profile != SevenSealsDifficulty.Original),
                    $"S2 Changes only misreported {id} on {profile} without battle data.");
            }
            var table = ShuffleWorldTables.Build(2, "pass-power", rules.Options, null, battles: data).Single(t => t.Id == "foes");
            var cells = table.Rows.Single().Cells;
            if (cells[2] != "3" || (cells[4] == "18") != (profile == SevenSealsDifficulty.Original) ||
                (cells[5] == "12") != (profile == SevenSealsDifficulty.Original))
                throw new InvalidDataException("S2 base attack preview or local level disagreed with the selected difficulty.");
        }
    }

    private static void CheckLabels(string root, int game)
    {
        var campaign = new CampaignProfile(Path.Combine(root, "labels"), game, PlayMode.Shuffle);
        Directory.CreateDirectory(campaign.Config);
        File.WriteAllText(Path.Combine(campaign.Loader, CampaignProfile.Marker), campaign.Id);
        var workspace = SettingsWorkspace.LoadProfile(campaign, () => false);
        var presets = new ShufflePresets(workspace);
        string prefix = $"s{game}.";
        string hero = game == 1 ? "Tir" : "Riou";
        string start = game == 1 ? "Before meeting Viktor" : "Viktor’s camp";
        string weapon = $"{hero}'s current weapon level ±3";
        if (game == 1)
        {
            var sources = SettingsCatalog.Find("s1.OptimizeSources");
            Check(ShuffleLabels.Value(sources, "Personal") == "Own pockets" &&
                ShuffleLabels.Value(sources, "Warehouse") == "Own + Warehouse" &&
                ShuffleLabels.Value(sources, "PartyAndWarehouse") == "Party + Warehouse",
                "Optimize sources differ from the in-game menu.");
        }
        var original = presets.Save("Original settings");
        workspace.Set(prefix + "start", game == 1 ? "BeforeViktor" : "ViktorCamp");
        workspace.Set(prefix + "joiningWeaponLevel", "Level1");
        workspace.Set(prefix + "joiningEquipment", "Donor");
        string changes = string.Join(Environment.NewLine, presets.Changes(original));
        Check(changes.Contains($"{start} → Beginning of the game") && changes.Contains($"Level 1 → {weapon}") &&
            changes.Contains("Replacement's starting inventory → Original role's starting inventory"),
            "The personal preset comparison did not explain both sides of a change.");
        Check(presets.Changes(presets.Entries.First()).Any(line => line.Contains("Level 1 → Match original character")),
            "The built-in preset did not explain the original character's weapon level.");
        var preview = ShuffleSpoilerSource.Read(workspace);
        string report = System.Net.WebUtility.HtmlDecode(ShuffleSpoiler.Render(preview, root));
        Check(report.Contains(start) && report.Contains(">Level 1<") && report.Contains("Replacement's starting inventory") &&
            !report.Contains("Level1") && !report.Contains("Donor") && !report.Contains(preview.StartPoint!),
            "Shuffle preview displayed an internal start or joining policy.");
        presets.Stage(original);
        var defaults = ShuffleSpoilerSource.Read(workspace);
        report = System.Net.WebUtility.HtmlDecode(ShuffleSpoiler.Render(defaults, root));
        string summary = ShuffleSpoiler.DescribeRebuild(defaults);
        Check(!report.Contains("±0") && report.Contains($"Matches {hero}’s weapon level at recruitment"),
            "A matching weapon level still displays a zero offset.");
        Check(!report.Contains("<tr class=\"changed\"><td>Treasure chests</td><td>Original</td>") &&
            !report.Contains($"<tr class=\"changed\"><td>Include {hero} in character shuffle</td><td>Off</td>"),
            "Changes only included unchanged Shuffle defaults.");
        foreach (string text in new[] { report, summary })
            Check(!text.Contains("100–100%") && text.Contains(weapon) && text.Contains("Original role's starting inventory") &&
                !text.Contains("MatchRole") && !text.Contains(hero + "Variance"), "Joining settings differed between views.");
        Check(report.Contains($"Include {hero} in character shuffle") && summary.Contains($"{hero} in shuffle") &&
            !summary.Contains("Shuffle regular enemies") && !summary.Contains("Shuffle bosses"),
            "The rebuild summary repeated its header or used an ambiguous hero label.");
        Check(ShuffleSpoiler.DescribeRebuild(defaults with { ShuffleChests = null }).Contains("Unresolved"),
            "The preview presented a missing chest setting as original treasure.");
        if (game == 1)
            Check(ShuffleSpoiler.DescribeRebuild(defaults with { ShuffleChests = true, S1TreasurePaused = true }).Contains("Saved shuffle paused"),
                "The preview showed a paused treasure shuffle as active.");
        Check(report.Contains("Beginning of the game") && defaults.StartPoint == "Opening" &&
            defaults.WeaponPolicy == hero + "Variance" && defaults.EquipmentPolicy == "MatchRole",
            "Displaying player labels changed the stored Shuffle values.");
    }

    private static void CheckGame(string root, int game)
    {
        CheckLabels(root, game);
        var campaign = new CampaignProfile(root, game, PlayMode.Shuffle);
        Directory.CreateDirectory(campaign.Config);
        File.WriteAllText(Path.Combine(campaign.Loader, CampaignProfile.Marker), campaign.Id);
        if (game == 1) File.WriteAllText(Path.Combine(campaign.Config, SettingsCatalog.S1File), "[Treasure]\nEnabled = false\n");
        var workspace = SettingsWorkspace.LoadProfile(campaign, () => false);
        string prefix = game == 1 ? "s1." : "s2.";
        workspace.Set(prefix + "seed", "preview");
        workspace.SetBoolean(prefix + "includeHero", true);
        workspace.SetBoolean(prefix + "chests", true);
        workspace.SetBoolean(prefix + "story.ShuffleEnemyStats", true);
        workspace.SetBoolean(prefix + "story." + StoryRandomizerRules.PermanentLossesKey, true);
        workspace.SetBoolean(prefix + "story." + EncounterDifficulty.AdaptiveKey(false), true);
        workspace.Set(prefix + "story.ExperienceMultiplier", "3");

        string expectedFiles = Snapshot(campaign.Root);
        workspace.SetBoolean(prefix + "story.ShuffleRecruitWeaponLevels", true);
        Check(ShuffleSpoilerSource.Read(workspace).WeaponPolicy == "Donor", "Randomized weapon roll did not override joining policy.");
        workspace.SetBoolean(prefix + "story.ShuffleRecruitWeaponLevels", false);
        var preview = ShuffleSpoilerSource.Read(workspace);
        foreach (var (mode, physical, magic, extra, wider) in new[]
        {
            (SevenSealsDifficulty.Hard, "20–30", "15–25", 10, "90–130"),
            (SevenSealsDifficulty.Expert, "30–40", "25–35", 20, "100–140")
        })
        {
            foreach (bool permanent in new[] { false, true })
            {
                var difficultyRules = new StoryRandomizerRules(OpenWorldFeatures.Enemies, permanent, 1, 1, false,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, mode, extras: CampaignExtras.WiderStats);
                string summary = ShuffleSpoiler.DescribeRebuild(preview with { Rules = difficultyRules });
                bool active = !permanent;
                Check(summary.Contains($"Physical power +{physical}%") == active &&
                    summary.Contains($"Magic power +{magic}%") == active && summary.Contains($"another {extra}%") == active &&
                    summary.Contains(wider + "%"), "Wrong difficulty or game in the Shuffle binding preview.");
            }
        }
        Check(preview.IsPreview && preview.SaveIdentity is null && preview.Profile.Seed == "preview"
            && !preview.Profile.IncludesProtagonist && preview.Rules.PermanentLosses && preview.ShuffleChests == true
            && preview.Rules.Options.EnemyDifficulty?.Adaptive == true && preview.Rules.Options.ExperienceMultiplier == 3
            && (game == 1 ? preview.S1Treasure?.Count > 0 : preview.Rules.ShuffleChests),
            "New Shuffle preview did not follow the staged hero, difficulty or chest rules.");
        Check(ShuffleSpoilerSource.Discover(workspace).Count == 0 && expectedFiles == Snapshot(campaign.Root),
            "A preview created a binding or wrote to the profile.");

        string saved = WriteBinding(campaign, new string('a', 64), true);
        Check((game == 1) == (preview.StartPoint == "Toran Castle after naming")
            && ShuffleSpoilerSource.Discover(workspace).Count == 0, "Permanent Death exposed an ordinary save or wrong start.");
        string other = WriteBinding(workspace.PlayProfile!, new string('a', 64), false);
        Check(ShuffleSpoilerSource.Discover(workspace).Single().Path == other, "Permanent Death did not isolate identical identities.");
        workspace.SetBoolean(prefix + "story." + StoryRandomizerRules.PermanentLossesKey, false);
        string original = WriteBinding(campaign, new string('b', 64), false);
        string legacy = WriteBinding(campaign, new string('c', 64), null);
        expectedFiles = Snapshot(campaign.Root);
        var choices = ShuffleSpoilerSource.Discover(workspace);
        Check(choices.Count == 3 && choices.Any(s => s.Path == saved), "Saved Shuffle profiles missing.");

        workspace.SetBoolean(prefix + "chests", false);
        workspace.PrepareTreasureSettingsForApply();
        var first = ShuffleSpoilerSource.Read(workspace, saved);
        Check(!first.IsPreview && first.Game == game && first.Profile.Seed == Seed && first.Profile.IncludesProtagonist
            && first.ShuffleChests == true && first.Rules.Options.PotchMultiplier == 4 && !first.Rules.PermanentLosses
            && first.Rules.Options.EnemyDifficulty is null && first.Rules.Options.ShuffleBosses
            && first.WeaponPolicy == (game == 1 ? "TirVariance" : "RiouVariance")
            && first.EquipmentPolicy == "Donor" && first.StartPoint == (game == 1 ? null : "ViktorCamp"),
            "A saved profile inherited current settings or lost its original policies.");
        // Reference values from each runtime's JoiningWeaponDelta for this bound seed.
        var offset = typeof(ShuffleSpoilerSource).GetMethod("WeaponOffset", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<ShuffleSpoilerInput, int, int, int?>>();
        Check(offset(first, 2, first.Profile.Assignments[2]) == (game == 1 ? -2 : -1)
            && offset(first, 4, first.Profile.Assignments[4]) == (game == 1 ? 3 : 2)
            && offset(first with { WeaponPolicy = "Level1" }, 2, first.Profile.Assignments[2]) is null,
            "Joining offset drifted from the runtime or applied to a fixed policy.");
        if (game == 2)
            Check(offset(first, 1, 13) is null && offset(first, 6, 76) is null, "Protected or natural weapon got a level offset.");
        CheckHeroLoadouts(first, root);
        RecruitSpoilerChecks.Run(first, root);
        if (game == 1)
        {
            Check(first.S1TreasurePaused, "Staging a change to a legacy pause overrode the applied setting.");
            var expected = TreasureShuffleProfile.Create(Seed);
            Check(first.S1Treasure?.Count == expected.Assignments.Count &&
                expected.Assignments.All(item => first.S1Treasure[item.Key] == item.Value), "Bound chest mapping drifted.");
        }
        workspace.SetBoolean(prefix + "chests", true);
        Check(ShuffleSpoilerSource.Read(workspace, original).ShuffleChests == false, "Disabled saved chests adopted new defaults.");
        var absent = ShuffleSpoilerSource.Read(workspace, legacy);
        Check(absent.Rules == StoryRandomizerRules.Original && absent.S1Treasure is null &&
            (game == 1 ? absent.ShuffleChests is null : absent.ShuffleChests == false), "Legacy rules were invented.");
        if (game == 1)
        {
            string html = ShuffleSpoiler.Render(absent, root);
            string chests = html.Split("<section id=\"treasure\">")[1].Split("</section>")[0];
            Check(chests.Contains("Unresolved") && !chests.Contains("<tr class=\"changed\">"),
                "An unresolved S1 chest was reported as a changed reward.");
        }
        workspace.Reload();
        var after = ShuffleSpoilerSource.Read(workspace, saved);
        Check(first.Profile.Fingerprint == after.Profile.Fingerprint && first.Profile.Assignments.SequenceEqual(after.Profile.Assignments)
            && first.ShuffleChests == after.ShuffleChests && expectedFiles == Snapshot(campaign.Root),
            "Inspecting a binding rerolled assignments or modified the campaign.");

        string wrong = Path.Combine(campaign.Config, Path.GetFileName(saved));
        Reject(() => ShuffleSpoilerSource.Read(workspace, wrong));
        string folder = Path.GetDirectoryName(saved)!;
        string rules = StoryRandomizerRules.BindingPath(game == 1 ? Path.GetDirectoryName(folder)! : folder, first.SaveIdentity!);
        File.AppendAllText(rules, "unrelated binding");
        Reject(() => ShuffleSpoilerSource.Read(workspace, saved));
    }

    private static void CheckHeroLoadouts(ShuffleSpoilerInput input, string root)
    {
        int hero = input.Game == 1 ? 8 : 1;
        var profile = input.Profile;
        Check(profile.Assignments[hero] != hero, "Hero protection fixture needs a non-self assignment.");
        var flags = OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitRunes | OpenWorldFeatures.RecruitWeaponLevels |
            OpenWorldFeatures.RecruitEquipment | OpenWorldFeatures.RecruitItems;
        var rolled = input with { Rules = new StoryRandomizerRules(flags, false, 1, 1, false), WeaponPolicy = "Donor" };
        string Name(int id) => System.Net.WebUtility.HtmlEncode(ShuffleProfiles.GetName(profile.Game, id));
        foreach (var source in new[] { input, rolled, rolled with { IsPreview = true, SaveIdentity = null } })
        {
            string html = ShuffleSpoiler.Render(source, root);
            Check(html.Contains("each use their own weapon") && !html.Contains("Protected role loadout"),
                "A hero exchange still advertised the original role's weapon.");
            foreach (var (role, donor) in profile.Assignments.Where(p => p.Key == hero || p.Value == hero))
            {
                string level = source.IsPreview ? "Original role level" : "Saved sharpening (minimum 1)";
                string stats = source.IsPreview ? Name(donor) : "Saved stats kept";
                Check(html.Contains($"<td>{role}</td><td>{donor}</td><td>Own weapon, {level.ToLowerInvariant()}</td>"),
                    "A hero exchange advertised a weapon level roll.");
                Check(html.Contains($"<tr class=\"changed\"><td>{Name(donor)}</td><td>{level}</td><td>{stats}</td>" +
                    $"<td>{Name(role)}</td><td>{Name(role)}</td><td>{Name(role)}</td></tr>"),
                    "A hero exchange lost the role's story kit or misreported the fighter's stats.");
            }
            Check(html.Contains("See starting rolls") == source.Rules.Options.ShuffleRecruitWeaponLevels,
                "Weapon previews did not follow the policy for unprotected roles.");
            if (input.Game == 2)
                Check(html.Contains("<td>6</td><td>76</td><td>Natural weapon</td>"),
                    "An S2 natural weapon advertised a sharpening policy.");
        }
        if (input.Game != 2) return;
        string Preview(string seed) => ShuffleSpoiler.Render(input with
        {
            Profile = ShuffleProfiles.Create(input.Profile.Game, seed, true),
            IsPreview = true,
            SaveIdentity = null
        }, root);
        string gabocha = Preview("4cfbebf860");
        Check(gabocha.Contains("<td>1</td><td>29</td><td>Own weapon, original role level</td>") &&
            gabocha.Contains("<td>48</td><td>1</td><td>Own weapon, level 1</td>"),
            "Gabocha and Riou's weapon previews did not account for Mukumuku's original level zero.");
        string shiro = Preview("178");
        Check(shiro.Contains("<td>1</td><td>26</td><td>Natural weapon</td>") && shiro.Contains("minimum reference level of 1"),
            "A natural weapon on Riou's role advertised ordinary sharpening.");
        Check(!Preview("446").Contains("each use their own weapon"), "An unchanged Riou was described as a swap.");
    }

    private static string Snapshot(string root) => string.Join("\n", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(p => p + File.GetLastWriteTimeUtc(p).Ticks + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action read)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Foreign or invalid saved Shuffle input was accepted.");
    }
}
