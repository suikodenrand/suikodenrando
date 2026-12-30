using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;

internal static partial class Program
{
    private static void CheckRebuildEditor(Type type, string temp, string? screenshots)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (int number in new[] { 1, 2 })
        {
            string game = Path.Combine(temp, "rebuild-" + number);
            string configRoot = Directory.CreateDirectory(Path.Combine(game, "BepInEx", "config")).FullName;
            string plugins = Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins")).FullName;
            const string fix = "Suikoden_Fix.dll";
            File.WriteAllText(Path.Combine(plugins, fix), "Offline UI fixture");
            File.WriteAllText(Path.Combine(configRoot, SettingsCatalog.FixFile), "[Misc]\nSaveSlots = 99\n");
            File.WriteAllText(Path.Combine(game, GameInstallation.GameExeName), "Offline UI fixture");
            using var launcher = (Form)Activator.CreateInstance(type, flags, null, new object?[]
            {
                game, (Action<ProcessStartInfo>)(_ => throw new InvalidOperationException("Unexpected external launch.")),
                null, false, Path.Combine(game, "preferences")
            }, null)!;
            type.GetField("Previewing", flags)!.SetValue(launcher, true);
            Call(launcher, "LoadInstallation", game);
            Field<ComboBox>(launcher, "_game").SelectedIndex = number - 1;
            var workspace = Field<SettingsWorkspace>(launcher, "_workspace");
            var profile = workspace.Campaign!;
            Check(profile.Game == number && profile.Mode == PlayMode.Shuffle && profile.Root.StartsWith(game + Path.DirectorySeparatorChar),
                "Wrong test profile.");
            string id = $"s{number}.";
            workspace.Set(id + "seed", "editor-review");
            workspace.SetBoolean(id + "unites", true);
            workspace.SetBoolean(id + "chests", true);
            workspace.Set(id + "story.ExperienceMultiplier", "3");
            workspace.SetBoolean(id + "story.ShuffleBosses", true);
            workspace.SetBoolean(id + "includeHero", true);
            workspace.SetBoolean(id + "story.UseHeroBaseStats", true);
            new ShufflePresets(workspace).Save("Testing my preset");
            workspace.SetBoolean(id + "includeHero", false);
            workspace.SetBoolean(id + "story.UseHeroBaseStats", false);
            workspace.SetBoolean(id + "unites", false);
            workspace.SetBoolean(id + "chests", false);
            workspace.Set(id + "story.ExperienceMultiplier", "1");
            workspace.SetBoolean(id + "story.ShuffleBosses", false);
            var fixture = RebuildFixture.Write(profile, 15);
            string input = RebuildFixture.Slot(profile, 16);
            var seed = DonorStatConversion.Preview(fixture, "unbound");
            File.WriteAllBytes(input, ConvertedSavePlan.Create(seed, profile.Root, input).Files[0].Bytes);
            var original = NativeSaveDocument.Load(input);
            _ = launcher.Handle;
            var selection = Field<ProfilePlugins>(launcher, "_plugins");
            selection.Set(fix, false);
            var button = Field<Button>(launcher, "_bindingButton");
            Check(button.Enabled, "Save bindings unavailable in Shuffle.");
            typeof(Button).GetMethod("OnClick", flags)!.Invoke(button, new object[] { EventArgs.Empty });
            var editor = Field<Form>(launcher, "_editor");
            Check(editor.GetType().FullName == "SaveBindingEditor.App.MainForm", "Wrong embedded tool.");
            var factory = editor.GetType().GetMethod("CreateRebuildDialog", flags)!;
            using var dialog = (Form)factory.Invoke(editor, new object?[] { null })!;
            // Keep every path and the process guard inside the disposable fixture.
            string backups = Path.Combine(game, "backups");
            dialog.GetType().GetField("_backupRoot", flags)!.SetValue(dialog, backups);
            bool playing = true;
            dialog.GetType().GetField("_gameRunning", flags)!.SetValue(dialog, (Func<bool>)(() => playing));
            _ = dialog.Handle;
            var entries = Field<ComboBox>(dialog, "_presets");
            var also = Field<CheckBox>(dialog, "_stagePreset");
            var apply = Field<Button>(dialog, "_apply");
            var preview = Field<TextBox>(dialog, "_settings");
            var output = Field<TextBox>(dialog, "_output");
            var seedBox = Field<TextBox>(dialog, "_seed");
            Check(entries.Items.Count == 7 && entries.SelectedIndex == 0 && !also.Enabled && seedBox.Text == "editor-review",
                "Missing preset choices or active seed.");
            Call(dialog, "LoadNativeSave", input);
            Check(output.Text == RebuildFixture.Slot(profile, 1), "The editor missed the first empty manual slot.");
            Check(Field<SaveSlotLayout>(dialog, "_saveSlots").ManualSlots == 16,
                "The editor offered extended slots with Suikoden Fix turned off in the launcher.");
            output.Text = RebuildFixture.Slot(profile, 17);
            try
            {
                Call(dialog, "PreviewPlan");
                throw new InvalidOperationException("The editor accepted a manually entered slot above the pending limit.");
            }
            catch (IOException error) when (error.Message.Contains("Data17")) { }
            selection.Set(fix, true);
            workspace.Set("fix.SaveSlots", "20");
            Call(dialog, "SuggestOutput");
            Check(Field<SaveSlotLayout>(dialog, "_saveSlots").ManualSlots == 20 && output.Text == RebuildFixture.Slot(profile, 1),
                "The editor ignored a pending reduction to 20 slots.");
            workspace.Set("fix.SaveSlots", "99");
            entries.SelectedIndex = entries.FindStringExact("Treasure hunt");
            string config = Path.Combine(profile.Config, SettingsCatalog.S1File);
            string? oldConfig = number == 1 && File.Exists(config) ? File.ReadAllText(config) : null;
            if (number == 1) File.WriteAllText(config, "[Treasure]\nEnabled=false\n");
            Call(dialog, "PreviewPlan");
            Check(!apply.Enabled && preview.Text.Contains("Shuffled") && !workspace.GetBoolean(id + "chests"),
                "Preview either touched pending settings or allowed writes while playing.");
            if (number == 1)
            {
                Check(preview.Text.Contains("Chest rewards are paused"), "Missing legacy chest pause warning.");
                if (oldConfig == null) File.Delete(config);
                else File.WriteAllText(config, oldConfig);
            }
            playing = false;
            Call(dialog, "RefreshState");
            Check(apply.Enabled, "The game guard did not release after closing.");
            entries.SelectedIndex = entries.FindStringExact("Testing my preset");
            Check(!apply.Enabled && also.Enabled && !also.Checked, "A preset change reused a stale plan or opted in the player.");
            Call(dialog, "PreviewPlan");
            Check(preview.Text.Contains("3× XP") && preview.Text.Contains("Launcher differences left unchanged") &&
                !preview.Text.Contains("Chest rewards are paused") && preview.Text.Contains("Bosses   Shuffled"),
                "Missing campaign or profile setting review.");
            var bases = Field<CheckBox>(dialog, "_heroBase");
            var rolls = Field<CheckBox>(dialog, "_heroShuffle");
            Check(bases.Checked && !rolls.Checked, "Missing preset protagonist choices.");
            rolls.Checked = true;
            Check(!apply.Enabled, "Changing protagonist stats kept the old preview.");
            if (number == 1) rolls.Checked = false;
            Call(dialog, "PreviewPlan");
            also.Checked = number == 2;
            Check(also.Checked != apply.Enabled, "Changing the launcher option did not request a new review.");
            seedBox.Text = "review-" + number;
            Check(!apply.Enabled, "Seed change left the old plan available.");
            Call(dialog, "PreviewPlan");
            Check(apply.Enabled && Field<string>(dialog, "_backupRoot") == backups, "Wrong fixture backup path.");
            var plan = Field<ConvertedSavePlan>(dialog, "_plan");
            Check(plan.OutputPath == RebuildFixture.Slot(profile, 1), "Unexpected write outside the chosen test slot.");
            var state = Field<Label>(dialog, "_state");
            string? warning = null;
            dialog.GetType().GetField("_showErrorMessage", flags)!.SetValue(dialog, (Action<Exception>)(error => warning = BindingErrors.ForPlayer(error)));
            File.WriteAllText(plan.OutputPath, "Occupied after preview");
            Call(dialog, "Apply");
            Call(dialog, "RefreshState");
            Check(!string.IsNullOrEmpty(warning) && state.Text == warning && state.ForeColor != Color.DarkGreen &&
                !apply.Enabled && dialog.DialogResult == DialogResult.None && File.ReadAllText(plan.OutputPath) == "Occupied after preview",
                "Refreshing after a destination conflict lost the warning, allowed another write or replaced the occupied slot.");
            File.Delete(plan.OutputPath);
            Call(dialog, "RefreshState");
            Check(!apply.Enabled && state.Text == warning, "An old preview became writable after a conflict.");
            Call(dialog, "PreviewPlan");
            Check(apply.Enabled && state.Text != warning && state.ForeColor == Color.DarkGreen, "A fresh preview kept the previous error.");
            plan = Field<ConvertedSavePlan>(dialog, "_plan");
            if (screenshots == null) Call(dialog, "Apply");
            else
            {
                Directory.CreateDirectory(screenshots);
                dialog.ShowInTaskbar = false;
                dialog.Shown += (_, _) => dialog.BeginInvoke(() =>
                {
                    seedBox.Focus();
                    seedBox.Select(0, 0);
                    using var bitmap = new Bitmap(dialog.Width, dialog.Height);
                    dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, dialog.Size));
                    bitmap.Save(Path.Combine(screenshots, $"S{number}-preset.png"), System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"S{number} reviewing {Path.GetFileName(plan.OutputPath)}");
                    apply.PerformClick();
                });
                dialog.ShowDialog();
                Console.WriteLine($"S{number} dialog returned {dialog.DialogResult}");
            }
            Check(dialog.DialogResult == DialogResult.OK && Directory.Exists(backups), "Save export failed.");
            var saved = ShuffleSpoilerSource.ReadSaved(profile, plan.MainPath);
            Check(saved.Rules.UseHeroBaseStats && saved.Rules.ShuffleHeroStats == (number == 2) &&
                plan.Preview.Changes.Any(c => c.RoleId == (number == 1 ? 8 : 1)), "Missing protagonist roll in exported copy.");
            Check(saved.Rules.Options.ExperienceMultiplier == 3 && saved.Rules.Options.ShuffleBosses &&
                saved.Profile.Seed == "review-" + number && saved.ShuffleChests == true,
                "The chosen preset did not follow the native copy.");
            Call(editor, "AcceptConvertedSave", dialog);
            if (screenshots != null) Console.WriteLine($"S{number} exported and selected the new binding.");
            Check(Field<string>(editor, "_lastBackup").StartsWith(backups + Path.DirectorySeparatorChar),
                "The embedded editor lost the receipt.");
            editor.Close();
            Check(workspace.GetBoolean(id + "story.ShuffleHeroStats") == (number == 2) &&
                workspace.GetBoolean(id + "story.UseHeroBaseStats") == (number == 2), "Hero override was staged incorrectly.");
            Check(workspace.GetBoolean(id + "unites") == (number == 2) && workspace.Get(id + "seed") == "editor-review",
                "Profile preferences changed without consent or the original profile seed was changed.");
            original.EnsureUnchanged();
        }
    }
}
