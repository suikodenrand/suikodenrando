using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using StarsOfDestiny.Dialogue;
using StarsOfDestiny.DialogueEditor;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Treasure;

internal static class EditorChecks
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        var dir = Directory.CreateTempSubdirectory("stars-dialogue-");
        try
        {
            string path = OpenWorldDialogue.PathFor(dir.FullName);
            Check(Program.ResolveFile(["--game-path", dir.FullName]) == path, "Wrong profile.");
            Check(Program.ResolveFile(["--dialogue-file", path]) == path, "Explicit file ignored.");
            Check(Program.CustomProfileFile(dir.FullName) == null, "Invented a project profile.");
            string folder = Directory.CreateDirectory(Path.Combine(dir.FullName, "Test profile", "BepInEx")).FullName;
            File.WriteAllText(Path.Combine(dir.FullName, "OpenWorld.profile"), Path.GetRelativePath(dir.FullName, folder));
            try { Program.CustomProfileFile(dir.FullName); throw new InvalidOperationException("Unverified profile accepted."); }
            catch (InvalidDataException) { }
            File.WriteAllText(Path.Combine(folder, OpenWorldProfile.Marker), "");
            Check(Program.CustomProfileFile(dir.FullName) == Path.Combine(dir.FullName, "Test profile", OpenWorldDialogue.FileName),
                "The editor and launcher disagree on the custom profile.");
            string preferences = Path.Combine(dir.FullName, "preferences");
            string customFile = Path.Combine(dir.FullName, "Test profile", OpenWorldDialogue.FileName);
            Check(Program.ProfileFile(dir.FullName, dir.FullName, preferences) == customFile, "Portable selection ignored.");
            OpenWorldSelection.Save(dir.FullName, folder, preferences);
            string selected = Program.ProfileFile(dir.FullName + Path.DirectorySeparatorChar, preferences, preferences);
            Check(selected == customFile, "Standalone editor ignored a saved profile selection.");
            OpenWorldDialogue.Save(selected, new Dictionary<string, string> { ["future.message"] = "Custom only" });
            OpenWorldSelection.Save(dir.FullName, null, preferences);
            Check(Program.ProfileFile(dir.FullName, dir.FullName, preferences) == path, "The portable hint overrode an explicit default.");
            OpenWorldDialogue.Save(path, new Dictionary<string, string> { ["future.message"] = "Save this too." });
            Check(OpenWorldDialogue.Load(customFile)["future.message"] == "Custom only", "Default dialogue overwrote the other profile.");
            var session = new DialogueSession(path);
            var entry = OpenWorldDialogue.Entries.First(x => x.Key.StartsWith("recruit.", StringComparison.Ordinal));
            Check(!session.IsCustom(entry) && session.ChangedCount == 0, "Built-in text was treated as customized.");
            string original = File.ReadAllText(path);
            using var form = new EditorForm(session) { ShowInTaskbar = false, Opacity = 0 };
            form.Show();
            Application.DoEvents();
            T Find<T>(string name) where T : Control => (T)form.Controls.Find(name, true).Single();
            var input = Find<RichTextBox>("Dialogue");
            var search = Find<TextBox>("Search");
            var list = Find<ListBox>("Entries");
            var preview = Find<RichTextBox>("Preview");
            var previous = Find<Button>("PreviousPage");
            var next = Find<Button>("NextPage");
            var pageNumber = Find<Label>("PageNumber");
            var insertBreak = Find<Button>("PageBreak");
            var custom = Find<CheckBox>("CustomOnly");
            var save = Find<Button>("Save");
            var reset = Find<Button>("Reset");
            Check(list.Items.Count == OpenWorldDialogue.Entries.Count && !save.Enabled, "Incorrect startup state.");
            Check(input.Text.ReplaceLineEndings("\n") == entry.DefaultText, "Incorrect speaker.");
            Capture("start");
            Check(input.WordWrap && insertBreak.Visible && pageNumber.Text == "Page 1 of 1" &&
                !previous.Enabled && !next.Enabled, "Short messages need a single readable preview.");
            const string setup = "I have a secret.";
            const string punchline = "I forgot it.";
            input.Text = setup + punchline;
            input.Select(setup.Length, punchline.Length);
            insertBreak.PerformClick();
            Check(input.Text == setup + "\n\n" + punchline && input.SelectedText == punchline && input.Focused &&
                pageNumber.Text == "Page 2 of 2" && preview.Text == punchline && previous.Enabled && !next.Enabled,
                "Page break overwrote selected text or failed to follow the cursor.");
            previous.PerformClick();
            Check(preview.Text == setup && pageNumber.Text == "Page 1 of 2" && !previous.Enabled && next.Enabled &&
                input.SelectedText == punchline, "Navigating the preview moved the selection.");
            next.PerformClick();
            Check(preview.Text == punchline && !next.Enabled && previous.Enabled, "Next page skipped the punchline.");
            input.Focus();
            Shortcut(Keys.Alt | Keys.Left);
            Check(preview.Text == setup, "Alt+Left did not navigate back.");
            Shortcut(Keys.Alt | Keys.Right);
            Check(preview.Text == punchline && input.SelectedText == punchline, "Preview shortcut changed the selection.");
            input.Text = setup + "\n" + punchline;
            input.Select(setup.Length, 0);
            Shortcut(Keys.Control | Keys.Enter);
            Check(input.Text == setup + "\n\n" + punchline && input.SelectionStart == setup.Length + 2,
                "Ctrl+Enter did not reuse an existing line break.");
            Shortcut(Keys.Control | Keys.Enter);
            Check(input.Text == setup + "\n\n" + punchline, "A repeated page break added an empty page.");
            string lengthy = "They promised a bonus if we finished this quest before the next full moon." +
                "\n\nSo I sold the calendar." + "\n\n" + string.Join("\n", Enumerable.Range(1, 15).Select(n => $"Another line {n}."));
            input.Text = lengthy;
            input.Select(0, 0);
            var pages = OpenWorldDialogue.PreviewPages(entry.Key, lengthy);
            Check(session.FirstInvalid == null && pages.Count >= 10 && preview.Text == pages[0],
                "A long invitation was blocked or displayed incorrectly.");
            Capture("pages");
            for (int i = 1; i < pages.Count; ++i)
            {
                next.PerformClick();
                Check(preview.Text == pages[i] && pageNumber.Text == $"Page {i + 1} of {pages.Count}",
                    "Preview disagreed with the dialogue page layout.");
            }
            Check(input.Text == lengthy && !next.Enabled, "Page navigation edited the draft.");
            input.Select(input.TextLength, 0);
            input.SelectedText = " Really!";
            Check(preview.Text.EndsWith("Really!", StringComparison.Ordinal), "Preview did not follow typing.");
            var staged = Path.Combine(dir.FullName, "pages.json");
            session.Export(staged);
            var merged = new DialogueSession(path);
            merged.Import(staged);
            Check(merged.TextFor(entry) == lengthy + " Really!" && merged.FirstInvalid == null &&
                File.ReadAllText(path) == original, "Export or import lost line breaks or changed the game profile.");
            string pasted = string.Concat(Enumerable.Repeat("Still talking. ", 2400));
            input.SelectAll();
            input.SelectedText = pasted;
            Check(pasted.Length > 32767 && input.Text == pasted && session.FirstInvalid == null &&
                previous.Enabled && !next.Enabled, "A long paste was truncated or did not display its last page.");
            Find<Button>("Choices").PerformClick();
            Check(!insertBreak.Visible && !next.Visible && !pageNumber.Visible && !previous.Visible,
                "A single-line choice offers page controls.");
            input.Text = "One\n\nTwo";
            Check(session.FirstInvalid != null, "Multiple pages allowed in the recruit choices.");
            reset.PerformClick();
            Find<Button>("All dialogue").PerformClick();
            search.Text = "  had MY word  ";
            Check(list.Items.Count == 7 && list.Items.Cast<DialogueEntry>().All(e => e.Key.EndsWith(".keeper", StringComparison.Ordinal)),
                "Searching for a phrase in the default seal dialogue missed the keepers.");
            custom.Checked = true;
            Check(list.Items.Count == 0, "Message search ignored Customized only.");
            search.Text = entry.Key;
            list.SelectedItem = entry;
            input.Text = "A bow, a duck,\r\nand one small favor.";
            Check(session.ChangedCount == 1 && preview.Text == input.Text && save.Enabled && reset.Enabled, "Preview out of sync.");
            search.Text = "ONE SMALL FAVOR";
            Check(list.Items.Count == 1 && list.SelectedItem == entry, "Search missed the unsaved second line.");
            input.Focus();
            input.Select(input.Text.IndexOf("small", StringComparison.Ordinal), 5);
            input.SelectedText = "last";
            Check(input.Focused && list.SelectedItem == entry && input.Text.EndsWith("one last favor.", StringComparison.Ordinal),
                "Editing the matching phrase interrupted the draft.");
            search.Focus();
            Check(list.Items.Count == 0, "Returning to search kept a replaced phrase.");
            search.Text = "last favor";
            Check(list.SelectedItem == entry && input.Text == "A bow, a duck,\nand one last favor.", "Search lost the edit.");
            custom.Checked = false;
            Check(File.ReadAllText(path) == original, "An unsaved edit leaked into the game profile.");
            search.Text = "unknown_text_32";
            Check(list.Items.Count == 0 && !input.Enabled, "Empty search still edits a hidden message.");
            search.Clear();
            Find<Button>("Seals").PerformClick();
            Check(list.Items.Count >= 14 && list.Items.Cast<DialogueEntry>().All(e => e.Category == "Seals"), "Incorrect category filter.");
            var seal = OpenWorldDialogue.Entries.First(e => e.Key == "seal.1.keeper");
            var courier = OpenWorldDialogue.Entries.Single(e => e.Key == "seal.courier");
            list.SelectedItem = courier;
            Check(input.Text.Contains("{location}") && !preview.Text.Contains("{location}") &&
                Flatten(courier, input.Text).Contains(OpenWorldDialogue.CourierLocationSample) &&
                OpenWorldDialogue.CourierLocationSample.Length >= S1TreasureCatalog.Chests.Max(c => c.AreaName.Length),
                "The courier preview must show an area name long enough for all seal chests.");
            Capture("courier");
            input.Text = "Go to Mt. Tigerwolf.";
            Check(session.FirstInvalid == courier, "A new fixed courier hint was accepted.");
            input.Text = string.Concat(Enumerable.Repeat("go ", 25)) + "{location}";
            Check(session.FirstInvalid == null && next.Enabled && Flatten(courier, input.Text).Contains(OpenWorldDialogue.CourierLocationSample),
                "A long clue should wrap after substituting the area.");
            input.Text = "I left it at {location}.";
            Check(session.FirstInvalid == null && Flatten(courier, input.Text) == $"I left it at {OpenWorldDialogue.CourierLocationSample}.",
                "Custom courier preview lost the seed placeholder.");
            reset.PerformClick();
            Check(!session.IsCustom(courier) && session.FirstInvalid == null, "Courier reset lost the seeded hint.");
            list.SelectedItem = seal;
            input.Text = "Where did I put it?";
            Check(session.FirstInvalid == seal, "Missing token accepted.");
            try { session.Save(); throw new InvalidOperationException("Invalid save succeeded."); }
            catch (InvalidDataException) { }
            Check(File.ReadAllText(path) == original, "Invalid draft overwrote a valid file.");
            input.Text = "There it is! {seal}";
            Check(preview.Text.Contains("1-Star Seal", StringComparison.Ordinal) && session.FirstInvalid == null, "Incorrect seal preview.");
            Capture("seal");
            save.PerformClick();
            Check(!save.Enabled && session.ChangedCount == 0, "Save left dirty state.");
            var reloaded = OpenWorldDialogue.Load(path);
            Check(reloaded.Count == 3 && reloaded.ContainsKey("future.message") &&
                reloaded[entry.Key].Contains('\n') && reloaded[seal.Key] == input.Text, "Save lost a line.");
            Find<Button>("All dialogue").PerformClick();
            custom.Checked = true;
            Check(list.Items.Count == 2, "Wrong custom count.");
            list.SelectedItem = entry;
            reset.PerformClick();
            Check(!session.IsCustom(entry) && list.Items.Count == 1, "Reset removed the wrong line.");
            string export = Path.Combine(dir.FullName, "export.json");
            session.Export(export);
            Check(!OpenWorldDialogue.Load(export).ContainsKey(entry.Key) && session.ChangedCount == 1, "Export changed profile.");
            session.Save();
            var imported = new DialogueSession(path);
            imported.Update(entry, "Take me with you!");
            imported.Reset(seal);
            imported.Import(export);
            Check(imported.IsCustom(entry) && imported.IsCustom(seal), "Merge overwrote an unrelated draft.");
            var other = new DialogueSession(path);
            other.Update(entry, "Another edit");
            other.Save();
            try { imported.Save(); throw new InvalidOperationException("Clobbered an external change."); }
            catch (IOException) { }
            Check(OpenWorldDialogue.Load(path)[entry.Key] == "Another edit", "Concurrent change lost.");
            string legacy = Path.Combine(dir.FullName, "legacy.json");
            const string old = """{"seal.courier":"Mt. Tigerwolf, again!","arrows.chest":"More arrows?","legacy.seal.courier":"Keep this."}""";
            File.WriteAllText(legacy, old);
            var older = new DialogueSession(legacy);
            Check(older.TextFor(courier) == courier.DefaultText && older.CustomCount == 1 &&
                File.ReadAllText(legacy) == old, "Loading legacy hints should restore the dynamic clue without writing to disk.");
            older.Update(courier, "Try {location}.");
            older.Save();
            var migrated = OpenWorldDialogue.Load(legacy);
            Check(migrated["seal.courier"] == "Try {location}." && migrated["arrows.chest"] == "More arrows?" &&
                migrated["legacy.seal.courier"] == "Keep this." && migrated["legacy.seal.courier.2"] == "Mt. Tigerwolf, again!",
                "Migrating a fixed courier hint destroyed another entry or failed to preserve the old line.");
            custom.Checked = false;
            form.Size = form.MinimumSize;
            foreach (var e in OpenWorldDialogue.Entries)
            {
                list.SelectedItem = e;
                bool paged = OpenWorldDialogue.IsPaged(e.Key);
                Check(paged == insertBreak.Visible && paged == pageNumber.Visible && paged == previous.Visible && paged == next.Visible,
                    "Incorrect controls for " + e.Key);
                Check(input.Enabled && input.Text.ReplaceLineEndings("\n") == session.TextFor(e) &&
                    input.Height >= input.Font.Height * 2 + SystemInformation.HorizontalScrollBarHeight &&
                    preview.Height >= preview.Font.Height * 2, "Cannot read two lines at minimum size for " + e.Key);
                if (e.Key == "fountain.open") Capture("small");
            }
            Console.WriteLine($"Dialogue editor passed {list.Items.Count} entries, page navigation, breaks, long pastes, filtering, validation, save, reset, import, export and concurrent writes.");
            form.Close();

            static string Flatten(DialogueEntry current, string draft) =>
                string.Join(" ", OpenWorldDialogue.PreviewPages(current.Key, draft)).Replace('\n', ' ');

            void Shortcut(Keys shortcut)
            {
                var command = typeof(EditorForm).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance);
                Check(command!.Invoke(form, [new Message(), shortcut]) is true, "Ignored keyboard shortcut " + shortcut);
            }

            void Capture(string name)
            {
                if (args is not ["--capture", var destination]) return;
                Directory.CreateDirectory(destination);
                form.PerformLayout();
                form.Refresh();
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(Path.Combine(destination, name + ".png"), ImageFormat.Png);
            }
        }
        finally { dir.Delete(recursive: true); }
    }

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }
}
