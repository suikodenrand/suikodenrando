using System;
using System.IO;
using System.Linq;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Core.Suikoden2;

internal static class RebuildPresetChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException) { return; }
        throw new InvalidOperationException("Unsafe or incomplete rebuild accepted.");
    }

    internal static void Run(string game, int number)
    {
        var profile = new CampaignProfile(game, number, PlayMode.Shuffle);
        var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
        var library = new ShufflePresets(workspace);
        var original = RebuildFixture.Write(profile);
        string id = $"s{number}.", story = id + "story.";
        string backup = Path.Combine(game, "backups");
        string seed = number == 1 ? "179" : "dash-43";
        workspace.Set(id + "seed", seed);
        var other = SettingsWorkspace.LoadProfile(new CampaignProfile(game, 3 - number, PlayMode.Shuffle), () => false);
        var wrongGame = new ShufflePresets(other).ForRebuild();
        Reject(() => DonorStatConversion.Preview(original, seed, wrongGame));

        // Compare to a separately staged preset through the normal launcher and
        // persisted report reader. The pending settings must not move on preview.
        foreach (var entry in library.Entries)
        {
            string current = workspace.ExportPreset();
            var preview = DonorStatConversion.Preview(original, seed, library.ForRebuild(entry));
            Check(workspace.ExportPreset() == current, "Opening a preset changed the launcher.");
            library.Stage(entry);
            var normal = ShuffleSpoilerSource.Read(workspace);
            var options = normal.Rules.Options;
            Check(options.VariantAbilities == (options.Variants(false) || options.Variants(true)),
                "A built-in preset did not respect the default ability gate.");
            RoundTrip(profile, preview, normal);
        }

        library.Stage(library.Entries[0]);
        workspace.SetBoolean(id + "includeHero", true);
        var defaults = DonorStatConversion.Preview(original, seed, library.ForRebuild());
        workspace.Set(id + "joiningWeaponLevel", number == 1 ? "TirVariance" : "RiouVariance");
        workspace.SetBoolean(id + "includeHero", true);
        workspace.SetBoolean(id + "chests", true);
        workspace.SetBoolean(id + "unites", false);
        workspace.SetBoolean(story + "GraduatedExperience", true);
        workspace.Set(story + "ExperienceMultiplier", "3");
        workspace.Set(story + "PotchMultiplier", "2");
        workspace.Set(story + "Difficulty", "Custom");
        foreach (var (key, _) in StoryRandomizerRules.FeatureKeys) workspace.SetBoolean(story + key, true);
        var whole = DonorStatConversion.Preview(original, seed, library.ForRebuild());
        workspace.SetBoolean(story + "IndependentRecruitStats", true);
        workspace.SetBoolean(story + "ShuffleRecruitGrowth", true);
        workspace.SetBoolean(story + "EndgameBossScaling", true);
        var mine = library.Save("Late game");
        var expected = ShuffleSpoilerSource.Read(workspace);
        Check(expected.Profile.IncludesProtagonist && expected.Rules.Options.ShuffleBosses &&
            expected.Rules.Options.ShuffleRecruitWeaponLevels && expected.WeaponPolicy == "Donor",
            "Custom preset fixture is incomplete.");
        var copy = DonorStatConversion.Preview(original, seed, library.ForRebuild(mine));
        VerifyRolls(number, seed, defaults, whole, copy);
        library.Stage(library.Entries[0]);
        Check(workspace.GetBoolean(id + "unites"), "The built-in preset did not restore Unites.");
        library.Delete(mine);
        RoundTrip(profile, copy, expected, true);
        Check(workspace.GetBoolean(id + "unites") && workspace.Get(id + "seed") == seed, "A rebuild changed global options or the seed.");
        workspace.SetBoolean(id + "chests", true);
        workspace.Set(id + "joiningWeaponLevel", number == 1 ? "TirVariance" : "RiouVariance");
        var settings = library.ForRebuild();
        var currentPreview = DonorStatConversion.Preview(original, seed, settings);
        Safeguards(profile, currentPreview, backup);
        SharedSaveUndo(profile, currentPreview, backup);
        RoundTrip(profile, currentPreview, ShuffleSpoilerSource.Read(workspace));
        workspace.SetBoolean(id + "includeHero", true);
        workspace.SetBoolean(story + "UseHeroBaseStats", true);
        string heroSeed = number == 1 ? "179" : "210286ce6";
        workspace.Set(id + "seed", heroSeed);
        int hero = HeroStatPlan.Hero(number);
        var natural = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild());
        var lead = natural.Changes.Single(row => row.RoleId == hero);
        Check(lead.DonorId != hero && natural.Changes.Any(row => row.DonorId == hero) &&
            lead.Level == (number == 1 ? 20 : 99) && lead.Experience == (number == 1 ? 370 : 0),
            "Replacement stats missed one side of a swap or changed level or XP.");
        if (number == 2)
            Check(lead.DonorId == 79 && lead.NewMaxHp == 999 && lead.NewStats.SequenceEqual(new[] { 48, 117, 171, 121, 168, 134, 182 }),
                "The level 99 replacement did not use its own original base stats and growth.");
        RoundTrip(profile, natural, ShuffleSpoilerSource.Read(workspace));
        var keep = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild().WithHeroStats(false, false));
        Check(!keep.Changes.Any(c => c.DonorId == hero || c.RoleId == hero) && keep.Weapons.SequenceEqual(natural.Weapons),
            "Hero opt-out or sharpening changed.");
        workspace.SetBoolean(story + "ShuffleHeroStats", true);
        workspace.SetBoolean(story + "IndependentRecruitStats", true);
        workspace.SetBoolean(story + "ShuffleRecruitGrowth", true);
        var both = library.Save("Hero choices");
        var rolled = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild(both));
        var single = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild().WithHeroStats(false, true));
        var baseline = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild().WithHeroStats(false, false));
        foreach (var change in rolled.Changes)
        {
            var expectedRow = (change.RoleId == hero || change.DonorId == hero ? single : baseline).Changes.Single(c => c.RoleId == change.RoleId);
            Check(change.NewStats.SequenceEqual(expectedRow.NewStats) && change.NewMaxHp == expectedRow.NewMaxHp &&
                change.Detail == expectedRow.Detail, "Hero option affected another roll or used the wrong precedence.");
        }
        Check(!rolled.Changes.Single(c => c.RoleId == hero).NewStats.SequenceEqual(lead.NewStats) &&
            rolled.Profile.Fingerprint == natural.Profile.Fingerprint, "The hero failed to roll or changed the cast.");
        RoundTrip(profile, rolled, ShuffleSpoilerSource.Read(workspace));
        library.Delete(both);
        workspace.SetBoolean(id + "includeHero", false);
        var solo = DonorStatConversion.Preview(original, heroSeed, library.ForRebuild());
        Check(!solo.Profile.Assignments.ContainsKey(hero) && solo.Changes.Single(c => c.RoleId == hero).DonorId == hero,
            "Rolling a fixed protagonist must leave the cast alone.");
        RoundTrip(profile, solo, ShuffleSpoilerSource.Read(workspace));
        workspace.Set(id + "seed", seed);
        library.Stage(library.Entries[0]);
        Check(!library.ForRebuild().ShuffleHeroStats && !library.ForRebuild().UseHeroBaseStats, "Hero choices leaked through a preset.");
        var isolated = profile.PermanentDeathProfile();
        isolated.Initialize();
        workspace.SetBoolean(story + StoryRandomizerRules.PermanentLossesKey, true);
        var lossPreview = DonorStatConversion.Preview(original, seed, library.ForRebuild());
        Reject(() => ConvertedSavePlan.Create(lossPreview, profile.Root, RebuildFixture.Slot(profile, 5)));
        Reject(() => ConvertedSavePlan.Create(currentPreview, isolated.Root, RebuildFixture.Slot(isolated, 5)));
        RoundTrip(isolated, lossPreview, ShuffleSpoilerSource.Read(workspace));
        original.EnsureUnchanged();

        void RoundTrip(CampaignProfile target, StatRebuildPreview preview, ShuffleSpoilerInput normal, bool replace = false)
        {
            string seed = normal.Profile.Seed;
            string output = RebuildFixture.Slot(target, 2);
            string oldOverride = output + ".json";
            if (replace)
            {
                File.WriteAllText(output, "taken");
                File.WriteAllText(oldOverride, "previous override");
                Reject(() => ConvertedSavePlan.Create(preview, target.Root, output));
            }
            var plan = ConvertedSavePlan.Create(preview, target.Root, output, replace);
            Reject(() => ConvertedSaveTransactions.Apply(plan, backup, () => true));
            var result = ConvertedSaveTransactions.Apply(plan, backup, () => false);
            var saved = ShuffleSpoilerSource.ReadSaved(target, plan.MainPath);
            string identity = NativeSaveDocument.Load(output).SaveIdentity;
            Check(saved.SaveIdentity == identity && saved.Profile.Fingerprint == normal.Profile.Fingerprint &&
                saved.Profile.Seed == seed && saved.Profile.IncludesProtagonist == normal.Profile.IncludesProtagonist,
                "Rebuilt cast or saved identity differs from selected settings.");
            Check(saved.Rules.SerializeBinding(identity, saved.Profile.Fingerprint, seed)
                .SequenceEqual(normal.Rules.SerializeBinding(identity, normal.Profile.Fingerprint, seed)) &&
                saved.EquipmentPolicy == normal.EquipmentPolicy && saved.WeaponPolicy == normal.WeaponPolicy &&
                saved.ShuffleChests == normal.ShuffleChests && (normal.S1Treasure == null ||
                    normal.S1Treasure.OrderBy(k => k.Key).SequenceEqual(saved.S1Treasure!.OrderBy(k => k.Key))),
                "The persisted seed, chests, joining gear or story rules do not match the launcher.");
            var bound = NativeSaveDocument.Load(output);
            var document = BindingDocument.Load(plan.MainPath);
            Check(document.RebuildRestriction() != null && !string.IsNullOrWhiteSpace(ShuffleSpoiler.DescribeRebuild(saved)),
                "In-place editing of modern campaign rules was allowed or its review is missing.");
            if (target.PermanentDeath)
            {
                string[] rows = File.ReadAllLines(plan.Files.Single(file => file.Path.EndsWith(".roster")).Path);
                Check(rows.Length == 4 && rows[1] == saved.Profile.Fingerprint && rows[2] == (number == 1 ? "2,8" : "1,2") &&
                    rows[3] == "", "New Permanent Death roster lost the active party or invented losses.");
                Reject(() => DonorStatConversion.Preview(bound, seed, library.ForRebuild()));
            }
            else
            {
                Check(document.RebuildRestriction(true) == null, "A standard Shuffle binding cannot create a new copy.");
                Reject(() => DonorStatConversion.Preview(bound, seed));
                if (replace)
                {
                    var bytes = File.ReadAllBytes(plan.MainPath);
                    var main = System.Text.Json.Nodes.JsonNode.Parse(bytes)!.AsObject();
                    main[number == 1 ? "equippedRune" : "EquippedRune"] = number == 1 ? 24 : 3;
                    File.WriteAllText(plan.MainPath, main.ToJsonString());
                    Check(BindingDocument.Load(plan.MainPath).RebuildRestriction(true)?.Contains("Rune Master") == true,
                        "A preset could discard an equipped extra rune.");
                    Reject(() => DonorStatConversion.Preview(bound, seed, library.ForRebuild()));
                    File.WriteAllBytes(plan.MainPath, bytes);
                }
                var another = DonorStatConversion.Preview(bound, seed + "-2", library.ForRebuild(library.Entries[0]));
                var second = ConvertedSavePlan.Create(another, target.Root, RebuildFixture.Slot(target, 4));
                var receipt = ConvertedSaveTransactions.Apply(second, backup, () => false);
                Check(ShuffleSpoilerSource.ReadSaved(target, second.MainPath).Profile.Seed == seed + "-2",
                    "Could not change settings on a copy of a bound native save.");
                BindingTransactions.Restore(receipt.BackupManifestPath, () => false);
                bound.EnsureUnchanged();
            }
            if (replace || target.PermanentDeath)
                RejectSharedUndo(plan, result.BackupManifestPath, RebuildFixture.Slot(target, 3), bound.SourceBytes);
            var undo = BindingTransactions.Restore(result.BackupManifestPath, () => false);
            Check(plan.Files.Where(f => f.Path != output && f.Path != oldOverride).All(f => !File.Exists(f.Path)) &&
                (replace ? File.ReadAllText(output) == "taken" && File.ReadAllText(oldOverride) == "previous override" :
                    !File.Exists(output)), "Undo left a campaign file or damaged the original destination.");
            if (replace || target.PermanentDeath)
            {
                string marker = Path.Combine(target.Root, "BepInEx", CampaignProfile.Marker);
                string previous = File.ReadAllText(marker);
                File.WriteAllText(marker, "s" + number + "/OpenWorld");
                Reject(() => BindingTransactions.Restore(undo.BackupManifestPath, () => false));
                Check(replace ? File.ReadAllText(output) == "taken" : !File.Exists(output), "Redo wrote to the wrong profile.");
                File.WriteAllText(marker, previous);
            }
            var redo = BindingTransactions.Restore(undo.BackupManifestPath, () => false);
            Check(plan.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)), "Redo generated different results.");
            BindingTransactions.Restore(redo.BackupManifestPath, () => false);
            if (replace) { File.Delete(output); File.Delete(oldOverride); }
            original.EnsureUnchanged();
        }
    }

    private static void SharedSaveUndo(CampaignProfile profile, StatRebuildPreview preview, string backup)
    {
        string output = RebuildFixture.Slot(profile, 2), copy = RebuildFixture.Slot(profile, 3);
        var plan = ConvertedSavePlan.Create(preview, profile.Root, output);
        var export = ConvertedSaveTransactions.Apply(plan, backup, () => false);
        string manifest = export.BackupManifestPath;
        var saved = NativeSaveDocument.Load(output);
        string game = "gsd" + profile.Game;
        string secondAccount = Path.Combine(profile.Saves, "456", game);
        string decoded = Path.Combine(profile.Root, "SuikodenFix", "Decrypted", game);
        Directory.CreateDirectory(secondAccount);
        Directory.CreateDirectory(decoded);
        RejectSharedUndo(plan, manifest, copy, saved.SourceBytes);
        RejectSharedUndo(plan, manifest, Path.Combine(secondAccount, "Data2"), saved.SourceBytes);
        RejectSharedUndo(plan, manifest, RebuildFixture.Slot(profile, 0), saved.SourceBytes);
        // Identity is independent of save encoding, export indentation and S1 inventory.
        string json = saved.Json.Insert(1, "\n  ");
        if (profile.Game == 1) json = json.Replace("\"status\":0", "\"status\":1", StringComparison.Ordinal);
        byte[] text = System.Text.Encoding.UTF8.GetBytes(json);
        RejectSharedUndo(plan, manifest, copy + ".json", text);
        RejectSharedUndo(plan, manifest, Path.Combine(decoded, "Data17.json"), text);

        // A missing destination is recoverable, but its companions may still be shared.
        File.Delete(output);
        RejectSharedUndo(plan, manifest, copy, saved.SourceBytes);
        File.WriteAllBytes(output, saved.SourceBytes);

        // A sync tool may publish a copy after the native slot is hidden.
        Reject(() => BindingTransactions.Restore(manifest, () =>
        {
            if (!File.Exists(output) && !File.Exists(copy)) File.WriteAllBytes(copy, saved.SourceBytes);
            return false;
        }));
        Check(plan.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)) && File.ReadAllBytes(copy).SequenceEqual(saved.SourceBytes),
            "A copy that arrived during undo lost its settings or prevented rollback.");
        File.Delete(copy);

        Reject(() => BindingTransactions.Restore(manifest, () =>
        {
            if (!File.Exists(output)) File.WriteAllBytes(output, saved.SourceBytes);
            return false;
        }));
        Check(plan.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)),
            "Undo stripped settings from a save synced back into its original slot.");
        Reject(() => BindingTransactions.Restore(manifest, () =>
        {
            if (!File.Exists(plan.MainPath) && !File.Exists(copy)) File.WriteAllBytes(copy, saved.SourceBytes);
            return false;
        }));
        Check(plan.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)) && File.Exists(copy),
            "A copy arriving during campaign removal lost its settings.");
        File.Delete(copy);

        // Backups, other games, non-account folders and different saves do not share these bindings.
        string[] unrelated = [copy + ".bak", Path.Combine(profile.Saves, "456", "gsd" + (3 - profile.Game), "Data3"),
            Path.Combine(profile.Saves, "backup", game, "Data3")];
        foreach (string path in unrelated)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(output, path);
        }
        File.Copy(preview.Source.Path, copy);
        var undo = BindingTransactions.Restore(manifest, () => false);
        Check(plan.Files.All(f => !File.Exists(f.Path)) && unrelated.All(path => File.ReadAllBytes(path).SequenceEqual(saved.SourceBytes))
            && File.ReadAllBytes(copy).SequenceEqual(preview.Source.SourceBytes), "Undo damaged another save or failed to remove the export.");
        File.WriteAllBytes(copy, saved.SourceBytes);
        var redo = BindingTransactions.Restore(undo.BackupManifestPath, () => false);
        Check(plan.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)) && File.ReadAllBytes(copy).SequenceEqual(saved.SourceBytes),
            "Redo did not restore the shared binding.");
        File.Delete(copy);
        BindingTransactions.Restore(redo.BackupManifestPath, () => false);
        foreach (string path in unrelated) File.Delete(path);
    }

    private static void RejectSharedUndo(ConvertedSavePlan plan, string manifest, string copy, byte[] bytes)
    {
        File.WriteAllBytes(copy, bytes);
        Check(NativeSaveDocument.Load(copy).SaveIdentity == Path.GetFileNameWithoutExtension(plan.MainPath), "Copy has the wrong identity.");
        string backup = Path.GetDirectoryName(Path.GetDirectoryName(manifest)!)!;
        var before = Directory.GetDirectories(backup).ToHashSet();
        var files = plan.Files.Select(f => f.Path).Append(copy).Append(plan.Preview.Source.Path)
            .Concat(Directory.GetFiles(Path.GetDirectoryName(manifest)!))
            .ToDictionary(path => path, path => File.Exists(path) ? File.ReadAllBytes(path) : null);
        try
        {
            BindingTransactions.Restore(manifest, () => false);
            throw new InvalidOperationException("Undo removed campaign data shared with " + copy);
        }
        catch (IOException error) when (error.Message.Contains(Path.GetFileName(copy), StringComparison.OrdinalIgnoreCase) &&
            error.Message.Contains("share", StringComparison.OrdinalIgnoreCase))
        { }
        Check(before.SetEquals(Directory.GetDirectories(backup)) && files.All(pair => pair.Value == null
            ? !File.Exists(pair.Key) : File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)), "Refused undo changed a save, binding or backup.");
        File.Delete(copy);
    }

    private static void VerifyRolls(int game, string seed, StatRebuildPreview defaults, StatRebuildPreview whole, StatRebuildPreview split)
    {
        // Fixed level-one examples for 179 and dash-43. Calculated separately
        // from the v1 shuffle domains and original tables, with HP first.
        // S2 donor 49 also exercises the separate large-ally HP pool and a natural weapon.
        if (game == 1)
        {
            Example(10, [13, 3, 7, 2, 16, 27, 6], [28, 11, 13, 5, 15, 2, 20], "Sydonia", 1);
            Example(20, [20, 17, 25, 13, 9, 7, 15], [20, 16, 7, 7, 11, 18, 15], "Lotte", 15);
        }
        else
        {
            Example(10, [20, 12, 12, 12, 12, 13, 13, 13], [24, 14, 11, 12, 11, 13, 12, 12], "Bolgan", 13);
            Example(49, [20, 12, 12, 12, 12, 12, 12, 13], [50, 12, 12, 12, 13, 14, 12, 12], "Oulan", 0);
        }

        void Example(int donor, int[] combinedStats, int[] splitStats, string growthSource, int weaponLevel)
        {
            var combinedRow = whole.Changes.Single(c => c.DonorId == donor);
            var splitRow = split.Changes.Single(c => c.DonorId == donor);
            string label = $"S{game} seed {seed}, donor {donor}";
            Check(combinedRow.Level == 1 && combinedRow.NewStats.Prepend(combinedRow.NewMaxHp).SequenceEqual(combinedStats),
                $"{label} changed whole starting stats.");
            Check(splitRow.Level == 1 && splitRow.NewStats.Prepend(splitRow.NewMaxHp).SequenceEqual(splitStats),
                $"{label} changed independent starting stats.");
            Check(splitRow.Detail.Contains($"Growth from {growthSource}."), $"{label} changed growth source.");
            Check(split.Weapons.Single(w => w.DonorId == donor).WeaponLevel == weaponLevel, $"{label} changed weapon level.");
        }

        // Also check that the rebuild applies the runtime plans across the full roster.
        var ids = game == 1 ? CombatCatalog.NormalCombatIds : Gsd2CharacterCatalog.NormalCombatIds;
        var combined = game == 1 ? OpenWorldRecruitStats.Assign(seed, true) : Gsd2RecruitRoll.StartingStats(seed, _ => 1);
        var independent = RecruitVariation.Independent(seed, game, ids);
        var growth = RecruitVariation.Growth(seed, game, ids);
        var starts = defaults.Changes.Where(c => c.Level == 1).ToDictionary(c => c.DonorId);
        int checkedStats = 0;
        foreach (var row in whole.Changes.Where(c => c.Level == 1))
        {
            if (!starts.TryGetValue(combined[row.DonorId], out var start)) continue;
            Check(row.NewMaxHp == start.NewMaxHp && row.NewStats.SequenceEqual(start.NewStats), "Whole stat permutation mismatch.");
            checkedStats++;
        }
        Check(checkedStats > 50, "Too few starting stat comparisons.");
        checkedStats = 0;
        foreach (var row in split.Changes)
        {
            Check(row.Detail.Contains("Growth from " + ShuffleProfiles.GetName(split.Profile.Game, growth[row.DonorId]) + "."),
                "Wrong growth source.");
            if (row.Level != 1) continue;
            var columns = independent[row.DonorId];
            for (int i = 0; i < columns.Length; i++)
            {
                if (!starts.TryGetValue(columns[i], out var start)) continue;
                Check(i == 0 ? row.NewMaxHp == start.NewMaxHp : row.NewStats[i - 1] == start.NewStats[i - 1],
                    "Independent roll used the wrong stat column.");
                checkedStats++;
            }
        }
        Check(checkedStats > 400, "Too few independent stat comparisons.");
        var normal = defaults.Weapons.ToDictionary(w => w.RoleId);
        int changed = 0, kept = 0;
        foreach (var row in split.Weapons)
        {
            int old = normal[row.RoleId].WeaponLevel;
            if (old == 0 || (game == 1 ? row.RoleId is 0 or 1 or 2 or 8 : row.RoleId <= 4))
            {
                Check(row.WeaponLevel == old, "Active, benched or natural weapon changed.");
                if (old == 9) kept++;
                continue;
            }
            int expected = game == 1 ? 1 + new OpenWorldRecruitRoll(seed, row.DonorId, "weapon").Next(16)
                : Gsd2RecruitRoll.WeaponLevel(seed, row.DonorId);
            Check(row.WeaponLevel == expected, $"S{game} role {row.RoleId} expected weapon level {expected}, got {row.WeaponLevel}.");
            if (old != expected) changed++;
        }
        Check(kept >= 2 && changed > 40, "Missing protected or unused weapon coverage.");
    }

    private static void Safeguards(CampaignProfile profile, StatRebuildPreview preview, string backup)
    {
        string output = RebuildFixture.Slot(profile, 6);
        var plan = ConvertedSavePlan.Create(preview, profile.Root, output);
        Reject(() => ConvertedSaveTransactions.Apply(plan, backup, () => File.Exists(plan.Files[^1].Path)));
        Check(plan.Files.All(file => !File.Exists(file.Path)), "Game start left partial campaign data.");
        bool disrupted = false;
        Reject(() => ConvertedSaveTransactions.Apply(plan, backup, () =>
        {
            if (!disrupted && plan.Files.Skip(1).All(file => File.Exists(file.Path)))
            {
                File.Delete(plan.Files[^1].Path);
                disrupted = true;
            }
            return false;
        }));
        Check(disrupted && plan.Files.All(file => !File.Exists(file.Path)), "Published a save with a missing companion.");
        File.WriteAllText(output, "occupied after preview");
        Reject(() => ConvertedSaveTransactions.Apply(plan, backup, () => false));
        Check(File.ReadAllText(output) == "occupied after preview", "Overwrote an unexpected destination.");
        File.Delete(output);
        string original = File.ReadAllText(preview.Source.Path);
        File.AppendAllText(preview.Source.Path, " ");
        Reject(() => ConvertedSaveTransactions.Apply(plan, backup, () => false));
        File.WriteAllText(preview.Source.Path, original);
        Check(plan.Files.All(file => !File.Exists(file.Path)), "Published stale preview.");
    }
}
