using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;

internal static class BindingSafetyChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Refused(Action operation)
    {
        try { operation(); }
        catch (Exception error) when (error is InvalidDataException or IOException) { return; }
        throw new InvalidOperationException("A protected checkpoint was accepted for rewriting.");
    }

    internal static void Run(string root)
    {
        foreach (int game in new[] { 1, 2 })
        {
            var profile = new CampaignProfile(root, game, PlayMode.Shuffle);
            profile.Initialize();
            string folder = Directory.CreateDirectory(Path.Combine(profile.Saves, "123", "gsd" + game)).FullName;
            string sourcePath = Path.Combine(folder, "Data1"), empty = Path.Combine(folder, "Data2"), occupied = Path.Combine(folder, "Data3");
            string copy = Path.Combine(root, $"export-{game}.json"), backups = Path.Combine(root, "backups");
            File.WriteAllText(sourcePath, game == 1 ? SaveConversionChecks.SyntheticSave() : SyntheticS2());
            File.Copy(sourcePath, copy);
            File.WriteAllText(occupied, "original slot");
            var source = NativeSaveDocument.Load(sourcePath);
            var detached = NativeSaveDocument.Load(copy);
            var original = VanillaBindingPlan.Create(source, profile.Root, "legacy");
            VanillaBindingTransactions.Apply(original, backups, () => false);
            var binding = BindingDocument.Load(original.MainPath);
            var candidate = ShuffleProfiles.Create(source.Game, "next", false);
            var oldPlan = binding.Plan(candidate);
            Check(binding.RebuildRestriction() == null && oldPlan.Files.Count != 0, "A legacy Shuffle binding became read-only.");
            var preview = DonorStatConversion.Preview(source, candidate.Seed);
            var exported = DonorStatConversion.Preview(detached, candidate.Seed);
            var fresh = ConvertedSavePlan.Create(preview, profile.Root, empty);
            var replace = ConvertedSavePlan.Create(exported, profile.Root, occupied, true);
            void AssertOriginal()
            {
                source.EnsureUnchanged();
                detached.EnsureUnchanged();
                Check(!File.Exists(empty) && File.ReadAllText(occupied) == "original slot", "A conversion altered an unrelated slot.");
                Check(original.Files.All(f => File.ReadAllBytes(f.Path).SequenceEqual(f.Bytes)), "The source binding changed.");
                Check(fresh.Files.Skip(1).All(f => !File.Exists(f.Path)), "A new binding companion was left behind.");
            }
            foreach (var plan in new[] { fresh, replace })
            {
                var receipt = ConvertedSaveTransactions.Apply(plan, backups, () => false);
                Check(BindingDocument.Load(plan.MainPath).Seed == candidate.Seed, "A legacy export did not use the selected seed.");
                BindingTransactions.Restore(receipt.BackupManifestPath, () => false);
                AssertOriginal();
            }

            // A Rune Master equipped an orb after the save editor prepared a conversion.
            // An in-place seed edit preserves the slot. Native-only rebuilds cannot.
            string field = game == 1 ? "equippedRune" : "EquippedRune";
            int rune = game == 1 ? 31 : 16;
            var originalBytes = File.ReadAllBytes(original.MainPath);
            var primary = JsonNode.Parse(originalBytes)!.AsObject();
            primary[field] = rune;
            File.WriteAllText(original.MainPath, primary.ToJsonString());
            var equippedBytes = File.ReadAllBytes(original.MainPath);
            var equipped = BindingDocument.Load(original.MainPath);
            Check(equipped.RebuildRestriction()?.Contains("Rune Master", StringComparison.Ordinal) == true,
                "The editor did not explain how to recover the extra rune before rebuilding.");
            Refused(() => DonorStatConversion.Preview(source, candidate.Seed));
            Refused(() => ConvertedSavePlan.Create(exported, profile.Root, empty));
            Refused(() => ConvertedSaveTransactions.Apply(fresh, backups, () => false));
            Refused(() => ConvertedSaveTransactions.Apply(replace, backups, () => false));
            Refused(() => BindingTransactions.Apply(oldPlan, backups, () => false));
            var edited = BindingTransactions.Apply(equipped.Plan(candidate), backups, () => false);
            Check(JsonNode.Parse(File.ReadAllBytes(original.MainPath))![field]!.GetValue<int>() == rune &&
                BindingDocument.Load(original.MainPath).Seed == candidate.Seed, "Reseeding dropped the equipped rune.");
            BindingTransactions.Restore(edited.BackupManifestPath, () => false);
            Check(File.ReadAllBytes(original.MainPath).SequenceEqual(equippedBytes), "Undo changed the original rune binding.");
            primary[field] = game == 1 ? 1 : 13;
            File.WriteAllText(original.MainPath, primary.ToJsonString());
            Refused(() => BindingDocument.Load(original.MainPath));
            Refused(() => ConvertedSavePlan.Create(exported, profile.Root, empty));
            primary[field] = 0;
            File.WriteAllText(original.MainPath, primary.ToJsonString());
            Check(BindingDocument.Load(original.MainPath).RebuildRestriction() == null, "An empty slot blocked rebuilding.");
            File.WriteAllBytes(original.MainPath, originalBytes);
            AssertOriginal();
            CheckHeroChange(profile, field, rune);

            string basis = Path.Combine(original.ConfigRoot, game == 1 ? "avatar-shuffle" : "gsd2-campaigns");
            string rules = StoryRandomizerRules.BindingPath(basis, binding.SaveIdentity);
            var plain = new StoryRandomizerRules(OpenWorldFeatures.None, false, 1, 1, false,
                EncounterDifficulty.Default(false, true), EncounterDifficulty.Default(true, true), SevenSealsDifficulty.Original);
            // Simulate a campaign record arriving after the first write. Recheck
            // even when the source is a detached export and roll back the bundle.
            foreach (var plan in new[] { fresh, replace })
            {
                Refused(() => ConvertedSaveTransactions.Apply(plan, backups, () =>
                {
                    if (File.Exists(plan.Files[^1].Path))
                        plain.Store(basis, binding.SaveIdentity, binding.OriginalProfile.Fingerprint, binding.Seed);
                    return false;
                }));
                Check(File.Exists(rules), "The interruption did not occur during commit.");
                AssertOriginal();
                File.Delete(rules);
            }

            void AssertProtected()
            {
                byte[] before = File.ReadAllBytes(rules);
                Check(binding.RebuildRestriction()?.Contains("campaign rules", StringComparison.Ordinal) == true,
                    "The editor did not warn before searching a protected campaign.");
                Refused(() => binding.Plan(candidate));
                Refused(() => BindingTransactions.Apply(oldPlan, backups, () => false));
                Refused(() => DonorStatConversion.Preview(source, candidate.Seed));
                Refused(() => ConvertedSavePlan.Create(exported, profile.Root, empty));
                Refused(() => ConvertedSaveTransactions.Apply(replace, backups, () => false));
                Check(File.ReadAllBytes(rules).SequenceEqual(before), "Campaign rules were rewritten.");
                AssertOriginal();
            }
            foreach (var settings in new[]
            {
                plain,
                new StoryRandomizerRules(OpenWorldFeatures.Enemies, true, 2, 3, true),
                new StoryRandomizerRules(OpenWorldFeatures.BossStats, false, 1, 1, false, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses),
                new StoryRandomizerRules(OpenWorldFeatures.Bosses, false, 1, 1, false, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses,
                    SevenSealsDifficulty.Expert, true, CampaignExtras.BossVariants)
            })
            {
                settings.Store(basis, binding.SaveIdentity, binding.OriginalProfile.Fingerprint, binding.Seed);
                AssertProtected();
                File.Delete(rules);
            }
            File.WriteAllText(rules, "story-rules-v3\nwrong identity\n");
            AssertProtected();
            File.Delete(rules);
            Directory.CreateDirectory(rules);
            Refused(() => ConvertedSavePlan.Create(exported, profile.Root, empty));
            AssertOriginal();
        }
    }

    private static void CheckHeroChange(CampaignProfile profile, string field, int rune)
    {
        string path = ShuffleBindingFixture.WriteBinding(profile, new string('f', 64), null);
        var binding = BindingDocument.Load(path);
        int hero = binding.RequiredLocks.Single().DonorId;
        var change = Enumerable.Range(0, 4096).Select(i => ShuffleProfiles.Create(binding.Game, $"rune-test-{i}", true))
            .First(p => ShuffleProfiles.Matches(p, binding.RequiredLocks) &&
                p.Assignments[hero] != binding.OriginalProfile.Assignments[hero]);
        Check(binding.Plan(change).Files.Count > 0, "The control seed could not change the protagonist.");
        var primary = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        primary[field] = rune;
        File.WriteAllText(path, primary.ToJsonString());
        Refused(() => BindingDocument.Load(path).Plan(change));
    }

    private static string SyntheticS2()
    {
        var save = JsonNode.Parse(SaveConversionChecks.SyntheticS2Save())!;
        save["chara_data"]!["c_varia_dat"] = JsonSerializer.SerializeToNode(Enumerable.Repeat(new
        {
            level = 1,
            exp = 0,
            max_hp = 10,
            now_hp = 10,
            para = new int[7],
            mp = new int[4],
            buki_lv = 1,
            buki_mon = 0
        }, 84));
        return save.ToJsonString();
    }
}
