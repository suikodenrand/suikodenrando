using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm : Form
{
    private const string AppTitle = "Stars of Destiny Launcher";
    private const string DiscordInvite = "https://discord.gg/NbjPpcG3Cb";
    private const string KoFiPage = "https://ko-fi.com/agilen";
#if SOD_PLAYTEST
    private const string BuildLabel = " · Private playtest P1";
#else
    private const string BuildLabel = "";
#endif
    private static readonly string VersionedTitle = AppTitle + " " + typeof(MainForm).Assembly.GetName().Version?.ToString(3) + BuildLabel;
    private static readonly Color Navy = Color.FromArgb(14, 43, 69);
    private static readonly Color Muted = Color.FromArgb(84, 94, 105);
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly TextBox _seed = new() { Dock = DockStyle.Fill, MaxLength = 128 };
    private readonly ComboBox _game = new AppComboBox() { Dock = DockStyle.Fill };
    private readonly Label _installation = new() { Dock = DockStyle.Fill, AutoSize = false, ForeColor = Muted };
    private readonly Label _status = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Muted };
    private readonly Label _running = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TabControl _tabs = new LauncherTabs() { Dock = DockStyle.Fill, Padding = new Point(7, 7) };
    private readonly Button _apply = Button("Apply settings");
    private readonly Button _directLaunch = Button("Launch EXE…");
    private readonly Button _launch = Button("Save && launch game");
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    private readonly Action<ProcessStartInfo> _openWithShell;
    private readonly string? _openWorldProfile;
    private string? _gameFolder;
    private SettingsWorkspace? _worldWorkspace;
    private SettingsWorkspace? _workspace;
    private DataGridView? _advanced;
    private bool _loading;
    private bool _wasAdvanced;
    private string GameId => _game.SelectedIndex == 1 ? "s2" : "s1";
    private string GameName => _game.SelectedIndex == 1 ? "Suikoden II" : "Suikoden I";

    internal MainForm(string? gameFolder, string? openWorldProfile = null, bool startOpenWorld = false)
        : this(gameFolder, info => Process.Start(info)?.Dispose(), openWorldProfile, startOpenWorld) { }

    private MainForm(string? gameFolder, Action<ProcessStartInfo> openWithShell)
        : this(gameFolder, openWithShell, null, false) { }

    private MainForm(string? gameFolder, Action<ProcessStartInfo> openWithShell, string? openWorldProfile, bool startOpenWorld, string? profilePreferenceDirectory = null)
    {
        _openWithShell = openWithShell;
        _openWorldProfile = openWorldProfile;
        _profilePreferenceDirectory = profilePreferenceDirectory ?? OpenWorldSelection.PreferenceDirectory;
        Text = VersionedTitle;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(244, 245, 247);
        ClientSize = new Size(1180, 860);
        MinimumSize = new Size(1020, 750);
        StartPosition = FormStartPosition.CenterScreen;
        using (var emblem = typeof(MainForm).Assembly.GetManifestResourceStream("StarsOfDestiny.Emblem.ico")!)
            Icon = new Icon(emblem);
        KeyPreview = true;

        var shell = Grid(1, 4);
        shell.Padding = new Padding(12, 0, 12, 10);
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 85));
        shell.Controls.Add(BuildHeader(), 0, 0);
        shell.Controls.Add(BuildTop(), 0, 1);
        shell.Controls.Add(_tabs, 0, 2);
        shell.Controls.Add(BuildFooter(), 0, 3);
        Controls.Add(shell);
        RegisterSettingTips(this);
        Disposed += (_, _) => _settingTips.Dispose();

        _game.Items.AddRange(new object[] { "Suikoden I", "Suikoden II" });
        _game.SelectedIndex = 0;
        ChooseGame(startOpenWorld ? PlayMode.OpenWorld : PlayMode.Shuffle);
        _game.SelectedIndexChanged += (_, _) => ChooseGame();
        _mode.SelectedIndexChanged += (_, _) =>
        {
            if (_changingGame) return;
            _lastMode[GameNumber] = Mode;
            SelectCampaign();
        };
        ApplyTheme();
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _workspace is null) return;
            bool advanced = _tabs.SelectedTab?.Text == "Advanced";
            if (advanced) RefreshAdvancedValues();
            else if (_wasAdvanced) RebuildPages();
            _wasAdvanced = advanced;
        };
        _seed.TextChanged += (_, _) => Set(GameId + ".seed", _seed.Text);
        _apply.Click += (_, _) => ApplySettings(false);
        _launch.Click += (_, _) => ApplySettings(true);
        _directLaunch.AccessibleDescription = "Save settings and start Suikoden directly from its executable.";
        _directLaunch.Click += (_, _) => ApplySettingsOrLaunch(true, direct: true);
        KeyDown += (_, e) =>
        {
            if (_editor != null) return;
            if (e.Control && e.KeyCode == Keys.S) { ApplySettings(false); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.F5) { LoadInstallation(_folder.Text); e.SuppressKeyPress = true; }
        };
        FormClosing += (_, e) =>
        {
            if (_editor != null) { _editor.Close(); if (_editor != null) { e.Cancel = true; return; } }
            if (!CanDiscard()) e.Cancel = true;
        };
        _timer.Tick += (_, _) => { RefreshStatus(); CheckIncidents(); };
        _timer.Start();
        _folder.Text = gameFolder ?? ReadPreferredFolder() ?? GameInstallation.DetectGameFolder() ?? "";
        Shown += (_, _) =>
        {
            if (string.IsNullOrEmpty(_folder.Text))
            {
                _status.Text = "No game installation found. Use Launch EXE or Game folder to locate it.";
                RefreshStatus();
            }
            else LoadInstallation(_folder.Text);
            CheckIncidents();
        };
        // Verify any pending Setup receipt only after Shown has selected the installation.
        ConfigureUpdates();
    }

    private void LoadInstallation(string folder)
    {
        if (!CanDiscard()) return;
        try
        {
            if (!File.Exists(Path.Combine(folder, "Suikoden I and II HD Remaster.exe")))
                throw new DirectoryNotFoundException("Choose the folder containing Suikoden I and II HD Remaster.exe.");
            _gameFolder = Path.GetFullPath(folder);
            if (!SettingsWorkspace.GameIsRunning()) CampaignProfile.CreateFolders(folder);
            _worldWorkspace = null;
            _openProfiles.Clear();
            _selections.Clear();
            _folder.Text = _gameFolder;
            if (_legacyNuzlocke && !new CampaignProfile(_gameFolder, GameNumber, PlayMode.Nuzlocke).HasLegacyNuzlocke)
                ChooseGame();
            else SelectCampaign();
        }
        catch (Exception error) { ShowError(error); }
    }

    private void SelectCampaign()
    {
        _profileButton.Visible = Mode == PlayMode.OpenWorld && _gameFolder is not null;
        _legacySaves.Visible = _gameFolder is not null &&
            new CampaignProfile(_gameFolder, GameNumber, PlayMode.Nuzlocke).HasLegacyNuzlocke;
        _legacySaves.Text = _legacyNuzlocke ? "Return to campaigns" : "Legacy Nuzlocke saves";
        if (_gameFolder is null) return;
        try
        {
            _advanced?.EndEdit();
            string game = _gameFolder;
            if (Mode == PlayMode.OpenWorld)
            {
                if (_worldWorkspace is null) _worldWorkspace = OpenProfile(game, ReadProfileChoice(game));
                else if (!_worldWorkspace.IsDirty) _worldWorkspace.Reload();
                _workspace = _worldWorkspace;
            }
            else
            {
                var selected = new CampaignProfile(game, GameNumber, Mode);
                if (!_openProfiles.TryGetValue(selected.Root, out _workspace))
                    _openProfiles[selected.Root] = _workspace = SettingsWorkspace.LoadProfile(selected);
                else if (!_workspace.IsDirty) _workspace.Reload();
            }
            var profile = _workspace.Campaign!;
            if (!_selections.TryGetValue(profile.Root, out _plugins) || !_plugins.IsDirty)
                _selections[profile.Root] = _plugins = new ProfilePlugins(profile);
            RebuildPages();
            _status.Text = Mode == PlayMode.Vanilla ? "No mods will load. Normal Steam saves remain available." :
                Mode == PlayMode.PluginsOnly ? "Normal Steam saves. Selected plugins and quality-of-life options apply." :
                _legacyNuzlocke ? $"Choose {GameName} on the title screen, then load your legacy save." :
                $"Choose {GameName} on the title screen. This profile has separate save slots and settings.";
        }
        catch (Exception error)
        {
            _workspace = null;
            _advanced = null;
            _settingTips.RemoveAll();
            _refreshChallengeWeapon = null;
            _difficultyXp = null;
            while (_tabs.TabPages.Count > 0) { var tab = _tabs.TabPages[0]; _tabs.TabPages.Remove(tab); tab.Dispose(); }
            RegisterSettingTips(this);
            RefreshStatus();
            ShowError(error);
        }
    }

    private void RebuildPages()
    {
        if (_workspace is null) return;
        bool openWorld = _workspace.OpenWorld is not null;
        bool wasOpenWorld = _tabs.TabPages.Count > 0 && _tabs.TabPages[0].Text == "Open World";
        string? selected = wasOpenWorld == openWorld ? _tabs.SelectedTab?.Text : null;
        _loading = true;
        try
        {
            _settingTips.RemoveAll();
            while (_tabs.TabPages.Count > 0) { var tab = _tabs.TabPages[0]; _tabs.TabPages.Remove(tab); tab.Dispose(); }
            _advanced = null;
            bool randomized = Profile!.Randomized;
            _seed.Text = randomized ? Get(GameId + ".seed") : "";
            _seed.Enabled = _presets.Enabled = _newSeed.Enabled = randomized;
            _launch.Text = Mode switch
            {
                PlayMode.Vanilla => "Launch vanilla",
                PlayMode.PluginsOnly => "Launch with plugins",
                PlayMode.Nuzlocke => "Launch legacy saves",
                _ => "Save && launch game"
            };
            _apply.Visible = Mode != PlayMode.Vanilla;
            _profileFolder.Enabled = _log.Enabled = _config.Enabled = Mode != PlayMode.Vanilla;
            _bindingButton.Enabled = randomized;
            if (Mode == PlayMode.Vanilla) AddPage("Vanilla", BuildVanilla());
            else if (Mode == PlayMode.PluginsOnly)
            {
                AddPage("Plugins", BuildPluginPage(), fitContent: true);
                AddPage("Quality of Life", BuildQualityOfLife(), fitContent: true);
                AddPage("Display & Sound", BuildDisplay(), fitContent: true);
            }
            else if (openWorld)
            {
                AddPage("Open World", BuildOpenWorld(), fitContent: true);
                AddPage("Randomization", BuildRandomization(openWorld: true), fitContent: true);
                if (_workspace.OpenWorld?.IsLiberation == false)
                {
                    AddPage("Variety", BuildVariety("world."), fitContent: true);
                    AddPage("Difficulty", BuildEncounterDifficulty());
                }
                AddPage("Tracker", BuildTracker(), fitContent: true);
            }
            else
            {
                AddPage("Characters", BuildCharacters(), fitContent: true);
                AddPage("Randomization", BuildRandomization(openWorld: false), fitContent: true);
                if (Mode == PlayMode.Shuffle)
                {
                    AddPage("Variety", BuildVariety(GameId + ".story."), fitContent: true);
                    AddPage("Difficulty", BuildEncounterDifficulty(GameId + ".story."));
                }
            }
            if (randomized)
            {
                AddPage("Battle", BuildBattle(), fitContent: true);
                AddPage("Quality of Life", BuildQualityOfLife(), fitContent: true);
                AddPage("Display & Sound", BuildDisplay(), fitContent: true);
                AddPage("Dialogue & UI", BuildInterface(), fitContent: true);
                AddPage("Plugins", BuildPluginPage(), fitContent: true);
                AddPage("Advanced", BuildAdvanced());
            }
            ApplyTheme();
            _tabs.SelectedTab = _tabs.TabPages.Cast<TabPage>().FirstOrDefault(tab => tab.Text == selected) ?? _tabs.TabPages[0];
            _wasAdvanced = _tabs.SelectedTab?.Text == "Advanced";
            RegisterSettingTips(this);
        }
        finally { _loading = false; }
        RefreshStatus();
    }

    private Control BuildCharacters()
    {
        var page = SettingsGrid(2, 2);
        var left = SettingsGrid(1, 2);
        var right = SettingsGrid(1, 2);
        var note = SettingsNote(_legacyNuzlocke
            ? "Existing Nuzlocke saves load with their own rules. For a new campaign, return to Shuffle and enable Permanent Death."
            : Mode == PlayMode.Shuffle ? "Choose settings for new games and rebuilt copies. Loading a campaign restores its saved rules."
            : "These settings apply to new games. Loading a campaign restores its saved rules.", 790);
        page.Controls.Add(note, 0, 0);
        page.SetColumnSpan(note, 2);
        page.Controls.Add(left, 0, 1);
        page.Controls.Add(right, 1, 1);
        var modeGroup = SettingsGroup("Character randomization");
        var startChoice = Choice(GameId + ".start", "New game starts",
            GameId == "s1" ? new[] { "Opening", "BeforeViktor" } : new[] { "Opening", "ViktorCamp" }, ShuffleLabels.Start);
        const string beforeViktor = "Skip the opening and start just before you meet Viktor.";
        var startNote = SettingsNote(GameId == "s1" ? beforeViktor : "Skip the opening and start in the camp storage room before Pohl's chores.", 385);
        var modes = SettingsGrid(1, Mode == PlayMode.Shuffle ? 6 : 2);
        modes.Controls.Add(CompactCheck("shared.enabled", "Enable Stars of Destiny"));
        if (Mode != PlayMode.Shuffle)
            modes.Controls.Add(SettingsNote("Leave this on to play your campaign.", 385));
        if (Mode == PlayMode.Shuffle)
        {
            var permanent = CompactCheck(GameId + ".story." + StoryRandomizerRules.PermanentLossesKey, "Permanent Death");
            var hero = CompactCheck(GameId + ".includeHero", GameId == "s1" ? "Include Tir in character shuffle" : "Include Riou in character shuffle");
            bool firstGame = GameId == "s1";
            void ShowStart()
            {
                if (permanent.Checked) hero.Checked = false;
                hero.Enabled = !permanent.Checked;
                if (!firstGame) return;
                startChoice.Visible = !permanent.Checked;
                startChoice.Enabled = !permanent.Checked;
                startNote.Text = permanent.Checked
                    ? "Toran Castle · After the Zombie Dragon and castle naming. Six level 18 fighters, level 5 weapons and no Fallen. Joining settings apply to later recruits."
                    : beforeViktor;
            }
            ShowStart();
            permanent.CheckedChanged += (_, _) => ShowStart();
            modes.Controls.Add(permanent);
            modes.Controls.Add(hero);
            modes.Controls.Add(CompactCheck(GameId + ".story.UseHeroBaseStats", "Use replacement base stats on rebuild"));
            modes.Controls.Add(CompactCheck(GameId + ".story.ShuffleHeroStats", "Shuffle protagonist stats"));
            modes.Controls.Add(SettingsNote(GameId == "s1"
                ? "Permanent Death uses separate saves and starts at Toran Castle. Tir keeps his role. F6 lists the Fallen."
                : "Permanent Death uses separate saves. Riou keeps his role. F6 lists the Fallen outside the party and Convoy.", 385));
        }
        modeGroup.Controls.Add(modes);
        left.Controls.Add(modeGroup, 0, 0);

        var start = SettingsGroup("Starting point");
        var startFields = SettingsGrid(1, 2);
        startFields.Controls.Add(startChoice);
        startFields.Controls.Add(startNote);
        start.Controls.Add(startFields);
        right.Controls.Add(start, 0, 0);
        var weapons = SettingsGroup("Joining weapon level");
        var weaponFields = SettingsGrid(1, 2);
        string defaultWeapon = GameId == "s1" ? "TirVariance" : "RiouVariance";
        var weaponChoices = new List<KeyValuePair<string, string>>
        {
            new(defaultWeapon, ShuffleLabels.Weapon(defaultWeapon) + " (default)"),
            new("MatchRole", ShuffleLabels.Weapon("MatchRole")),
            new("Level1", ShuffleLabels.Weapon("Level1"))
        };
        var weaponLevel = new AppComboBox { Dock = DockStyle.Top, DisplayMember = "Value" };
        var weaponVersion = GameId == "s1" ? new Version(0, 8, 14) : GameInstallation.RiouJoiningWeaponMinimumVersion;
        if (!SupportsHost(weaponVersion))
        {
            weaponLevel.Enabled = false;
            weapons.Text += " (requires plug-in " + weaponVersion + ")";
        }
        weaponLevel.Items.AddRange(weaponChoices.Cast<object>().ToArray());
        weaponLevel.SelectedItem = weaponChoices.FirstOrDefault(choice => choice.Key == Get(GameId + ".joiningWeaponLevel"));
        weaponLevel.SelectedIndexChanged += (_, _) =>
        {
            if (weaponLevel.SelectedItem is KeyValuePair<string, string> choice)
                Set(GameId + ".joiningWeaponLevel", choice.Key);
        };
        Tip(weaponLevel, SettingTip(GameId + ".joiningWeaponLevel"));
        weaponFields.Controls.Add(weaponLevel);
        weaponFields.Controls.Add(SettingsNote(GameId == "s1"
            ? "Tir ±3 uses his current weapon level with a seeded offset from −3 to +3 when a character first joins. The policy is saved per campaign."
            : "Riou ±3 uses his current weapon level with a seeded offset from −3 to +3 when a character first joins. The policy is saved per campaign.", 385));
        weapons.Controls.Add(weaponFields);
        left.Controls.Add(weapons, 0, 1);
        var equipment = SettingsGroup("Joining inventory & equipment");
        var equipmentFields = SettingsGrid(1, 2);
        var equipmentChoices = new[]
        {
            new KeyValuePair<string, string>("MatchRole", ShuffleLabels.Equipment("MatchRole") + " (default)"),
            new KeyValuePair<string, string>("Donor", ShuffleLabels.Equipment("Donor"))
        };
        var equipmentChoice = new AppComboBox { Dock = DockStyle.Top, DisplayMember = "Value" };
        if (!SupportsHost(GameInstallation.JoiningEquipmentMinimumVersion))
        {
            equipmentChoice.Enabled = false;
            equipment.Text += " (requires plug-in " + GameInstallation.JoiningEquipmentMinimumVersion + ")";
        }
        equipmentChoice.Items.AddRange(equipmentChoices.Cast<object>().ToArray());
        equipmentChoice.SelectedItem = equipmentChoices.FirstOrDefault(choice => choice.Key == Get(GameId + ".joiningEquipment"));
        equipmentChoice.SelectedIndexChanged += (_, _) =>
        {
            if (equipmentChoice.SelectedItem is KeyValuePair<string, string> choice)
                Set(GameId + ".joiningEquipment", choice.Key);
        };
        Tip(equipmentChoice, SettingTip(GameId + ".joiningEquipment"));
        equipmentFields.Controls.Add(equipmentChoice);
        equipmentFields.Controls.Add(SettingsNote("At first join, receive the original role's inventory and equipped gear, with comparable wearable replacements where needed. Saved campaigns keep their policy.", 385));
        equipment.Controls.Add(equipmentFields);
        right.Controls.Add(equipment, 0, 1);
        return page;
    }

    private string Get(string id) => _workspace!.Get(id);
    private void Set(string id, string value)
    {
        if (_loading || _workspace is null) return;
        var setting = SettingsCatalog.Find(id);
        _workspace.StageValue(setting, value);
        _status.Text = "Unsaved settings. Apply them before starting the game.";
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        _directLaunch.Enabled = _workspace?.IsGameRunning != true;
        if (_workspace is null)
        {
            _apply.Enabled = false;
            _launch.Enabled = CampaignProfile.FindSteamExecutable() is null;
            return;
        }
        bool running = _workspace.IsGameRunning;
        bool dirty = _workspace.IsDirty || _plugins?.IsDirty == true;
        Text = VersionedTitle + (dirty ? " *" : "");
        _running.Text = running ? "Game running · close it to apply changes" : dirty ? "Unsaved changes" : "Ready to play";
        _running.ForeColor = running || dirty ? Palette.Emphasis : Palette.Success;
        _apply.Enabled = _launch.Enabled = !running;
        _installation.Text = Mode == PlayMode.Vanilla ? "Steam   /   " + _folder.Text : Profile!.Root;
    }

    private void ApplySettings(bool launch) => ApplySettingsOrLaunch(launch, direct: false);

    private void ApplySettingsOrLaunch(bool launch, bool direct)
    {
        try
        {
            _advanced?.EndEdit();
            string? gameExe = null;
            if (launch && (direct || CampaignProfile.FindSteamExecutable() is null))
            {
                using var picker = new OpenFileDialog
                {
                    Title = "Locate the Suikoden I and II HD Remaster executable",
                    Filter = "Suikoden I and II HD Remaster|" + GameInstallation.GameExeName,
                    FileName = GameInstallation.GameExeName,
                    InitialDirectory = _gameFolder ?? AppContext.BaseDirectory,
                    CheckFileExists = true
                };
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                gameExe = picker.FileName;
                if (!string.Equals(Path.GetFileName(gameExe), GameInstallation.GameExeName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Choose " + GameInstallation.GameExeName + ".");
                string folder = Path.GetDirectoryName(gameExe)!;
                if (!string.Equals(folder, _gameFolder, StringComparison.OrdinalIgnoreCase)) LoadInstallation(folder);
                if (!string.Equals(folder, _workspace?.GameFolder, StringComparison.OrdinalIgnoreCase)) return;
            }
            if (_workspace is null) return;
            var profile = Profile!;
            var selection = _plugins!;
            if (profile.Mode != PlayMode.Vanilla)
            {
                if (profile.Randomized) _workspace.PrepareTreasureSettingsForApply();
                selection = _workspace.SaveForPlay(selection, RebuildPages, launch);
                profile = selection.Profile;
                _status.Text = $"{profile.GameName} · {profile.Label} settings saved.";
            }
            try
            {
                string path = OpenWorldSelection.PreferencesPath(AppContext.BaseDirectory);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(new { gameFolder = _workspace.GameFolder }));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { _status.Text += " The launcher could not remember this folder."; }
            RefreshStatus();
            if (launch)
            {
                PreserveRun(profile);
                profile.Launch(selection, gameExe);
                _status.Text = TrackerApp.TryAutoOpen(_workspace, _profilePreferenceDirectory, _openWithShell)
                    ?? $"Starting {profile.GameName} · {profile.Label} {(gameExe is null ? "through Steam" : "from the game EXE")}.";
            }
        }
        catch (Exception error) { ShowError(error); }
    }

    private bool CanDiscard() => (!_selections.Values.Any(item => item.IsDirty) && !_openProfiles.Values.Any(profile => profile.IsDirty)) || MessageBox.Show(this,
        "Discard the unsaved launcher changes?", AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    private void ShowError(Exception error) { if (Previewing) throw new InvalidOperationException("Could not display the preview.", error); _status.Text = error.Message; MessageBox.Show(this, error.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    private void OpenPath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        OpenInDefaultApp(path);
    }
    private LinkLabel HeaderLink(string text, string description, string address)
    {
        var link = new LinkLabel
        {
            Text = text,
            AccessibleDescription = description,
            Dock = DockStyle.Right,
            Width = 120,
            TextAlign = ContentAlignment.MiddleCenter,
            TabStop = true,
            LinkColor = Color.White,
            ActiveLinkColor = Color.Gold
        };
        link.LinkClicked += (_, _) => OpenInDefaultApp(address);
        return link;
    }
    private void OpenInDefaultApp(string target)
    {
        try { _openWithShell(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception error) { ShowError(new InvalidOperationException($"Windows could not open {target}.\n\n{error.Message}", error)); }
    }
    private static string? ReadPreferredFolder() => OpenWorldSelection.PreferredGame(AppContext.BaseDirectory);

    private void AddPage(string title, Control control, bool fitContent = false)
    {
        var page = new TabPage(title) { BackColor = BackColor, Padding = new Padding(8), AutoScroll = true };
        control.Dock = fitContent ? DockStyle.Top : DockStyle.Fill;
        page.Controls.Add(control);
        _tabs.TabPages.Add(page);
    }
    private CheckBox Check(string id, string label)
    {
        var control = new LauncherCheck { Text = label, AutoSize = true, Checked = bool.TryParse(Get(id), out bool value) && value, Margin = new Padding(4, 7, 4, 5) };
        if (id is "shared.enabled" or "s1.treasureEnabled")
        {
            if (!SupportsHost(new Version(0, 11, 1)))
            {
                control.Enabled = false;
                control.Text += " (requires plug-in 0.11.1)";
            }
        }
        control.CheckedChanged += (_, _) => Set(id, control.Checked ? "true" : "false");
        return Tip(control, SettingTip(id));
    }
    private bool SupportsHost(Version minimum)
    {
        string? installed = GameInstallation.Inspect(_workspace!.GameFolder).HostVersion;
        return Version.TryParse(installed, out var version) && version >= minimum;
    }
    private string ChoiceValue(string id)
    {
        // A hand-edited INI can spell 16 as 016. Match the number without rewriting the file.
        string value = Get(id);
        return SettingsCatalog.Find(id).Kind == SettingKind.Integer &&
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            ? number.ToString(CultureInfo.InvariantCulture) : value;
    }

    private Control Choice(string id, string label, string[] choices, Func<string, string>? display = null)
    {
        var row = Grid(2, 1);
        row.Height = 33;
        row.Dock = DockStyle.Top;
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        var combo = new AppComboBox { Dock = DockStyle.Fill };
        string current = ChoiceValue(id);
        combo.Items.AddRange(display == null ? choices : choices.Select(display).ToArray());
        combo.SelectedIndex = Array.FindIndex(choices, option => string.Equals(option, current, StringComparison.OrdinalIgnoreCase));
        combo.SelectedIndexChanged += (_, _) => { if (combo.SelectedIndex >= 0) Set(id, choices[combo.SelectedIndex]); };
        string help = SettingTip(id);
        combo.AccessibleName = label;
        row.Controls.Add(Tip(TextLabel(label), help), 0, 0);
        row.Controls.Add(Tip(combo, help), 1, 0);
        return row;
    }
    private Control Number(string id, string label, decimal minimum, decimal maximum, int decimals = 0)
    {
        var row = Grid(2, 1);
        row.Height = 34;
        row.Dock = DockStyle.Top;
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        decimal.TryParse(Get(id), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value);
        var number = new NumericUpDown
        {
            Dock = DockStyle.Fill,
            Minimum = minimum,
            Maximum = maximum,
            DecimalPlaces = decimals,
            Increment = decimals == 0 ? 1 : 0.1m,
            Value = Math.Clamp(value, minimum, maximum)
        };
        number.ValueChanged += (_, _) => Set(id, number.Value.ToString(CultureInfo.InvariantCulture));
        string help = SettingTip(id);
        number.AccessibleName = label;
        row.Controls.Add(Tip(TextLabel(label), help), 0, 0);
        row.Controls.Add(Tip(number, help), 1, 0);
        return row;
    }
    private static TableLayoutPanel Grid(int columns, int rows) => new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty };
    private static GroupBox Group(string title) => new LauncherGroup() { Text = title, Dock = DockStyle.Fill, Padding = new Padding(12, 20, 12, 10), Margin = new Padding(0, 0, 8, 8) };
    private static Label TextLabel(string text) => new() { Text = text, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private static Label Note(string text) => new() { Text = text, ForeColor = Muted, Height = 48, Width = 470, Dock = DockStyle.Top, Margin = new Padding(4, 4, 4, 8) };
    private static Button Button(string title) => new() { Text = title, AutoSize = true, Height = 29, Padding = new Padding(5, 0, 5, 0), Margin = new Padding(2, 0, 4, 3) };
    private static FlowLayoutPanel Buttons(params Button[] buttons)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, AutoSize = true };
        panel.Controls.AddRange(buttons);
        return panel;
    }

    private sealed class AppComboBox : ComboBox
    {
        internal AppComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, e.Bounds, e.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        }
    }
}
