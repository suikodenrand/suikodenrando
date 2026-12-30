using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;

namespace SaveBindingEditor.App;

internal sealed class MainForm : Form
{
    private readonly TextBox _folder = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly ListView _bindings = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        ShowItemToolTips = true
    };
    private readonly TextBox _selected = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control };
    private readonly ComboBox _role = Choice();
    private readonly ComboBox _donor = Choice();
    private readonly ListView _pairs = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false };
    private readonly TextBox _prefix = new() { Text = "shuffle", MaxLength = 80, Dock = DockStyle.Fill };
    private readonly NumericUpDown _start = Number(0, 9_999_999_999, 0);
    private readonly NumericUpDown _attempts = Number(1, 100_000_000, 500_000);
    private readonly Label _locks = Note("");
    private readonly Label _progress = Note("Load a Shuffle binding, then add the character pairs you want.");
    private readonly Label _gameState = Note("");
    private readonly TextBox _foundSeed = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly DataGridView _map = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly TextBox _notes = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    private readonly Label _status = Note("Close the game before changing a save’s campaign settings.");
    private readonly Button _search = Button("Search next batch");
    private readonly Button _cancel = Button("Cancel search");
    private readonly Button _apply = Button("Rebuild save with found seed…");
    private readonly Button _restore = Button("Restore backup…");
    private readonly Button _openBackup = Button("Open backups");
    private readonly Button _refresh = Button("Refresh list");
    private readonly Button _browse = Button("Choose folder…");
    private readonly Button _open = Button("Open binding JSON…");
    private readonly Button _bindVanilla = Button("Import / rebuild save…");
    private readonly Button _add = Button("Add / update pair");
    private readonly Button _remove = Button("Remove pair");
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly string _backupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarsOfDestinyBindingEditor", "Backups");
    private BindingDocument? _document;
    private ShuffleProfile? _candidate;
    private readonly SettingsWorkspace? _workspace;
    private readonly ProfilePlugins? _plugins;
    internal bool PresetStaged { get; private set; }
    private CancellationTokenSource? _cancellation;
    private string? _lastBackup;
    private bool _loading, _closing;
    private string? _conversionWarning;
    private string? _previewWarning;

    internal MainForm(string? gameFolder) : this(gameFolder, null) { }

    internal MainForm(string? gameFolder, SettingsWorkspace? workspace, ProfilePlugins? plugins = null)
    {
        _plugins = plugins;
        _workspace = workspace?.Campaign is { Mode: PlayMode.Shuffle } ? workspace : null;
        Text = "Save Binding Editor";
        Font = new Font("Segoe UI", 9F);
        ClientSize = new Size(1200, 900);
        MinimumSize = new Size(1040, 882);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = SystemColors.Control;

        var shell = Grid(1, 6);
        shell.Padding = new Padding(12);
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        shell.Controls.Add(Note(_workspace == null ? "Choose Shuffle in the launcher to import a save with a preset."
            : "Import a save with a Shuffle preset, or find a seed matching your character pairs. Rebuilding creates a separate copy."), 0, 0);
        shell.Controls.Add(BuildFolder(), 0, 1);
        shell.Controls.Add(BuildBindings(), 0, 2);
        shell.Controls.Add(_selected, 0, 3);
        shell.Controls.Add(BuildEditor(), 0, 4);
        shell.Controls.Add(BuildFooter(), 0, 5);
        Controls.Add(shell);

        _bindings.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _bindings.SelectedItems.Count != 1) return;
            if (_bindings.SelectedItems[0].Tag is BindingSummary summary) LoadBinding(summary.Path);
        };
        _role.SelectedIndexChanged += (_, _) => PopulateDonors();
        _add.Click += (_, _) => AddPair();
        _remove.Click += (_, _) =>
        {
            if (_pairs.SelectedItems.Count == 1) _pairs.Items.Remove(_pairs.SelectedItems[0]);
            ClearCandidate();
            RefreshState();
        };
        _search.Click += async (_, _) => await SearchAsync();
        _cancel.Click += (_, _) => { _cancellation?.Cancel(); _cancel.Enabled = false; _progress.Text = "Canceling search…"; };
        _apply.Click += (_, _) => ApplyCandidate();
        _restore.Click += (_, _) => RestoreBackup();
        _openBackup.Click += (_, _) =>
        {
            try
            {
                if (Directory.Exists(_backupRoot)) Process.Start(new ProcessStartInfo(_backupRoot) { UseShellExecute = true });
                else _status.Text = "No backups yet. A backup is created before applying an edit.";
            }
            catch (Exception error) { ShowError(error); }
        };
        _browse.Click += (_, _) => BrowseFolder();
        _open.Click += (_, _) => OpenBinding();
        _bindVanilla.Click += (_, _) => BindVanillaSave();
        _refresh.Click += (_, _) => Discover();
        _timer.Tick += (_, _) => RefreshState();
        _timer.Start();
        FormClosing += (_, _) => { _closing = true; _cancellation?.Cancel(); _timer.Stop(); };

        if (!string.IsNullOrWhiteSpace(gameFolder)) _folder.Text = Path.GetFullPath(gameFolder);
        if (_folder.Text.Length != 0) Discover();
        RefreshState();
    }

    private Control BuildFolder()
    {
        var row = Grid(4, 1);
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 143));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        row.Controls.Add(_folder, 0, 0);
        row.Controls.Add(_browse, 1, 0);
        row.Controls.Add(_open, 2, 0);
        row.Controls.Add(_refresh, 3, 0);
        return row;
    }

    private Control BuildBindings()
    {
        var group = Group("Save bindings — select a snapshot");
        _bindings.Columns.Add("Game", 80);
        _bindings.Columns.Add("Saved seed", 240);
        _bindings.Columns.Add("Modified", 145);
        _bindings.Columns.Add("Save identity", 415);
        _bindings.Columns.Add("Status", 230);
        group.Controls.Add(_bindings);
        return group;
    }

    private Control BuildEditor()
    {
        var area = Grid(2, 1);
        area.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 385));
        area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var left = Grid(1, 2);
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        left.Controls.Add(BuildConstraints(), 0, 0);
        left.Controls.Add(BuildSearch(), 0, 1);
        area.Controls.Add(left, 0, 0);
        area.Controls.Add(BuildPreview(), 1, 0);
        return area;
    }

    private Control BuildConstraints()
    {
        var group = Group("Desired character pairs");
        var layout = Grid(2, 5);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        layout.Controls.Add(Note("Story role"), 0, 0);
        layout.Controls.Add(_role, 1, 0);
        layout.Controls.Add(Note("Replacement"), 0, 1);
        layout.Controls.Add(_donor, 1, 1);
        var actions = Flow(_add, _remove);
        layout.Controls.Add(actions, 0, 2); layout.SetColumnSpan(actions, 2);
        _pairs.Columns.Add("Story role", 155); _pairs.Columns.Add("Wanted replacement", 165);
        layout.Controls.Add(_pairs, 0, 3); layout.SetColumnSpan(_pairs, 2);
        layout.Controls.Add(_locks, 0, 4); layout.SetColumnSpan(_locks, 2);
        group.Controls.Add(layout);
        return group;
    }

    private Control BuildSearch()
    {
        var group = Group("Search for a compatible seed");
        var layout = Grid(2, 5);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Note("Seed prefix"), 0, 0); layout.Controls.Add(_prefix, 1, 0);
        layout.Controls.Add(Note("Next index"), 0, 1); layout.Controls.Add(_start, 1, 1);
        layout.Controls.Add(Note("Batch attempts"), 0, 2); layout.Controls.Add(_attempts, 1, 2);
        var actions = Flow(_search, _cancel);
        layout.Controls.Add(actions, 0, 3); layout.SetColumnSpan(actions, 2);
        layout.Controls.Add(_progress, 0, 4); layout.SetColumnSpan(_progress, 2);
        group.Controls.Add(layout);
        return group;
    }

    private Control BuildPreview()
    {
        var group = Group("Complete shuffle preview");
        var layout = Grid(2, 3);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 89));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 95));
        layout.Controls.Add(Note("Found seed"), 0, 0); layout.Controls.Add(_foundSeed, 1, 0);
        _map.Columns.Add("Role", "Story role");
        _map.Columns.Add("Current", "Current replacement");
        _map.Columns.Add("Preview", "Preview replacement");
        _map.Columns[0].FillWeight = 34; _map.Columns[1].FillWeight = 33; _map.Columns[2].FillWeight = 33;
        layout.Controls.Add(_map, 0, 1); layout.SetColumnSpan(_map, 2);
        layout.Controls.Add(_notes, 0, 2); layout.SetColumnSpan(_notes, 2);
        group.Controls.Add(layout);
        return group;
    }

    private Control BuildFooter()
    {
        var layout = Grid(1, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var actions = Flow(_bindVanilla, _apply, _restore, _openBackup);
        layout.Controls.Add(actions, 0, 0);
        layout.Controls.Add(_gameState, 0, 1);
        layout.Controls.Add(_status, 0, 2);
        return layout;
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the game, config or binding folder", UseDescriptionForTitle = true };
        if (Directory.Exists(_folder.Text)) dialog.SelectedPath = _folder.Text;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _folder.Text = dialog.SelectedPath;
        Discover();
    }

    private void OpenBinding()
    {
        using var dialog = new OpenFileDialog { Filter = "Save-binding JSON (*.json)|*.json", Title = "Open a save-binding JSON file" };
        if (Directory.Exists(_folder.Text)) dialog.InitialDirectory = _folder.Text;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LoadBinding(dialog.FileName);
    }

    private void BindVanillaSave()
    {
        using var dialog = CreateRebuildDialog(null);
        if (dialog.ShowDialog(this) == DialogResult.OK) AcceptConvertedSave(dialog);
    }

    private ConvertedSaveForm CreateRebuildDialog(ShuffleProfile? found) =>
        new(_folder.Text, _backupRoot, null, found?.Seed, _workspace, found?.IncludesProtagonist, _plugins);

    private void AcceptConvertedSave(ConvertedSaveForm dialog)
    {
        if (dialog.Result is not ApplyResult result || dialog.CreatedBindingPath is not string path) return;
        PresetStaged |= dialog.PresetStaged;
        _lastBackup = result.BackupManifestPath;
        _folder.Text = dialog.DestinationFolder;
        Discover();
        foreach (ListViewItem row in _bindings.Items)
            if (row.Tag is BindingSummary summary && summary.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
            { row.Selected = true; row.EnsureVisible(); break; }
        LoadBinding(path);
        _status.Text = (dialog.PresetStaged ? "Review the preset in the launcher. " : "") +
            $"Load {dialog.CreatedNativePath} to check your rebuilt save. Your backup is at {result.BackupManifestPath}";
        RefreshState();
    }

    private void Discover()
    {
        if (_folder.Text.Length == 0) { BrowseFolder(); return; }
        _document = null;
        _candidate = null;
        _previewWarning = null;
        _pairs.Items.Clear();
        _map.Rows.Clear();
        _foundSeed.Clear();
        _role.DataSource = null;
        _donor.DataSource = null;
        _selected.Text = "Select the snapshot that matches your save. The binding ID differs from the slot number.";
        _notes.Clear();
        _locks.Text = "";
        try
        {
            _conversionWarning = null;
            try { SaveConversionScope.CheckFolder(_folder.Text); }
            catch (InvalidDataException error) { _conversionWarning = error.Message; }
            var summaries = BindingDocument.Discover(_folder.Text);
            _loading = true;
            _bindings.BeginUpdate();
            _bindings.Items.Clear();
            foreach (var item in summaries.OrderByDescending(item => item.LastWriteTimeUtc))
            {
                var row = new ListViewItem(GameName(item.Game)) { Tag = item, ToolTipText = item.Status + Environment.NewLine + item.Path };
                row.SubItems.Add(item.Seed);
                row.SubItems.Add(item.LastWriteTimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                row.SubItems.Add(item.Identity);
                row.SubItems.Add(item.Status);
                _bindings.Items.Add(row);
            }
            _status.Text = summaries.Count == 0 ? "No supported binding snapshots found. You can open a binding JSON directly."
                : $"Found {summaries.Count} binding snapshots. Choose the one that matches your save.";
        }
        catch (Exception error) { ShowError(error); }
        finally { _bindings.EndUpdate(); _loading = false; RefreshState(); }
    }

    private void LoadBinding(string path, bool preservePairs = false)
    {
        try
        {
            var oldGame = _document?.Game;
            var previous = Constraints();
            _document = BindingDocument.Load(path);
            _previewWarning = _document.RebuildRestriction(_workspace != null);
            _candidate = null;
            _foundSeed.Clear();
            _pairs.Items.Clear();
            _start.Value = 0;
            var characters = ShuffleProfiles.Characters(_document.Game, _document.OriginalProfile.IncludesProtagonist);
            _role.DataSource = characters.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            PopulateDonors();
            if (preservePairs && oldGame == _document.Game)
                foreach (var pair in previous) AddPairRow(pair);
            var locks = ShuffleProfiles.RequiredLocks(_document.OriginalProfile);
            _locks.Text = locks.Count == 0 ? "" : "Protected placement: " + string.Join("; ", locks.Select(p => CharacterName(p.RoleId) + " → " + CharacterName(p.DonorId))) + ". Kept for this save.";
            _selected.Text = $"{GameName(_document.Game)} · Current seed: {_document.Seed}{Environment.NewLine}Save identity: {_document.SaveIdentity}";
            _selected.AccessibleDescription = _document.Path;
            _progress.Text = "Add the character pairs you want, then search. More pairs can take much longer to find.";
            _notes.Text = _previewWarning ?? "Identical copies of a save share the same campaign settings, even in different slots. Previewing a cast leaves your save alone.";
            PopulateMap(null);
            _status.Text = "Loaded " + _document.Path;
        }
        catch (Exception error)
        {
            _document = null; _candidate = null; _previewWarning = null; _pairs.Items.Clear(); _map.Rows.Clear();
            _role.DataSource = null; _donor.DataSource = null; _foundSeed.Clear();
            _selected.Text = path; _locks.Text = ""; _notes.Text = "";
            ShowError(error);
        }
        RefreshState();
    }

    private void PopulateDonors()
    {
        if (_document is null || _role.SelectedItem is not Character role) { _donor.DataSource = null; return; }
        _donor.DataSource = ShuffleProfiles.Characters(_document.Game, _document.OriginalProfile.IncludesProtagonist)
            .Where(c => c.SlotCost == role.SlotCost).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        int current = _document.OriginalProfile.Assignments[role.Id];
        foreach (Character candidate in _donor.Items)
            if (candidate.Id == current) { _donor.SelectedItem = candidate; break; }
    }

    private void AddPair()
    {
        if (_document is null || _role.SelectedItem is not Character role || _donor.SelectedItem is not Character donor) return;
        try
        {
            var next = Constraints().Where(p => p.RoleId != role.Id).Append(new AssignmentConstraint(role.Id, donor.Id)).ToArray();
            ShuffleProfiles.ValidateConstraints(_document.OriginalProfile, next);
            _pairs.Items.Clear();
            foreach (var pair in next) AddPairRow(pair);
            ClearCandidate();
            _start.Value = 0;
            _status.Text = $"{next.Length} requested pair(s). Other shuffled assignments can change with the new seed.";
        }
        catch (Exception error) { ShowError(error); }
        RefreshState();
    }

    private void AddPairRow(AssignmentConstraint pair)
    {
        var row = new ListViewItem(CharacterName(pair.RoleId)) { Tag = pair };
        row.SubItems.Add(CharacterName(pair.DonorId));
        _pairs.Items.Add(row);
    }

    private AssignmentConstraint[] Constraints() => _pairs.Items.Cast<ListViewItem>().Select(row => (AssignmentConstraint)row.Tag!).ToArray();

    private async Task SearchAsync()
    {
        if (_document is null || _cancellation is not null) return;
        var document = _document;
        try
        {
            var requested = Constraints();
            if (requested.Length == 0) throw new InvalidOperationException("Add at least one desired character pair first.");
            ShuffleProfiles.ValidateConstraints(document.OriginalProfile, requested);
            ClearCandidate();
            _cancellation = new CancellationTokenSource();
            RefreshState();
            _progress.Text = "Searching…";
            var progress = new Progress<SearchProgress>(value =>
            {
                if (_closing || IsDisposed) return;
                double seconds = value.Elapsed.TotalSeconds;
                _progress.Text = $"{value.Attempts:N0} attempts · {seconds:N1}s" + (seconds > 0 ? $" · {value.Attempts / seconds:N0}/sec" : "");
            });
            var result = await SeedSearch.SearchAsync(document.OriginalProfile, requested, _prefix.Text,
                decimal.ToInt64(_start.Value), decimal.ToInt32(_attempts.Value), progress, _cancellation.Token);
            if (_closing || IsDisposed) return;
            _start.Value = Math.Clamp((decimal)result.NextIndex, _start.Minimum, _start.Maximum);
            if (result.Cancelled)
            {
                _progress.Text = $"Canceled after {result.Attempts:N0} attempts. Search again to continue from index {result.NextIndex:N0}.";
                return;
            }
            if (result.Profile is null)
            {
                _progress.Text = $"No match in {result.Attempts:N0} attempts. Search again for the next batch.";
                _status.Text = "No files changed. You can keep searching with the same pairs.";
                return;
            }
            // The search offers a separate rebuilt copy, never an in-place edit.
            _previewWarning = document.RebuildRestriction(_workspace != null);
            _candidate = _previewWarning == null ? result.Profile : null;
            _foundSeed.Text = result.Profile.Seed;
            PopulateMap(result.Profile);
            _progress.Text = $"Match found after {result.Attempts:N0} attempts. Green rows change.";
            if (_candidate == null)
            {
                _notes.Text = _previewWarning;
                _status.Text = "Preview only. Copy the found seed to start a new Shuffle campaign with the same character pool.";
                return;
            }
            int changes = _candidate.Assignments.Count(pair => document.OriginalProfile.Assignments[pair.Key] != pair.Value);
            _notes.Text = $"Changed roles: {changes}. Rebuild a copy of the matching save to try the new cast at your current levels."
                + Environment.NewLine + "Choose another slot, then preview the stats and weapons. Check which save you’ll replace if the slot is occupied.";
            _status.Text = "Review the cast before rebuilding. Your original save keeps its seed and party.";
        }
        catch (OperationCanceledException) { if (!_closing) _progress.Text = "Search canceled. No files changed."; }
        catch (Exception error) { if (!_closing) ShowError(error); }
        finally
        {
            _cancellation?.Dispose(); _cancellation = null;
            if (!_closing && !IsDisposed) RefreshState();
        }
    }

    private void PopulateMap(ShuffleProfile? candidate)
    {
        _map.Rows.Clear();
        if (_document is null) return;
        foreach (int role in _document.OriginalProfile.RoleIds)
        {
            int current = _document.OriginalProfile.Assignments[role];
            int? next = candidate?.Assignments[role];
            int row = _map.Rows.Add(CharacterName(role), CharacterName(current), next is int id ? CharacterName(id) : "");
            if (next is not null && next != current) _map.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(225, 244, 226);
        }
    }

    private void ClearCandidate()
    {
        _candidate = null; _foundSeed.Clear(); PopulateMap(null);
        _notes.Text = _previewWarning ?? (_document is null ? "" : "Search for a seed to preview the cast. Other roles may change too. Your progress stays intact.");
    }

    private void ApplyCandidate()
    {
        if (_candidate is null || _document is null) return;
        try
        {
            _previewWarning = _document.RebuildRestriction(_workspace != null);
            if (_previewWarning != null)
            {
                _candidate = null;
                _notes.Text = _previewWarning;
                throw new NotSupportedException(_previewWarning);
            }
            using var dialog = CreateRebuildDialog(_candidate);
            dialog.RequireSourceIdentity(_document.SaveIdentity);
            dialog.SetSourceHint("Choose the save that matches this campaign ID: " + _document.SaveIdentity);
            if (dialog.ShowDialog(this) == DialogResult.OK) AcceptConvertedSave(dialog);
        }
        catch (Exception error) { ShowError(error); }
        RefreshState();
    }

    private void RestoreBackup()
    {
        using var dialog = new OpenFileDialog { Filter = "Backup files (*.json)|*.json", Title = "Choose backup-manifest.json from the backup folder" };
        if (_lastBackup is not null && File.Exists(_lastBackup)) { dialog.InitialDirectory = Path.GetDirectoryName(_lastBackup); dialog.FileName = Path.GetFileName(_lastBackup); }
        else if (Directory.Exists(_backupRoot)) dialog.InitialDirectory = _backupRoot;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var result = BindingTransactions.Restore(dialog.FileName);
            _lastBackup = result.BackupManifestPath;
            string? selectedPath = _document?.Path;
            Discover();
            if (selectedPath is not null && File.Exists(selectedPath)) LoadBinding(selectedPath);
            _status.Text = result.FilesChanged == 0
                ? "The files already match that backup. Nothing changed."
                : $"Restore complete. Files changed: {result.FilesChanged}. Backup: {result.BackupManifestPath}";
        }
        catch (Exception error) { ShowError(error); }
        RefreshState();
    }

    private void UpdateSelectedSummary()
    {
        if (_document is null) return;
        foreach (ListViewItem row in _bindings.Items)
            if (row.Tag is BindingSummary summary && summary.Path.Equals(_document.Path, StringComparison.OrdinalIgnoreCase))
            {
                row.SubItems[1].Text = _document.Seed;
                row.SubItems[2].Text = File.GetLastWriteTime(_document.Path).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                row.SubItems[4].Text = "Shuffle";
            }
    }

    private string CharacterName(int id) => _document is null ? id.ToString(CultureInfo.InvariantCulture) : ShuffleProfiles.GetName(_document.Game, id);
    private static string GameName(BindingGame? game) => game switch { BindingGame.SuikodenI => "Suikoden I", BindingGame.SuikodenII => "Suikoden II", _ => "Unsupported" };

    private void RefreshState()
    {
        bool searching = _cancellation is not null;
        bool loaded = _document is not null;
        bool running;
        try { running = BindingTransactions.IsGameRunning(); }
        catch { running = true; }
        _browse.Enabled = _open.Enabled = _refresh.Enabled = _bindings.Enabled = !searching;
        _bindVanilla.Enabled = !searching && (_workspace != null || _conversionWarning == null);
        _role.Enabled = _donor.Enabled = _add.Enabled = _remove.Enabled = loaded && !searching;
        _prefix.Enabled = _start.Enabled = _attempts.Enabled = loaded && !searching;
        _search.Enabled = loaded && !searching && _pairs.Items.Count > 0 && _conversionWarning == null;
        _cancel.Enabled = searching && _cancellation?.IsCancellationRequested != true;
        _apply.Enabled = _candidate is not null && !running && !searching && _conversionWarning == null && _previewWarning == null;
        _restore.Enabled = !running && !searching;
        _openBackup.Enabled = !searching;
        _gameState.Text = running ? "Game is running or its state cannot be checked. Close it before creating a rebuilt save or restoring a backup."
            : "Game is closed. Review the destination and backup plan before writing a rebuilt save.";
        if (_previewWarning != null) _gameState.Text = "Preview only for this save. Search for a seed to use in a new game. Your current campaign will stay unchanged.";
        if (_conversionWarning != null) _gameState.Text = _conversionWarning;
        _gameState.ForeColor = running || _conversionWarning != null || _previewWarning != null ? Color.DarkGoldenrod : Color.DarkGreen;
    }

    private void ShowError(Exception error)
    {
        _status.Text = BindingErrors.ForPlayer(error);
        ShowBindingError(this, Text, error);
    }

    internal static void ShowBindingError(Form owner, string title, Exception error)
    {
        string message = BindingErrors.ForPlayer(error);
        if (message == error.Message)
        {
            MessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        TaskDialog.ShowDialog(owner, new TaskDialogPage
        {
            Caption = title,
            Text = message,
            Icon = TaskDialogIcon.Warning,
            Buttons = { TaskDialogButton.OK },
            Expander = new TaskDialogExpander
            {
                CollapsedButtonText = "Show technical details",
                ExpandedButtonText = "Hide technical details",
                Text = error.Message
            }
        });
    }

    internal void RenderPreview(string directory)
    {
        try
        {
            if (_document is null)
            {
                foreach (ListViewItem row in _bindings.Items)
                {
                    if (row.Tag is not BindingSummary summary) continue;
                    try { _ = BindingDocument.Load(summary.Path); }
                    catch { continue; }
                    LoadBinding(summary.Path);
                    break;
                }
            }
            Directory.CreateDirectory(directory);
            PerformLayout(); Refresh();
            using var image = new Bitmap(Width, Height);
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            // Native ComboBox WM_PRINT omits selected text on some Windows themes.
            using (var graphics = Graphics.FromImage(image)) DrawPreviewComboText(graphics, this);
            image.Save(Path.Combine(directory, "binding-editor.png"), ImageFormat.Png);
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "render-error.txt"), error.ToString());
        }
        finally { Close(); }
    }

    private void DrawPreviewComboText(Graphics graphics, Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible) continue;
            if (child is ComboBox combo && combo.SelectedItem is not null)
            {
                Point origin = combo.PointToScreen(Point.Empty);
                var bounds = new Rectangle(origin.X - Left + 2, origin.Y - Top + 2,
                    Math.Max(0, combo.Width - SystemInformation.VerticalScrollBarWidth - 5), Math.Max(0, combo.Height - 4));
                using var background = new SolidBrush(combo.Enabled ? combo.BackColor : SystemColors.Control);
                graphics.FillRectangle(background, bounds);
                bounds.X += 1;
                TextRenderer.DrawText(graphics, combo.GetItemText(combo.SelectedItem), combo.Font, bounds,
                    combo.Enabled ? combo.ForeColor : SystemColors.GrayText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            DrawPreviewComboText(graphics, child);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _cancellation?.Cancel(); }
        base.Dispose(disposing);
    }

    private static ComboBox Choice() => new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private static NumericUpDown Number(decimal min, decimal max, decimal value) => new() { Minimum = min, Maximum = max, Value = value, Dock = DockStyle.Fill, ThousandsSeparator = true };
    private static Button Button(string text) => new() { Text = text, AutoSize = true, Height = 29, Margin = new Padding(3), Padding = new Padding(5, 1, 5, 1) };
    private static Label Note(string text) => new() { Text = text, Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3) };
    private static GroupBox Group(string text) => new() { Text = text, Dock = DockStyle.Fill, Padding = new Padding(9), Margin = new Padding(4) };
    private static TableLayoutPanel Grid(int columns, int rows) => new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, Margin = new Padding(0) };
        flow.Controls.AddRange(controls);
        return flow;
    }
}
