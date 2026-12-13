using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using SaveBindingEditor.Core;

namespace SaveBindingEditor.App;

/// <summary>Creates a reviewed first binding for an unchanged native-save snapshot.</summary>
internal sealed class VanillaBindingForm : Form
{
    private readonly TextBox _source = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly TextBox _destination = new() { Dock = DockStyle.Fill };
    private readonly TextBox _seed = new() { Dock = DockStyle.Fill, MaxLength = 128, Text = "vanilla-test-" + Guid.NewGuid().ToString("N")[..8] };
    private readonly TextBox _summary = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control };
    private readonly DataGridView _map = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly TextBox _notes = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    private readonly Label _state = Note("");
    private readonly Button _preview = Button("Preview shuffle");
    private readonly Button _apply = Button("Assign seed to this save");
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly string _backupRoot;
    private readonly Func<bool> _gameRunning;
    private NativeSaveDocument? _save;
    private VanillaBindingPlan? _plan;

    internal ApplyResult? Result { get; private set; }
    internal string? CreatedBindingPath { get; private set; }
    internal string DestinationFolder => _destination.Text;

    internal VanillaBindingForm(string? gameFolder, string backupRoot, Func<bool>? gameRunning = null)
    {
        _backupRoot = backupRoot;
        _gameRunning = gameRunning ?? BindingTransactions.IsGameRunning;
        Text = "Bind a vanilla save — Save Binding Seed Editor 0.2.0";
        Font = new Font("Segoe UI", 9F);
        ClientSize = new Size(940, 790);
        MinimumSize = new Size(820, 700);
        StartPosition = FormStartPosition.CenterParent;
        _destination.Text = gameFolder ?? "";
        var shell = Grid(1, 8);
        shell.Padding = new Padding(12);
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        shell.Controls.Add(Note("Assign a Shuffle seed to an existing vanilla save. Keep saved stats and equipment. Select the actual native Data file, then review the complete cast before applying."), 0, 0);
        shell.Controls.Add(BuildInputs(), 0, 1);
        shell.Controls.Add(_summary, 0, 2);
        shell.Controls.Add(Note("Complete shuffle preview — story role → replacement character"), 0, 3);
        _map.Columns.Add("Role", "Story role");
        _map.Columns.Add("Replacement", "Replacement character");
        shell.Controls.Add(_map, 0, 4);
        shell.Controls.Add(_notes, 0, 5);
        shell.Controls.Add(_state, 0, 6);
        var close = Button("Cancel");
        close.DialogResult = DialogResult.Cancel;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        actions.Controls.AddRange([_apply, close]);
        shell.Controls.Add(actions, 0, 7);
        Controls.Add(shell);
        CancelButton = close;
        _destination.TextChanged += (_, _) => InvalidatePlan();
        _seed.TextChanged += (_, _) => InvalidatePlan();
        _preview.Click += (_, _) => Preview();
        _apply.Click += (_, _) => Apply();
        _timer.Tick += (_, _) => RefreshState();
        _timer.Start();
        _notes.Text = "The editor creates save-binding metadata. It keeps the native save file intact and makes a backup before writing. Use the matching save snapshot when you load the game.";
        RefreshState();
    }

    private Control BuildInputs()
    {
        var grid = Grid(3, 3);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        for (int index = 0; index < 3; index++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        var choose = Button("Choose save…");
        choose.Click += (_, _) => ChooseSave();
        var folder = Button("Choose folder…");
        folder.Click += (_, _) => ChooseDestination();
        grid.Controls.Add(Note("Native save"), 0, 0); grid.Controls.Add(_source, 1, 0); grid.Controls.Add(choose, 2, 0);
        grid.Controls.Add(Note("Game / config"), 0, 1); grid.Controls.Add(_destination, 1, 1); grid.Controls.Add(folder, 2, 1);
        grid.Controls.Add(Note("Seed"), 0, 2); grid.Controls.Add(_seed, 1, 2); grid.Controls.Add(_preview, 2, 2);
        return grid;
    }

    private void ChooseSave()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose the vanilla save snapshot to bind",
            Filter = "Native PC saves (Data*)|Data*|Exact save JSON (*.json)|*.json|All files (*.*)|*.*"
        };
        if (Directory.Exists(_destination.Text))
        {
            string saves = Path.Combine(_destination.Text, "Save");
            dialog.InitialDirectory = Directory.Exists(saves) ? saves : _destination.Text;
        }
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { LoadNativeSave(dialog.FileName); }
        catch (Exception error) { ShowError(error); }
    }

    private void ChooseDestination()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the target game's installation or randomizer config folder", UseDescriptionForTitle = true };
        if (Directory.Exists(_destination.Text)) dialog.SelectedPath = _destination.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) _destination.Text = dialog.SelectedPath;
    }

    internal void LoadNativeSave(string path)
    {
        _save = null;
        _source.Clear();
        _summary.Clear();
        InvalidatePlan();
        _save = NativeSaveDocument.Load(path);
        _source.Text = _save.Path;
        string game = _save.Game == BindingGame.SuikodenI ? "Suikoden I" : "Suikoden II";
        _summary.Text = $"{game} · {_save.PlayerName}{Environment.NewLine}{_save.Summary}{Environment.NewLine}Save identity: {_save.SaveIdentity}";
        RefreshState();
    }

    private void Preview()
    {
        try { PreviewPlan(); }
        catch (Exception error) { ShowError(error); }
    }

    internal void PreviewPlan()
    {
        InvalidatePlan();
        if (_save is null) throw new InvalidOperationException("Choose a vanilla save first.");
        _plan = VanillaBindingPlan.Create(_save, _destination.Text, _seed.Text);
        foreach (int role in _plan.Profile.RoleIds)
            _map.Rows.Add(ShuffleProfiles.GetName(_save.Game, role), ShuffleProfiles.GetName(_save.Game, _plan.Profile.Assignments[role]));
        _notes.Text = "Seed: " + _plan.Profile.Seed + Environment.NewLine + string.Join(Environment.NewLine, _plan.Notes)
            + Environment.NewLine + "Undo affects this snapshot's binding. Later saves keep their own campaign metadata."
            + Environment.NewLine + "Binding destination: " + _plan.MainPath;
        RefreshState();
    }

    private void InvalidatePlan()
    {
        _plan = null;
        _map.Rows.Clear();
        _notes.Text = "Preview again after selecting a save or changing the destination or seed. Applying creates a binding for this exact saved snapshot; identical copies share that binding.";
        RefreshState();
    }

    private void Apply()
    {
        if (_plan is null) return;
        try
        {
            Result = VanillaBindingTransactions.Apply(_plan, _backupRoot, _gameRunning);
            CreatedBindingPath = _plan.MainPath;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception error) { ShowError(error); }
    }

    private void RefreshState()
    {
        bool running;
        try { running = _gameRunning(); }
        catch { running = true; }
        _preview.Enabled = _save is not null && !string.IsNullOrWhiteSpace(_destination.Text) && !string.IsNullOrWhiteSpace(_seed.Text);
        _apply.Enabled = _plan is not null && !running;
        _state.Text = running ? "Close Suikoden before assigning a seed. You can still review the preview."
            : _plan is null ? "No changes made. Preview the seed to enable assignment." : "Game is closed. Ready to back up and create this save's binding.";
        _state.ForeColor = running ? Color.DarkGoldenrod : Color.DarkGreen;
    }

    private void ShowError(Exception error)
    {
        _state.Text = error.Message;
        MessageBox.Show(this, error.Message, "Bind a vanilla save", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal void RenderPreview(string directory)
    {
        try
        {
            PreviewPlan();
            Directory.CreateDirectory(directory);
            PerformLayout(); Refresh();
            using var image = new Bitmap(Width, Height);
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            image.Save(Path.Combine(directory, "vanilla-binding-import.png"), ImageFormat.Png);
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "render-error.txt"), error.ToString());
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
