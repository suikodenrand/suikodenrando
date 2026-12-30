using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Library;

namespace StarsOfDestiny.Music.Manager;

internal sealed partial class MainForm : Form
{
    private sealed record LoopChoice(MusicLoopMode Mode, string Text)
    {
        public override string ToString()
        {
            return Text;
        }
    }

    private sealed class AppComboBox : ComboBox
    {
        internal AppComboBox()
        {
            base.DropDownStyle = ComboBoxStyle.DropDownList;
            base.DrawMode = DrawMode.OwnerDrawFixed;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index >= 0)
            {
                TextRenderer.DrawText(e.Graphics, GetItemText(base.Items[e.Index]), Font, e.Bounds, e.ForeColor, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
            }
            e.DrawFocusRectangle();
        }
    }

    private static readonly Color Navy = Color.FromArgb(14, 43, 69);

    private static readonly Color Muted = Color.FromArgb(84, 94, 105);

    private readonly TextBox _folder = new TextBox
    {
        Dock = DockStyle.Fill,
        ReadOnly = true
    };

    private readonly ComboBox _game = Choice();

    private readonly TextBox _search = new TextBox
    {
        Dock = DockStyle.Fill,
        PlaceholderText = "Search by title, location, file name or bank ID…"
    };

    private readonly ComboBox _show = Choice();

    private readonly ComboBox _order = Choice();

    private readonly DataGridView _grid = new DataGridView();

    private readonly TabControl _tabs = new TabControl
    {
        Dock = DockStyle.Fill,
        Padding = new Point(13, 6)
    };

    private readonly Label _installation = TextLabel();

    private readonly Label _counts = TextLabel();

    private readonly Label _status = TextLabel();

    private readonly Label _bank = TextLabel();

    private readonly TextBox _details = new TextBox
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.None,
        BackColor = Color.FromArgb(244, 245, 247),
        ForeColor = Muted,
        WordWrap = true
    };

    private readonly Label _libraryPath = TextLabel();

    private readonly Label _runtime = TextLabel();

    private readonly ComboBox _loop = Choice();

    private readonly CheckBox _enabled = new CheckBox
    {
        Text = "Enable custom music in game",
        AutoSize = true,
        Dock = DockStyle.Fill
    };

    private readonly CheckBox _normalize = new CheckBox
    {
        Text = "Normalize imported tracks",
        Checked = true,
        AutoSize = true
    };

    private readonly NumericUpDown _lufs = Number(-70m, -5m, -18m, 1);

    private readonly NumericUpDown _peak = Number(-9m, 0m, -1.5m, 1);

    private readonly NumericUpDown _range = Number(1m, 50m, 11m, 1);

    private readonly TextBox _retroPlugins = new TextBox { Dock = DockStyle.Fill };

    private readonly TextBox _ffmpeg = new TextBox
    {
        Dock = DockStyle.Fill
    };

    private readonly ProgressBar _progress = new ProgressBar
    {
        Dock = DockStyle.Fill,
        Visible = false,
        Style = ProgressBarStyle.Marquee
    };

    private readonly Button _cancel = Button("Cancel job");

    private readonly IAudioPreparation _audioPreparation;

    private readonly bool _rememberPreferences;

    private readonly List<Control> _headerMutators = new List<Control>();

    private MusicLibrary? _library;

    private MusicProgram _applied = new();

    private CancellationTokenSource? _importCancellation;

    private bool _loading;

    private bool _busy;

    private bool _closeAfterCancellation;

    private readonly bool _legacyNormalize;

    private MusicGame CurrentGame
    {
        get
        {
            if (_game.SelectedIndex != 1)
            {
                return MusicGame.S1;
            }
            return MusicGame.S2;
        }
    }

    private MusicCatalogEntry? SelectedEntry => _grid.CurrentRow?.Tag as MusicCatalogEntry;

    internal MainForm(string? gameFolder, IAudioPreparation? audioPreparation = null, bool rememberPreferences = false, int game = 1)
    {
        _audioPreparation = audioPreparation ?? new FfmpegAudioPreparation();
        _rememberPreferences = rememberPreferences;
        ManagerPreferences managerPreferences = (rememberPreferences ? ManagerPreferences.Read() : new ManagerPreferences());
        _legacyNormalize = managerPreferences.NormalizeImports;
        Text = "Stars of Destiny Music Manager 0.1.8";
        Font = new Font("Segoe UI", 9f);
        BackColor = Color.FromArgb(244, 245, 247);
        base.ClientSize = new Size(1280, 850);
        MinimumSize = new Size(1080, 850);
        base.StartPosition = FormStartPosition.CenterScreen;
        base.Icon = SystemIcons.Application;
        base.KeyPreview = true;
        base.AutoScaleMode = AutoScaleMode.Dpi;
        TableLayoutPanel tableLayoutPanel = Grid(1, 4);
        tableLayoutPanel.Padding = new Padding(12, 0, 12, 10);
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 135f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 89f));
        Panel panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Navy,
            Margin = new Padding(0, 0, 0, 9)
        };
        panel.Controls.Add(new Label
        {
            Text = "STARS OF DESTINY MUSIC",
            Font = new Font(Font.FontFamily, 15f, FontStyle.Bold),
            ForeColor = Color.White,
            Dock = DockStyle.Left,
            Width = 390,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0)
        });
        panel.Controls.Add(new Label
        {
            Text = "Custom soundtracks for Suikoden I and II",
            ForeColor = Color.FromArgb(203, 215, 226),
            Dock = DockStyle.Right,
            Width = 380,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 12, 0)
        });
        tableLayoutPanel.Controls.Add(panel, 0, 0);
        tableLayoutPanel.Controls.Add(BuildTop(), 0, 1);
        tableLayoutPanel.Controls.Add(_tabs, 0, 2);
        tableLayoutPanel.Controls.Add(BuildFooter(), 0, 3);
        base.Controls.Add(tableLayoutPanel);
        AddPage("Music library", BuildLibrary());
        AddPage("Loudness & playback", BuildSettings());
        AddPage("Setup", BuildSetup());
        AddPage("Console formats", BuildRetroSetup());
        _game.Items.AddRange("Suikoden I", "Suikoden II");
        _game.SelectedIndex = game == 2 ? 1 : 0;
        _show.Items.AddRange("All cues", "Custom music", "Original music", "Extras / variants");
        _order.Items.AddRange("Soundtrack order", "Bank ID", "Name");
        _order.SelectedIndex = 0;
        _show.SelectedIndex = 0;
        _loop.Items.AddRange(new LoopChoice(MusicLoopMode.Original, "Follow original track"), new LoopChoice(MusicLoopMode.Loop, "Loop custom track"), new LoopChoice(MusicLoopMode.Once, "Play custom track once"));
        _loop.SelectedIndex = 0;
        _normalize.Checked = managerPreferences.NormalizeImports;
        _ffmpeg.Text = ((File.Exists(managerPreferences.FfmpegPath)) ? managerPreferences.FfmpegPath : (MusicTools.FindFfmpeg(gameFolder) ?? ""));
        _folder.Text = gameFolder ?? (string.IsNullOrWhiteSpace(managerPreferences.GameFolder) ? (ManagerPreferences.DetectGameFolder() ?? "") : managerPreferences.GameFolder);
        _game.SelectedIndexChanged += OnFilterChanged;
        _search.TextChanged += OnFilterChanged;
        _show.SelectedIndexChanged += OnFilterChanged;
        _order.SelectedIndexChanged += OnFilterChanged;
        _grid.SelectionChanged += OnSelectionChanged;
        _grid.CurrentCellChanged += OnSelectionChanged;
        WireEditingControls();
        _enabled.CheckedChanged += OnPlaybackSettingChanged;
        _lufs.ValueChanged += OnPlaybackSettingChanged;
        _peak.ValueChanged += OnPlaybackSettingChanged;
        _range.ValueChanged += OnPlaybackSettingChanged;
        _cancel.Click += (_, _) => _importCancellation?.Cancel();
        _cancel.Enabled = false;
        base.KeyDown += (sender, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F)
            {
                _tabs.SelectedIndex = 0;
                _search.Focus();
                e.SuppressKeyPress = true;
            }
            if (e.Control && e.KeyCode == Keys.S && !_busy)
            {
                _ = ApplyEditsAsync();
                e.SuppressKeyPress = true;
            }
            if (e.KeyCode == Keys.F5 && !_busy)
            {
                RunUi(() => ReloadInstallation(_folder.Text));
                e.SuppressKeyPress = true;
            }
        };
        base.FormClosing += OnEditorClosing;
        base.Shown += (_, _) => LoadInstallation(_folder.Text);
        SetStatus("Choose the game folder to edit its soundtrack.");
    }

    private void OnFilterChanged(object? sender, EventArgs e)
    {
        if (!_loading) RefreshRows();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        if (!_loading) ShowSelection();
    }

    private void OnPlaybackSettingChanged(object? sender, EventArgs e) => UpdateDirtyState();

    private Control BuildTop()
    {
        TableLayoutPanel layout = Grid(3, 1);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        GroupBox installation = Group("Game installation");
        TableLayoutPanel installationLayout = Grid(1, 3);
        installationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31f));
        installationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33f));
        installationLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        Button browseFolder = Button("Browse…");
        browseFolder.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose the combined remaster game folder",
                UseDescriptionForTitle = true,
                InitialDirectory = _folder.Text,
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                RunUi(() => ReloadInstallation(dialog.SelectedPath));
        };
        Button reload = Button("Reload");
        reload.Click += (_, _) => RunUi(() => ReloadInstallation(_folder.Text));
        _headerMutators.AddRange(new Control[3] { browseFolder, reload, _game });
        installationLayout.Controls.Add(_folder, 0, 0);
        installationLayout.Controls.Add(Buttons(browseFolder, reload), 0, 1);
        installationLayout.Controls.Add(_installation, 0, 2);
        installation.Controls.Add(installationLayout);
        layout.Controls.Add(installation, 0, 0);
        GroupBox soundtrack = Group("Game soundtrack");
        TableLayoutPanel soundtrackLayout = Grid(1, 2);
        soundtrackLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        soundtrackLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        soundtrackLayout.Controls.Add(_game, 0, 0);
        soundtrackLayout.Controls.Add(_counts, 0, 1);
        soundtrack.Controls.Add(soundtrackLayout);
        layout.Controls.Add(soundtrack, 1, 0);
        GroupBox library = Group("Managed music library");
        _libraryPath.Padding = new Padding(4);
        library.Controls.Add(_libraryPath);
        layout.Controls.Add(library, 2, 0);
        return layout;
    }

    private Control BuildSettings()
    {
        TableLayoutPanel layout = Grid(1, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 235f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        GroupBox playback = Group("Playback");
        playback.Controls.Add(_enabled);
        layout.Controls.Add(playback, 0, 0);
        GroupBox loudness = Group("Import loudness");
        TableLayoutPanel loudnessLayout = Grid(2, 5);
        loudnessLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270f));
        loudnessLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 4; i++)
        {
            loudnessLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        }
        loudnessLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        loudnessLayout.Controls.Add(_normalize, 0, 0);
        loudnessLayout.SetColumnSpan(_normalize, 2);
        AddNumber(loudnessLayout, 1, "Integrated loudness target (LUFS)", _lufs);
        AddNumber(loudnessLayout, 2, "Maximum true peak (dBTP)", _peak);
        AddNumber(loudnessLayout, 3, "Loudness range target (LU)", _range);
        var targetInfo = new Label
        {
            Text = "New imports default to −18 LUFS with a peak limit of −1.5 dBTP. These are suggested settings. Changing them leaves tracks already in the library at their current volume.",
            Dock = DockStyle.Fill,
            ForeColor = Muted
        };
        loudnessLayout.Controls.Add(targetInfo, 0, 4);
        loudnessLayout.SetColumnSpan(targetInfo, 2);
        loudness.Controls.Add(loudnessLayout);
        layout.Controls.Add(loudness, 0, 1);
        GroupBox help = Group("How this works");
        help.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(7),
            ForeColor = Muted,
            Text = "Normalization helps imported tracks play at a similar volume. If you turn it off, Music Manager still converts the files for playback. Your source files stay unchanged. Use the game's volume controls while you play.\n\nApply Changes saves your playlists, playback settings and targets for future imports. Save Profile As… keeps a copy of those settings and playlists without changing the active soundtrack.\n\nSearch for a track by its official soundtrack title or the name shown in the library. In soundtrack order, variants follow the related track and unmatched tracks come last. Changing the sort order keeps each assignment on the same bank ID."
        });
        layout.Controls.Add(help, 0, 2);
        return layout;
    }

    private Control BuildSetup()
    {
        TableLayoutPanel layout = Grid(1, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 145f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        GroupBox converter = Group("Audio conversion tool");
        TableLayoutPanel converterLayout = Grid(1, 3);
        converterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
        converterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        converterLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        converterLayout.Controls.Add(_ffmpeg, 0, 0);
        Button detectFfmpeg = Button("Detect FFmpeg");
        detectFfmpeg.Click += (_, _) =>
        {
            string? ffmpegPath = MusicTools.FindFfmpeg(_folder.Text);
            _ffmpeg.Text = ffmpegPath ?? "";
            SetStatus((ffmpegPath == null) ? "FFmpeg was not found. Browse to your existing ffmpeg.exe to import audio." : "FFmpeg found. The original executable is used without copying or changing it.");
        };
        Button browseFfmpeg = Button("Browse…");
        browseFfmpeg.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Select ffmpeg.exe",
                Filter = "FFmpeg|ffmpeg.exe|Programs|*.exe",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                _ffmpeg.Text = dialog.FileName;
        };
        converterLayout.Controls.Add(Buttons(detectFfmpeg, browseFfmpeg), 0, 1);
        converterLayout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Muted,
            Text = "Previews and imports use FFmpeg. For imports, choose a build with loudnorm and Vorbis support."
        }, 0, 2);
        converter.Controls.Add(converterLayout);
        layout.Controls.Add(converter, 0, 0);
        GroupBox player = Group("In-game player");
        _runtime.Padding = new Padding(7);
        player.Controls.Add(_runtime);
        layout.Controls.Add(player, 0, 1);
        GroupBox rules = Group("Library rules");
        rules.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(7),
            ForeColor = Muted,
            Text = "Suikoden I and II keep their music in separate folders. Music Manager names the files for you. Choose Use original to play the game's music even if a replacement file is still in the folder.\n\nClose the game before saving settings, importing tracks or changing assignments. When you replace the active library settings or a saved profile, Music Manager keeps the previous version in the Backups folder.\n\nMusic Manager leaves your randomizer settings alone. If you used Audio Redirector, keep its folder. Import any tracks you want to use here manually."
        });
        layout.Controls.Add(rules, 0, 2);
        return layout;
    }


    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible = false;
        _grid.BackgroundColor = Color.White;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(230, 235, 241);
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 249, 251);
        _grid.RowTemplate.Height = 27;
        foreach (var (name, weight) in new[]
        {
            ("Bank", 150f),
            ("Cue", 140f),
            ("Assignment", 110f),
            ("Source file", 165f),
            ("LUFS", 55f),
            ("Track", 235f),
            ("Where / context", 185f)
        })
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = name,
                FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }
        _grid.Columns["Cue"]!.Visible = false;
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Disc / #",
            HeaderText = "Disc / #",
            FillWeight = 85f,
            MinimumWidth = 66,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns["Disc / #"]!.DisplayIndex = 0;
        _grid.Columns["Track"]!.DisplayIndex = 1;
        _grid.Columns["Where / context"]!.DisplayIndex = 2;
        _grid.Columns["Disc / #"]!.ToolTipText = "Disc and track number on the official soundtrack. Variants show the related track number. Extra means no album position is known.";
        _grid.ShowCellToolTips = true;
    }

    private static string OriginalLoopDescription(MusicCatalogEntry entry)
    {
        bool? originalLoop = entry.OriginalLoop;
        if (originalLoop.HasValue)
        {
            if (originalLoop == true)
            {
                return "Original bank: looping";
            }
            return "Original bank: one-shot";
        }
        return "It’s unclear whether the original track loops. Choose Loop custom track or Play custom track once.";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _tabs.Enabled = !busy;
        foreach (Control headerMutator in _headerMutators)
        {
            headerMutator.Enabled = !busy;
        }
        _progress.Visible = busy;
        _cancel.Enabled = busy;
        _cancel.Visible = busy;
        ShowSelection();
    }

    private void RefreshRuntimeStatus()
    {
        string gameFolder = RequireLibrary().GameDirectory;
        string path = Path.Combine(gameFolder, "BepInEx", "plugins");
        var plugins = Directory.Exists(path) ? Directory.GetFiles(path, "*.dll", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true
        }) : Array.Empty<string>();
        var names = plugins.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool conflict = names.Contains("SuikodenAudioRedirect.dll");
        bool installed = names.Contains("StarsOfDestiny.Music.Plugin.dll") || names.Contains("StarsOfDestiny.Music.dll");
        _installation.Text = installed ? "Stars of Destiny Music player found." : "Music library ready. Player not installed.";
        _runtime.Text = installed
            ? "In the launcher, turn on Plugins → Music Manager for this game and mode."
            : "In-game playback needs the separate Stars of Destiny Music plugin.";
        if (conflict)
            _runtime.Text += "\n\nThe old Audio Redirector conflicts with this player. Disable it before launching the game.";
        if (!File.Exists(MusicTools.Resolve(gameFolder, Path.Combine("preview", "vgmstream-cli.exe"))))
            _runtime.Text += "\n\nOriginal previews need the preview decoder in StarsOfDestiny Music Manager\\tools.";
    }

    private void OpenLibraryFolder()
    {
        MusicLibrary musicLibrary = RequireLibrary();
        if (!Directory.Exists(musicLibrary.RootDirectory))
        {
            throw new InvalidOperationException("The music folder is created when you first import a track or save settings.");
        }
        Process.Start(new ProcessStartInfo(musicLibrary.RootDirectory)
        {
            UseShellExecute = true
        });
    }

    private MusicSettings SettingsFromControls()
    {
        return new MusicSettings
        {
            Enabled = _enabled.Checked,
            TargetLufs = (double)_lufs.Value,
            TruePeakDb = (double)_peak.Value,
            LoudnessRange = (double)_range.Value
        };
    }

    private MusicLoopMode SelectedLoop()
    {
        return (_loop.SelectedItem as LoopChoice)?.Mode ?? MusicLoopMode.Original;
    }

    private static void EnsureLoopKnown(MusicCatalogEntry entry, MusicLoopMode mode)
    {
        if (mode == MusicLoopMode.Original && !entry.OriginalLoop.HasValue)
        {
            throw new InvalidOperationException("The original loop behavior for " + entry.Bank + " is unknown. Choose Loop custom track or Play custom track once before applying.");
        }
    }

    private MusicLibrary RequireLibrary()
    {
        return _library ?? throw new InvalidOperationException("Load the game installation first.");
    }

    private MusicCatalogEntry RequireEntry()
    {
        return SelectedEntry ?? throw new InvalidOperationException("Select a music entry first.");
    }

    private void SavePreferences()
    {
        if (!_rememberPreferences) return;
        try
        {
            new ManagerPreferences
            {
                GameFolder = _folder.Text,
                FfmpegPath = _ffmpeg.Text,
                NormalizeImports = _normalize.Checked
            }.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // These defaults are for next time. A failed write shouldn't block closing
            // the editor or make a successful playlist save look like it failed.
        }
    }

    private void RunUi(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            ShowError(error);
        }
    }

    private void ShowError(Exception error)
    {
        SetStatus(error.Message);
        MessageBox.Show(this, error.Message, "Stars of Destiny Music", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
    }

    private void SetStatus(string message)
    {
        _status.Text = message;
    }

    internal void RenderPreviews(string outputDirectory)
    {
        string fullPath = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(fullPath);
        try
        {
            if (!base.Visible)
            {
                base.ShowInTaskbar = false;
                base.Opacity = 0.0;
                Show();
            }
            for (int selectedIndex = 0; selectedIndex < _tabs.TabCount; selectedIndex++)
            {
                _tabs.SelectedIndex = selectedIndex;
                PerformLayout();
                Refresh();
                Application.DoEvents();
                using Bitmap bitmap = new Bitmap(base.Width, base.Height);
                DrawToBitmap(bitmap, new Rectangle(Point.Empty, base.Size));
                bitmap.Save(Path.Combine(fullPath, "music-manager-" + selectedIndex + ".png"));
            }
        }
        finally
        {
            Close();
        }
    }

    private void AddPage(string name, Control content)
    {
        TabPage tabPage = new TabPage(name)
        {
            BackColor = BackColor,
            Padding = new Padding(7)
        };
        tabPage.Controls.Add(content);
        _tabs.TabPages.Add(tabPage);
    }

    private static Label TextLabel()
    {
        return new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Muted,
            AutoSize = false
        };
    }

    private static ComboBox Choice()
    {
        return new AppComboBox
        {
            Dock = DockStyle.Fill
        };
    }

    private static Button Button(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(110, 29),
            Dock = DockStyle.Fill
        };
    }

    private static NumericUpDown Number(decimal minimum, decimal maximum, decimal value, int places)
    {
        return new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Value = value,
            DecimalPlaces = places,
            Increment = ((places == 0) ? 1m : 0.5m),
            Width = 125
        };
    }

    private static decimal Clamp(decimal value, NumericUpDown control)
    {
        return Math.Min(control.Maximum, Math.Max(control.Minimum, value));
    }

    private static TableLayoutPanel Grid(int columns, int rows)
    {
        return new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = columns,
            RowCount = rows,
            Margin = new Padding(0)
        };
    }

    private static GroupBox Group(string text)
    {
        return new GroupBox
        {
            Text = text,
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            Margin = new Padding(4)
        };
    }

    private static FlowLayoutPanel Buttons(params Control[] controls)
    {
        FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        foreach (Control control in controls)
        {
            control.Dock = DockStyle.None;
            control.Margin = new Padding(0, 0, 7, 0);
            flowLayoutPanel.Controls.Add(control);
        }
        return flowLayoutPanel;
    }

    private static void AddNumber(TableLayoutPanel parent, int row, string text, NumericUpDown control)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, row);
        parent.Controls.Add(control, 1, row);
    }
}
