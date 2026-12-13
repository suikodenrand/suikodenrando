using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher;

internal static class TrackerApp
{
    internal static void Open(PlayMode mode, string preferences, Action<ProcessStartInfo> start)
    {
        using Stream? embedded = typeof(TrackerApp).Assembly.GetManifestResourceStream(PopTrackerLaunch.PackName);
        start(PopTrackerLaunch.OpenInfo(mode, AppContext.BaseDirectory, preferences, embedded));
    }

    // The Steam launch has already succeeded. Keep tracker failures separate from game startup.
    internal static string? TryAutoOpen(SettingsWorkspace workspace, string preferences, Action<ProcessStartInfo> start)
    {
        if (!PopTrackerLaunch.ShouldAutoOpen(workspace)) return null;
        try
        {
            Open(PlayMode.OpenWorld, preferences, start);
            return null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        { return "The game is starting. PopTracker could not open. " + error.Message; }
    }
}

internal sealed partial class MainForm
{
    private Control BuildTracker()
    {
        var page = SettingsGrid(1, 2);
        var group = SettingsGroup(Profile!.Label + " tracking");
        var options = SettingsGrid(2, 3, equalColumns: false);
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 305));
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var live = Check("tracker.enabled", "Send live progress to PopTracker");
        var auto = Check("tracker.autoOpen", "Open PopTracker when I launch this mode");
        var mode = new AppComboBox { Width = 245, Anchor = AnchorStyles.Left, AccessibleName = "Tracker visibility" };
        mode.Items.AddRange(new[] { "Standard", "Blind", "Developer (spoilers)" });
        mode.SelectedIndex = Get("tracker.mode").Trim().ToLowerInvariant() switch { "blind" => 1, "developer" => 2, _ => 0 };
        var detail = SettingsNote("", 520);
        void RefreshTracker()
        {
            mode.Enabled = auto.Enabled = live.Checked;
            detail.Text = !live.Checked ? "The game will stop sending progress on the next launch. You can still open the pack manually."
                : mode.SelectedIndex switch
                {
                    1 => "Blind hides undiscovered locations and their rewards.",
                    2 => "Spoilers enabled. Developer mode can show randomized rewards before you find them.",
                    _ => "Standard shows accessible checks while keeping unopened rewards hidden."
                };
            detail.ForeColor = live.Checked && mode.SelectedIndex == 2 ? Palette.Emphasis : Palette.Text;
        }
        mode.SelectedIndexChanged += (_, _) =>
        {
            Set("tracker.mode", mode.SelectedIndex switch { 1 => "blind", 2 => "developer", _ => "standard" });
            RefreshTracker();
        };
        live.CheckedChanged += (_, _) => RefreshTracker();
        options.Controls.Add(live, 0, 0);
        options.Controls.Add(auto, 1, 0);
        string visibilityHelp = SettingTip("tracker.mode") + " Requires live tracking.";
        options.Controls.Add(Tip(mode, visibilityHelp), 0, 1);
        Tip(detail, visibilityHelp);
        options.Controls.Add(detail, 1, 1);
        var notice = SettingsNote("Track seals, Soul Eater, travel and all 75 recruits. Fallen recruits stay counted with permanent losses. Changes apply on the next launch.", 790);
        options.Controls.Add(notice, 0, 2);
        options.SetColumnSpan(notice, 2);
        RefreshTracker();
        group.Controls.Add(options);
        page.Controls.Add(group, 0, 0);

        var app = SettingsGroup("PopTracker for Windows");
        var fields = SettingsGrid(2, 2, equalColumns: false);
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var path = new TextBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = "PopTracker executable",
            ReadOnly = true,
            PlaceholderText = "Browse for poptracker.exe",
            Text = PopTrackerLaunch.Detect(AppContext.BaseDirectory, _profilePreferenceDirectory) ?? ""
        };
        var find = Button("Browse...");
        var open = Button("Open tracker");
        bool Browse()
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Choose PopTracker for Seven Seals",
                Filter = "PopTracker (poptracker.exe)|poptracker.exe",
                CheckFileExists = true,
                FileName = "poptracker.exe"
            };
            if (File.Exists(path.Text)) dialog.InitialDirectory = Path.GetDirectoryName(path.Text);
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            PopTrackerLaunch.Remember(dialog.FileName, _profilePreferenceDirectory);
            path.Text = dialog.FileName;
            _status.Text = "PopTracker location saved for Seven Seals.";
            return true;
        }
        find.Click += (_, _) => { try { Browse(); } catch (Exception error) { ShowError(error); } };
        open.Click += (_, _) =>
        {
            try
            {
                if (!File.Exists(path.Text) && !Browse()) return;
                TrackerApp.Open(Mode, _profilePreferenceDirectory, _openWithShell);
                _status.Text = "Opening the " + Profile!.Label + " pack in PopTracker.";
            }
            catch (Exception error) { ShowError(error); }
        };
        fields.Controls.Add(Tip(path, "Location of poptracker.exe on this PC. Select Browse to change it."), 0, 0);
        fields.Controls.Add(Buttons(Tip(find, "Choose the PopTracker executable and remember its location."),
            Tip(open, "Open the Seven Seals tracker pack now without launching the game.")), 1, 0);
        var help = SettingsNote("Enable UAT in PopTracker for live updates. Press F2 for the broadcast window.", 790);
        fields.Controls.Add(help, 0, 1);
        fields.SetColumnSpan(help, 2);
        app.Controls.Add(fields);
        page.Controls.Add(app, 0, 1);
        return page;
    }
}
