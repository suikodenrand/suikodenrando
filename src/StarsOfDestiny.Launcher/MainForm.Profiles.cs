using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private readonly ComboBox _mode = new AppComboBox { Dock = DockStyle.Fill, AccessibleName = "Play mode" };
    private readonly Dictionary<int, PlayMode> _lastMode = new();
    private readonly Dictionary<string, ProfilePlugins> _selections = new(StringComparer.OrdinalIgnoreCase);
    private readonly Button _newSeed = Button("New seed");
    private readonly Button _presets = Button("Presets");
    private readonly Button _saves = Button("Saves");
    private readonly Button _legacySaves = Button("Legacy Nuzlocke saves");
    private readonly Button _profileFolder = Button("Profile folder");
    private readonly Button _config = Button("Config");
    private readonly Button _log = Button("Log");
    private readonly Button _musicButton = Button("Music");
    private readonly Button _bindingButton = Button("Save bindings");
    private readonly Panel _header = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly ComboBox _theme = new AppComboBox { Width = 137, AccessibleName = "Launcher theme" };
    private ProfilePlugins? _plugins;
    private CampaignProfile? Profile => _workspace?.PlayProfile;
    private int GameNumber => _game.SelectedIndex == 1 ? 2 : 1;
    private bool _legacyNuzlocke;
    private PlayMode Mode => _legacyNuzlocke ? PlayMode.Nuzlocke :
        _mode.SelectedItem is ModeChoice selection ? selection.Value : PlayMode.Shuffle;
    private bool _changingGame;
    private sealed record ModeChoice(PlayMode Value)
    {
        public override string ToString() => CampaignProfile.Title(Value);
    }


    private void ChooseGame(PlayMode? requested = null)
    {
        _changingGame = true;
        try
        {
            _legacyNuzlocke = false;
            _mode.Enabled = true;
            _mode.Items.Clear();
            foreach (PlayMode value in Enum.GetValues<PlayMode>())
                if (CampaignProfile.Offered(GameNumber, value)) _mode.Items.Add(new ModeChoice(value));
            PlayMode mode = requested ?? _lastMode.GetValueOrDefault(GameNumber, PlayMode.Shuffle);
            if (!CampaignProfile.Offered(GameNumber, mode)) mode = PlayMode.Shuffle;
            _mode.SelectedItem = _mode.Items.Cast<ModeChoice>().First(x => x.Value == mode);
        }
        finally { _changingGame = false; }
        SelectCampaign();
    }

    private void OpenLegacySaves()
    {
        if (_legacyNuzlocke) { ChooseGame(); return; }
        if (_gameFolder is null || !new CampaignProfile(_gameFolder, GameNumber, PlayMode.Nuzlocke).HasLegacyNuzlocke) return;
        _lastMode[GameNumber] = Mode;
        _changingGame = true;
        try
        {
            _legacyNuzlocke = true;
            _mode.SelectedIndex = -1;
            _mode.Enabled = false;
        }
        finally { _changingGame = false; }
        SelectCampaign();
    }

    private Control BuildHeader()
    {
        var name = new Label
        {
            Text = "STARS OF DESTINY",
            Dock = DockStyle.Left,
            Width = 230,
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            Padding = new Padding(47, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent
        };
        name.Paint += (_, e) => LauncherColors.DrawMark(e.Graphics, new Rectangle(6, (name.Height - 34) / 2, 34, 34), Palette.Accent);
        _header.Controls.Add(name);
        _header.Controls.Add(HeaderLink("Join our Discord", "Opens the Stars of Destiny randomizer Discord invite in your browser.", DiscordInvite));
        _header.Controls.Add(HeaderLink("Support on Ko-fi", "Opens Agilen's Ko-fi page in your browser.", KoFiPage));
        var tools = Buttons(_musicButton, _bindingButton, _updates);
        tools.Dock = DockStyle.Left;
        tools.Padding = new Padding(0, 13, 0, 0);
        tools.Width = 345;
        _header.Controls.Add(tools);
        tools.BringToFront();
        var themeHolder = new Panel { Dock = DockStyle.Right, Width = 149 };
        _theme.Location = new Point(4, 16);
        _theme.Items.AddRange(new object[] { "Stars of Destiny", "Classic", "Dark" });
        _theme.SelectedIndex = (int)ReadTheme();
        _theme.SelectedIndexChanged += (_, _) => { ApplyTheme(); SaveTheme(); };
        themeHolder.Controls.Add(Tip(_theme, "Change the launcher colors. This does not change how the game looks."));
        _header.Controls.Add(themeHolder);
        _musicButton.Click += (_, _) => OpenTool(ToolPage.Music);
        _bindingButton.Click += (_, _) => OpenTool(ToolPage.Bindings);
        return _header;
    }

    private Control BuildTop()
    {
        var top = Grid(3, 1);
        top.Padding = new Padding(0, 10, 0, 4);
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
        var play = Group("Campaign");
        var fields = Grid(2, 2);
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        const string gameHelp = "Choose which Suikoden game to configure. Available modes depend on the game.";
        const string modeHelp = "Choose the campaign rules and save profile. Vanilla and Plugins Only use the normal Steam saves.";
        _game.AccessibleName = "Game";
        fields.Controls.Add(Tip(TextLabel("Game"), gameHelp), 0, 0);
        fields.Controls.Add(Tip(_game, gameHelp), 1, 0);
        fields.Controls.Add(Tip(TextLabel("Mode"), modeHelp), 0, 1);
        fields.Controls.Add(Tip(_mode, modeHelp), 1, 1);
        play.Controls.Add(fields);
        top.Controls.Add(play, 0, 0);
        var seed = Group("Seed");
        // Leave space for the full second row, including the button borders.
        play.Padding = seed.Padding = new Padding(12, 10, 12, 6);
        var seedRows = Grid(1, 2);
        seedRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        _seed.AccessibleName = "Campaign seed";
        seedRows.Controls.Add(Tip(_seed, SettingTip("s1.seed")), 0, 0);
        _newSeed.Click += (_, _) => _seed.Text = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
        var presets = new ContextMenuStrip();
        presets.Items.Add("Load settings…", null, (_, _) => ImportPreset());
        presets.Items.Add("Save settings…", null, (_, _) => ExportPreset());
        _presets.Click += (_, _) =>
        {
            if (Mode == PlayMode.Shuffle) ShowShufflePresets();
            else presets.Show(_presets, 0, _presets.Height);
        };
        _presets.Disposed += (_, _) => presets.Dispose();
        seedRows.Controls.Add(Buttons(
            Tip(_newSeed, "Generate a different seed for the next new campaign."),
            Tip(_presets, "Load or save a settings preset for this game and mode.")), 0, 1);
        seed.Controls.Add(seedRows);
        top.Controls.Add(seed, 1, 0);
        var actions = Grid(2, 2);
        actions.Padding = new Padding(5, 7, 0, 9);
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
        _launch.Dock = _apply.Dock = _directLaunch.Dock = DockStyle.Fill;
        _launch.AutoSize = _apply.AutoSize = _directLaunch.AutoSize = false;
        actions.Controls.Add(_launch, 0, 0);
        actions.SetColumnSpan(_launch, 2);
        actions.Controls.Add(_apply, 0, 1);
        actions.Controls.Add(_directLaunch, 1, 1);
        top.Controls.Add(actions, 2, 0);
        return top;
    }

    private Control BuildFooter()
    {
        var footer = Grid(2, 3);
        footer.Padding = new Padding(0, 5, 0, 0);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var browse = Button("Game folder…");
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Select the Suikoden I and II HD Remaster installation",
                UseDescriptionForTitle = true,
                InitialDirectory = _folder.Text,
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) LoadInstallation(dialog.SelectedPath);
        };
        var reload = Button("Reload");
        reload.Click += (_, _) => LoadInstallation(_folder.Text);
        ConfigureProfileButton();
        _legacySaves.Click += (_, _) => OpenLegacySaves();
        _profileFolder.Click += (_, _) => { if (Profile is { } profile) OpenPath(profile.Root); };
        _saves.Click += (_, _) => { if (Profile is { } profile) OpenPath(profile.Saves); };
        _config.Click += (_, _) => { if (_workspace != null) OpenPath(_workspace.ConfigDirectory); };
        _log.Click += (_, _) => { if (Profile is { } profile) OpenPath(Path.Combine(profile.Loader, "LogOutput.log")); };
        _installation.AutoEllipsis = _status.AutoEllipsis = true;
        _installation.TextAlign = ContentAlignment.MiddleLeft;
        footer.Controls.Add(_running, 0, 0);
        footer.Controls.Add(Buttons(_profileButton, _legacySaves, _profileFolder, _saves, _config, _log, ReportButton(), FeatureRequestsButton(), reload,
            Tip(browse, "Choose a different Suikoden I & II HD Remaster installation.")), 1, 0);
        var location = Grid(2, 1);
        location.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        location.Controls.Add(_installation, 0, 0);
        location.Controls.Add(Tip(_excludeReportSeed, "Leave this checked to omit your seed from every new report ZIP. Older ZIPs can still contain seeds and raw logs."), 1, 0);
        footer.Controls.Add(location, 0, 1);
        footer.SetColumnSpan(location, 2);
        footer.Controls.Add(_status, 0, 2);
        footer.SetColumnSpan(_status, 2);
        return footer;
    }

    private Control BuildPluginPage()
    {
        var panel = SettingsGrid(1, 2);
        var description = SettingsNote(Mode == PlayMode.PluginsOnly
            ? "The game uses normal Steam saves. Select your plugins here or unlock equipment and runes under Quality of Life."
            : Mode == PlayMode.Shuffle && !_legacyNuzlocke
                ? $"Shuffle and Permanent Death share these plugin choices for {GameName}. Their saves stay separate. New plugins start enabled."
                : $"Choose plugins for {GameName} · {Profile!.Label}. New plugins start enabled.", 790);
        panel.Controls.Add(description, 0, 0);
        var list = SettingsGrid(1, _plugins!.Choices.Count * 2);
        foreach (var item in _plugins!.Choices)
        {
            var checkbox = new CheckBox
            {
                Text = item.Name,
                Enabled = item.Installed,
                Checked = item.Installed && _plugins.Enabled(item.Key),
                Font = new Font(Font.FontFamily, 10, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(8, 12, 0, 2)
            };
            checkbox.CheckedChanged += (_, _) =>
            {
                if (_loading) return;
                _plugins!.Set(item.Key, checkbox.Checked);
                _status.Text = "Save this profile to keep its plugin choices.";
                RefreshStatus();
            };
            string help = item.Installed ? item.Description + " This choice applies to the current profile."
                : item.Description + " Install the plugin in BepInEx/plugins, then reload.";
            list.Controls.Add(Tip(checkbox, help));
            var detail = Tip(SettingsNote(item.Installed ? item.Description : "Add this plugin to BepInEx/plugins, then reload.", 740), help);
            detail.Margin = new Padding(32, 0, 0, 10);
            list.Controls.Add(detail);
        }
        var plugins = SettingsGroup("Available plugins");
        plugins.Controls.Add(list);
        panel.Controls.Add(plugins, 0, 1);
        return panel;
    }

    private Control BuildVanilla()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32) };
        var body = TextLabel("Play with the game’s normal Steam saves.\n\nThe mod loader, randomizer and all extra plugins stay off for this launch.\nYour campaign folders and plugin selections stay intact.\n\nChoose Plugins Only to unlock equipment and runes or use extra plugins with normal Steam saves.");
        body.Font = new Font(Font.FontFamily, 11);
        body.TextAlign = ContentAlignment.TopLeft;
        var title = TextLabel("Vanilla");
        title.Font = new Font(Font.FontFamily, 19, FontStyle.Bold);
        title.Dock = DockStyle.Top;
        title.Height = 66;
        panel.Controls.Add(body);
        panel.Controls.Add(title);
        return panel;
    }
}
