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
        PlaceholderText = "Search names, soundtrack, location or bank…"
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
        Text = "Stars of Destiny Music Manager 0.1.8 Preview";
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
        _show.Items.AddRange("All entries", "Custom assigned", "Original music", "Extra / unmatched");
        _order.Items.AddRange("Soundtrack order", "Bank ID", "Name");
        _order.SelectedIndex = 0;
        _show.SelectedIndex = 0;
        _loop.Items.AddRange(new LoopChoice(MusicLoopMode.Original, "Follow original track"), new LoopChoice(MusicLoopMode.Loop, "Loop custom track"), new LoopChoice(MusicLoopMode.Once, "Play custom track once"));
        _loop.SelectedIndex = 0;
        _normalize.Checked = managerPreferences.NormalizeImports;
        _ffmpeg.Text = ((File.Exists(managerPreferences.FfmpegPath)) ? managerPreferences.FfmpegPath : (MusicTools.FindFfmpeg(gameFolder) ?? ""));
        _folder.Text = gameFolder ?? (string.IsNullOrWhiteSpace(managerPreferences.GameFolder) ? (ManagerPreferences.DetectGameFolder() ?? "") : managerPreferences.GameFolder);
        _game.SelectedIndexChanged += delegate
        {
            if (!_loading)
            {
                RefreshRows();
            }
        };
        _search.TextChanged += delegate
        {
            if (!_loading)
            {
                RefreshRows();
            }
        };
        _show.SelectedIndexChanged += delegate
        {
            if (!_loading)
            {
                RefreshRows();
            }
        };
        _order.SelectedIndexChanged += delegate
        {
            if (!_loading) RefreshRows();
        };
        _grid.SelectionChanged += delegate
        {
            if (!_loading)
            {
                ShowSelection();
            }
        };
        _grid.CurrentCellChanged += delegate
        {
            if (!_loading) ShowSelection();
        };
        WireEditingControls();
        _enabled.CheckedChanged += delegate
        {
            UpdateDirtyState();
        };
        _lufs.ValueChanged += delegate
        {
            UpdateDirtyState();
        };
        _peak.ValueChanged += delegate
        {
            UpdateDirtyState();
        };
        _range.ValueChanged += delegate
        {
            UpdateDirtyState();
        };
        _cancel.Click += delegate
        {
            _importCancellation?.Cancel();
        };
        _cancel.Enabled = false;
        base.KeyDown += delegate (object? _, KeyEventArgs e)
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
                RunUi(delegate
                {
                    ReloadInstallation(_folder.Text);
                });
                e.SuppressKeyPress = true;
            }
        };
        base.FormClosing += OnEditorClosing;
        base.Shown += delegate
        {
            LoadInstallation(_folder.Text);
        };
        SetStatus("Choose the game folder to edit its soundtrack.");
    }

    private Control BuildTop()
    {
        TableLayoutPanel tableLayoutPanel = Grid(3, 1);
        tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        GroupBox groupBox = Group("Game installation");
        TableLayoutPanel tableLayoutPanel2 = Grid(1, 3);
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 31f));
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 33f));
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        Button button = Button("Browse…");
        button.Click += delegate
        {
            FolderBrowserDialog dialog = new FolderBrowserDialog
            {
                Description = "Choose the combined remaster game folder",
                UseDescriptionForTitle = true,
                InitialDirectory = _folder.Text,
                ShowNewFolderButton = false
            };
            try
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    RunUi(delegate
                    {
                        ReloadInstallation(dialog.SelectedPath);
                    });
                }
            }
            finally
            {
                if (dialog != null)
                {
                    ((IDisposable)(object)dialog).Dispose();
                }
            }
        };
        Button button2 = Button("Reload");
        button2.Click += delegate
        {
            RunUi(delegate
            {
                ReloadInstallation(_folder.Text);
            });
        };
        _headerMutators.AddRange(new Control[3] { button, button2, _game });
        tableLayoutPanel2.Controls.Add(_folder, 0, 0);
        tableLayoutPanel2.Controls.Add(Buttons(button, button2), 0, 1);
        tableLayoutPanel2.Controls.Add(_installation, 0, 2);
        groupBox.Controls.Add(tableLayoutPanel2);
        tableLayoutPanel.Controls.Add(groupBox, 0, 0);
        GroupBox groupBox2 = Group("Game soundtrack");
        TableLayoutPanel tableLayoutPanel3 = Grid(1, 2);
        tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tableLayoutPanel3.Controls.Add(_game, 0, 0);
        tableLayoutPanel3.Controls.Add(_counts, 0, 1);
        groupBox2.Controls.Add(tableLayoutPanel3);
        tableLayoutPanel.Controls.Add(groupBox2, 1, 0);
        GroupBox groupBox3 = Group("Managed music library");
        _libraryPath.Padding = new Padding(4);
        groupBox3.Controls.Add(_libraryPath);
        tableLayoutPanel.Controls.Add(groupBox3, 2, 0);
        return tableLayoutPanel;
    }

    private Control BuildSettings()
    {
        TableLayoutPanel tableLayoutPanel = Grid(1, 3);
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 72f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 235f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        GroupBox groupBox = Group("Playback");
        groupBox.Controls.Add(_enabled);
        tableLayoutPanel.Controls.Add(groupBox, 0, 0);
        GroupBox groupBox2 = Group("Import loudness");
        TableLayoutPanel tableLayoutPanel2 = Grid(2, 5);
        tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270f));
        tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 4; i++)
        {
            tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        }
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tableLayoutPanel2.Controls.Add(_normalize, 0, 0);
        tableLayoutPanel2.SetColumnSpan(_normalize, 2);
        AddNumber(tableLayoutPanel2, 1, "Integrated loudness target (LUFS)", _lufs);
        AddNumber(tableLayoutPanel2, 2, "Maximum true peak (dBTP)", _peak);
        AddNumber(tableLayoutPanel2, 3, "Loudness range target (LU)", _range);
        var targetInfo = new Label
        {
            Text = "The starting target is −18 LUFS with a −1.5 dBTP ceiling. It is adjustable and is not a measurement of the original soundtrack. Targets apply to new imports. Existing files keep their measured level.",
            Dock = DockStyle.Fill,
            ForeColor = Muted
        };
        tableLayoutPanel2.Controls.Add(targetInfo, 0, 4);
        tableLayoutPanel2.SetColumnSpan(targetInfo, 2);
        groupBox2.Controls.Add(tableLayoutPanel2);
        tableLayoutPanel.Controls.Add(groupBox2, 0, 1);
        GroupBox groupBox3 = Group("How this works");
        groupBox3.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(7),
            ForeColor = Muted,
            Text = "Normalization brings different source tracks to a consistent measured loudness before copying them into the library. The in-game player then follows the game's volume controls.\n\nApply Changes saves the playback switch and future import targets. Profiles save those settings together with your cue playlists. Unchecking normalization still converts the selected file to the playback format. Original source files are retained.\n\nNames include your reviewed identifications and the supplied official soundtrack listing. Extra banks appear after the soundtrack. Reviewed variants follow their related track. Official names remain searchable alongside your labels. Exact bank IDs and music assignments stay the same."
        });
        tableLayoutPanel.Controls.Add(groupBox3, 0, 2);
        return tableLayoutPanel;
    }

    private Control BuildSetup()
    {
        TableLayoutPanel tableLayoutPanel = Grid(1, 3);
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 145f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 150f));
        tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        GroupBox groupBox = Group("Audio conversion tool");
        TableLayoutPanel tableLayoutPanel2 = Grid(1, 3);
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tableLayoutPanel2.Controls.Add(_ffmpeg, 0, 0);
        Button button = Button("Detect FFmpeg");
        button.Click += delegate
        {
            string? text = MusicTools.FindFfmpeg(_folder.Text);
            _ffmpeg.Text = text ?? "";
            SetStatus((text == null) ? "FFmpeg was not found. Browse to your existing ffmpeg.exe to import audio." : "FFmpeg found. The original executable is used without copying or changing it.");
        };
        Button button2 = Button("Browse…");
        button2.Click += delegate
        {
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Title = "Select ffmpeg.exe",
                Filter = "FFmpeg|ffmpeg.exe|Programs|*.exe",
                CheckFileExists = true
            };
            try
            {
                if (openFileDialog.ShowDialog(this) == DialogResult.OK)
                {
                    _ffmpeg.Text = openFileDialog.FileName;
                }
            }
            finally
            {
                ((IDisposable)(object)openFileDialog)?.Dispose();
            }
        };
        tableLayoutPanel2.Controls.Add(Buttons(button, button2), 0, 1);
        tableLayoutPanel2.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Muted,
            Text = "Previews and imports use FFmpeg. For imports, choose a build with loudnorm and Vorbis support."
        }, 0, 2);
        groupBox.Controls.Add(tableLayoutPanel2);
        tableLayoutPanel.Controls.Add(groupBox, 0, 0);
        GroupBox groupBox2 = Group("In-game player");
        _runtime.Padding = new Padding(7);
        groupBox2.Controls.Add(_runtime);
        tableLayoutPanel.Controls.Add(groupBox2, 0, 1);
        GroupBox groupBox3 = Group("Library rules");
        groupBox3.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(7),
            ForeColor = Muted,
            Text = "S1 and S2 use separate managed folders and exact bank assignments. Import handles the filenames for you. An entry set to original music stays original even if an unused file remains in its folder.\n\nClose the game before saving settings, importing or changing assignments. Backups are created when managed files or library settings are replaced.\n\nThis manager does not change the randomizer settings or import files automatically from the old Audio Redirector folder. Keep that folder intact while testing the new player."
        });
        tableLayoutPanel.Controls.Add(groupBox3, 0, 2);
        return tableLayoutPanel;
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
        (string, float)[] array = new (string, float)[7]
        {
            ("Bank", 150f),
            ("Cue", 140f),
            ("Assignment", 110f),
            ("Source file", 165f),
            ("LUFS", 55f),
            ("Track", 235f),
            ("Where / context", 185f)
        };
        for (int i = 0; i < array.Length; i++)
        {
            (string, float) tuple = array[i];
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = tuple.Item1,
                HeaderText = tuple.Item1,
                FillWeight = tuple.Item2,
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
        _grid.Columns["Disc / #"]!.ToolTipText = "Official soundtrack disc and disc-local track number. Extra entries have no confirmed album position.";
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
        return "Original loop behavior is unknown. Choose Loop or Once for custom audio.";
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
            ? "To play your assignments in the game, enable Music in the Plugins tab for the selected mode."
            : "Install the Stars of Destiny Music plugin to play your assignments in the game.";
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
        if (!_rememberPreferences)
        {
            return;
        }
        try
        {
            ManagerPreferences managerPreferences = new ManagerPreferences();
            managerPreferences.GameFolder = _folder.Text;
            managerPreferences.FfmpegPath = _ffmpeg.Text;
            managerPreferences.NormalizeImports = _normalize.Checked;
            managerPreferences.Save();
        }
        catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
        {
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
            int[] array = new int[4] { 0, 1, 2, 3 };
            for (int i = 0; i < array.Length; i++)
            {
                int selectedIndex = array[i];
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
