using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher;
using StarsOfDestiny.Launcher.Core;

internal static partial class Program
{
    private static void CheckPresetSharing(string game)
    {
        foreach (var (number, mode) in new[] { (1, PlayMode.Shuffle), (2, PlayMode.Shuffle), (1, PlayMode.OpenWorld) })
        {
            var profile = new CampaignProfile(game, number, mode);
            Directory.CreateDirectory(profile.Config);
            File.WriteAllText(Path.Combine(profile.Loader, CampaignProfile.Marker), profile.Id);
            var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
            string seed = $"s{number}.seed";
            const string damage = "fix.PlayerDamageMultiplier";
            workspace.Set(seed, "seed-from-file");
            workspace.Set(damage, "2");
            var shared = MainForm.ChoosePresetExport(workspace, page => Pick(page, "Share without seed"))!.Value;
            var seeded = MainForm.ChoosePresetExport(workspace, page => Pick(page, "Share with seed"))!.Value;
            var copy = MainForm.ChoosePresetExport(workspace, page => Pick(page, "Private settings copy"))!.Value;
            Check(shared.Json == workspace.ExportPreset() && !workspace.PresetContainsSeed(shared.Json) &&
                seeded.Json == workspace.ExportPreset(includeSeed: true) && workspace.PresetContainsSeed(seeded.Json) &&
                copy.Json == workspace.ExportConfiguration(), "The export choices produced the wrong settings.");
            Check(seeded.FileName.Contains("with-seed") && copy.FileName.Contains("private") &&
                MainForm.ChoosePresetExport(workspace, page => Pick(page, null)) is null,
                "Sensitive exports need distinct filenames and cancellation must produce no file.");

            workspace.Set(seed, "current-seed");
            workspace.Set(damage, "1");
            string before = workspace.ExportConfiguration();
            Check(!MainForm.TryStagePreset(workspace, seeded.Json, page => Pick(page, null)) &&
                workspace.ExportConfiguration() == before, "Cancel changed the current settings.");
            Check(MainForm.TryStagePreset(workspace, seeded.Json, page => Pick(page, "Keep current seed")) &&
                workspace.Get(seed) == "current-seed" && workspace.Get(damage) == "2", "Keeping the seed lost other settings.");
            workspace.Set(damage, "1");
            Check(MainForm.TryStagePreset(workspace, shared.Json, _ => throw new InvalidOperationException("Unexpected seed prompt.")) &&
                workspace.Get(seed) == "current-seed" && workspace.Get(damage) == "2", "Seedless import changed the seed or lost settings.");
            Check(MainForm.TryStagePreset(workspace, seeded.Json, page => Pick(page, "Use file seed")) &&
                workspace.Get(seed) == "seed-from-file", "The explicit seed choice was ignored.");
            if (mode == PlayMode.Shuffle)
            {
                string otherFile = number == 1 ? SettingsCatalog.S2File : SettingsCatalog.S1File;
                string otherSeed = System.Text.Json.JsonSerializer.Serialize(new
                {
                    schema = workspace.PresetSchema,
                    configFiles = new System.Collections.Generic.Dictionary<string, string> { [otherFile] = "[Shuffle]\nSeed=other-game" }
                });
                try
                {
                    MainForm.TryStagePreset(workspace, otherSeed, _ => throw new InvalidOperationException("Prompted for the other game's seed."));
                    throw new InvalidOperationException("A file with only the other game's seed had nothing to import.");
                }
                catch (InvalidDataException)
                {
                    Check(workspace.Get(seed) == "seed-from-file" && workspace.Get(damage) == "2",
                        "Rejecting a preset changed the current settings.");
                }
            }
        }

        static TaskDialogButton Pick(TaskDialogPage page, string? label)
        {
            var links = page.Buttons.OfType<TaskDialogCommandLinkButton>().ToArray();
            string expected = page.Caption == "Save settings" ? "Share without seed" : "Keep current seed";
            Check(page.DefaultButton == links.First() && links.First().Text == expected && page.AllowCancel &&
                page.Buttons.Contains(TaskDialogButton.Cancel), "Seed choices must default to privacy and allow cancellation.");
            string visible = page.Caption + page.Heading + page.Text + string.Concat(links.Select(link => link.Text + link.DescriptionText));
            Check(!visible.Contains("seed-from-file") && !visible.Contains("current-seed"), "The prompt disclosed a seed.");
            if (label == "Private settings copy")
                Check(links.Single(link => link.Text == label).DescriptionText!.Contains("seeds, comments and extra settings"),
                    "The private settings warning is missing.");
            return label is null ? TaskDialogButton.Cancel : links.Single(link => link.Text == label);
        }
    }
}
