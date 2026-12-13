using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace StarsOfDestiny.Music.Manager;

internal sealed class RetroImportDialog : Form
{
    private sealed record SongChoice(RetroTrack Track)
    {
        public override string ToString()
        {
            string label = string.IsNullOrWhiteSpace(Track.Label) ? "Unnamed song" : Track.Label.Replace('\r', ' ').Replace('\n', ' ');
            if (label.Length > 180) label = label[..180] + "…";
            return $"{Track.Index:00} · {label}";
        }
    }

    private readonly RetroMetadata _metadata;
    private readonly bool _targetLoops;
    private readonly ComboBox _songs = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, IntegralHeight = true, MaxDropDownItems = 12 };
    private readonly NumericUpDown _duration = new() { Minimum = 1, Maximum = 1800, DecimalPlaces = 2, Increment = 1, Value = 120, Width = 130, ThousandsSeparator = true };
    private readonly NumericUpDown _fade = new() { Minimum = 0, Maximum = 60, DecimalPlaces = 2, Increment = 1, Value = 5, Width = 130 };
    private readonly Label _timing = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _total = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, ForeColor = Color.FromArgb(70, 86, 101) };
    private readonly Label _notice = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, ForeColor = Color.FromArgb(81, 92, 104) };

    internal RetroTrack SelectedTrack => (_songs.SelectedItem as SongChoice)?.Track
        ?? throw new InvalidOperationException("Choose a song to render.");
    internal double DurationSeconds => (double)_duration.Value;
    internal double FadeSeconds => (double)_fade.Value;

    internal RetroImportDialog(RetroMetadata metadata, bool targetLoops)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (metadata.Tracks == null || metadata.Tracks.Count == 0)
            throw new ArgumentException("The retro music file has no selectable songs.", nameof(metadata));
        _metadata = metadata;
        _targetLoops = targetLoops;
        Text = "Import console music";
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(244, 245, 247);
        ClientSize = new Size(620, 455);
        MinimumSize = new Size(600, 465);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(18), Margin = Padding.Empty };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        Controls.Add(outer);

        string format = string.IsNullOrWhiteSpace(metadata.Format) ? "Console music" : metadata.Format;
        outer.Controls.Add(new Label
        {
            Text = format + " · choose one song",
            Dock = DockStyle.Fill,
            Font = new Font(Font.FontFamily, 14f, FontStyle.Bold),
            ForeColor = Color.FromArgb(14, 43, 69),
            AutoEllipsis = true,
            UseMnemonic = false
        }, 0, 0);
        string title = !string.IsNullOrWhiteSpace(metadata.Title) ? metadata.Title : metadata.Game;
        string description = string.IsNullOrWhiteSpace(title) ? "No title is stored in this file." : title;
        if (!string.IsNullOrWhiteSpace(metadata.Game) && !string.Equals(metadata.Game, title, StringComparison.Ordinal)) description += "\nGame: " + metadata.Game;
        if (!string.IsNullOrWhiteSpace(metadata.Artist)) description += "\nArtist: " + metadata.Artist;
        outer.Controls.Add(new Label { Text = description, Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, Margin = new Padding(0, 3, 0, 8) }, 0, 1);

        var songPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        songPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        songPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        songPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        songPanel.Controls.Add(new Label { Text = metadata.Tracks.Count == 1 ? "Song" : $"Song ({metadata.Tracks.Count} available)", Dock = DockStyle.Fill }, 0, 0);
        songPanel.Controls.Add(_songs, 0, 1);
        outer.Controls.Add(songPanel, 0, 2);

        var lengths = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 8, 0, 0) };
        lengths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        lengths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        lengths.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        lengths.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        lengths.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lengths.Controls.Add(new Label { Text = "Music length (seconds)", Dock = DockStyle.Fill }, 0, 0);
        lengths.Controls.Add(new Label { Text = "Fade-out (seconds)", Dock = DockStyle.Fill }, 1, 0);
        lengths.Controls.Add(_duration, 0, 1);
        lengths.Controls.Add(_fade, 1, 1);
        lengths.Controls.Add(_timing, 0, 2);
        lengths.SetColumnSpan(_timing, 2);
        outer.Controls.Add(lengths, 0, 3);
        outer.Controls.Add(_total, 0, 4);
        outer.Controls.Add(_notice, 0, 5);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        var cancel = new Button { Text = "Cancel", AutoSize = true, Height = 30, MinimumSize = new Size(90, 30), DialogResult = DialogResult.Cancel };
        var render = new Button { Text = "Render && import", AutoSize = true, Height = 30, MinimumSize = new Size(140, 30) };
        render.Click += (_, _) => { if (ValidateChildren()) DialogResult = DialogResult.OK; };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(render);
        outer.Controls.Add(buttons, 0, 6);
        AcceptButton = render;
        CancelButton = cancel;

        foreach (var track in metadata.Tracks.OrderBy(track => track.Index)) _songs.Items.Add(new SongChoice(track));
        int initial = _songs.Items.Cast<SongChoice>().ToList().FindIndex(choice => choice.Track.Index == metadata.DefaultSubsong);
        _songs.SelectedIndexChanged += (_, _) => SetTrackTiming();
        _duration.ValueChanged += (_, _) => UpdateTotal();
        _fade.ValueChanged += (_, _) => UpdateTotal();
        _songs.SelectedIndex = initial >= 0 ? initial : 0;
        _songs.Enabled = _songs.Items.Count > 1;
    }

    private void SetTrackTiming()
    {
        var track = SelectedTrack;
        double body = Positive(track.RecommendedDurationSeconds, 120);
        double fade = Nonnegative(track.RecommendedFadeSeconds, 5);
        _duration.Value = ToValue(body, _duration);
        _fade.Value = ToValue(_targetLoops ? 0 : fade, _fade);
        bool hasDuration = track.TagDurationSeconds is > 0 && double.IsFinite(track.TagDurationSeconds.Value);
        bool hasFade = track.TagFadeSeconds is >= 0 && double.IsFinite(track.TagFadeSeconds.Value);
        _timing.Text = hasDuration ? "Music length comes from the file's timing tag." : $"No song length is stored; {_duration.Value:0.##} seconds is a starting point.";
        string notice = "The selected song is rendered to audio, then uses your import loudness settings. Your source file stays unchanged.";
        if (_targetLoops) notice += "\nThis game entry loops; fade-out starts at 0 seconds to avoid a faded loop boundary.";
        else if (!hasFade) notice += "\nNo fade is stored; 5 seconds is a starting point.";
        if (_metadata.Format?.Contains("PSF", StringComparison.OrdinalIgnoreCase) == true)
            notice += "\nKeep miniPSF / miniPSF2 files beside their required library files.";
        if (body < (double)_duration.Minimum || body > (double)_duration.Maximum || fade > (double)_fade.Maximum)
            notice += "\nA suggested timing is outside this preview's limits; review the values above.";
        if (_metadata.Warnings?.Count > 0) notice += "\nFile note: " + string.Join(" ", _metadata.Warnings);
        _notice.Text = notice;
        UpdateTotal();
    }

    private void UpdateTotal()
    {
        double total = DurationSeconds + FadeSeconds;
        _total.Text = $"Rendered length: {TimeSpan.FromSeconds(total):m\\:ss\\.ff} ({total.ToString("0.##", CultureInfo.InvariantCulture)} seconds, including fade).";
    }

    private static double Positive(double value, double fallback) => double.IsFinite(value) && value > 0 ? value : fallback;
    private static double Nonnegative(double value, double fallback) => double.IsFinite(value) && value >= 0 ? value : fallback;
    private static decimal ToValue(double value, NumericUpDown control) => Math.Round((decimal)Math.Clamp(value, (double)control.Minimum, (double)control.Maximum), control.DecimalPlaces);
}
