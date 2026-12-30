using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Windows.Forms;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;

namespace SaveBindingEditor.App;

/// <summary>Previews the new party and writes a copy to a different save slot.</summary>
internal sealed partial class ConvertedSaveForm : Form
{
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly TextBox _destination = new() { Dock = DockStyle.Fill };
    private readonly TextBox _seed = new() { Dock = DockStyle.Fill, MaxLength = 128, Text = "shuffle-" + Guid.NewGuid().ToString("N")[..8] };
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly TextBox _summary = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control };
    private readonly DataGridView _map = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly DataGridView _weapons = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly TabControl _previewTabs = new() { Dock = DockStyle.Fill };
    private IReadOnlyDictionary<int, StatChange> _statDetails = new Dictionary<int, StatChange>();
    private IReadOnlyDictionary<int, WeaponChange> _weaponDetails = new Dictionary<int, WeaponChange>();
    private readonly TextBox _detail = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    private readonly TextBox _notes = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    private readonly Label _state = Note("");
    private readonly Label _slotInfo = Note("");
    private readonly Button _preview = Button("Preview rebuild");
    private readonly Button _apply = Button("Create rebuilt save");
    private readonly CheckBox _replaceExisting = new() { Text = "Replace occupied destination (back up first)", AutoSize = true, Margin = new Padding(3, 7, 12, 3) };
    private readonly Button _nextEmpty = Button("Find unsaved slot");
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly string _backupRoot;
    private readonly Func<bool> _gameRunning;
    private readonly Action<Exception> _showErrorMessage;
    private readonly string? _initialSeed;
    private NativeSaveDocument? _save;
    private ConvertedSavePlan? _plan;
    private bool _loading;
    private bool _allSlotsOccupied;
    private SaveSlotLayout? _saveSlots;
    private readonly SettingsWorkspace? _workspace;
    private readonly ProfilePlugins? _plugins;
    private string? _slotLayoutError;
    private string? _lastError;
    private string? _requiredSourceIdentity;

    internal ApplyResult? Result { get; private set; }
    internal string? CreatedBindingPath { get; private set; }
    internal string? CreatedNativePath { get; private set; }
    internal string DestinationFolder => _destination.Text;

    internal ConvertedSaveForm(string? gameFolder, string backupRoot, Func<bool>? gameRunning = null)
        : this(gameFolder, backupRoot, gameRunning, null) { }

    internal ConvertedSaveForm(string? gameFolder, string backupRoot, Func<bool>? gameRunning, string? initialSeed)
        : this(gameFolder, backupRoot, gameRunning, initialSeed, null, null) { }

    internal ConvertedSaveForm(string? gameFolder, string backupRoot, Func<bool>? gameRunning, string? initialSeed,
        SettingsWorkspace? workspace, bool? requiredPool, ProfilePlugins? plugins = null)
    {
        _workspace = workspace;
        _plugins = plugins;
        _backupRoot = backupRoot;
        _gameRunning = gameRunning ?? BindingTransactions.IsGameRunning;
        _showErrorMessage = error => MainForm.ShowBindingError(this, "Import / rebuild save", error);
        _initialSeed = initialSeed;
        if (initialSeed is not null) _seed.Text = initialSeed;
        _requiredPool = requiredPool;
        _profile = workspace?.Campaign;
        if (workspace != null && _profile is { Mode: PlayMode.Shuffle })
        {
            _library = new ShufflePresets(workspace);
            if (initialSeed == null) _seed.Text = workspace.Get($"s{_profile.Game}.seed");
        }
        Text = "Import / rebuild save — Save Binding Editor";
        Font = new Font("Segoe UI", 9F);
        ClientSize = new Size(1120, 856);
        MinimumSize = new Size(930, 678);
        StartPosition = FormStartPosition.CenterParent;
        _destination.Text = gameFolder ?? "";
        var shell = Grid(1, 9);
        shell.Padding = new Padding(12);
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, _library == null ? 214 : 286));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        shell.Controls.Add(Note("Choose a seed and a separate slot for your copy. The source save and its campaign stay unchanged."), 0, 0);
        shell.Controls.Add(BuildInputs(), 0, 1);
        shell.Controls.Add(_summary, 0, 2);
        shell.Controls.Add(Note("Review the settings, stats and weapons before creating your copy. The current party appears first."), 0, 3);
        foreach (var column in new[] { ("Role", "Story role"), ("Replacement", "Replacement"), ("Level", "Level kept"), ("Experience", "EXP kept"), ("OldHP", "Max HP before"), ("NewHP", "Max HP after"), ("OldStats", "Stats before"), ("NewStats", "Stats after") })
            _map.Columns.Add(column.Item1, column.Item2);
        _map.Columns[0].FillWeight = 115; _map.Columns[1].FillWeight = 115;
        _map.Columns[2].FillWeight = 63; _map.Columns[3].FillWeight = 65;
        _map.Columns[4].FillWeight = 78; _map.Columns[5].FillWeight = 78;
        _map.Columns[6].FillWeight = 180; _map.Columns[7].FillWeight = 180;
        foreach (var column in new[] { ("Role", "Story role"), ("Replacement", "Replacement"), ("Before", "Weapon before"), ("After", "Weapon after"), ("Level", "Sharpening level"), ("Range", "Attack range") })
            _weapons.Columns.Add(column.Item1, column.Item2);
        _weapons.Columns[0].FillWeight = 110; _weapons.Columns[1].FillWeight = 110;
        _weapons.Columns[2].FillWeight = 110; _weapons.Columns[3].FillWeight = 110;
        _weapons.Columns[4].FillWeight = 90; _weapons.Columns[5].FillWeight = 90;
        var statsTab = new TabPage("Stats"); statsTab.Controls.Add(_map);
        var weaponsTab = new TabPage("Weapons & range"); weaponsTab.Controls.Add(_weapons);
        _previewTabs.TabPages.AddRange([statsTab, weaponsTab]);
        if (_library != null)
        {
            var settingsTab = new TabPage("Shuffle settings");
            settingsTab.Controls.Add(_settings);
            _previewTabs.TabPages.Add(settingsTab);
            _previewTabs.SelectedTab = settingsTab;
        }
        shell.Controls.Add(_previewTabs, 0, 4);
        shell.Controls.Add(_detail, 0, 5);
        shell.Controls.Add(_notes, 0, 6);
        shell.Controls.Add(_state, 0, 7);
        var close = Button("Cancel"); close.DialogResult = DialogResult.Cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        actions.Controls.AddRange([_apply, close]);
        shell.Controls.Add(actions, 0, 8);
        Controls.Add(shell);
        CancelButton = close;
        _destination.TextChanged += (_, _) =>
        {
            ReadSlotLayout();
            InvalidatePlan();
            if (!_loading && _save is not null) SuggestOutput();
        };
        _seed.TextChanged += (_, _) => InvalidatePlan();
        _output.TextChanged += (_, _) => { ShowCheckpoint(); InvalidatePlan(); };
        _replaceExisting.CheckedChanged += (_, _) => InvalidatePlan();
        _nextEmpty.Click += (_, _) => { _replaceExisting.Checked = false; SuggestOutput(); };
        _map.SelectionChanged += (_, _) => ShowSelectedDetails();
        _weapons.SelectionChanged += (_, _) => ShowSelectedDetails();
        _previewTabs.SelectedIndexChanged += (_, _) => ShowSelectedDetails();
        _preview.Click += (_, _) => { try { PreviewPlan(); } catch (Exception error) { ShowError(error); } };
        _apply.Click += (_, _) => Apply();
        _timer.Tick += (_, _) => RefreshState();
        if (_library != null) PopulatePresets();
        _timer.Start();
        ReadSlotLayout();
        InvalidatePlan();
    }

    private Control BuildInputs()
    {
        int extra = _library == null ? 0 : 2;
        var grid = Grid(3, 6 + extra);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
        for (int index = 0; index < 5 + extra; index++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        var source = Button("Choose source…"); source.Click += (_, _) => ChooseSource();
        var target = Button("Choose folder…"); target.Click += (_, _) => ChooseDestination();
        var output = Button("Choose slot…"); output.Click += (_, _) => ChooseOutput();
        grid.Controls.Add(Note("Source save"), 0, 0); grid.Controls.Add(_source, 1, 0); grid.Controls.Add(source, 2, 0);
        if (_library != null)
        {
            grid.Controls.Add(Note("Shuffle preset"), 0, 1);
            var picker = Grid(2, 1);
            picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            picker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            picker.Controls.Add(_presets, 0, 0); picker.Controls.Add(_stagePreset, 1, 0);
            grid.Controls.Add(picker, 1, 1); grid.SetColumnSpan(picker, 2);
            grid.Controls.Add(Note("Protagonist"), 0, 2);
            var stats = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            stats.Controls.AddRange([_heroBase, _heroShuffle]);
            grid.Controls.Add(stats, 1, 2); grid.SetColumnSpan(stats, 2);
        }
        grid.Controls.Add(Note("Game / config"), 0, 1 + extra); grid.Controls.Add(_destination, 1, 1 + extra); grid.Controls.Add(target, 2, 1 + extra);
        grid.Controls.Add(Note("Shuffle seed"), 0, 2 + extra); grid.Controls.Add(_seed, 1, 2 + extra); grid.Controls.Add(_preview, 2, 2 + extra);
        grid.Controls.Add(Note("Destination save"), 0, 3 + extra); grid.Controls.Add(_output, 1, 3 + extra); grid.Controls.Add(output, 2, 3 + extra);
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
        options.Controls.AddRange([_replaceExisting, _nextEmpty]);
        grid.Controls.Add(options, 1, 4 + extra); grid.SetColumnSpan(options, 2);
        grid.Controls.Add(_slotInfo, 0, 5 + extra); grid.SetColumnSpan(_slotInfo, 3);
        return grid;
    }

    private void ChooseSource()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a save to rebuild",
            Filter = "PC saves (Data*)|Data*|Decoded save JSON (*.json)|*.json|All files (*.*)|*.*"
        };
        string? installation = _preset?.PermanentDeath == true ? _profile?.Root : InstallationFolder(_destination.Text);
        if (installation is not null && Directory.Exists(Path.Combine(installation, "Save")))
            dialog.InitialDirectory = Path.Combine(installation, "Save");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { LoadNativeSave(dialog.FileName); }
        catch (Exception error) { ShowError(error); }
    }

    private void ChooseDestination()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the target game or randomizer config folder", UseDescriptionForTitle = true };
        if (Directory.Exists(_destination.Text)) dialog.SelectedPath = _destination.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) _destination.Text = dialog.SelectedPath;
    }

    private void ChooseOutput()
    {
        using var dialog = new SaveFileDialog
        {
            Title = _replaceExisting.Checked ? "Choose a destination save to back up and replace" : "Choose a Data file for an empty slot",
            Filter = "PC save (Data*)|Data*|All files (*.*)|*.*",
            AddExtension = false,
            OverwritePrompt = false,
            FileName = "Data1"
        };
        if (_output.Text.Length != 0)
        {
            dialog.FileName = Path.GetFileName(_output.Text);
            string? parent = Path.GetDirectoryName(_output.Text);
            if (Directory.Exists(parent)) dialog.InitialDirectory = parent;
        }
        else if (_save is not null && Directory.Exists(Path.GetDirectoryName(_save.Path)))
            dialog.InitialDirectory = Path.GetDirectoryName(_save.Path);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { AcceptOutputSelection(dialog.FileName); }
        catch (Exception error) { ShowError(error); }
    }

    internal void AcceptOutputSelection(string path)
    {
        if (_save is not null && Path.GetFullPath(path).Equals(_save.Path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The source save is protected. Choose a different destination slot.");
        if (Directory.Exists(path)) throw new IOException("You selected a folder. Choose a Data file in the save folder.");
        if (File.Exists(path) && !_replaceExisting.Checked)
            throw new IOException("This destination slot is occupied. Enable “Replace occupied destination (back up first)” to select it.");
        _output.Text = path;
    }

    internal void LoadNativeSave(string path)
    {
        _save = null; _source.Clear(); _summary.Clear(); InvalidatePlan();
        _replaceExisting.Checked = false;
        var source = NativeSaveDocument.Load(path);
        if (_profile != null && (_profile.Game == 1) != (source.Game == BindingGame.SuikodenI))
            throw new InvalidDataException("Select the matching game in the launcher before importing this save.");
        if (_requiredSourceIdentity is not null && source.SaveIdentity != _requiredSourceIdentity)
            throw new InvalidDataException("This save doesn’t match the selected campaign record. Select the save file you used to create it.");
        _save = source;
        _source.Text = _save.Path;
        ShowCheckpoint();
        try { TryLoadCurrentSeed(); }
        catch
        {
            _save = null; _source.Clear(); _summary.Clear(); RefreshState(); throw;
        }
        SuggestOutput();
        RefreshState();
    }

    internal void SetOutputPath(string path) => _output.Text = path;

    internal void SetReplacementMode(bool enabled) => _replaceExisting.Checked = enabled;

    internal void SetSourceHint(string text) => _summary.Text = text;

    private void ShowCheckpoint()
    {
        if (_save is null) return;
        string label = _preset?.PermanentDeath == true ? "Permanent Death" : "Shuffle";
        string target = string.IsNullOrWhiteSpace(_output.Text) ? "Choose a manual slot" : Path.GetFileName(_output.Text);
        _summary.Text = $"{Path.GetFileName(_save.Path)}   →   {target}   ·   {label}{Environment.NewLine}{_save.PlayerName}   ·   {_save.Summary}";
        if (!_output.Focused) { _output.Select(_output.TextLength, 0); _output.ScrollToCaret(); }
    }

    internal void RequireSourceIdentity(string identity) => _requiredSourceIdentity = identity;

    private void TryLoadCurrentSeed(bool adoptSeed = true)
    {
        if (_save is null || string.IsNullOrWhiteSpace(_destination.Text)) return;
        BindingDocument? current = null;
        string root = VanillaBindingPlan.ResolveConfigRoot(_destination.Text);
        // Do this outside the optional seed lookup. A matching campaign
        // record must never be treated as an unbound vanilla import.
        SaveConversionScope.CheckSource(_save, root, _preset);
        try
        {
            string binding = _save.Game == BindingGame.SuikodenI
                ? Path.Combine(root, "avatar-shuffle", "save-bindings", _save.SaveIdentity + ".json")
                : Path.Combine(root, "gsd2-campaigns", _save.SaveIdentity + ".json");
            if (File.Exists(binding)) current = BindingDocument.Load(binding);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or ArgumentException)
        { /* The user can enter a seed if an existing binding cannot be validated. */ }
        if (_preset == null && current?.OriginalProfile.IncludesProtagonist == true)
            throw new NotSupportedException("You can preview this cast, but this rebuild requires protagonist shuffle to be off.");
        if (current is not null && _initialSeed is null && adoptSeed) _seed.Text = current.Seed;
    }

    private void SuggestOutput()
    {
        ReadSlotLayout();
        _loading = true;
        try
        {
            if (_slotLayoutError is not null) { _allSlotsOccupied = false; _output.Clear(); }
            else _output.Text = SuggestedOutput(_save, _destination.Text, out _allSlotsOccupied) ?? "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _allSlotsOccupied = false; _output.Clear(); _slotLayoutError = error.Message; }
        finally { _loading = false; }
        InvalidatePlan();
    }

    private void ReadSlotLayout()
    {
        _saveSlots = null; _slotLayoutError = null;
        if (_presetError != null || _preset?.PermanentDeath == true && !Directory.Exists(_destination.Text))
        {
            _slotLayoutError = _presetError ?? "Start Permanent Death once from the launcher and close the game to initialize its separate save folder.";
            _slotInfo.Text = _slotLayoutError;
            _slotInfo.ForeColor = Color.DarkGoldenrod;
            return;
        }
        if (string.IsNullOrWhiteSpace(_destination.Text) || !Directory.Exists(_destination.Text))
        { _slotInfo.Text = "Choose the game folder to read its configured save-slot range."; return; }
        try
        {
            SaveConversionScope.CheckFolder(_destination.Text, _preset);
            _saveSlots = NativeSaveSlots.ReadForRebuild(_destination.Text, _workspace, _plugins, _stagePreset.Checked);
            _slotInfo.Text = _saveSlots.Description;
            _slotInfo.ForeColor = SystemColors.ControlText;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            _slotLayoutError = error.Message;
            _slotInfo.Text = "Cannot read the configured save-slot range: " + error.Message;
            _slotInfo.ForeColor = Color.DarkGoldenrod;
        }
    }

    private string? SuggestedOutput(NativeSaveDocument? source, string destination, out bool allSlotsOccupied)
    {
        allSlotsOccupied = false;
        if (source is null) return null;
        string? installation = InstallationFolder(destination);
        if (installation is null) return null;
        string saveRoot = Path.Combine(installation, "Save");
        if (!Directory.Exists(saveRoot)) return null;
        string game = source.Game == BindingGame.SuikodenI ? "gsd1" : "gsd2";
        string? selected = null;
        if (SaveConversionScope.CheckSource(source, _preset) is string accountId)
        {
            selected = Path.Combine(saveRoot, accountId, game);
            if (!Directory.Exists(selected)) return null;
        }
        else
        {
            string[] candidates = Directory.EnumerateDirectories(saveRoot).Where(account => new DirectoryInfo(account).Name.All(char.IsAsciiDigit))
                .Select(account => Path.Combine(account, game)).Where(Directory.Exists).ToArray();
            if (candidates.Length == 1) selected = candidates[0];
        }
        if (selected is null) return null;
        if (_saveSlots == null) return null;
        int? slot = NativeSaveSlots.FindUnsavedSlot(_saveSlots, selected, Path.Combine(installation, "SuikodenFix", "Decrypted", game));
        allSlotsOccupied = slot is null;
        return slot is int number ? Path.Combine(selected, "Data" + number) : null;
    }

    private static string? InstallationFolder(string destination)
    {
        if (string.IsNullOrWhiteSpace(destination) || !Directory.Exists(destination)) return null;
        try
        {
            string config = VanillaBindingPlan.ResolveConfigRoot(destination);
            var randomizer = new DirectoryInfo(config);
            if (randomizer.Name.Equals("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase)
                && randomizer.Parent?.Name.Equals("config", StringComparison.OrdinalIgnoreCase) == true
                && randomizer.Parent.Parent?.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) == true)
                return randomizer.Parent.Parent.Parent?.FullName;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException) { }
        return null;
    }

    internal void PreviewPlan()
    {
        InvalidatePlan();
        if (_save is null) throw new InvalidOperationException("Choose the save you want to copy first.");
        ReadSlotLayout();
        if (_slotLayoutError is not null) throw new InvalidDataException(_slotLayoutError);
        if (string.IsNullOrWhiteSpace(_output.Text)) throw new InvalidOperationException("Choose a destination Data file before previewing.");
        AcceptOutputSelection(_output.Text);
        if (_saveSlots != null) NativeSaveSlots.ValidateOutput(_output.Text, _saveSlots);
        TryLoadCurrentSeed(false);
        UseWaitCursor = true;
        try
        {
            var rebuilt = DonorStatConversion.Preview(_save, _seed.Text, _preset);
            if (_requiredPool.HasValue && _requiredPool != rebuilt.Profile.IncludesProtagonist)
                throw new InvalidDataException("This preset changes the protagonist pool and would lose the pairs you searched for. Choose a preset using the same pool or import directly.");
            var plan = ConvertedSavePlan.Create(rebuilt, _destination.Text, _output.Text, _replaceExisting.Checked);
            if (rebuilt.Campaign != null) ShowSettings(rebuilt.Campaign, plan.ConfigRoot);
            var changes = rebuilt.Changes.ToDictionary(change => change.RoleId);
            _statDetails = changes;
            _weaponDetails = rebuilt.Weapons.ToDictionary(change => change.RoleId);
            _weapons.Columns[2].HeaderText = _save.Game == BindingGame.SuikodenII ? "Original owner ID" : "Weapon before";
            _weapons.Columns[3].HeaderText = _save.Game == BindingGame.SuikodenII ? "New owner ID" : "Weapon after";
            using var native = JsonDocument.Parse(_save.Json);
            string partyField = _save.Game == BindingGame.SuikodenI ? "chara_code" : "party_cha_no";
            var party = native.RootElement.GetProperty("party_data").GetProperty(partyField).EnumerateArray()
                .Select(value => value.GetInt32()).ToHashSet();
            foreach (int role in rebuilt.Profile.RoleIds.Union(changes.Keys).OrderBy(role => party.Contains(role) ? 0 : 1))
            {
                changes.TryGetValue(role, out StatChange? change);
                int row = _map.Rows.Add(ShuffleProfiles.GetName(_save.Game, role),
                    ShuffleProfiles.GetName(_save.Game, rebuilt.Profile.Assignments.GetValueOrDefault(role, role)),
                    change?.Level.ToString() ?? "", change?.Experience.ToString() ?? "", change?.OldMaxHp.ToString() ?? "", change?.NewMaxHp.ToString() ?? "",
                    change is null ? "Unchanged" : string.Join(" / ", change.OldStats),
                    change is null ? "Unchanged" : string.Join(" / ", change.NewStats));
                _map.Rows[row].Tag = change;
                if (change is not null && (change.OldMaxHp != change.NewMaxHp || !change.OldStats.SequenceEqual(change.NewStats)))
                    _map.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(225, 244, 226);
                _weaponDetails.TryGetValue(role, out WeaponChange? weapon);
                int weaponRow = _weapons.Rows.Add(ShuffleProfiles.GetName(_save.Game, role),
                    ShuffleProfiles.GetName(_save.Game, rebuilt.Profile.Assignments.GetValueOrDefault(role, role)),
                    weapon is null ? "Unchanged" : "#" + weapon.OldWeaponId,
                    weapon is null ? "Unchanged" : "#" + weapon.NewWeaponId,
                    weapon?.WeaponLevel.ToString() ?? "", weapon?.Range ?? "");
                _weapons.Rows[weaponRow].Tag = weapon;
                if (weapon is not null && weapon.OldWeaponId != weapon.NewWeaponId)
                    _weapons.Rows[weaponRow].DefaultCellStyle.BackColor = Color.FromArgb(225, 244, 226);
            }
            _notes.Text = (plan.IsReplacement ? $"The existing {Path.GetFileName(plan.OutputPath)} save and any decoded overrides will be backed up before replacement."
                : $"Load {Path.GetFileName(plan.OutputPath)} to play this copy. Your original save stays intact.")
                + (_treasurePaused ? Environment.NewLine + "Apply settings in the launcher to resume shuffled chest rewards." : "")
                + Environment.NewLine + string.Join(Environment.NewLine, rebuilt.Notes);
            _plan = plan;
            if (_map.Rows.Count > 0)
            {
                _map.Rows[0].Selected = true;
                if (_weapons.Rows.Count > 0) _weapons.Rows[0].Selected = true;
                ShowSelectedDetails();
            }
        }
        finally { UseWaitCursor = false; RefreshState(); }
    }

    private void InvalidatePlan(string? error = null)
    {
        _lastError = error;
        _plan = null; _map.Rows.Clear(); _weapons.Rows.Clear(); _detail.Clear();
        _treasurePaused = false;
        _statDetails = new Dictionary<int, StatChange>(); _weaponDetails = new Dictionary<int, WeaponChange>();
        _notes.Text = "Preview the rebuilt save before creating it. Replacing an occupied slot requires a backup. The original save stays intact.";
        DescribeSelection();
        RefreshState();
    }

    private void Apply()
    {
        if (_plan is null) return;
        try
        {
            Result = ConvertedSaveTransactions.Apply(_plan, _backupRoot, _gameRunning);
            CreatedBindingPath = _plan.MainPath; CreatedNativePath = _plan.OutputPath;
            StageSelectedPreset();
            DialogResult = DialogResult.OK; Close();
        }
        catch (Exception error) { ShowError(error); }
    }

    private void RefreshState()
    {
        bool running;
        try { running = _gameRunning(); } catch { running = true; }
        _preview.Enabled = _save is not null && _slotLayoutError is null && !string.IsNullOrWhiteSpace(_destination.Text)
            && !string.IsNullOrWhiteSpace(_seed.Text) && !string.IsNullOrWhiteSpace(_output.Text);
        _apply.Enabled = _plan is not null && !running;
        _apply.Text = _plan?.IsReplacement == true ? "Back up and replace destination" : "Create rebuilt save";
        _nextEmpty.Enabled = _save is not null && _slotLayoutError is null;
        if (_lastError is not null)
        {
            _state.Text = _lastError;
            _state.ForeColor = Color.DarkRed;
            return;
        }
        _state.Text = running ? "Close Suikoden before writing the rebuilt save. Preview remains available."
            : _slotLayoutError is not null ? "Save-slot settings need attention: " + _slotLayoutError
            : _plan is not null ? "Ready to " + (_plan.IsReplacement ? "back up and replace " : "create ") + Path.GetFileName(_plan.OutputPath) + "."
            : _save is not null && string.IsNullOrWhiteSpace(_output.Text) && _allSlotsOccupied ? $"All {_saveSlots?.ManualSlots} manual slots are in use. Back up the slot you want to replace, then check Replace occupied destination."
            : _save is not null && string.IsNullOrWhiteSpace(_output.Text) ? "Choose a destination Data file."
            : "Choose the save to copy and a different slot, then select Preview rebuild.";
        _state.ForeColor = running || _slotLayoutError != null ? Color.DarkGoldenrod : Color.DarkGreen;
    }

    private void ShowError(Exception error)
    {
        InvalidatePlan(BindingErrors.ForPlayer(error));
        _showErrorMessage(error);
    }

    private void ShowSelectedDetails()
    {
        if (_previewTabs.SelectedIndex == 2) { ShowScope(); return; }
        int? role = _previewTabs.SelectedIndex == 1
            ? (_weapons.SelectedRows.Count == 1 ? (_weapons.SelectedRows[0].Tag as WeaponChange)?.RoleId : null)
            : (_map.SelectedRows.Count == 1 ? (_map.SelectedRows[0].Tag as StatChange)?.RoleId : null);
        if (role is null) { _detail.Clear(); return; }
        _statDetails.TryGetValue(role.Value, out StatChange? stats);
        _weaponDetails.TryGetValue(role.Value, out WeaponChange? weapon);
        _detail.Text = string.Join(Environment.NewLine, new[] { stats?.Detail, weapon?.Detail }.Where(text => !string.IsNullOrWhiteSpace(text)));
    }

    internal void RenderPreview(string directory, bool weapons = false)
    {
        try
        {
            PreviewPlan(); if (weapons) _previewTabs.SelectedIndex = 1;
            Directory.CreateDirectory(directory); PerformLayout(); Refresh();
            using var image = new Bitmap(Width, Height);
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            image.Save(Path.Combine(directory, weapons ? "converted-weapons-preview.png" : "converted-save-preview.png"), ImageFormat.Png);
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "render-error.txt"), error.ToString());
        }
        finally { Close(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    private static Button Button(string text) => new() { Text = text, AutoSize = true, Height = 29, Margin = new Padding(3), Padding = new Padding(5, 1, 5, 1) };
    private static Label Note(string text) => new() { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3) };
    private static TableLayoutPanel Grid(int columns, int rows) => new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
}
