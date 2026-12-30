using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Library;

namespace StarsOfDestiny.Music.Manager;

internal sealed partial class MainForm
{
    private static readonly string[] AudioExtensions =
    {
        ".mp3", ".ogg", ".wav", ".flac", ".m4a", ".aac", ".opus", ".aif", ".aiff",
        ".nsf", ".nsfe", ".spc", ".psf", ".minipsf", ".psf2", ".minipsf2",
    };

    private const string ProfileExtension = ".sodmusic.json";
    private readonly Dictionary<(MusicGame, string), DraftCue> _draft = new();
    private readonly ListBox _playlist = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = "Replacement playlist" };
    private readonly Label _playlistLabel = TextLabel();
    private readonly Label _draftStatus = TextLabel();
    private readonly Button _replaceTracks = Button("Replace…");
    private readonly Button _addTracks = Button("Add tracks…");
    private readonly Button _removeTrack = Button("Remove track");
    private readonly Button _useOriginal = Button("Use original");
    private readonly Button _previewOriginal = Button("Play original");
    private readonly Button _previewCustom = Button("Play selected");
    private readonly Button _stopPreview = Button("Stop preview");
    private readonly Button _loadProfile = Button("Load Profile…");
    private readonly Button _saveProfile = Button("Save Profile As…");
    private readonly Button _resetAll = Button("Reset All…");
    private readonly Button _apply = Button("Apply Changes");
    private readonly System.Windows.Forms.Timer _previewTimer = new();
    private AudioWorkFolder? _previewFolder;
    private SoundPlayer? _previewPlayer;
    private bool _playlistChanged;
    private string? _profileName;

    private bool HasEdits => _library != null && (_playlistChanged ||
        _applied.NormalizeImports != _normalize.Checked || _applied.Settings.Enabled != _enabled.Checked ||
        (decimal)_applied.Settings.TargetLufs != _lufs.Value || (decimal)_applied.Settings.TruePeakDb != _peak.Value ||
        (decimal)_applied.Settings.LoudnessRange != _range.Value);

    private DraftCue? FindDraft(MusicCatalogEntry entry) => _draft.GetValueOrDefault((entry.Game, entry.Bank));
    private DraftCue? CurrentDraft => SelectedEntry == null ? null : FindDraft(SelectedEntry);

    private void WireEditingControls()
    {
        _replaceTracks.Click += async (_, _) => await ChooseSourcesAsync(append: false);
        _addTracks.Click += async (_, _) => await ChooseSourcesAsync(append: true);
        _removeTrack.Click += (_, _) => RemoveSelectedTrack();
        _useOriginal.Click += (_, _) => UseOriginalSelected();
        _previewOriginal.Click += async (_, _) => await PreviewAsync(original: true);
        _previewCustom.Click += async (_, _) => await PreviewAsync(original: false);
        _playlist.DoubleClick += async (_, _) => await PreviewAsync(original: false);
        _stopPreview.Click += (_, _) => StopPreview(showStatus: true);
        _previewTimer.Tick += (_, _) => StopPreview(showStatus: true);
        _loadProfile.Click += (_, _) => RunUi(PickProfileToLoad);
        _saveProfile.Click += async (_, _) => await PickProfileToSaveAsync();
        _apply.Click += async (_, _) => await ApplyEditsAsync();
        _resetAll.Click += (_, _) => ResetDraft();
        _normalize.CheckedChanged += (_, _) => UpdateDirtyState();
        _playlist.SelectedIndexChanged += (_, _) => UpdateSelectionButtons();
        _loop.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || CurrentDraft is not { } cue) return;
            cue.LoopMode = SelectedLoop();
            _playlistChanged = true;
            UpdateDirtyState();
        };
        _grid.AllowDrop = true;
        _grid.DragEnter += UpdateDropTarget;
        _grid.DragOver += UpdateDropTarget;
        _grid.DragDrop += async (_, args) =>
        {
            if (DropRow(args) is not { } row || args.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
            _grid.CurrentCell = row.Cells["Track"];
            await QueueSourcesAsync((MusicCatalogEntry)row.Tag!, files, append: true);
        };
    }

    private Control BuildLibrary()
    {
        var layout = Grid(2, 3);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var filters = Grid(3, 1);
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 158));
        filters.Controls.Add(_search, 0, 0);
        filters.Controls.Add(_show, 1, 0);
        filters.Controls.Add(_order, 2, 0);
        layout.Controls.Add(filters, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Drop one or more songs onto a cue to add them to its playlist.",
            ForeColor = Muted,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
        }, 0, 1);
        ConfigureGrid();
        layout.Controls.Add(_grid, 0, 2);

        var selected = Group("Selected cue");
        var controls = Grid(1, 10);
        controls.Padding = new Padding(5);
        foreach (int height in new[] { 44, 81, 24, 0, 34, 34, 38, 34, 33, 24 })
            controls.RowStyles.Add(new RowStyle(height == 0 ? SizeType.Percent : SizeType.Absolute, height == 0 ? 100 : height));
        _bank.Font = new Font(Font, FontStyle.Bold);
        controls.Controls.Add(_bank, 0, 0);
        controls.Controls.Add(_details, 0, 1);
        controls.Controls.Add(_playlistLabel, 0, 2);
        controls.Controls.Add(_playlist, 0, 3);
        controls.Controls.Add(Buttons(_replaceTracks, _addTracks), 0, 4);
        controls.Controls.Add(Buttons(_removeTrack, _useOriginal), 0, 5);
        controls.Controls.Add(_loop, 0, 6);
        controls.Controls.Add(Buttons(_previewOriginal, _previewCustom), 0, 7);
        controls.Controls.Add(Buttons(_stopPreview), 0, 8);
        controls.Controls.Add(new Label { Text = "Previews play up to 60 seconds.", ForeColor = Muted, Dock = DockStyle.Fill }, 0, 9);
        selected.Controls.Add(controls);
        layout.Controls.Add(selected, 1, 0);
        layout.SetRowSpan(selected, 3);
        return layout;
    }

    private Control BuildFooter()
    {
        var layout = Grid(2, 3);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        _apply.Font = new Font(Font, FontStyle.Bold);
        var commands = Buttons(_loadProfile, _saveProfile, _resetAll, _apply, _cancel);
        layout.Controls.Add(commands, 0, 0);
        layout.SetColumnSpan(commands, 2);
        var info = Grid(2, 1);
        info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        info.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 265));
        _draftStatus.TextAlign = ContentAlignment.MiddleRight;
        _draftStatus.ForeColor = Muted;
        info.Controls.Add(_status, 0, 0);
        info.Controls.Add(_draftStatus, 1, 0);
        layout.Controls.Add(info, 0, 1);
        layout.SetColumnSpan(info, 2);
        layout.Controls.Add(_progress, 0, 2);
        layout.SetColumnSpan(_progress, 2);
        _cancel.Visible = false;
        return layout;
    }

    private Control BuildRetroSetup()
    {
        var layout = Grid(1, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 165));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 145));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var formats = Group("Supported console decoders");
        formats.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            Text =
            "NES NSF and NSFE · NotSo Fatso\nSuper Nintendo SPC · SNESAPU\nPlayStation PSF and miniPSF · Highly Experimental\nPlayStation 2 PSF2 and miniPSF2 · Highly Experimental"
        });
        layout.Controls.Add(formats, 0, 0);
        var instructions = Group("Console imports");
        instructions.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ForeColor = Muted,
            Text =
            "Drop the files or select Add tracks. Choose a song, duration, and fade for each console file before it joins the queue. Keep miniPSF and miniPSF2 files beside the library files they reference. Apply Changes starts conversion and updates the game library."
        });
        layout.Controls.Add(instructions, 0, 1);
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            Text = "Keep the tools folder from the full Music Manager installation. The launcher looks for the decoders under StarsOfDestiny Music Manager\\tools in your game folder. You can use all editor features here without starting the separate app."
        }, 0, 2);
        return layout;
    }

    internal void LoadInstallation(string folder)
    {
        if (_busy) return;
        try
        {
            var library = new MusicLibrary(folder);
            var applied = MusicProgramFile.Load(library, _legacyNormalize);
            StopPreview(showStatus: false);
            _library = library;
            _applied = applied;
            _folder.Text = library.GameDirectory;
            _libraryPath.Text = "Music files and profiles under\n" + library.RootDirectory;
            RefreshRuntimeStatus();
            SetDraft(applied, changed: false, profileName: null);
            SetStatus("Active soundtrack loaded.");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            if (_library == null)
            {
                _installation.Text = "Choose the Suikoden I and II HD Remaster folder.";
                _libraryPath.Text = "No library loaded.";
                RefreshRows();
            }
            SetStatus(error.Message);
        }
    }

    private void ReloadInstallation(string folder)
    {
        if (ConfirmDiscard("Reload the active soundtrack and discard your unapplied edits?")) LoadInstallation(folder);
    }

    internal void RefreshRows()
    {
        string? selectedBank = SelectedEntry?.Bank;
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            _grid.Rows.Clear();
            string query = _search.Text.Trim();
            var entries = MusicCatalog.All.Where(entry => entry.Game == CurrentGame).ToArray();
            DataGridViewRow? selectedRow = null;
            foreach (MusicCatalogEntry entry in SoundtrackCatalog.Ordered(entries, _order.SelectedIndex))
            {
                DraftCue? cue = FindDraft(entry);
                if (_show.SelectedIndex == 1 && cue == null || _show.SelectedIndex == 2 && cue != null ||
                    _show.SelectedIndex == 3 && SoundtrackCatalog.HasSoundtrackMatch(entry)) continue;
                if (!SoundtrackCatalog.Matches(entry, query) && cue?.Tracks.Any(track => track.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) != true) continue;
                DataGridViewRow row = _grid.Rows[_grid.Rows.Add()];
                row.Tag = entry;
                row.Cells["Bank"].Value = entry.Bank;
                row.Cells["Cue"].Value = entry.CueName;
                int queued = cue?.Tracks.Count(track => track.Queued != null) ?? 0;
                int count = cue?.Tracks.Count ?? 0;
                row.Cells["Assignment"].Value = queued > 0 ? $"{queued} queued" : count > 1 ? $"Shuffle · {count}" : cue == null ? "Original" : "Custom";
                row.Cells["Source file"].Value = cue == null ? "" : count == 1 ? cue.Tracks[0].Name : $"{count} tracks";
                row.Cells["LUFS"].Value = count == 1 ? cue?.Tracks[0].Saved?.Normalization.OutputLufs?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—" : "—";
                row.Cells["Track"].Value = SoundtrackCatalog.DisplayTitle(entry);
                row.Cells["Where / context"].Value = SoundtrackCatalog.DisplayUsage(entry);
                row.Cells["Disc / #"].Value = SoundtrackCatalog.DiscTrack(entry);
                string details = SoundtrackCatalog.Details(entry) + (MusicDescriptions.Find(entry.Game, entry.Bank)?.GalleryTitle ?? "");
                row.Cells["Track"].ToolTipText = details;
                row.Cells["Disc / #"].ToolTipText = details;
                row.Cells["Where / context"].ToolTipText = details;
                if (entry.Bank == selectedBank) selectedRow = row;
            }
            int assigned = _draft.Values.Count(cue => cue.Entry.Game == CurrentGame);
            _counts.Text = $"{entries.Length} cues · {assigned} custom\n{_grid.Rows.Count} shown";
            if (_grid.Rows.Count > 0) _grid.CurrentCell = (selectedRow ?? _grid.Rows[0]).Cells["Track"];
        }
        finally { _loading = wasLoading; }
        ShowSelection();
    }

    private void ShowSelection()
    {
        MusicCatalogEntry? entry = SelectedEntry;
        DraftCue? cue = CurrentDraft;
        int previous = _playlist.SelectedIndex;
        bool wasLoading = _loading;
        _loading = true;
        _playlist.BeginUpdate();
        try
        {
            _bank.Text = entry == null ? "Select a cue" : $"{SoundtrackCatalog.DisplayTitle(entry)}\n{entry.Game} / {entry.Bank}";
            _details.Text = entry == null ? "" : string.Join(Environment.NewLine, new[]
            {
                SoundtrackCatalog.DisplayUsage(entry), SoundtrackCatalog.Details(entry), OriginalLoopDescription(entry),
            }.Where(line => !string.IsNullOrWhiteSpace(line))).Replace("\n", Environment.NewLine).Replace("\r\r\n", "\r\n");
            _details.SelectionStart = 0;
            _details.SelectionLength = 0;
            _playlist.Items.Clear();
            if (cue != null)
            {
                _playlist.Items.AddRange(cue.Tracks.Cast<object>().ToArray());
                _playlist.SelectedIndex = Math.Clamp(previous, 0, cue.Tracks.Count - 1);
            }
            _playlistLabel.Text = cue?.Tracks.Count > 1 ? $"Playlist · {cue.Tracks.Count} tracks shuffled on replay" : "Replacement audio";
            MusicLoopMode mode = cue?.LoopMode ?? (entry?.OriginalLoop == null ? MusicLoopMode.Once : MusicLoopMode.Original);
            if (_loop.Items.Count > 0) _loop.SelectedItem = _loop.Items.Cast<LoopChoice>().Single(choice => choice.Mode == mode);
        }
        finally
        {
            _playlist.EndUpdate();
            _loading = wasLoading;
        }
        UpdateSelectionButtons();
        UpdateDirtyState();
    }

    private void UpdateSelectionButtons()
    {
        bool valid = !_busy && _library != null && SelectedEntry != null;
        _replaceTracks.Enabled = _addTracks.Enabled = _previewOriginal.Enabled = valid;
        _loop.Enabled = _useOriginal.Enabled = valid && CurrentDraft != null;
        _removeTrack.Enabled = _previewCustom.Enabled = valid && _playlist.SelectedItem is DraftTrack;
        _stopPreview.Enabled = _previewPlayer != null && !_busy;
    }

    private void UpdateDirtyState()
    {
        bool valid = !_busy && _library != null;
        _loadProfile.Enabled = _saveProfile.Enabled = _resetAll.Enabled = valid;
        _apply.Enabled = valid && HasEdits;
        _apply.Text = HasEdits ? "Apply Changes *" : "Apply Changes";
        int queued = _draft.Values.Sum(cue => cue.Tracks.Count(track => track.Queued != null));
        _draftStatus.Text = _library == null ? "" : queued > 0 ? $"{queued} queued · {(_profileName ?? "Active library")}" : (_profileName ?? "Active library");
    }

    private void SetDraft(MusicProgram program, bool changed, string? profileName)
    {
        _loading = true;
        try
        {
            _draft.Clear();
            foreach (CuePlaylist cue in program.Playlists)
            {
                MusicCatalogEntry entry = MusicCatalog.Find(cue.Game, cue.Bank)!;
                _draft.Add((cue.Game, cue.Bank), new DraftCue(entry, cue.LoopMode, cue.Tracks.Select(track => new DraftTrack(track, null))));
            }
            _enabled.Checked = program.Settings.Enabled;
            _normalize.Checked = program.NormalizeImports;
            _lufs.Value = Clamp((decimal)program.Settings.TargetLufs, _lufs);
            _peak.Value = Clamp((decimal)program.Settings.TruePeakDb, _peak);
            _range.Value = Clamp((decimal)program.Settings.LoudnessRange, _range);
            _playlistChanged = changed;
            _profileName = profileName;
        }
        finally { _loading = false; }
        RefreshRows();
    }

    private DataGridViewRow? DropRow(DragEventArgs args)
    {
        if (_busy || _library == null || args.Data?.GetDataPresent(DataFormats.FileDrop) != true) return null;
        Point point = _grid.PointToClient(new Point(args.X, args.Y));
        var hit = _grid.HitTest(point.X, point.Y);
        return hit.Type == DataGridViewHitTestType.Cell && hit.RowIndex >= 0 && _grid.Rows[hit.RowIndex].Tag is MusicCatalogEntry
            ? _grid.Rows[hit.RowIndex] : null;
    }

    private void UpdateDropTarget(object? sender, DragEventArgs args)
    {
        var row = DropRow(args);
        args.Effect = row == null ? DragDropEffects.None : DragDropEffects.Copy;
        if (row != null && _grid.CurrentRow != row) _grid.CurrentCell = row.Cells["Track"];
    }

    private async Task ChooseSourcesAsync(bool append)
    {
        if (_busy || _library == null || SelectedEntry is not { } entry) return;
        string patterns = string.Join(';', AudioExtensions.Select(extension => "*" + extension));
        using var picker = new OpenFileDialog
        {
            Title = $"{(append ? "Add tracks to" : "Replace audio for")} {entry.Bank}",
            Filter = $"Audio and playlists|{patterns};*.m3u;*.m3u8|All files|*.*",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (picker.ShowDialog(this) == DialogResult.OK) await QueueSourcesAsync(entry, picker.FileNames, append);
    }

    private Task QueueSourcesAsync(MusicCatalogEntry entry, string[] inputs, bool append) => RunEditorJobAsync(async cancellation =>
    {
        var paths = ExpandInputs(inputs).ToArray();
        int currentCount = append ? FindDraft(entry)?.Tracks.Count ?? 0 : 0;
        if (currentCount + paths.Length > MusicProgramFile.TracksPerCue)
            throw new InvalidOperationException($"Each cue can have up to {MusicProgramFile.TracksPerCue} replacement tracks.");
        var requests = new List<ImportRequest>();
        foreach (string source in paths)
        {
            cancellation.ThrowIfCancellationRequested();
            RetroRenderPlan? plan = null;
            if (RetroAudioService.Supports(source))
            {
                SetStatus($"Reading {Path.GetFileName(source)}…");
                var metadata = await RetroAudioService.ProbeAsync(source, cancellation, _library?.GameDirectory);
                using var picker = new RetroImportDialog(metadata, entry.OriginalLoop == true);
                if (picker.ShowDialog(this) != DialogResult.OK) continue;
                plan = new RetroRenderPlan(metadata, picker.SelectedTrack, picker.DurationSeconds, picker.FadeSeconds);
            }
            requests.Add(new ImportRequest(source, plan));
        }
        cancellation.ThrowIfCancellationRequested();
        QueueTracks(entry, requests, append);
    });

    private static IEnumerable<string> ExpandInputs(IEnumerable<string> inputs)
    {
        foreach (string input in inputs)
        {
            string path = Path.GetFullPath(input);
            if (!File.Exists(path)) throw new FileNotFoundException($"Can't find {Path.GetFileName(path)}.", path);
            if (!Path.GetExtension(path).Equals(".m3u", StringComparison.OrdinalIgnoreCase) &&
                !Path.GetExtension(path).Equals(".m3u8", StringComparison.OrdinalIgnoreCase))
            {
                yield return path;
                continue;
            }
            if (new FileInfo(path).Length > 256 * 1024) throw new IOException("The playlist file is too large.");
            foreach (string line in File.ReadLines(path).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')))
            {
                if (line.Contains("://", StringComparison.Ordinal)) throw new IOException("M3U playlists must reference local audio files.");
                string item = Path.GetFullPath(line.Trim('"'), Path.GetDirectoryName(path)!);
                if (!AudioExtensions.Contains(Path.GetExtension(item), StringComparer.OrdinalIgnoreCase))
                    throw new IOException($"The playlist entry {Path.GetFileName(item)} is not a supported audio file.");
                if (!File.Exists(item)) throw new FileNotFoundException($"The playlist audio {Path.GetFileName(item)} is missing.", item);
                yield return item;
            }
        }
    }

    internal void QueueTracks(MusicCatalogEntry entry, IReadOnlyList<ImportRequest> sources, bool append)
    {
        RequireLibrary();
        if (sources.Count == 0) { SetStatus("No files queued."); return; }
        DraftCue? previous = FindDraft(entry);
        var tracks = append && previous != null ? new List<DraftTrack>(previous.Tracks) : new List<DraftTrack>();
        tracks.AddRange(sources.Select(source => new DraftTrack(null, source)));
        if (tracks.Count > MusicProgramFile.TracksPerCue)
            throw new InvalidOperationException($"Each cue can have up to {MusicProgramFile.TracksPerCue} tracks.");
        var loop = previous?.LoopMode ?? (entry.OriginalLoop.HasValue ? MusicLoopMode.Original : MusicLoopMode.Once);
        _draft[(entry.Game, entry.Bank)] = new DraftCue(entry, loop, tracks);
        _playlistChanged = true;
        RefreshRows();
        SetStatus($"Queued {sources.Count} for {entry.Bank}. Apply Changes begins conversion.");
    }

    private void RemoveSelectedTrack()
    {
        if (_busy || CurrentDraft is not { } cue || _playlist.SelectedIndex < 0) return;
        cue.Tracks.RemoveAt(_playlist.SelectedIndex);
        if (cue.Tracks.Count == 0) _draft.Remove((cue.Entry.Game, cue.Entry.Bank));
        MarkPlaylistEdited("Track removed from the draft.");
    }

    internal void UseOriginalSelected()
    {
        if (_busy || SelectedEntry is not { } entry || !_draft.Remove((entry.Game, entry.Bank))) return;
        MarkPlaylistEdited($"{entry.Bank} will use its original music after you apply the draft.");
    }

    private void MarkPlaylistEdited(string status)
    {
        _playlistChanged = true;
        RefreshRows();
        SetStatus(status);
    }

    private bool ConfirmDiscard(string prompt) => !HasEdits ||
        MessageBox.Show(this, prompt, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    private void ResetDraft()
    {
        if (_library == null || MessageBox.Show(this,
                "Reset both games to their original music and reset loudness settings? The reset takes effect when you apply it.",
                "Reset soundtrack", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        ResetAllEdits();
    }

    internal void ResetAllEdits()
    {
        StopPreview(showStatus: false);
        SetDraft(new MusicProgram(), changed: true, profileName: null);
        SetStatus("Choose Apply Changes to reset the music in both games.");
    }

    private void PickProfileToLoad()
    {
        string folder = MusicLibraryEditor.ProfilesDirectory(RequireLibrary());
        if (!Directory.Exists(folder)) { SetStatus("Save a profile first to make it available here."); return; }
        using var picker = new OpenFileDialog { InitialDirectory = folder, Filter = "Music profiles|*.sodmusic.json", CheckFileExists = true, Title = "Load Music Profile" };
        if (picker.ShowDialog(this) == DialogResult.OK && ConfirmDiscard("Load this profile and discard your unapplied edits?")) LoadProfile(picker.FileName);
    }

    internal void LoadProfile(string path)
    {
        var library = RequireLibrary();
        var profile = MusicProgramFile.ReadProfile(MusicLibraryEditor.ProfilePath(library, path));
        StopPreview(showStatus: false);
        SetDraft(profile, changed: true, profileName: Path.GetFileName(path)[..^ProfileExtension.Length]);
        SetStatus($"Loaded {_profileName}. Apply Changes activates this profile.");
    }

    private async Task PickProfileToSaveAsync()
    {
        try
        {
            string folder = MusicLibraryEditor.ProfilesDirectory(RequireLibrary());
            Directory.CreateDirectory(folder);
            using var picker = new SaveFileDialog
            {
                InitialDirectory = folder,
                Title = "Save Music Profile",
                Filter = "Music profiles|*.sodmusic.json",
                AddExtension = false,
                FileName = (_profileName ?? "New profile") + ProfileExtension,
                OverwritePrompt = false,
            };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string path = picker.FileName.EndsWith(ProfileExtension, StringComparison.OrdinalIgnoreCase)
                ? picker.FileName : picker.FileName + ProfileExtension;
            path = MusicLibraryEditor.ProfilePath(RequireLibrary(), path);
            if (File.Exists(path) && MessageBox.Show(this, $"Replace the saved profile {Path.GetFileName(path)}?", Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            await ApplyEditsAsync(path);
        }
        catch (Exception error) { ShowError(error); }
    }

    private Task ApplyEditsAsync(string? profile = null) => RunEditorJobAsync(cancellation => SaveDraftAsync(profile, cancellation));

    internal async Task SaveDraftAsync(string? profile, CancellationToken cancellation)
    {
        MusicLibrary library = RequireLibrary();
        if (profile == null)
        {
            if (!HasEdits) return;
            MusicLibrary.AssertGameClosed();
            string installed = Path.Combine(library.GameDirectory, "BepInEx", "plugins", "StarsOfDestinyMusic", "StarsOfDestiny.Music.Plugin.dll");
            if (File.Exists(installed) && Version.TryParse(FileVersionInfo.GetVersionInfo(installed).FileVersion, out var version) && version < new Version(0, 1, 6))
                throw new IOException("Update the Stars of Destiny Music plugin to version 0.1.6 or later before applying playlists.");
        }

        StopPreview(showStatus: false);
        DraftCue[] cues = _draft.Values.OrderBy(cue => cue.Entry.Game).ThenBy(cue => cue.Entry.Bank, StringComparer.Ordinal).ToArray();
        var settings = SettingsFromControls();
        foreach (DraftCue cue in cues) EnsureLoopKnown(cue.Entry, cue.LoopMode);
        bool normalize = _normalize.Checked;
        var audio = new AudioJobs(_audioPreparation, _ffmpeg.Text.Trim().Trim('"'), _library?.GameDirectory);
        var requests = cues.SelectMany(cue => cue.Tracks).Select(track => track.Queued).OfType<ImportRequest>().Distinct().ToArray();
        var results = new ConcurrentDictionary<ImportRequest, (PlaylistTrack Track, string Path)>();
        var temporary = new ConcurrentBag<AudioWorkFolder>();
        int finished = 0;
        var progress = new Progress<int>(count => SetStatus($"Converted {count} of {requests.Length}…"));
        try
        {
            SetStatus(requests.Length == 0 ? "Saving the soundtrack…" : $"Converting {requests.Length} queued files…");
            await Parallel.ForEachAsync(requests, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancellation }, async (request, token) =>
            {
                try
                {
                    var work = new AudioWorkFolder();
                    temporary.Add(work);
                    results[request] = await audio.PrepareAsync(request, work, settings, normalize, token, null).ConfigureAwait(false);
                    ((IProgress<int>)progress).Report(Interlocked.Increment(ref finished));
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    throw new IOException($"{request.SourceName}: {error.Message}", error);
                }
            });

            var program = new MusicProgram { Generation = _applied.Generation, Settings = settings, NormalizeImports = normalize };
            foreach (DraftCue cue in cues)
            {
                program.Playlists.Add(new CuePlaylist
                {
                    Game = cue.Entry.Game,
                    Bank = cue.Entry.Bank,
                    LoopMode = cue.LoopMode,
                    Tracks = cue.Tracks.Select(track => track.Saved ?? results[track.Queued!].Track)
                        .DistinctBy(track => track.Sha256, StringComparer.OrdinalIgnoreCase).ToList(),
                });
            }
            var files = results.Values.ToDictionary(result => result.Track, result => result.Path);
            var saved = await Task.Run(() => MusicLibraryEditor.Commit(library, program, files, profile, cancellation), cancellation);
            if (profile == null) _applied = saved;
            SetDraft(saved, changed: profile != null, profileName: profile == null ? _profileName : Path.GetFileName(profile)[..^ProfileExtension.Length]);
            SavePreferences();
            SetStatus(profile == null ? $"Applied {saved.Playlists.Count} cue playlists. Launch or restart the game to use them."
                : $"Saved {_profileName}. Select Apply Changes to use it in the game.");
        }
        finally
        {
            await Task.Run(() => { foreach (AudioWorkFolder work in temporary) work.Dispose(); });
        }
    }

    private Task PreviewAsync(bool original) => RunEditorJobAsync(async cancellation =>
    {
        if (SelectedEntry is not { } entry) return;
        MusicLibrary library = RequireLibrary();
        DraftTrack? track = _playlist.SelectedItem as DraftTrack;
        if (!original && track == null) return;
        StopPreview(showStatus: false);
        string name = original ? SoundtrackCatalog.DisplayTitle(entry) : track!.Name;
        SetStatus($"Preparing preview for {name}…");
        var audio = new AudioJobs(_audioPreparation, _ffmpeg.Text.Trim().Trim('"'), _library?.GameDirectory);
        MusicSettings settings = SettingsFromControls();
        bool normalize = _normalize.Checked;
        var work = new AudioWorkFolder();
        try
        {
            string wave = await Task.Run(async () =>
            {
                if (original) return await audio.PreviewOriginalAsync(library, entry, work, cancellation);
                string source = track!.Saved is { } saved ? MusicProgramFile.Resolve(library, entry.Game, saved, verifyHash: true)
                    : (await audio.PrepareAsync(track.Queued!, work, settings, normalize, cancellation, null)).AudioPath;
                return await audio.PreviewAudioAsync(source, work, cancellation);
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var player = new SoundPlayer(wave);
            try { player.Load(); player.Play(); }
            catch { player.Dispose(); throw; }
            _previewPlayer = player;
            _previewFolder = work;
            _previewTimer.Interval = Math.Clamp((int)(new FileInfo(wave).Length / 192 + 500), 500, AudioJobs.PreviewSeconds * 1000 + 500);
            _previewTimer.Start();
            SetStatus($"Playing {(original ? "original" : "custom")} preview · {name}");
        }
        finally { if (_previewFolder != work) work.Dispose(); }
    });

    private void StopPreview(bool showStatus)
    {
        _previewTimer.Stop();
        if (_previewPlayer != null)
        {
            _previewPlayer.Stop();
            _previewPlayer.Dispose();
            _previewPlayer = null;
            _previewFolder?.Dispose();
            _previewFolder = null;
            if (showStatus) SetStatus("Preview stopped.");
        }
        UpdateSelectionButtons();
    }

    private async Task RunEditorJobAsync(Func<CancellationToken, Task> action)
    {
        if (_busy || _library == null) return;
        using var cancellation = new CancellationTokenSource();
        _importCancellation = cancellation;
        SetBusy(true);
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) { SetStatus("Cancelled. Your draft is available to continue editing."); }
        catch (Exception error) { ShowError(error); }
        finally
        {
            _importCancellation = null;
            SetBusy(false);
            if (_closeAfterCancellation && IsHandleCreated) BeginInvoke(Close);
        }
    }

    private void OnEditorClosing(object? sender, FormClosingEventArgs args)
    {
        if (_busy)
        {
            args.Cancel = true;
            _closeAfterCancellation = true;
            _importCancellation?.Cancel();
            SetStatus("Cancelling the current job…");
            return;
        }
        _closeAfterCancellation = false;
        if (!ConfirmDiscard("Close Music Manager and discard your unapplied edits?")) { args.Cancel = true; return; }
        StopPreview(showStatus: false);
        _previewTimer.Dispose();
        SavePreferences();
    }
}
