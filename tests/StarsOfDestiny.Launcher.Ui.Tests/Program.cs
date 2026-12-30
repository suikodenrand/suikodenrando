using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Manager;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        CheckDiagnosticSanitizer();
        Console.WriteLine("PASS Diagnostic sanitizer and seed controls");
        CheckDiagnosticArchives();
        Console.WriteLine("PASS Synthetic saved and fallback ZIPs, privacy, exclusions and source integrity");
        if (args.Contains("--diagnostic-privacy")) return 0;

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        string game = Path.Combine(Path.GetTempPath(), "stars-launcher-ui-tests-" + Guid.NewGuid().ToString("N"));
        string config = Path.Combine(game, "BepInEx", "config");
        string preference = Path.Combine(AppContext.BaseDirectory, "launcher-preferences.json");
        byte[]? originalPreference = File.Exists(preference) ? File.ReadAllBytes(preference) : null;
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(game, GameInstallation.GameExeName), "Fake executable used only for settings UI tests.");
        string originalS1 = "# S1 comment must survive\r\n[Shuffle]\r\nSeed = first-seed\r\nMode = Shuffle\r\nCompanions = \r\nIncludeTir = false\r\n\r\n[Treasure]\r\nEnabled = false\r\nShuffleChests = false\r\n\r\n[Custom]\r\n## Keep this fixture value unchanged.\r\n# Setting type: String\r\nUnrelated = retained\r\n";
        File.WriteAllText(Path.Combine(config, SettingsCatalog.S1File), originalS1);
        File.WriteAllText(Path.Combine(config, SettingsCatalog.S2File), "[Shuffle]\r\nSeed = second-seed\r\nMode = Shuffle\r\nCompanions = \r\nIncludeProtagonist = false\r\n");
        File.WriteAllText(Path.Combine(config, SettingsCatalog.SharedFile), "[General]\r\nEnabled = true\r\n[Interface]\r\nViewMode = Full\r\n");
        File.WriteAllText(Path.Combine(config, SettingsCatalog.FixFile), "[Audio]\r\nDisableStartledSound = true\r\n");

        Form? form = null;
        int passed = 0;
        try
        {
            var type = Assembly.Load("StarsOfDestiny.Launcher").GetType("StarsOfDestiny.Launcher.MainForm", true)!;
            if (args.Contains("--equipment-unlocks"))
            {
                CheckUnlockProfiles(type, game);
                Passed("Existing Shuffle profiles can opt into unrestricted gear independently, save presets and switch back.");
                return 0;
            }
            bool bindingOnly = args.FirstOrDefault() == "--binding-presets-only";
            if (!bindingOnly)
            {
                CheckPresetSharing(Path.Combine(game, "Preset sharing"));
                Passed("Preset file choices protect seeds in both Shuffle games and Seven Seals");
                if (args.Contains("--preset-sharing")) return 0;
            }
            CheckRebuildEditor(type, game, bindingOnly ? args.Skip(1).FirstOrDefault() : null);
            Passed("Save bindings imports a native checkpoint with a built-in or personal Shuffle preset in both games");
            if (bindingOnly) return 0;
            string previousWorld = Path.Combine(game, "ToranDiscovery", "BepInEx");
            Directory.CreateDirectory(previousWorld);
            File.WriteAllText(Path.Combine(previousWorld, OpenWorldProfile.Marker), "Existing playtest.");
            foreach (bool worldShortcut in new[] { false, true })
            {
                using var shared = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                    binder: null, args: new object?[] { game, previousWorld, worldShortcut }, culture: null)!;
                Call(shared, "LoadInstallation", game);
                var selection = Field<ComboBox>(shared, "_game");
                var modes = Field<ComboBox>(shared, "_mode");
                Check(selection.Items.Count == 2 && selection.SelectedIndex == 0 && modes.Text == (worldShortcut ? "Open World · Seven Seals" : "Shuffle"),
                    "The shared launcher did not open on the requested campaign.");
                modes.SelectedIndex = modes.FindStringExact("Open World · Seven Seals");
                Check(Field<SettingsWorkspace>(shared, "_workspace").OpenWorld?.Root == previousWorld,
                    "The shared launcher lost the existing Open World save profile.");
            }
            Passed("Both project shortcuts open the requested mode and preserve the existing Open World profile");
            CheckOpenWorldProfiles(type, game, previousWorld);
            Passed("The installed launcher can remember an existing Open World profile per game and retain pending edits across profiles");
            string appearance = Path.Combine(game, "ui-theme");
            string versionedTitle = "Stars of Destiny Launcher " + type.Assembly.GetName().Version!.ToString(3);
#if SOD_PLAYTEST
            versionedTitle += " · Private playtest P1";
#endif
            var shellRequests = new List<ProcessStartInfo>();
            form = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: new object?[] { game, (Action<ProcessStartInfo>)shellRequests.Add, null, false, appearance }, culture: null)!;
            var discord = Descendants<LinkLabel>(form).Single(link => link.Text == "Join our Discord");
            var support = Descendants<LinkLabel>(form).Single(link => link.Text == "Support on Ko-fi");
            Check(discord.Parent is Panel && discord.Parent == support.Parent,
                "The Discord and Ko-fi links must appear together in the launcher header.");
            foreach (var (link, url) in new[] { (discord, "https://discord.gg/NbjPpcG3Cb"), (support, "https://ko-fi.com/agilen") })
            {
                Check(link.TabStop && link.Enabled && link.Links.Count == 1, link.Text + " must be keyboard accessible.");
                shellRequests.Clear();
                typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(link, new object[] { new LinkLabelLinkClickedEventArgs(link.Links[0]) });
                Check(shellRequests.Count == 1 && shellRequests[0].UseShellExecute && shellRequests[0].FileName == url
                    && shellRequests[0].Arguments == "", link.Text + " did not open its address in the default browser.");
            }
            Passed("Both header links request their intended browser addresses before game setup");
            CheckUpdateDialog(type, game, appearance);
            Passed("Update alerts, dialog controls, release link and skip preference work offline");
            CheckUpdateRestart(type, game);
            Passed("Restart verifies the selected installation and reports completed, cancelled and altered updates");
            Call(form, "LoadInstallation", game);
            var workspace = Field<SettingsWorkspace>(form, "_workspace");
            var seed = Field<TextBox>(form, "_seed");
            var gameChoice = Field<ComboBox>(form, "_game");
            var tabs = Field<TabControl>(form, "_tabs");
            _ = form.Handle;
            _ = tabs.Handle;
            Check(seed.Text == "first-seed" && tabs.TabPages.Count == 10 && tabs.TabPages.Cast<TabPage>().Any(p => p.Text == "Variety"),
                "Actual form did not load its settings and pages.");
            Check(form.Text == versionedTitle, "The title does not display the assembly version.");
            Check(!workspace.IsDirty, "Building controls changed the original configuration.");
            Passed("Actual form loads the temporary installation without staging settings");
            foreach (int selection in new[] { 1, 0 })
            {
                gameChoice.SelectedIndex = selection;
                var active = Field<SettingsWorkspace>(form, "_workspace");
                var choice = Descendants<ComboBox>(tabs).Single(b => b.AccessibleName == "Spoiler source");
                typeof(ComboBox).GetMethod("OnDropDown", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(choice, new object[] { EventArgs.Empty });
                Check(choice.SelectedIndex == 0 && choice.Text.Contains("preview"), "Missing Shuffle preview source.");
                shellRequests.Clear();
                foreach (string label in new[] { "Generate spoiler", "Spoiler folder" })
                {
                    var button = Descendants<Button>(tabs).Single(b => b.Text == label);
                    typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .Invoke(button, new object[] { EventArgs.Empty });
                }
                Check(shellRequests.Count == 2 && Path.GetDirectoryName(shellRequests[0].FileName) == shellRequests[1].FileName &&
                    File.ReadAllText(shellRequests[0].FileName).Contains(selection == 0 ? "first-seed" : "second-seed") &&
                    !active.IsDirty, "Shuffle spoiler controls did not open the selected preview and folder.");
                string binding = ShuffleBindingFixture.WriteBinding(active.Campaign!, new string('a', 64), true);
                byte[] before = File.ReadAllBytes(binding);
                typeof(ComboBox).GetMethod("OnDropDown", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(choice, new object[] { EventArgs.Empty });
                Check(choice.Items.Count == 2 && choice.SelectedIndex == 0, "Refreshing the list lost the preview or the save.");
                choice.SelectedIndex = 1;
                shellRequests.Clear();
                typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(Descendants<Button>(tabs).Single(b => b.Text == "Generate spoiler"), new object[] { EventArgs.Empty });
                string export = shellRequests.Single().FileName;
                Check(Path.GetFileName(export).Contains("-saved-") && File.ReadAllText(export).Contains(ShuffleBindingFixture.Seed)
                    && before.SequenceEqual(File.ReadAllBytes(binding)) && !active.IsDirty,
                    "Saved Shuffle export ignored the selected binding or changed the campaign.");
            }
            shellRequests.Clear();
            workspace = Field<SettingsWorkspace>(form, "_workspace");
            Passed("Both Shuffle games open their preview, saved report and folder without changing settings");
            var directLaunch = Field<Button>(form, "_directLaunch");
            Check(directLaunch.Enabled && directLaunch.TabStop && directLaunch.AccessibleDescription?.Contains("executable", StringComparison.Ordinal) == true,
                "Direct launch must be available from the launcher and keyboard accessible.");
            Passed("The launcher exposes an accessible direct EXE action");
            Form TestForm() => (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: new object?[] { game, (Action<ProcessStartInfo>)(_ => { }), null, false, appearance }, culture: null)!;
            using (var reporter = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: new object?[] { game, (Action<ProcessStartInfo>)shellRequests.Add, null, false, appearance }, culture: null)!)
                CheckReporter(reporter, game, shellRequests);
            Passed("Bug reports filter session logs and open the form and folder. Feature requests opens Discussions");
            using (var tooltipForm = TestForm())
            {
                Call(tooltipForm, "LoadInstallation", game);
                CheckLauncherSettingTips(tooltipForm);
            }
            Passed("Hover help covers settings across all seven game and mode combinations and survives page rebuilds");
            using (var tools = TestForm())
            {
                File.WriteAllText(Path.Combine(game, "GameAssembly.dll"), "Fixture");
                string library = Directory.CreateDirectory(Path.Combine(game, "StarsOfDestiny Music")).FullName;
                string manifest = Path.Combine(library, "library.json");
                const string playlist = """
                    {
                      "SchemaVersion": 2,
                      "Playlists": [{
                        "Game": "S1", "Bank": "SD_OPENING", "LoopMode": "Original",
                        "Tracks": [
                          { "SourceName": "opening.spc", "Sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" },
                          { "SourceName": "title.nsf", "Sha256": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb" }
                        ]
                      }]
                    }
                    """;
                File.WriteAllText(manifest, playlist);
                tools.Opacity = 0;
                tools.ShowInTaskbar = false;
                tools.Show();
                Application.DoEvents();
                var themes = Field<ComboBox>(tools, "_theme");
                Check(themes.SelectedIndex == 0 && themes.Items.Count == 3 && themes.Text == "Stars of Destiny", "Logo theme should be the default.");
                var colors = new HashSet<int>();
                for (int index = 0; index < 3; index++) { themes.SelectedIndex = index; colors.Add(tools.BackColor.ToArgb()); }
                Check(colors.Count == 3, "Changing themes did not repaint the form.");
                type.GetField("Previewing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tools, true);
                Check(!Descendants<Button>(tools).Any(b => b.Text.Contains("CTB", StringComparison.OrdinalIgnoreCase))
                    && type.Assembly.GetType("StarsOfDestiny.CtbEditor.EditorForm") == null, "CTB tuning is still embedded.");
                foreach (string name in new[] { "_musicButton", "_bindingButton", "_musicButton" })
                {
                    Field<Button>(tools, name).PerformClick();
                    Application.DoEvents();
                    var editor = Field<Form>(tools, "_editor");
                    Check(!editor.TopLevel && editor.Parent != null && editor.Visible && editor.TopLevelControl == tools, "Expected embedded editor " + name);
                    if (name == "_musicButton")
                    {
                        string status = Field<Label>(editor, "_status").Text;
                        Check(status == "Active soundtrack loaded.", "Could not open the schema 2 library. " + status);
                        Check(Field<ListBox>(editor, "_playlist").Items.Count == 2, "The opening playlist lost one of its songs.");
                        Check(Field<TabControl>(editor, "_tabs").TabPages.Cast<TabPage>().Any(page => page.Text == "Console formats"),
                            "Console format options missing.");
                        foreach (string button in new[] { "_previewOriginal", "_previewCustom", "_stopPreview" })
                            Check(Field<Button>(editor, button).Visible, "Missing preview control " + button);
                        var grid = Field<DataGridView>(editor, "_grid");
                        DataGridViewRow Track(string bank) => grid.Rows.Cast<DataGridViewRow>().Single(row => (string?)row.Cells["Bank"].Value == bank);
                        Check(Track("SD_STR_CDSE20").Cells["Where / context"].Value as string == "Location unknown",
                            "An unknown location should be clear in the music library.");
                        var water = Track("SD_STR_CDSE2");
                        Check(water.Cells["Where / context"].Value as string == "Possibly at headquarters" &&
                            SoundtrackCatalog.Matches((MusicCatalogEntry)water.Tag!, "headquarters"),
                            "The tentative music location should be searchable without presenting it as confirmed.");
                        string details = water.Cells["Track"].ToolTipText;
                        Check(!details.Contains("Track identification reviewed", StringComparison.Ordinal) &&
                            !details.Contains("Where it plays:", StringComparison.Ordinal), "The tooltip repeats the music library row.");
                        var supports = type.Assembly.GetType("StarsOfDestiny.Music.Manager.RetroAudioService", true)!
                            .GetMethod("Supports", BindingFlags.NonPublic | BindingFlags.Static)!;
                        var errorText = supports.DeclaringType!.GetMethod("ErrorText", BindingFlags.NonPublic | BindingFlags.Static)!;
                        string DecodeError(string value) => (string)errorText.Invoke(null, new object[] { value })!;
                        Check(DecodeError("[]") == "[]" && DecodeError("{\"error\":3}") == "{\"error\":3}" &&
                            DecodeError("{\"error\":\"missing file\"}") == "missing file" &&
                            DecodeError("  plain text  ") == "plain text" && DecodeError(new string('a', 3100)).Length == 3000,
                            "The decoder lost the original error or returned too much text.");
                        foreach (string extension in new[] { "SPC", "nsf", "nsfe", "psf", "minipsf", "psf2", "minipsf2" })
                            Check((bool)supports.Invoke(null, new object[] { "track." + extension })!, "Missing console format " + extension);
                    }
                    editor.Close();
                    Application.DoEvents();
                    Check(tools.Controls.Count == 1 && tools.Controls[0].Visible, "Editor did not return to the launcher.");
                }
                Check(File.ReadAllText(manifest) == playlist, "Opening the editor rewrote the playlist.");
                Passed("The embedded Music Manager reopens schema 2 playlists, offers preview and console formats, and preserves the file");
                var modes = Field<ComboBox>(tools, "_mode");
                modes.SelectedIndex = modes.FindStringExact("Vanilla");
                Check(Field<TabControl>(tools, "_tabs").TabPages.Count == 1 && Field<Button>(tools, "_launch").Text == "Launch vanilla", "Vanilla should show a clean launch.");
                modes.SelectedIndex = modes.FindStringExact("Plugins Only");
                var pluginsTabs = Field<TabControl>(tools, "_tabs");
                Check(pluginsTabs.TabPages[0].Text == "Plugins" && !Field<Button>(tools, "_bindingButton").Enabled &&
                    !pluginsTabs.TabPages.Cast<TabPage>().Any(page => page.Text == "Difficulty"), "Extras-only pages exposed Shuffle rules.");
                Field<ComboBox>(tools, "_game").SelectedIndex = 1;
                Check(modes.FindStringExact("Open World · Seven Seals") < 0 && modes.FindStringExact("Liberation Campaign") < 0, "S2 must not offer Open World.");
            }
            using (var reopened = TestForm())
                Check(Field<ComboBox>(reopened, "_theme").SelectedIndex == 2, "Theme choice did not persist.");
            Passed("Both editors open in place, close cleanly and respect the selected theme");
            Passed("Vanilla, Plugins Only and per-game mode selectors show only supported options");

            string equipmentGame = Directory.CreateDirectory(Path.Combine(game, "equipment-lock-settings-game")).FullName;
            File.Copy(Path.Combine(game, GameInstallation.GameExeName), Path.Combine(equipmentGame, GameInstallation.GameExeName));
            using (var settings = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: new object?[] { equipmentGame, (Action<ProcessStartInfo>)(_ => { }), null, false, appearance }, culture: null)!)
            {
                Call(settings, "LoadInstallation", equipmentGame);
                type.GetField("Previewing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, true);
                settings.Show();
                Application.DoEvents();
                var modes = Field<ComboBox>(settings, "_mode");
                var games = Field<ComboBox>(settings, "_game");
                var qualityTabs = Field<TabControl>(settings, "_tabs");
                const string label = "Unlock character equipment and runes";
                const string fullLabel = "Unlock all gear and rune slots";
                const string shopLabel = "Buy and equip gear directly in shops";
                CheckBox Unlock() => Descendants<CheckBox>(settings).Single(box => box.Text == label);
                foreach (var (gameIndex, mode) in new[]
                    { (0, "Shuffle"), (1, "Shuffle"), (0, "Open World · Seven Seals"), (0, "Plugins Only"), (1, "Plugins Only") })
                {
                    games.SelectedIndex = gameIndex;
                    modes.SelectedIndex = modes.FindStringExact(mode);
                    var current = Field<SettingsWorkspace>(settings, "_workspace");
                    Check(Unlock().Enabled && Unlock().Checked, mode + " should enable equipment and rune unlocking by default.");
                    var full = Descendants<CheckBox>(settings).SingleOrDefault(box => box.Text == fullLabel);
                    Check(mode == "Shuffle" ? full is { Enabled: true, Checked: false } : full == null,
                        "The optional unlock should be off by default and confined to Shuffle.");
                    CheckSettingsLayout(settings, qualityTabs, $"S{gameIndex + 1} {mode}");
                    if (mode is "Shuffle" or "Open World · Seven Seals")
                    {
                        CheckZeroDamageWarning(settings, qualityTabs, current);
                        string profileKey = current.OpenWorld is not null ? "world.Difficulty" : $"s{gameIndex + 1}.story.Difficulty";
                        void ChooseProfile(string title)
                        {
                            qualityTabs.SelectedTab = qualityTabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Difficulty");
                            Descendants<Button>(qualityTabs.SelectedTab!).Single(button => button.Text == title).PerformClick();
                        }
                        ChooseProfile("Custom");
                        Check(current.Get(profileKey) == "Custom", "The visible Difficulty tab did not switch to Custom.");
                        CheckSettingsLayout(settings, qualityTabs, $"S{gameIndex + 1} {mode} Custom", custom: true);
                        CheckBox Scaling() => Descendants<CheckBox>(settings).Single(box => box.Name == "EndgameBossScaling");
                        Check(!Descendants<CheckBox>(settings).Any(box => box.Name == "EndgameBossScaling"), "Custom offered two competing scaling rules.");
                        ChooseProfile("Original (Default)");
                        if (mode == "Shuffle")
                        {
                            var start = Descendants<ComboBox>(settings).Single(combo => combo.AccessibleName == "New game starts");
                            int originalStart = start.SelectedIndex;
                            Check(start.Items[0]?.ToString() == "Beginning of the game" &&
                                start.Items[1]?.ToString() == (gameIndex == 0 ? "Before meeting Viktor" : "Viktor’s camp"),
                                "The start choices showed internal names.");
                            start.SelectedIndex = 1;
                            Check(current.Get($"s{gameIndex + 1}.start") == (gameIndex == 0 ? "BeforeViktor" : "ViktorCamp"),
                                "The start choice changed its saved value.");
                            start.SelectedIndex = originalStart;
                            Descendants<CheckBox>(settings).Single(box => box.Text == fullLabel).Checked = true;
                            Check(current.GetBoolean(EquipmentLockOptions.UnrestrictedId), "Full unlock did not update the selected profile.");
                            Check(Scaling().Enabled && !Scaling().Checked, "Original did not start with boss scaling off.");
                            Scaling().Checked = true;
                            string key = $"s{gameIndex + 1}.story.EndgameBossScaling";
                            Check(current.GetBoolean(key), "Boss scaling checkbox did not update this game.");
                            using var picker = (Form)settings.GetType().GetMethod("CreateShufflePresets",
                                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(settings, null)!;
                            picker.Opacity = 0;
                            picker.ShowInTaskbar = false;
                            picker.Show();
                            var list = Descendants<DataGridView>(picker).Single(grid => grid.Name == "ShufflePresetList");
                            Button ActionButton(string text) => Descendants<Button>(picker).Single(b => b.Text == text);
                            Check(list.Rows.Count == 5 && !ActionButton("Delete").Enabled, "Protected presets missing.");
                            for (int n = 0; n < 14; n++)
                            {
                                Descendants<TextBox>(picker).Single(field => field.Name == "PresetName").Text = $"Party {n:D2}";
                                ActionButton("Save as new").PerformClick();
                            }
                            Check(list.Rows.Count == 19 && list.FirstDisplayedScrollingRowIndex > 0 &&
                                ActionButton("Update selected").Enabled, "Could not save and scroll to personal presets.");
                            list.CurrentCell = list.Rows[0].Cells[0];
                            Check(Descendants<TextBox>(picker).Single(field => field.Name == "PresetChanges").Text.Contains("Endgame boss scaling    On → Off"),
                                "Preset preview missed changed boss scaling.");
                            if (Environment.GetEnvironmentVariable("STARS_SETTINGS_PREVIEWS") is string previews)
                            {
                                Directory.CreateDirectory(previews);
                                using var image = new System.Drawing.Bitmap(picker.Width, picker.Height);
                                picker.DrawToBitmap(image, new System.Drawing.Rectangle(System.Drawing.Point.Empty, picker.Size));
                                image.Save(Path.Combine(previews, $"S{gameIndex + 1} presets.png"), System.Drawing.Imaging.ImageFormat.Png);
                            }
                            ActionButton("Use preset").PerformClick();
                            Check(!current.GetBoolean(key) && picker.DialogResult == DialogResult.OK, "Using Characters only did not clear scaling.");
                            picker.Close();
                            Call(settings, "RebuildPages");
                        }
                        Check(current.Get(profileKey) == "Original", "The visible Difficulty tab did not restore Original.");
                    }
                    var shop = Descendants<CheckBox>(settings).SingleOrDefault(box => box.Text == shopLabel);
                    if (gameIndex == 0)
                    {
                        Check(shop is { Enabled: true, Checked: true }, mode + " should enable shop equipping by default.");
                        shop!.Checked = false;
                    }
                    else Check(shop is null, "Suikoden II offered the Suikoden I shop option.");
                    string? permanentDeaths = null;
                    if (mode == "Shuffle")
                    {
                        permanentDeaths = (gameIndex == 0 ? "s1" : "s2") + ".story.PermanentRosterLosses";
                        if (gameIndex == 1) current.Set("s2.joiningWeaponLevel", "MatchRole");
                        current.SetBoolean(permanentDeaths, true);
                    }
                    Unlock().Checked = true;
                    Call(settings, "ApplySettings", false);
                    var reloaded = SettingsWorkspace.LoadProfile(current.Campaign!, () => false);
                    if (mode == "Shuffle")
                        Check(reloaded.GetBoolean(EquipmentLockOptions.UnrestrictedId), "The optional unlock did not persist.");
                    Check(reloaded.GetBoolean(EquipmentLockOptions.SettingId) && Unlock().Checked,
                        mode + " lost the option after Apply and reload.");
                    if (shop is not null)
                    {
                        Check(!reloaded.GetBoolean(S1ShopEquipmentOptions.SettingId), mode + " lost the disabled shop setting.");
                        shop.Checked = true;
                    }
                    if (permanentDeaths is not null) Check(reloaded.GetBoolean(permanentDeaths), "Apply changed the selected permanent-death rules.");
                    Unlock().Checked = false;
                    if (permanentDeaths is not null) current.SetBoolean(permanentDeaths, false);
                    Call(settings, "ApplySettings", false);
                    Check(!SettingsWorkspace.LoadProfile(current.Campaign!, () => false).GetBoolean(EquipmentLockOptions.SettingId),
                        mode + " did not preserve the explicit equipment opt-out.");
                }
                for (int gameIndex = 0; gameIndex < 2; gameIndex++)
                {
                    games.SelectedIndex = gameIndex;
                    modes.SelectedIndex = modes.FindStringExact("Vanilla");
                    Check(!Descendants<CheckBox>(settings).Any(box => box.Text is label or shopLabel), "Vanilla offered a mod option.");
                    CheckSettingsLayout(settings, qualityTabs, $"S{gameIndex + 1} Vanilla");
                }
            }
            Passed("The installed launcher applies and reloads equipment lock preferences across both games and campaign modes");
            Passed("Suikoden I shop equipment is enabled by default, profile-scoped, and absent in Suikoden II and Vanilla");
            Passed($"Settings pages fit both test sizes at {form.DeviceDpi} DPI across both games and all offered modes");

            var weaponChoice = WeaponChoice(tabs);
            Check(!weaponChoice.Enabled && weaponChoice.Parent!.Parent!.Text.Contains("requires plug-in 0.8.14", StringComparison.Ordinal),
                "A missing host did not disable joining weapon selection with the required version.");
            Check(!EquipmentChoice(tabs).Enabled && EquipmentChoice(tabs).Parent!.Parent!.Text.Contains("requires plug-in 0.14.4", StringComparison.Ordinal),
                "A missing host did not disable original-role inventory selection with the required version.");
            Check(!Descendants<GroupBox>(tabs).Single(group => group.Text.StartsWith("Suikoden I inventory and quick start", StringComparison.Ordinal)).Enabled,
                "A missing host exposed S1 equipment and quick-start controls.");
            gameChoice.SelectedIndex = 1;
            Check(form.Contains(discord) && form.Contains(support) && !tabs.Contains(discord) && !tabs.Contains(support),
                "Changing games removed a shared header link or moved it inside a settings page.");
            Check(!WeaponChoice(tabs).Enabled && WeaponChoice(tabs).Parent!.Parent!.Text.Contains("requires plug-in 0.14.3", StringComparison.Ordinal),
                "A missing host did not disable S2 joining weapon selection with the RiouVariance minimum.");
            Check(!EquipmentChoice(tabs).Enabled, "Missing S2 host incorrectly exposed original-role inventory support.");
            gameChoice.SelectedIndex = 0;
            string plugins = Path.Combine(game, "BepInEx", "plugins");
            Directory.CreateDirectory(plugins);
            string host = Path.Combine(plugins, "SuikodenRandomizer.dll");
            string preview = Path.Combine(plugins, "SuikodenRandomizer.S1BattlePreview.dll");
            File.Copy(args.Length > 0 ? Path.GetFullPath(args[0]) : type.Assembly.Location, preview);
            File.WriteAllText(Path.Combine(game, "BepInEx", Path.GetFileName(preview)), "dormant preview");
            File.WriteAllText(Path.Combine(config, SettingsCatalog.AtbFile), "[Preview]\nEnabled=true\n[CTB]\nEnabled=true\n");
            // Only assembly metadata is inspected; these fixtures are never loaded as plug-ins.
            File.Copy(typeof(Program).Assembly.Location, host, true);
            Check(Version.Parse(GameInstallation.Inspect(game).HostVersion!) < new Version(0, 11, 2), "Older-host fixture must remain below the feature version.");
            Call(form, "LoadInstallation", game);
            Check(!WeaponChoice(tabs).Enabled, "An older host did not disable joining weapon selection.");
            Check(!EquipmentChoice(tabs).Enabled, "An older host did not disable original-role inventory selection.");
            File.Copy(type.Assembly.Location, host, true);
            Call(form, "LoadInstallation", game);
            workspace = Field<SettingsWorkspace>(form, "_workspace");
            weaponChoice = WeaponChoice(tabs);
            Check(weaponChoice.Enabled && weaponChoice.Parent!.Parent!.Text == "Joining weapon level", "A supported host did not enable the weapon selection normally.");
            Check(EquipmentChoice(tabs).Enabled && EquipmentChoice(tabs).Parent!.Parent!.Text == "Joining inventory & equipment",
                "A supported host did not enable first-join inventory selection.");
            Check(!workspace.IsDirty, "Host compatibility checks staged configuration changes.");
            Passed("Joining weapon controls require the appropriate host version for each game without changing settings");

            var randomization = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Randomization");
            var chestSwitch = Descendants<CheckBox>(randomization).Single(box => box.Text == "Shuffle treasure chests");
            Check(!chestSwitch.Checked && Descendants<CheckBox>(tabs).Count(box => box.Text == chestSwitch.Text) == 1,
                "Randomization must have exactly one new-campaign chest checkbox.");
            Check(!workspace.GetBoolean("s1.treasureEnabled") && !workspace.IsDirty,
                "Loading the new treasure controls changed a legacy paused configuration.");
            chestSwitch.Checked = true;
            Check(workspace.GetBoolean("s1.chests"), "Checking the new-campaign option did not stage chest shuffle.");
            chestSwitch.Checked = false;
            Check(!workspace.GetBoolean("s1.chests"), "Unchecking the new-campaign option did not stage original rewards.");
            Check(!tabs.TabPages.Cast<TabPage>().Any(page => page.Text == "Treasure")
                && !Descendants<ListView>(tabs).Any()
                && !Descendants<Button>(tabs).Any(button => button.Text.Contains("chest settings", StringComparison.OrdinalIgnoreCase)),
                "The launcher still exposes a saved-policy control.");
            Check(!Field<DataGridView>(form, "_advanced").Rows.Cast<DataGridViewRow>().Any(candidate =>
                candidate.Tag is ValueTuple<string, string, string> field && field.Item1 == SettingsCatalog.S1File
                && field.Item2 == "Treasure" && field.Item3 == "Enabled"),
                "Advanced still exposes the removed chest master switch.");
            Passed("Randomization has one chest checkbox, with no saved-policy controls or legacy master gate");

            var qos = Descendants<GroupBox>(tabs).Single(group => group.Text == "Suikoden I inventory and quick start");
            var switches = Descendants<CheckBox>(qos).ToArray();
            var all = Descendants<Button>(qos).Single();
            string[] features = { "WarehouseMenu", "SharedBattleItems", "OptimizeEquipment", "MatchViktorStarterLevels" };
            Check(qos.Enabled && switches.Length == features.Length && switches.All(check => check.Checked) && all.Text == "Disable all four",
                "Fresh S1 quality-of-life settings did not expose four enabled features.");
            var click = typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            click.Invoke(all, new object[] { EventArgs.Empty });
            Check(features.All(key => !workspace.GetBoolean("s1." + key)) && all.Text == "Enable all four"
                && workspace.GetBoolean("shared.enabled") && !workspace.Documents.ContainsKey(SettingsCatalog.AtbFile),
                "Disabling the four S1 features modified unrelated settings or missed a feature.");
            click.Invoke(all, new object[] { EventArgs.Empty });
            var warehouse = switches.Single(check => check.Text.Contains("Warehouse", StringComparison.Ordinal));
            warehouse.Checked = false;
            Check(!workspace.GetBoolean("s1.WarehouseMenu") && features.Skip(1).All(key => workspace.GetBoolean("s1." + key)),
                "Individual S1 feature switches were not independent.");
            Passed("S1 quality-of-life switches stage independently or together");

            Check(weaponChoice.Items.Count == 3 && SelectedWeaponPolicy(weaponChoice) == "TirVariance",
                "S1 joining weapon choices did not include and default to Tir ±3.");
            weaponChoice.SelectedIndex = 2;
            Check(workspace.Get("s1.joiningWeaponLevel") == "Level1", "S1 joining weapon choice was not staged.");
            Passed("Joining weapon selection shows friendly choices and stages Level 1 for S1");
            var equipmentChoice = EquipmentChoice(tabs);
            Check(equipmentChoice.Items.Count == 2 && SelectedWeaponPolicy(equipmentChoice) == "MatchRole",
                "S1 first-join inventory does not default to original role equipment.");
            Check(((KeyValuePair<string, string>)equipmentChoice.SelectedItem!).Value == "Original role's starting inventory (default)",
                "The equipment choice does not explain that carried inventory is included.");
            equipmentChoice.SelectedIndex = 1;
            Check(workspace.Get("s1.joiningEquipment") == "Donor", "S1 inventory choice was not staged.");
            Passed("Original-role and replacement starting inventory choices stage independently from weapon level");

            var battlePage = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Battle");
            var uniteSwitch = Descendants<CheckBox>(battlePage).Single(control => control.Text == "Enable shuffled-character Unite attacks");
            Check(uniteSwitch.Enabled && uniteSwitch.Checked, "S1 Unites should start enabled and checked.");
            uniteSwitch.Checked = false;
            Check(!workspace.GetBoolean("s1.unites"), "The S1 Unite control did not stage the opt-out.");
            void CheckReleasePages()
            {
                Check(!Descendants<Control>(form).Any(c => new[] { "ATB", "CTB", "Battle preview", "Fixed roster", "Random roster", "S1BattlePreview" }
                    .Any(label => c.Text.Contains(label, StringComparison.OrdinalIgnoreCase))), "An archived control is visible.");
                var fields = Field<DataGridView>(form, "_advanced").Rows.Cast<DataGridViewRow>()
                    .Select(row => ((string File, string Section, string Key))row.Tag!);
                Check(!fields.Any(f => f.File == SettingsCatalog.AtbFile || (f.Section == "Shuffle" && f.Key is "Companions" or "Mode")),
                    "Advanced settings exposed an archived option.");
                Check(Descendants<CheckBox>(tabs).Any(c => c.Text == "Remember battle speed"), "Battle conveniences missing.");
            }
            CheckReleasePages();
            Passed("Battle retains Unites and conveniences with active and dormant legacy previews present");

            seed.Text = "";
            Check(workspace.Get("s1.seed") == "" && workspace.Validate().Count > 0, "An empty intermediate seed was not staged for later validation.");
            seed.Text = "edited-first-seed";
            Check(workspace.Get("s1.seed") == "edited-first-seed" && workspace.Validate().Count == 0, "Valid seed edit did not recover.");
            Check(form.Text == versionedTitle + " *", "Dirty status reverted the title to a stale version.");
            Passed("Seed editing tolerates an empty intermediate value and recovers before Apply");

            var modeChoice = Field<ComboBox>(form, "_mode");
            void Pick(string label)
            {
                modeChoice.SelectedIndex = modeChoice.FindStringExact(label);
                Check(modeChoice.Text == label, "Missing profile " + label);
            }
            var legacyButton = Field<Button>(form, "_legacySaves");
            Check(modeChoice.FindStringExact("Nuzlocke") < 0 && legacyButton.Text == "Legacy Nuzlocke saves" &&
                new CampaignProfile(game, 1, PlayMode.Nuzlocke).HasLegacyNuzlocke == false,
                "A fresh installation offered a separate Nuzlocke profile.");
            var previousLossProfile = new CampaignProfile(game, 1, PlayMode.Nuzlocke);
            Directory.CreateDirectory(previousLossProfile.Saves);
            string previousSave = Path.Combine(previousLossProfile.Saves, "legacy-save-fixture");
            File.WriteAllText(previousSave, "preserve");
            Call(form, "SelectCampaign");
            var clickLegacy = typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            clickLegacy.Invoke(legacyButton, new object[] { EventArgs.Empty });
            Check(!modeChoice.Enabled && legacyButton.Text == "Return to campaigns" &&
                Field<Button>(form, "_launch").Text == "Launch legacy saves" &&
                !tabs.TabPages.Cast<TabPage>().Any(page => page.Text == "Difficulty"),
                "Legacy saves did not open through their own launcher view.");
            var lossWorkspace = Field<SettingsWorkspace>(form, "_workspace");
            Check(lossWorkspace != workspace && seed.Text == "first-seed" && SelectedWeaponPolicy(EquipmentChoice(tabs)) == "MatchRole",
                "Nuzlocke inherited staged Shuffle edits.");
            seed.Text = "loss-seed";
            Call(form, "ApplySettings", false);
            Check(!lossWorkspace.IsDirty && workspace.IsDirty && File.ReadAllText(previousSave) == "preserve",
                "Applying legacy settings affected staged Shuffle settings or the legacy save.");
            clickLegacy.Invoke(legacyButton, new object[] { EventArgs.Empty });
            Check(modeChoice.Enabled && modeChoice.Text == "Shuffle", "Returning from legacy saves did not restore the campaign selector.");
            Passed("Legacy Nuzlocke saves open separately and keep staged Shuffle settings independent");

            gameChoice.SelectedIndex = 1;
            Check(seed.Text == "second-seed", "Changing to S2 showed S1's seed.");
            Check(!Descendants<GroupBox>(tabs).Any(group => group.Text.StartsWith("Suikoden I inventory and quick start", StringComparison.Ordinal)),
                "S1 quality-of-life controls appeared in the S2 view.");
            Check(WeaponChoice(tabs).Enabled && WeaponChoice(tabs).Items.Count == 3, "S2 joining weapon choices did not include all three supported policies.");
            Check(SelectedWeaponPolicy(WeaponChoice(tabs)) == "RiouVariance", "S2 did not default to Riou's weapon policy.");
            Check(((KeyValuePair<string, string>)WeaponChoice(tabs).SelectedItem!).Value == "Riou's current weapon level ±3 (default)",
                "The S2 default does not explain the Riou weapon reference and variance.");
            Check(EquipmentChoice(tabs).Enabled && SelectedWeaponPolicy(EquipmentChoice(tabs)) == "MatchRole",
                "S2 inventory default inherited S1's staged replacement choice.");
            battlePage = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Battle");
            uniteSwitch = Descendants<CheckBox>(battlePage).Single(control => control.Text == "Enable shuffled-character Unite attacks");
            Check(uniteSwitch.Enabled && uniteSwitch.Checked, "S2 Unites should start checked independently of S1.");
            var secondWorkspace = Field<SettingsWorkspace>(form, "_workspace");
            uniteSwitch.Checked = false;
            Check(!secondWorkspace.GetBoolean("s2.unites"), "The S2 Unite control did not stage the opt-out.");
            uniteSwitch.Checked = true;
            Check(secondWorkspace.GetBoolean("s2.unites") && !workspace.GetBoolean("s1.unites"), "Unite switches did not preserve independent per-game settings.");
            seed.Text = "edited-second-seed";
            gameChoice.SelectedIndex = 0;
            Check(seed.Text == "edited-first-seed" && lossWorkspace.Get("s1.seed") == "loss-seed",
                "Changing games lost S1 seed or roster edits.");
            Check(SelectedWeaponPolicy(WeaponChoice(tabs)) == "Level1", "Changing games lost S1's joining weapon selection.");
            Check(SelectedWeaponPolicy(EquipmentChoice(tabs)) == "Donor", "Changing games lost S1's joining inventory selection.");
            gameChoice.SelectedIndex = 1;
            Check(seed.Text == "edited-second-seed", "Changing back to S2 lost its seed edit.");
            Passed("Switching games preserves each game's staged seed and roster");

            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Advanced");
            var advanced = Field<DataGridView>(form, "_advanced");
            var row = advanced.Rows.Cast<DataGridViewRow>().Single(candidate => candidate.Tag is ValueTuple<string, string, string> field
                && field.Item1 == SettingsCatalog.S2File && field.Item2 == "Shuffle" && field.Item3 == "Seed");
            Check(row.Cells[3].Value?.ToString() == "edited-second-seed", "Advanced grid did not refresh dedicated control changes.");
            EditCell(advanced, row, "second-from-advanced");
            var weaponRow = advanced.Rows.Cast<DataGridViewRow>().Single(candidate => candidate.Tag is ValueTuple<string, string, string> field
                && field.Item1 == SettingsCatalog.S2File && field.Item2 == "Shuffle" && field.Item3 == "JoiningWeaponLevel");
            EditCell(advanced, weaponRow, "Level1");
            var equipmentRow = advanced.Rows.Cast<DataGridViewRow>().Single(candidate => candidate.Tag is ValueTuple<string, string, string> field
                && field.Item1 == SettingsCatalog.S2File && field.Item2 == "Shuffle" && field.Item3 == "JoiningEquipment");
            EditCell(advanced, equipmentRow, "Donor");
            Check(secondWorkspace.Get("s2.seed") == "second-from-advanced", "Advanced edit was not staged in the document.");
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters");
            Check(seed.Text == "second-from-advanced", "Leaving Advanced did not refresh the seed control.");
            Check(SelectedWeaponPolicy(WeaponChoice(tabs)) == "Level1", "Advanced did not refresh the joining weapon control.");
            Check(SelectedWeaponPolicy(EquipmentChoice(tabs)) == "Donor", "Advanced did not refresh the first-join inventory control.");
            EquipmentChoice(tabs).SelectedIndex = 0;
            Check(secondWorkspace.Get("s2.joiningEquipment") == "MatchRole", "S2 original-role inventory was not staged after an Advanced edit.");
            Call(form, "ApplySettings", false);
            gameChoice.SelectedIndex = 0;
            Check(seed.Text == "edited-first-seed", "Advanced S2 edit changed the S1 seed.");
            Passed("Advanced values and dedicated controls synchronize in both directions");

            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Advanced");
            advanced = Field<DataGridView>(form, "_advanced");
            var custom = advanced.Rows.Cast<DataGridViewRow>().Single(candidate => candidate.Tag is ValueTuple<string, string, string> field
                && field.Item1 == SettingsCatalog.S1File && field.Item2 == "Custom" && field.Item3 == "Unrelated");
            EditCell(advanced, custom, "edited unknown key");
            Call(form, "ApplySettings", false);
            Check(!workspace.IsDirty, "Applying valid UI settings did not finish successfully.");
            Check(form.Text == versionedTitle, "Successful Apply did not restore the versioned clean title.");
            Check(File.ReadAllText(Path.Combine(config, SettingsCatalog.S1File)) == originalS1,
                "Editing a profile changed the original installation.");
            string savedS1 = File.ReadAllText(Path.Combine(workspace.ConfigDirectory, SettingsCatalog.S1File));
            string savedS2 = File.ReadAllText(Path.Combine(secondWorkspace.ConfigDirectory, SettingsCatalog.S2File));
            var restored = SettingsWorkspace.LoadProfile(workspace.Campaign!, () => false);
            Check(!restored.GetBoolean("s1.WarehouseMenu") && features.Skip(1).All(key => restored.GetBoolean("s1." + key))
                && !savedS2.Contains("[QualityOfLife]", StringComparison.Ordinal),
                "Applying and reopening the launcher lost the selected S1 feature settings or wrote them into S2.");
            Check(savedS1.Contains("# S1 comment must survive\r\n", StringComparison.Ordinal)
                && savedS1.Contains("Seed = edited-first-seed", StringComparison.Ordinal)
                && File.ReadAllText(Path.Combine(lossWorkspace.ConfigDirectory, SettingsCatalog.S1File)).Contains("Seed = loss-seed", StringComparison.Ordinal)
                && savedS1.Contains("Unrelated = edited unknown key", StringComparison.Ordinal), "Saved S1 config lost staged settings or comments.");
            Check(savedS2.Contains("Seed = second-from-advanced", StringComparison.Ordinal), "Saved S2 config lost the Advanced edit.");
            Check(IniDocument.Parse(savedS1).Get("Treasure", "Enabled") == "true"
                && IniDocument.Parse(savedS1).Get("Treasure", "ShuffleChests") == "false",
                "Apply must clear an old global pause while preserving the unchecked new-campaign default.");
            Check(savedS1.Contains("JoiningWeaponLevel = Level1", StringComparison.Ordinal)
                && savedS2.Contains("JoiningWeaponLevel = Level1", StringComparison.Ordinal), "Joining weapon policies were not saved for both games.");
            Check(savedS1.Contains("JoiningEquipment = Donor", StringComparison.Ordinal)
                && savedS2.Contains("JoiningEquipment = MatchRole", StringComparison.Ordinal), "First-join inventory policies were not saved independently.");
            string backupRoot = Path.Combine(workspace.ConfigDirectory, "StarsOfDestiny.Launcher", "backups");
            string backup = Directory.GetDirectories(backupRoot).Single();
            Check(File.ReadAllText(Path.Combine(backup, SettingsCatalog.S1File)) == originalS1, "UI Apply did not create the exact pre-edit backup.");
            Check(File.Exists(preference), "UI Apply did not remember the selected game folder.");
            Passed("Actual Apply writes the staged files, preserves comments and creates original backups");

            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Advanced");
            Pick("Open World · Seven Seals");
            var world = Field<SettingsWorkspace>(form, "_workspace");
            Check(world.OpenWorld is not null && tabs.SelectedTab?.Text == "Open World"
                && tabs.TabPages.Cast<TabPage>().Select(page => page.Text).SequenceEqual(
                    new[] { "Open World", "Randomization", "Variety", "Difficulty", "Tracker", "Battle", "Quality of Life", "Display & Sound", "Dialogue & UI", "Plugins", "Advanced" }),
                "Selecting Open World did not open its campaign rules and compatible settings pages.");
            var partyChoices = Descendants<RadioButton>(tabs.TabPages[0]).ToArray();
            Check(partyChoices.Select(button => button.Text).SequenceEqual(new[] { "Keep a roster and change your party", "Keep a roster with permanent losses" })
                && partyChoices[0].Checked && world.Get("world.RecruitmentMode") == "Roster",
                "Seven Seals did not offer only the two roster options with Roster selected.");
            var varietyPage = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Randomization");
            var expanded = Descendants<CheckBox>(varietyPage).Single(box => box.Text == "Expanded boss pool");
            Check(expanded.Checked && expanded.Enabled &&
                !Descendants<Control>(varietyPage).Any(control => control.Text.Contains("Vary enemy attacks", StringComparison.OrdinalIgnoreCase)) &&
                expanded.AccessibleDescription!.Contains("seven distinct"),
                "Only the expanded boss pool should be visible.");
            expanded.Checked = false;
            Check(!world.GetBoolean("world.ExpandedBossPool"), "Expanded boss pool did not update.");
            expanded.Checked = true;
            ComboBox BattleXp() => Descendants<ComboBox>(tabs).Single(box => box.AccessibleName == "Battle experience multiplier");
            int savedXp = BattleXp().SelectedIndex;
            Check(Descendants<Label>(tabs).Any(label => label.Text == "Presets keep " + world.Get("world.ExperienceMultiplier") + "× XP"),
                "The Difficulty page did not show the initial XP setting.");
            BattleXp().SelectedIndex = 3;
            var difficulty = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Difficulty");
            tabs.SelectedTab = difficulty;
            CheckBox Weapons() => Descendants<CheckBox>(tabs).Single(box => box.Text == "Starting weapon levels");
            CheckBox AdvancedDifficulty() => Descendants<CheckBox>(tabs).Single(box => box.Name == "AdvancedDifficulty");
            Label Summary() => Descendants<Label>(tabs).Single(label => label.Name == "DifficultySummary");
            CheckBox Ceiling() => Descendants<CheckBox>(tabs).Single(box => box.Text == "Graduated XP ceiling");
            void SelectDifficulty(string title)
            {
                var button = Descendants<Button>(tabs.SelectedTab!).Single(b => b.Text == title);
                typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(button, [EventArgs.Empty]);
                difficulty = tabs.SelectedTab!;
            }
            Check(Summary().Text.StartsWith("Original (Default)", StringComparison.Ordinal) && Ceiling().Checked &&
                Ceiling().AccessibleDescription!.Contains("1,250") && !Descendants<TrackBar>(difficulty).Any(),
                "New Seven Seals games must start on Original with the graduated XP ceiling.");
            var originalSize = form.Size;
            form.Size = form.MinimumSize;
            form.PerformLayout();
            foreach (var control in Ceiling().Parent!.Controls.Cast<Control>())
                Check(control.Parent!.ClientRectangle.Contains(control.Bounds), "The new difficulty row clipped " + control.Text);
            form.Size = originalSize;
            world.SetBoolean("world.ShuffleEnemies", false);
            world.SetBoolean("world.ShuffleBosses", true);
            world.Set("world.RecruitmentMode", "Nuzlocke");
            Weapons().Checked = true;
            Ceiling().Checked = false;
            foreach (var (title, enemies, bosses, hp) in new[] { ("Hard", "105–115%", "108–118%", "35,400"),
                ("Expert", "115–125%", "120–130%", "39,000"), ("Original (Default)", "100%", "100%", "30,000") })
            {
                SelectDifficulty(title);
                var info = Descendants<Label>(difficulty).Select(item => item.Text).ToArray();
                Check(Descendants<GroupBox>(difficulty).Any(box => box.Text == "Above party level 60") &&
                    info.Any(s => s.Contains("median") && s.Contains("Hydra") && s.Contains("level 99") && s.Contains("STR and MAG")),
                    title + " did not explain high-level boss and guardian scaling.");
                var hpLimit = Descendants<Label>(difficulty).Single(label => label.Name == "EndgameBossHp");
                Check(hpLimit.Text.Contains("Above party level 60") && hpLimit.Text.Contains(hp + " HP") &&
                    hpLimit.AccessibleDescription is string tip && tip.Contains("HD difficulty") && tip.Contains("Suikoden Fix") &&
                    tip.Contains("1×") && tip.Contains("32,767"), title + " lost the endgame HP cap or multiplier guidance.");
                Check(Summary().Text.StartsWith(title, StringComparison.Ordinal) && info.Any(s => s.StartsWith(enemies, StringComparison.Ordinal)) &&
                    info.Any(s => s.StartsWith(bosses, StringComparison.Ordinal)) && !Ceiling().Checked &&
                    !world.GetBoolean("world.ShuffleEnemies") && world.GetBoolean("world.ShuffleBosses") &&
                    world.Get("world.RecruitmentMode") == "Nuzlocke" && world.Get("world.ExperienceMultiplier") == "4" &&
                    Weapons().Checked && Weapons().Enabled && !world.ChallengeWeaponLock,
                    title + " failed to show its stat ranges or changed independent run settings.");
            }
            world.SetBoolean("world.ShuffleEnemies", true);
            world.Set("world.RecruitmentMode", "Roster");
            Weapons().Checked = false;
            Ceiling().Checked = true;
            SelectDifficulty("Custom");
            string beforeViewChange = world.ExportPreset();
            Check(!Descendants<GroupBox>(difficulty).Any(box => box.Text == "Above party level 60") &&
                !Descendants<Label>(difficulty).Any(label => label.Name == "EndgameBossHp"),
                "Custom claimed to use the named profiles' high-level boss rules.");
            Check(!AdvancedDifficulty().Checked && Summary().Text.StartsWith("Custom · Standard", StringComparison.Ordinal) &&
                Descendants<Label>(difficulty).Any(label => label.Text.Contains("middle level of your living fighters")) &&
                !Descendants<Label>(difficulty).Any(label => label.Text.Contains("stat offset")) &&
                Descendants<Label>(difficulty).Any(label => label.Name == "EnemyExample" && label.Text.Contains("median 10")),
                "New Seven Seals campaigns should open with a preset and a worked example.");
            AdvancedDifficulty().Checked = true;
            Check(world.ExportPreset() == beforeViewChange &&
                Descendants<Label>(difficulty).Any(label => label.Text.Contains("8, 10 and 16") && label.Text.Contains("105%")),
                "Advanced tuning must show a worked example and preserve the campaign.");
            Weapons().Checked = true;
            var sliders = Descendants<TrackBar>(difficulty).ToDictionary(control => control.Name);
            static string DisplayValue(TrackBar track)
            {
                var group = (TableLayoutPanel)track.Parent!;
                return group.GetControlFromPosition(2, group.GetRow(track))!.Text;
            }
            var adaptiveStat = sliders["EnemyAdaptiveStatMax"];
            int previousStat = adaptiveStat.Value;
            adaptiveStat.Value = 5;
            Check(DisplayValue(adaptiveStat) == "105%" && world.Get("world.EnemyAdaptiveStatMax") == "5" &&
                Descendants<Label>(difficulty).Any(label => label.Name == "EnemyExample" && label.Text.Contains("105%")),
                "The adaptive stat slider must show the calculated percentage and retain its saved offset.");
            adaptiveStat.Value = previousStat;
            Check(sliders.Count == 16 && sliders["EnemyLevelMax"].Value == EncounterDifficulty.Enemies.Level.Maximum &&
                sliders["BossLevelMax"].Value == EncounterDifficulty.Bosses.Level.Maximum &&
                sliders["BossStatMax"].Value == EncounterDifficulty.Bosses.Stat.Maximum &&
                sliders["EnemyAdaptiveLevelMin"].Enabled && sliders["BossAdaptiveLevelMin"].Enabled,
                "Difficulty limits or adaptive defaults are missing.");
            CheckBox BossVariation() => Descendants<CheckBox>(tabs.SelectedTab!).Single(box => box.Text == "Vary boss levels and stats");
            bool savedVariation = BossVariation().Checked;
            BossVariation().Checked = false;
            Check(BossVariation().AccessibleDescription!.Contains("guardians always") &&
                Descendants<GroupBox>(difficulty).Any(box => box.Text == "Bosses · guardians only"),
                "Disabling boss variation hid the Seven Seals guardian exception.");
            Descendants<CheckBox>(difficulty).Single(box => box.Text == "Adapt bosses").Checked = false;
            string seedBeforeDifficulty = world.Get("s1.seed");
            sliders["EnemyLevelMax"].Value = 66;
            sliders["EnemyLevelMin"].Value = 77;
            Check(sliders["EnemyAdaptiveLevelMin"].Enabled && !sliders["BossAdaptiveLevelMin"].Enabled &&
                sliders["EnemyLevelMax"].Value == 77 && world.Get("world.EnemyLevelMax") == "77" &&
                sliders["EnemyLevelMin"].Parent!.Controls.OfType<Label>().Any(label => label.Text == "77") &&
                world.Get("world.BossLevelMax") == EncounterDifficulty.Bosses.Level.Maximum.ToString(),
                "Sliders lost their ranges, values or independent adaptive toggles.");
            var difficultySize = form.Size;
            form.Size = form.MinimumSize;
            form.PerformLayout();
            foreach (var track in sliders.Values)
                Check(track.Parent!.ClientRectangle.Contains(track.Bounds),
                    $"Difficulty slider {track.Name} at {track.Bounds} exceeds {track.Parent.ClientRectangle}.");
            foreach (var button in Descendants<Button>(difficulty))
                Check(button.Parent!.ClientRectangle.Contains(button.Bounds), $"Difficulty preset {button.Text} exceeds its row.");
            var xpSummary = Descendants<Label>(difficulty).Single(label => label.Text == "Presets keep 4× XP");
            Check(xpSummary.Parent!.ClientRectangle.Contains(xpSummary.Bounds), "Staged XP is clipped at minimum width.");
            form.Size = difficultySize;
            foreach (var (presetName, enemies, bosses) in new[]
            {
                ("Challenge", EncounterDifficulty.ChallengeEnemies, EncounterDifficulty.ChallengeBosses),
                ("Near Vanilla", EncounterDifficulty.Enemies, EncounterDifficulty.Bosses),
                ("Relaxed", EncounterDifficulty.RelaxedEnemies, EncounterDifficulty.RelaxedBosses),
                ("Standard", EncounterDifficulty.Enemies, EncounterDifficulty.Bosses)
            })
            {
                var presetButton = Descendants<Button>(tabs.SelectedTab!).Single(button => button.Text == presetName);
                typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(presetButton, [EventArgs.Empty]);
                bool near = presetName == "Near Vanilla";
                bool locked = presetName == "Challenge";
                Check(tabs.SelectedTab?.Text == "Difficulty" && AdvancedDifficulty().Checked &&
                    Summary().Text.StartsWith("Custom · " + presetName, StringComparison.Ordinal) &&
                    world.GetBoolean("world.NearVanilla") == near &&
                    world.ChallengeWeaponLock == locked && Weapons().Enabled == !locked && Weapons().Checked == !locked &&
                    EncounterDifficulty.Settings(false, enemies).Concat(EncounterDifficulty.Settings(true, bosses))
                        .All(setting => world.Get("world." + setting.Key) == setting.Value.ToString()) &&
                    world.GetBoolean("world.EnemyAdaptive") && world.GetBoolean("world.BossAdaptive") &&
                    !BossVariation().Checked && world.Get("world.ExperienceMultiplier") == "4" &&
                    Descendants<GroupBox>(tabs.SelectedTab).Any(box => box.Text == "Bosses · guardians only") &&
                    Descendants<Label>(tabs.SelectedTab).Any(label => label.Text == "Presets keep 4× XP") &&
                    world.Get("s1.seed") == seedBeforeDifficulty && world.Validate().Count == 0,
                    presetName + " did not stage the expected bounds or changed another campaign setting.");
                if (locked)
                {
                    var adapt = Descendants<CheckBox>(tabs.SelectedTab!).Single(box => box.Text == "Adapt enemies");
                    adapt.Checked = false;
                    Check(world.ChallengeWeaponLock && !Weapons().Enabled && !Weapons().Checked,
                        "Changing adaptation bypassed Challenge weapon protection.");
                    var limit = Descendants<TrackBar>(tabs.SelectedTab!).Single(bar => bar.Name == "EnemyLevelMax");
                    limit.Value--;
                    Check(!world.ChallengeWeaponLock && Weapons().Enabled && Weapons().Checked &&
                        Summary().Text.StartsWith("Custom · Your own", StringComparison.Ordinal), "Leaving Challenge did not restore the weapon preference.");
                    limit.Value++;
                    Check(world.ChallengeWeaponLock && !Weapons().Enabled && !Weapons().Checked,
                        "Returning to Challenge bounds did not lock the weapon preference.");
                    tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Advanced");
                    var rows = Field<DataGridView>(form, "_advanced").Rows.Cast<DataGridViewRow>().ToArray();
                    var lockedRow = rows.Single(row => (string?)row.Cells[2].Value == "ShuffleRecruitWeaponLevels" &&
                        (string?)row.Cells[1].Value == "OpenWorld");
                    Check(lockedRow.Cells[3].ReadOnly && (string?)lockedRow.Cells[3].Value == "false" &&
                        !rows.Any(row => (string?)row.Cells[2].Value == "NearVanilla"), "Advanced exposed a locked switch or preset marker.");
                    tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Difficulty");
                }
                if (near)
                {
                    Descendants<TrackBar>(tabs.SelectedTab!).Single(bar => bar.Name == "BossLevelMax").Value--;
                    Descendants<CheckBox>(tabs.SelectedTab!).Single(box => box.Text == "Adapt bosses").Checked = false;
                    Check(world.GetBoolean("world.NearVanilla") && Summary().Text.Contains("Near Vanilla (modified)") &&
                        Summary().Text.Contains("HD difficulty") && Weapons().Checked,
                        "Editing Near Vanilla lost the underlying regional rules or changed the weapon roll.");
                }
            }
            AdvancedDifficulty().Checked = false;
            Weapons().Checked = false;
            BossVariation().Checked = savedVariation;
            BattleXp().SelectedIndex = savedXp;
            SelectDifficulty("Original (Default)");
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Display & Sound");
            Call(form, "RebuildPages");
            Check(tabs.SelectedTab?.Text == "Display & Sound", "Refreshing the profile lost the selected settings tab.");
            tabs.SelectedIndex = 0;
            var airship = Descendants<ComboBox>(tabs.TabPages[0]).Single(box => box.AccessibleName == "Airship map");
            Check(airship.Text == "Continuous world" && airship.Items.Count == 2 &&
                world.Get("world.AirshipMap") == "Continuous" && airship.AccessibleDescription!.Contains("sharper"),
                "Seven Seals did not offer a single sharper Continuous default.");
            airship.SelectedIndex = 0;
            Check(airship.Text == "Original overworld" && world.Get("world.AirshipMap") == "Original",
                "Selecting Original kept Continuous enabled.");
            airship.SelectedIndex = 1;
            Check(airship.Text == "Continuous world" && world.Get("world.AirshipMap") == "Continuous" &&
                world.GetBoolean("world.ProgressiveTravel"), "Changing the flight map affected travel progression.");
            var worldSwitches = Descendants<CheckBox>(tabs).ToDictionary(box => box.Text!);
            Check(worldSwitches["Mute startled sound"].Checked && !worldSwitches.ContainsKey("Enable battle preview component")
                && !worldSwitches.ContainsKey("Warehouse in Items after recruiting Roc"),
                "Open World did not inherit sound settings or exposed a conflicting campaign switch.");
            worldSwitches["Mute startled sound"].Checked = false;
            worldSwitches["Share active party items in battle"].Checked = false;
            worldSwitches["Use shuffled character names in supported dialogue"].Checked = false;
            var advancedFields = Field<DataGridView>(form, "_advanced").Rows.Cast<DataGridViewRow>()
                .Select(row => ((string File, string Section, string Key))row.Tag!).ToHashSet();
            Check(advancedFields.Contains((SettingsCatalog.FixFile, "Display", "FPS"))
                && !advancedFields.Contains((SettingsCatalog.FixFile, "Cheat", "MoneyMultiplier"))
                && !advancedFields.Contains((SettingsCatalog.FixFile, "Cheat", "ExperienceMultiplier"))
                && !advancedFields.Contains((SettingsCatalog.S1File, "Start", "Point"))
                && advancedFields.All(entry => entry.File != SettingsCatalog.AtbFile && entry.File != SettingsCatalog.S2File),
                "Open World Advanced is missing Fix settings or exposes conflicting reward, battle or campaign settings.");
            Check(form.Contains(discord) && form.Contains(support) && !tabs.Contains(discord) && !tabs.Contains(support),
                "Changing to Open World removed a shared header link or moved it inside a settings page.");
            var itemStock = Descendants<CheckBox>(tabs).Single(box => box.Text == "Shuffle item shop stock");
            itemStock.Checked = false;
            var recruitGroup = Descendants<GroupBox>(tabs).Single(group => group.Text == "Recruit randomization");
            var recruitChoices = new[] { ("Starting runes", "ShuffleRecruitRunes"), ("Starting equipment", "ShuffleRecruitEquipment"),
                ("Starting items", "ShuffleRecruitItems"), ("Starting stats", "ShuffleRecruitStats"),
                ("Starting weapon levels", "ShuffleRecruitWeaponLevels") };
            var checkboxes = Descendants<CheckBox>(recruitGroup).ToDictionary(box => box.Text);
            var encounters = Descendants<CheckBox>(tabs).Where(box => box.Text is "Shuffle enemy drops" or "Shuffle drop rarity" or
                "Play Chinchirorin with Gaspar in Kaku" or "Shuffle treasure chests").ToArray();
            Check(encounters.Length == 4 && encounters.All(box => !box.Checked && box.Enabled), "World options must start independently unchecked.");
            var levelMatch = checkboxes["Join at Tir's level"];
            Check(checkboxes.Count == recruitChoices.Length + 1 && levelMatch.Checked && levelMatch.Enabled &&
                recruitChoices.All(choice => !checkboxes[choice.Item1].Checked && checkboxes[choice.Item1].Enabled),
                "Only matching Tir's level should be enabled by default in Recruit randomization.");
            levelMatch.Checked = false;
            Check(!world.GetBoolean("world.MatchRecruitLevelsToTir"), "Level matching switch missed its setting.");
            var previousSize = form.Size;
            CheckRewardAlignment(tabs);
            form.Size = form.MinimumSize;
            form.PerformLayout();
            CheckRewardAlignment(tabs);
            int linkGap = Math.Max(discord.Left, support.Left) - Math.Min(discord.Right, support.Right);
            Check(linkGap is >= 0 and <= 16 && discord.Top == support.Top && support.Parent!.ClientRectangle.Contains(support.Bounds)
                && discord.Parent!.ClientRectangle.Contains(discord.Bounds), "Header links must fit side by side at the minimum window size.");
            Check(checkboxes.Values.All(box => box.Parent!.ClientRectangle.Contains(box.Bounds)), "Recruit switches extend outside the minimum-size launcher window.");
            var travelRow = airship.Parent!;
            Check(travelRow.Controls.Cast<Control>().All(c => travelRow.ClientRectangle.Contains(c.Bounds)) &&
                travelRow.Controls.Cast<Control>().All(c => travelRow.Controls.Cast<Control>().All(other => c == other || !other.Bounds.IntersectsWith(c.Bounds))),
                "Travel settings overlap or overflow at minimum window size.");
            Check(encounters.All(box => box.Parent!.ClientRectangle.Contains(box.Bounds)) &&
                Descendants<ComboBox>(tabs.TabPages[0]).All(box => box.Parent!.ClientRectangle.Contains(box.Bounds)), "Reward or exploration controls exceed the minimum window size.");
            form.Size = previousSize;
            foreach (var (label, key) in recruitChoices)
            {
                checkboxes[label].Checked = true;
                Check(recruitChoices.All(choice => world.GetBoolean("world." + choice.Item2) == (choice.Item2 == key)), "Recruit switch controls the wrong setting: " + label);
                checkboxes[label].Checked = false;
            }
            checkboxes["Starting equipment"].Checked = true;
            checkboxes["Starting weapon levels"].Checked = true;
            Descendants<RadioButton>(tabs).Single(button => button.Text.Contains("permanent losses", StringComparison.Ordinal)).Checked = true;
            Check(Descendants<Label>(tabs).Any(label => label.Text.Contains("Tir returns alone with 1 HP", StringComparison.Ordinal)),
                "Selecting permanent losses did not show the party-wipe rule.");
            foreach (var option in encounters) option.Checked = true;
            Descendants<ComboBox>(tabs).Single(box => box.AccessibleName == "Battle experience multiplier").SelectedIndex = 3;
            Descendants<ComboBox>(tabs).Single(box => box.AccessibleName == "Battle potch multiplier").SelectedIndex = 2;
            seed.Text = "New Gregminster seed";
            gameChoice.SelectedIndex = 1;
            Check(Field<SettingsWorkspace>(form, "_workspace") == secondWorkspace && seed.Text == secondWorkspace.Get("s2.seed"), "Changing campaigns mixed the private seed into S2.");
            gameChoice.SelectedIndex = 0;
            Check(seed.Text == "New Gregminster seed" && world.IsDirty, "A campaign switch dropped pending Open World edits.");
            shellRequests.Clear();
            foreach (string label in new[] { "Generate spoiler", "Spoiler folder" })
            {
                var button = Descendants<Button>(tabs).Single(b => b.Text == label);
                typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(button, new object[] { EventArgs.Empty });
            }
            Check(shellRequests.Count == 2 && shellRequests.All(r => r.UseShellExecute) &&
                shellRequests[1].FileName == world.OpenWorld!.SpoilerDirectory &&
                Path.GetDirectoryName(shellRequests[0].FileName) == shellRequests[1].FileName &&
                File.ReadAllText(shellRequests[0].FileName).Contains("New Gregminster seed") && world.IsDirty,
                "Open World did not open the preview and its folder while preserving pending settings.");
            Passed("Open World previews and opens the staged seed without applying it");
            Call(form, "ApplySettings", false);
            var privateConfig = IniDocument.Parse(File.ReadAllText(Path.Combine(world.ConfigDirectory, SettingsCatalog.S1File)));
            var worldFix = IniDocument.Parse(File.ReadAllText(Path.Combine(world.ConfigDirectory, SettingsCatalog.FixFile)));
            var worldInterface = IniDocument.Parse(File.ReadAllText(Path.Combine(world.ConfigDirectory, SettingsCatalog.SharedFile)));
            Check(worldFix.Get("Audio", "DisableStartledSound") == "false" && worldInterface.Get("Dialogue", "ReplaceCharacterMentions") == "false"
                && privateConfig.Get("QualityOfLife", "SharedBattleItems") == "false" && workspace.GetBoolean("fix.DisableStartledSound")
                && workspace.GetBoolean("s1.SharedBattleItems") && workspace.GetBoolean("shared.dialogue"),
                "Applying Open World settings failed to preserve shared QoL, audio or dialogue overrides independently of the ordinary campaign.");
            Passed("Open World shares compatible settings pages and saves profile overrides alongside its campaign rules");
            Check(privateConfig.Get("OpenWorld", "MatchRecruitLevelsToTir") == "false", "Level-one mode was lost on Apply.");
            Check(privateConfig.Get("OpenWorld", "AirshipMap") == "Continuous", "The selected map was lost on Apply.");
            Check(privateConfig.Get("OpenWorld", "SharpContinuousMap") == "", "A new profile wrote the retired detail switch.");
            Passed("Airship map defaults to the sharper Continuous world and keeps Original selectable independently of progression");
            Check(privateConfig.Get("OpenWorld", "PotchMultiplier") == "3" && privateConfig.Get("OpenWorld", "ShuffleEnemyDrops") == "true" &&
                privateConfig.Get("OpenWorld", "ShuffleDropRarity") == "true" && privateConfig.Get("OpenWorld", "GasparInKaku") == "true" &&
                privateConfig.Get("Treasure", "ShuffleChests") == "true", "Reward, chest or Kaku options did not survive an actual Apply.");
            Check(recruitChoices.All(choice => privateConfig.Get("OpenWorld", choice.Item2) ==
                (choice.Item2 is "ShuffleRecruitEquipment" or "ShuffleRecruitWeaponLevels" ? "true" : "false")),
                "Applying settings did not save the selected recruit switches independently.");
            Check(privateConfig.Get("Start", "Point") == "ToranDiscovery" && privateConfig.Get("OpenWorld", "ExperienceMultiplier") == "4" &&
                privateConfig.Get("OpenWorld", "RecruitmentMode") == "Nuzlocke" && privateConfig.Get("OpenWorld", "ShuffleItemShops") == "false" &&
                privateConfig.Get("OpenWorld", "ShuffleEquipmentShops") == "true" && File.ReadAllText(Path.Combine(workspace.ConfigDirectory, SettingsCatalog.S1File)) == savedS1,
                "Applying Open World settings failed to persist just the chosen private settings.");
            Check(modeChoice.FindStringExact("Liberation Campaign") < 0 &&
                !Descendants<ComboBox>(tabs).Any(box => box.AccessibleName == "Liberation Start"),
                "A shelved campaign is still offered.");
            var travel = Descendants<CheckBox>(tabs).Single(box => box.Text.StartsWith("Start on foot", StringComparison.Ordinal));
            Check(travel.Checked && world.GetBoolean("world.ProgressiveTravel"), "Progressive travel must be the new default.");
            travel.Checked = false;
            Check(!world.GetBoolean("world.ProgressiveTravel") && world.Get("world.AirshipMap") == "Continuous",
                "Free travel selection changed the flight map or was ignored.");
            travel.Checked = true;
            var keys = world;
            var trackerPage = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Tracker");
            tabs.SelectedTab = trackerPage;
            var visibility = Descendants<ComboBox>(trackerPage).Single(box => box.AccessibleName == "Tracker visibility");
            var live = Descendants<CheckBox>(trackerPage).Single(box => box.Text == "Send live progress to PopTracker");
            var autoOpen = Descendants<CheckBox>(trackerPage).Single(box => box.Text == "Open PopTracker when I launch this mode");
            Check(live.Checked && !autoOpen.Checked && visibility.Text == "Standard", "The tracker exposed spoilers on first use.");
            form.Size = form.MinimumSize;
            form.PerformLayout();
            Check(Descendants<Button>(trackerPage).Count() == 2 && Descendants<Button>(trackerPage).All(button =>
                button.Parent!.ClientRectangle.Contains(button.Bounds)) && visibility.Parent!.ClientRectangle.Contains(visibility.Bounds),
                "Tracker controls are clipped at minimum window size.");
            form.Size = previousSize;
            visibility.SelectedIndex = 1;
            autoOpen.Checked = true;
            live.Checked = false;
            Check(!autoOpen.Enabled && !visibility.Enabled && !PopTrackerLaunch.ShouldAutoOpen(keys), "Disabled tracker retained automatic launch.");
            live.Checked = true;
            Check(keys.Get("tracker.mode") == "blind" && PopTrackerLaunch.ShouldAutoOpen(keys),
                "Tracker preferences were not retained.");
            Passed("Seven Seals has travel options and tracker controls, with Liberation shelved");
            Pick("Shuffle");
            Check(!tabs.TabPages.Cast<TabPage>().Any(page => page.Text == "Tracker"), "Tracker page leaked into story modes.");
            Check(!Descendants<ComboBox>(tabs).Any(c => c.AccessibleName == "Airship map"), "Airship map leaked into story modes.");
            Passed("Open World controls fit at minimum size and retain recruit, shop, treasure, drop, Potch, XP and Kaku settings");
            foreach (int gameIndex in new[] { 0, 1 })
            {
                gameChoice.SelectedIndex = gameIndex;
                Pick("Shuffle");
                var story = Field<SettingsWorkspace>(form, "_workspace");
                string id = gameIndex == 0 ? "s1" : "s2";
                TabPage DifficultyPage() => tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Difficulty");
                var previous = story.Get(id + ".story.Difficulty");
                foreach (var (name, physical, magic, other) in new[]
                {
                    ("Hard", "20–30", "15–25", 10), ("Expert", "30–40", "25–35", 20)
                })
                {
                    tabs.SelectedTab = DifficultyPage();
                    var button = Descendants<Button>(DifficultyPage()).Single(b => b.Text == name);
                    typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(button, [EventArgs.Empty]);
                    var label = Descendants<Label>(DifficultyPage()).Single(x => x.Text.Contains($"Physical power +{physical}%"));
                    Check(label.Text.Contains($"Magic power +{magic}%") && label.Text.Contains($"another {other}%") &&
                        label.Parent!.ClientRectangle.Contains(label.Bounds), id + " power or stat bonus missing or clipped.");
                }
                story.Set(id + ".story.Difficulty", previous);
                Call(form, "RebuildPages");
                var characters = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters");
                tabs.SelectedTab = characters;
                var permanent = Descendants<CheckBox>(characters).Single(box => box.Text == "Permanent Death");
                Check(permanent.AccessibleDescription is string lossTip && lossTip.Contains("Toran Castle") == (gameIndex == 0) &&
                    Descendants<Label>(characters).Any(label => label.Text.Contains("starts at Toran Castle")) == (gameIndex == 0),
                    "The HQ threshold should appear in Suikoden I Shuffle only.");
                var hero = Descendants<CheckBox>(characters).Single(box => box.Text == (gameIndex == 0
                    ? "Include Tir in character shuffle" : "Include Riou in character shuffle"));
                Check(hero.AccessibleDescription is string help && help.Contains("own weapon") &&
                    help.Contains("growth rates") && help.Contains("Story runes") && help.Contains("sharpening") &&
                    (gameIndex == 0 || help.Contains("eight directions")), "Hero help lost weapon, story or movement guidance.");
                string lossesKey = id + ".story.PermanentRosterLosses";
                Check(!permanent.Checked && hero.Enabled, "New Shuffle must allow the protagonist option and default to Permanent Death off.");
                hero.Checked = true;
                permanent.Checked = true;
                var dedicated = story.PlayProfile!;
                Check(dedicated.PermanentDeath && dedicated.Saves != story.Campaign!.Saves &&
                    Descendants<Label>(characters).Any(label => label.Text.Contains("Zombie Dragon")) == (gameIndex == 0),
                    "Permanent Death did not select separate saves or show the correct starting point.");
                Check(!hero.Checked && !hero.Enabled && !story.GetBoolean(id + ".includeHero") && story.GetBoolean(lossesKey),
                    "Permanent Death did not fix the protagonist in the original role.");
                Call(form, "ApplySettings", false);
                Check(Directory.Exists(dedicated.Saves) &&
                    SettingsWorkspace.LoadProfile(dedicated, () => false).GetBoolean(lossesKey) &&
                    File.ReadAllText(Path.Combine(dedicated.Loader, CampaignProfile.Marker)) == id + "/PermanentDeath",
                    "Apply did not prepare the dedicated profile.");
                Call(form, "SelectCampaign");
                characters = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters");
                permanent = Descendants<CheckBox>(characters).Single(box => box.Text == "Permanent Death");
                hero = Descendants<CheckBox>(characters).Single(box => box.Text.StartsWith("Include ", StringComparison.Ordinal));
                Check(permanent.Checked && !hero.Checked && !hero.Enabled && story.GetBoolean(lossesKey),
                    "Reopening Shuffle lost Permanent Death or enabled the protagonist option.");
                CheckStoryRandomization(form, tabs, story, id);
                Call(form, "RebuildPages");
                CheckStoryDifficulty(form, tabs, story, id);
                characters = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters");
                permanent = Descendants<CheckBox>(characters).Single(box => box.Text == "Permanent Death");
                hero = Descendants<CheckBox>(characters).Single(box => box.Text.StartsWith("Include ", StringComparison.Ordinal));
                permanent.Checked = false;
                hero.Checked = true;
                Call(form, "ApplySettings", false);
                Check(hero.Enabled && story.GetBoolean(id + ".includeHero") && !story.GetBoolean(lossesKey),
                    "Turning off Permanent Death did not restore the protagonist option.");
                CheckReleasePages();
                Check(modeChoice.Items.Count == (gameIndex == 0 ? 4 : 3)
                    && modeChoice.FindStringExact("Fixed Roster") < 0 && modeChoice.FindStringExact("Random Roster") < 0
                    && modeChoice.FindStringExact("Nuzlocke") < 0, "Archived roster mode still offered.");
            }
            gameChoice.SelectedIndex = 0;
            Passed("Both Shuffle profiles round-trip difficulty presets and switches with Permanent Death");

            Passed("Both games exclude archived modes, editor, battle controls and advanced settings");
            if (args.Length > 1)
            {
                // A fresh window loads the fixture without prompting about staged tracker edits.
                using var previewForm = TestForm();
                previewForm.ClientSize = new System.Drawing.Size(1100, 820);
                previewForm.StartPosition = FormStartPosition.Manual;
                previewForm.Location = new System.Drawing.Point(-20000, -20000);
                previewForm.ShowInTaskbar = false;
                previewForm.Show();
                Application.DoEvents();
                var previewTabs = Field<TabControl>(previewForm, "_tabs");
                previewTabs.SelectedTab = previewTabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Battle");
                void Capture(string file)
                {
                    previewForm.PerformLayout();
                    using var bitmap = new System.Drawing.Bitmap(previewForm.Width, previewForm.Height);
                    previewForm.DrawToBitmap(bitmap, new System.Drawing.Rectangle(System.Drawing.Point.Empty, previewForm.Size));
                    string snapshot = Path.GetFullPath(file);
                    Directory.CreateDirectory(Path.GetDirectoryName(snapshot)!);
                    bitmap.Save(snapshot, System.Drawing.Imaging.ImageFormat.Png);
                }
                Capture(args[1]);
                if (args.Length > 2)
                {
                    var modes = Field<ComboBox>(previewForm, "_mode");
                    modes.SelectedIndex = modes.FindString("Open World");
                    previewTabs.SelectedIndex = 0;
                    previewForm.Size = previewForm.MinimumSize;
                    var view = Descendants<ComboBox>(previewTabs.TabPages[0]).Single(box => box.AccessibleName == "Airship map");
                    Check(view.Text == "Continuous world", "The reopened launcher lost the chosen airship map.");
                    view.SelectedIndex = 0;
                    Application.DoEvents();
                    Capture(args[2]);
                }
            }

            Console.WriteLine(passed + " actual WinForms launcher checks passed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            form?.Dispose();
            if (originalPreference is null) File.Delete(preference);
            else File.WriteAllBytes(preference, originalPreference);
            Directory.Delete(game, true);
        }

        void Passed(string name) { passed++; Console.WriteLine("PASS " + name); }
    }

    private static void CheckSettingsLayout(Form form, TabControl tabs, string profile, bool custom = false)
    {
        string? previews = Environment.GetEnvironmentVariable("STARS_SETTINGS_PREVIEWS");
        var pages = tabs.TabPages.Cast<TabPage>().Where(page => page.Text != "Advanced").ToArray();
        foreach (var size in new[] { form.MinimumSize, new System.Drawing.Size(1920, 1080), form.MinimumSize })
        {
            form.Size = size;
            Application.DoEvents();
            foreach (var name in new[] { "_newSeed", "_presets" })
                CheckVisibleInPage(Field<Button>(form, name), form, profile + " seed buttons");
            foreach (var button in new[] { Field<Button>(form, "_launch"), Field<Button>(form, "_apply") }.Where(button => button.Visible))
                Check(button.Parent!.ClientRectangle.Contains(button.Bounds) && button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width,
                    $"{profile} at {size}: {button.Text} exceeds the campaign actions column.");
            foreach (var page in pages)
            {
                tabs.SelectedTab = page;
                Application.DoEvents();
                string location = $"{profile}/{page.Text} at {size}";
                Check(!page.VerticalScroll.Visible && !page.HorizontalScroll.Visible, $"{location} requires page scrolling.");
                Check(!Descendants<ScrollableControl>(page).Any(control => control.AutoScroll), $"{location} has a nested scroll container.");
                if (page.Text == "Difficulty" && Descendants<Button>(page).Any(control => control.Text == "Custom") && !custom)
                {
                    Check(!Descendants<TrackBar>(page).Any() && Descendants<Label>(page).Any(control => control.Name == "DifficultySummary"),
                        $"{location} must show the named profile without custom sliders.");
                }
                else if (page.Text == "Difficulty")
                {
                    var advanced = Descendants<CheckBox>(page).Single(control => control.Name == "AdvancedDifficulty");
                    var tracks = Descendants<TrackBar>(page).ToArray();
                    Check(!advanced.Checked && tracks.Length == 16 && tracks.All(track => !track.Visible),
                        $"{location} must start in the simple view.");
                    advanced.Checked = true;
                    Application.DoEvents();
                    Check(tracks.All(track => track.Visible) && !page.VerticalScroll.Visible && !page.HorizontalScroll.Visible,
                        $"{location} Advanced tuning lost sliders or needs scrolling.");
                    foreach (var control in Descendants<Control>(page).Where(control =>
                        control.Visible && control is (CheckBox or Button or Label or TrackBar or GroupBox)))
                    {
                        CheckVisibleInPage(control, page, location);
                    }
                    advanced.Checked = false;
                    Application.DoEvents();
                }
                foreach (var control in Descendants<Control>(page)
                    .Where(control => control.Visible && control is (CheckBox or Button or NumericUpDown or Label or ComboBox or RadioButton or TrackBar)))
                {
                    var parent = control.Parent!;
                    Check(control.Width > 0 && control.Height > 0 && parent.ClientRectangle.Contains(control.Bounds),
                        $"{location}: {control.Text} at {control.Bounds} exceeds {parent.ClientRectangle}.");
                    if (control is CheckBox or RadioButton)
                        Check(control.Width >= control.GetPreferredSize(System.Drawing.Size.Empty).Width, $"{location}: {control.Text} has clipped text.");
                    if (control is CheckBox { Enabled: false } box && box.GetType().Name == "LauncherCheck")
                        CheckDisabledRepaint(box, location);
                    if (parent is TableLayoutPanel && control is CheckBox or Label or RadioButton)
                        foreach (var sibling in parent.Controls.Cast<Control>().Where(s => s.Visible && s != control))
                            Check(!control.Bounds.IntersectsWith(sibling.Bounds),
                                $"{location}: {control.Text} overlaps {sibling.Text}.");
                }
                if (previews is not null && size == form.MinimumSize)
                {
                    string directory = Directory.CreateDirectory(Path.Combine(previews, profile)).FullName;
                    using var bitmap = new System.Drawing.Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(System.Drawing.Point.Empty, form.Size));
                    bitmap.Save(Path.Combine(directory, page.Text + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
    }

    private static void CheckVisibleInPage(Control control, Control page, string location)
    {
        // A slider may fit its own grid but extend past a containing panel.
        var bounds = control.Parent!.RectangleToScreen(control.Bounds);
        for (Control parent = control.Parent; ; parent = parent.Parent!)
        {
            var area = parent.RectangleToScreen(parent.ClientRectangle);
            Check(area.Contains(bounds),
                $"{location} clipped {control.Name} {control.Text} at {bounds} inside {parent.GetType().Name} {area}.");
            if (parent == page) return;
        }
    }

    private static void CheckDisabledRepaint(CheckBox box, string location)
    {
        if (SystemInformation.HighContrast || box.RightToLeft == RightToLeft.Yes ||
            box.CheckAlign != System.Drawing.ContentAlignment.MiddleLeft || box.Appearance != Appearance.Normal) return;
        // An opaque ButtonBase can inherit pixels from the old layout when the
        // window is resized. A clean DrawToBitmap alone cannot exercise this.
        using var surface = new System.Drawing.Bitmap(box.Width, box.Height);
        using var graphics = System.Drawing.Graphics.FromImage(surface);
        graphics.Clear(System.Drawing.Color.Magenta);
        using var paint = new PaintEventArgs(graphics, box.ClientRectangle);
        box.GetType().GetMethod("OnPaint", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(box, new object[] { paint });
        Check(surface.GetPixel(box.Width - 1, 0).ToArgb() == box.BackColor.ToArgb(),
            $"{location}: disabled {box.Text} retained old pixels behind its caption.");
    }

    private static void CheckZeroDamageWarning(Form form, TabControl tabs, SettingsWorkspace settings)
    {
        var previous = (Hero: settings.Get("fix.PlayerDamageMultiplier"), Enemy: settings.Get("fix.MonsterDamageMultiplier"));
        TabPage Page()
        {
            var page = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Quality of Life");
            tabs.SelectedTab = page;
            form.PerformLayout();
            return page;
        }
        NumericUpDown Value(string name) => Descendants<NumericUpDown>(Page()).Single(number => number.AccessibleName == name);
        Label Warning() => Descendants<Label>(Page()).Single(label => label.Name == "ZeroDamageWarning");
        Value("Hero dmg.").Value = 1;
        Value("Enemy dmg.").Value = 0;
        Check(!Warning().Visible, "Zero enemy damage alone should not trigger an unwinnable fight warning.");
        Value("Hero dmg.").Value = 0;
        Check(Warning().Visible && Warning().Text.Contains("1×") && Warning().Text.Contains("unwinnable"),
            "Zero player damage should show a clear warning and reset advice.");
        string imported = System.Text.Json.JsonSerializer.Serialize(new
        {
            schema = settings.PresetSchema,
            configFiles = new Dictionary<string, string>
            {
                [SettingsCatalog.FixFile] = "[Cheat]\nPlayerDamageMultiplier=0\nMonsterDamageMultiplier=0"
            }
        });
        Value("Hero dmg.").Value = 1;
        Check(!Warning().Visible, "Damage warning did not clear on reset.");
        settings.StagePreset(imported);
        string staged = settings.ExportPreset();
        Call(form, "RebuildPages");
        Check(Warning().Visible && Value("Hero dmg.").Value == 0 && Value("Enemy dmg.").Value == 0,
            "Imported zero-damage settings were silently changed or hidden.");
        Check(settings.ExportPreset() == staged, "Displaying a warning edited the preset.");
        settings.Set("fix.PlayerDamageMultiplier", previous.Hero);
        settings.Set("fix.MonsterDamageMultiplier", previous.Enemy);
        Call(form, "RebuildPages");
        Check(!Warning().Visible && Value("Hero dmg.").Value == 1 && Value("Enemy dmg.").Value == 1,
            "Damage controls did not restore their original defaults.");
    }

    private static void CheckStoryRandomization(Form form, TabControl tabs, SettingsWorkspace settings, string game)
    {
        string original = settings.ExportPreset();
        string prefix = game + ".story.";
        Check(settings.Get(prefix + "Difficulty") == "Original" && !settings.GetBoolean(prefix + "GraduatedExperience"), "Fresh Shuffle defaults changed.");
        var variety = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Variety");
        tabs.SelectedTab = variety;
        var extras = Descendants<CheckBox>(variety).ToArray();
        var traits = extras.Single(box => box.Name == "VariantAbilities");
        Check(extras.Length == 9 && extras.All(x => x.Checked == (x == traits)) && !traits.Enabled,
            "Only the inactive ability preference should start checked.");
        var enemies = extras.Single(box => box.Name == "EnemyVariants");
        var bosses = extras.Single(box => box.Name == "BossVariants");
        enemies.Checked = true;
        Check(traits.Checked && traits.Enabled && settings.GetBoolean(prefix + "VariantAbilities"), "Enemy variants lack abilities by default.");
        traits.Checked = false;
        bosses.Checked = true;
        enemies.Checked = false;
        Check(!traits.Checked && traits.Enabled && !settings.GetBoolean(prefix + "VariantAbilities"), "Boss-only variants lost the opt-out.");
        traits.Checked = true;
        bosses.Checked = false;
        Check(!traits.Enabled && traits.Checked, "Dormant preference changed when the last parent was disabled.");
        Check(!extras.Single(box => box.Name == "IndependentRecruitStats").Enabled, "Independent stats need a starting roll.");
        extras.Single(box => box.Name == "ShuffleRecruitGrowth").Checked = true;
        Check(settings.GetBoolean(prefix + "ShuffleRecruitGrowth"), "Growth setting did not reach the selected game.");
        settings.Set(prefix + "Difficulty", "Custom");
        Call(form, "RebuildPages");
        var rules = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Randomization");
        var difficulty = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Difficulty");
        var chest = Descendants<CheckBox>(rules).Single(box => box.Text == "Shuffle treasure chests");
        var switches = Descendants<CheckBox>(rules).Where(box => box != chest).Concat(Descendants<CheckBox>(difficulty)
            .Where(box => box.Text.StartsWith("Vary ", StringComparison.Ordinal))).ToDictionary(box => box.Text);
        var keys = new[] {
            ("Shuffle regular enemies", "ShuffleEnemies"), ("Shuffle bosses", "ShuffleBosses"),
            ("Vary enemy levels and stats", "ShuffleEnemyStats"), ("Vary boss levels and stats", "ShuffleBossStats"),
            ("Shuffle enemy drops", "ShuffleEnemyDrops"), ("Shuffle drop rarity", "ShuffleDropRarity"),
            ("Shuffle item shop stock", "ShuffleItemShops"), ("Shuffle equipment shop stock", "ShuffleEquipmentShops"),
            ("Randomize shop prices", "ShufflePrices"), ("Starting runes", "ShuffleRecruitRunes"),
            ("Starting equipment", "ShuffleRecruitEquipment"), ("Starting items", "ShuffleRecruitItems"),
            ("Starting stats", "ShuffleRecruitStats"), ("Starting weapon levels", "ShuffleRecruitWeaponLevels") };
        Check(switches.Count == keys.Length && switches.Values.All(box => !box.Checked), "Story shuffles must be opt-in on an existing installation.");
        foreach (var (label, key) in keys)
        {
            switches[label].Checked = true;
            Check(settings.GetBoolean(prefix + key), label + " did not set the matching " + game + " story rule.");
        }
        var xp = Descendants<ComboBox>(rules).Single(box => box.AccessibleName == "Battle experience multiplier");
        var potch = Descendants<ComboBox>(rules).Single(box => box.AccessibleName == "Battle potch multiplier");
        Check(xp.SelectedIndex == 0 && potch.SelectedIndex == 0, "Legacy stories should retain their original reward multipliers.");
        xp.SelectedIndex = 3;
        potch.SelectedIndex = 2;
        bool originalChest = chest.Checked;
        chest.Checked = !originalChest;
        Check(settings.Validate().Count == 0 && settings.GetBoolean(prefix + "PermanentRosterLosses"),
            "The selected Shuffle profile lost Permanent Death.");
        settings.SaveChanges();
        var persisted = IniDocument.Parse(File.ReadAllText(Path.Combine(settings.ConfigDirectory, game == "s1" ? SettingsCatalog.S1File : SettingsCatalog.S2File)));
        Check(keys.All(pair => persisted.Get("StoryRandomizer", pair.Item2) == "true")
            && persisted.Get("StoryRandomizer", "ExperienceMultiplier") == "4" && persisted.Get("StoryRandomizer", "PotchMultiplier") == "3"
            && persisted.Get("Treasure", "ShuffleChests") == (originalChest ? "false" : "true")
            && persisted.Get("StoryRandomizer", "PermanentRosterLosses") == "true", "Story settings did not reach the ordinary game config.");
        settings.StagePreset(original);
        settings.SaveChanges();
        Check(keys.All(pair => !settings.GetBoolean(prefix + pair.Item2)) && settings.Get(prefix + "PotchMultiplier") == "1"
            && settings.GetBoolean(game + ".chests") == originalChest
            && settings.GetBoolean(prefix + "PermanentRosterLosses"), "A preset exported from an older, unconfigured install did not reset the story options.");

    }

    private static void CheckStoryDifficulty(Form form, TabControl tabs, SettingsWorkspace story, string game)
    {
        string prefix = game + ".story.";
        string file = game == "s1" ? SettingsCatalog.S1File : SettingsCatalog.S2File;
        string original = story.ExportPreset();
        TabPage Page() => tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Difficulty");
        TrackBar Slider(string key) => Descendants<TrackBar>(Page()).Single(track => track.Name == key);
        void Preset(string name)
        {
            tabs.SelectedTab = Page();
            var button = Descendants<Button>(Page()).Single(control => control.Text == name);
            typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(button, [EventArgs.Empty]);
            Check(tabs.SelectedTab == Page() && story.GetBoolean(prefix + "PermanentRosterLosses"),
                "The Difficulty preset lost the selected page or Permanent Death.");
        }
        var size = form.Size;
        form.Size = form.MinimumSize;
        form.PerformLayout();
        tabs.SelectedTab = Page();
        Check(!Descendants<Button>(Page()).Any(button => button.Text == "Near Vanilla") &&
            Descendants<TrackBar>(Page()).All(track => !track.Enabled),
            "A fresh Shuffle profile exposed Seven Seals rules or active tuning.");
        Preset("Hard");
        Check(story.Get(prefix + "Difficulty") == "Hard" && Descendants<Label>(Page()).Any(label => label.Text.Contains("105–115%")), "Hard did not show the new Shuffle ranges.");
        Check(!Descendants<Label>(Page()).Any(label => label.Text.Contains("Physical power +")),
            "Permanent Death advertised standard Shuffle power bonuses.");
        Preset("Expert");
        Check(story.Get(prefix + "Difficulty") == "Expert" && Descendants<Label>(Page()).Any(label => label.Text.Contains("120–130%")), "Expert boss range missing.");
        Preset("Custom");
        Descendants<CheckBox>(Page()).Single(box => box.Name == "AdvancedDifficulty").Checked = true;
        Check(Descendants<TrackBar>(Page()).Count() == 16 && Descendants<TrackBar>(Page()).All(track =>
            track.Parent!.ClientRectangle.Contains(track.Bounds)), "Shuffle sliders do not fit the minimum-size launcher.");
        form.Size = size;
        Preset("Relaxed");
        Check(Slider("EnemyStatMin").Value == 65 && Slider("BossLevelMax").Value == 85, "The Relaxed preset did not refresh the sliders.");
        Preset("Challenge");
        Check(Slider("BossStatMax").Value == 165 && Slider("BossLevelMax").Value == 99 &&
            !story.ChallengeWeaponLock && Descendants<CheckBox>(tabs).Single(box => box.Text == "Starting weapon levels").Enabled &&
            Descendants<GroupBox>(Page()).Count(box => box.Text.EndsWith(" · inactive", StringComparison.Ordinal)) == 2 &&
            Descendants<Label>(Page()).Any(label => label.Text.Contains("Presets leave variation switches unchanged")),
            "The Challenge preset did not explain that both Shuffle groups are inactive.");
        Preset("Standard");
        Check(Slider("BossStatMax").Value == 115 && Slider("EnemyStatMin").Value == 85 &&
            !Slider("BossAdaptiveLevelMin").Enabled && !story.GetBoolean(prefix + "ShuffleBossStats"),
            "Standard did not restore Shuffle defaults or changed the variation switch.");
        Descendants<CheckBox>(Page()).Single(box => box.Text == "Vary boss levels and stats").Checked = true;
        Check(Slider("BossLevelMin").Enabled && !Slider("BossAdaptiveLevelMin").Enabled && !Slider("EnemyLevelMin").Enabled,
            "Inactive Shuffle groups or offsets stayed enabled.");
        Descendants<CheckBox>(Page()).Single(box => box.Text == "Adapt bosses").Checked = true;
        Check(Slider("BossAdaptiveLevelMin").Enabled, "Boss adaptation did not enable its offsets.");
        Slider("BossLevelMin").Value = 14;
        Slider("BossLevelMax").Value = 81;
        Slider("BossStatMax").Value = 255;
        Slider("BossAdaptiveLevelMin").Value = -9;
        Check(Descendants<GroupBox>(Page()).Any(box => box.Text == "Bosses · active") &&
            Descendants<GroupBox>(Page()).Any(box => box.Text == "Ordinary enemies · inactive"),
            "The Shuffle difficulty indicators did not follow their own variation switches.");
        string picked = story.ExportPreset();
        story.SaveChanges();
        var written = IniDocument.Parse(File.ReadAllText(Path.Combine(story.ConfigDirectory, file)));
        Check(written.Get("StoryRandomizer", "BossLevelMin") == "14" && written.Get("StoryRandomizer", "BossLevelMax") == "81" &&
            written.Get("StoryRandomizer", "BossStatMax") == "255" && written.Get("StoryRandomizer", "BossAdaptiveLevelMin") == "-9" &&
            written.Get("StoryRandomizer", "BossAdaptive") == "true" && written.Get("StoryRandomizer", "ShuffleBossStats") == "true" &&
            !story.GetBoolean(prefix + "EnemyAdaptive"), "Shuffle difficulty did not persist independently.");
        var reopened = SettingsWorkspace.LoadProfile(story.Campaign!, () => false);
        string otherGame = game == "s1" ? "s2" : "s1";
        Check(reopened.Get(prefix + "BossLevelMax") == "81" && reopened.GetBoolean(prefix + "BossAdaptive") &&
            reopened.Get(otherGame + ".story.BossLevelMax") == "99", "Reopening the profile changed an independent game setting.");
        story.Set(prefix + "BossLevelMin", "90");
        Check(story.Validate().Any(error => error.Contains("boss difficulty", StringComparison.Ordinal)),
            "The advanced settings accepted an inverted boss range.");
        story.StagePreset(original);
        story.StagePreset(picked);
        Check(story.Get(prefix + "BossStatMax") == "255" && story.Get(prefix + "BossAdaptiveLevelMin") == "-9",
            "The profile preset lost custom difficulty values.");
        story.StagePreset(original);
        story.SaveChanges();
        Call(form, "RebuildPages");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckRewardAlignment(TabControl tabs)
    {
        var rewards = Descendants<GroupBox>(tabs).Single(group => group.Text == "Battle rewards");
        foreach (string name in new[] { "Experience", "Potch" })
        {
            var label = Descendants<Label>(rewards).Single(control => control.Text == name);
            var choice = Descendants<ComboBox>(rewards).Single(control => control.AccessibleName == "Battle " + name.ToLowerInvariant() + " multiplier");
            int labelCenter = label.Top + label.Height / 2;
            int choiceCenter = choice.Top + choice.Height / 2;
            Check(label.Parent == choice.Parent && label.Right <= choice.Left && Math.Abs(labelCenter - choiceCenter) <= 2,
                name + " must line up with its multiplier.");
        }
    }

    private static T Field<T>(Form form, string name) =>
        (T)form.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

    private static void Call(Form form, string name, params object?[] arguments)
    {
        try { form.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, arguments); }
        catch (TargetInvocationException error) { throw error.InnerException ?? error; }
    }

    private static IEnumerable<T> Descendants<T>(Control root) where T : Control
    {
        foreach (Control control in root.Controls)
        {
            if (control is T match) yield return match;
            foreach (var descendant in Descendants<T>(control)) yield return descendant;
        }
    }

    private static ComboBox WeaponChoice(TabControl tabs) => Descendants<ComboBox>(
        Descendants<GroupBox>(tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters"))
            .Single(group => group.Text.StartsWith("Joining weapon level", StringComparison.Ordinal))).Single();

    private static ComboBox EquipmentChoice(TabControl tabs) => Descendants<ComboBox>(
        Descendants<GroupBox>(tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Characters"))
            .Single(group => group.Text.StartsWith("Joining inventory & equipment", StringComparison.Ordinal))).Single();

    private static string SelectedWeaponPolicy(ComboBox choice) => choice.SelectedItem is KeyValuePair<string, string> selected
        ? selected.Key : throw new InvalidOperationException("The joining weapon policy has no selected value.");

    private static void EditCell(DataGridView grid, DataGridViewRow row, string value)
    {
        row.Cells[3].Value = value;
        typeof(DataGridView).GetMethod("OnCellEndEdit", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(grid, new object[] { new DataGridViewCellEventArgs(3, row.Index) });
    }
}
