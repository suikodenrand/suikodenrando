using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Launcher.Core.Updates;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private sealed class UpdateDialog : Form
    {
        private readonly MainForm owner;
        private readonly string? game;
        private readonly Label heading = TextLabel("Checking for updates…");
        private readonly Label detail = TextLabel("");
        private readonly TextBox notes = new()
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            AccessibleName = "Release notes from GitHub",
            ShortcutsEnabled = true
        };
        private readonly Label status = TextLabel("");
        private readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Visible = false };
        private readonly CheckBox automatic = new() { Text = "Check GitHub daily when I open the launcher", AutoSize = true };
        private readonly CheckBox backup = new() { Text = "Back up local saves and settings before updating", Checked = true, AutoSize = true };
        private readonly Button check = Button("Check now");
        private readonly Button page = Button("View on GitHub");
        private readonly Button skip = Button("Skip version");
        private readonly Button later = Button("Remind me later");
        private readonly Button download = Button("Download");
        private readonly Button close = Button("Close");
        private StableRelease? release;
        private UpdatePackage? package;
        private CancellationTokenSource? operation;
        public UpdateClient.VerifiedDownload? ConfirmedSetup { get; private set; }

        public UpdateDialog(MainForm owner)
        {
            this.owner = owner;
            game = owner._gameFolder;
            Text = "Stars of Destiny  ·  Updates";
            Icon = owner.Icon;
            Font = owner.Font;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(668, 554);
            MinimumSize = Size;
            var grid = Grid(1, 10);
            grid.Padding = new Padding(18, 12, 18, 12);
            foreach (int height in new[] { 40, 30, 38, 0, 66, 18, 28, 28, 40, 40 })
                grid.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            heading.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
            grid.Controls.Add(heading, 0, 0);
            grid.Controls.Add(TextLabel($"Installed launcher  {LauncherVersion}     /     Stable releases     /     suikodenrand on GitHub"), 0, 1);
            grid.Controls.Add(detail, 0, 2);
            grid.Controls.Add(notes, 0, 3);
            grid.Controls.Add(status, 0, 4);
            grid.Controls.Add(progress, 0, 5);
            grid.Controls.Add(automatic, 0, 6);
            grid.Controls.Add(backup, 0, 7);
            grid.Controls.Add(Buttons(check, page, skip, later), 0, 8);
            var actions = Buttons(close, download);
            actions.FlowDirection = FlowDirection.RightToLeft;
            grid.Controls.Add(actions, 0, 9);
            Controls.Add(grid);
            var colors = owner.Palette;
            colors.Style(this);
            heading.ForeColor = colors.Emphasis;
            download.BackColor = colors.Emphasis;
            download.ForeColor = colors.OnAccent;
            automatic.Checked = owner._updatePreferences.Automatic;
            automatic.Click += (_, _) =>
            {
                if (!Save(owner._updatePreferences with { Automatic = automatic.Checked }))
                    automatic.Checked = owner._updatePreferences.Automatic;
            };
            page.Click += (_, _) => owner.OpenInDefaultApp(release?.Page ?? StableRelease.ReleasePage);
            check.Click += async (_, _) => await CheckAsync();
            skip.Click += (_, _) => Dismiss(true);
            later.Click += (_, _) => Dismiss(false);
            close.Click += (_, _) => Close();
            CancelButton = close;
            download.Click += async (_, _) => await DownloadAsync();
            FormClosing += (_, e) =>
            {
                if (operation == null) return;
                e.Cancel = true;
                operation.Cancel();
            };
            Shown += async (_, _) => await CheckAsync();
            SetBusy(false);
        }

        private bool Save(UpdatePreferences preferences)
        {
            try { owner.SaveUpdatePreferences(preferences); return true; }
            catch (Exception error) { status.Text = "Could not save preferences. " + error.Message; return false; }
        }

        private void Dismiss(bool skipVersion)
        {
            if (release == null) return;
            var preferences = owner._updatePreferences;
            if (Save(skipVersion ? preferences with { Skipped = release.Version } :
                preferences with { Skipped = null, RemindAfter = DateTimeOffset.UtcNow.AddDays(1) })) Close();
        }

        private void SetBusy(bool busy)
        {
            check.Enabled = page.Enabled = !busy;
            close.Text = busy ? "Cancel" : "Close";
            skip.Visible = later.Visible = !busy && release?.Version > LauncherVersion;
            download.Visible = backup.Visible = !busy && package.HasValue;
            progress.Visible = busy;
            progress.Value = 0;
        }

        private async Task CheckAsync()
        {
            release = null;
            package = null;
            heading.Text = "Checking for updates…";
            detail.Text = notes.Text = status.Text = "";
            progress.Style = ProgressBarStyle.Marquee;
            using var request = operation = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                release = await owner.CheckLatestAsync(request.Token);
                notes.Text = string.IsNullOrWhiteSpace(release.Notes) ? "See GitHub for release details." : release.Notes.ReplaceLineEndings();
                detail.Text = "Latest stable version  " + release.Version;
                if (release.Version <= LauncherVersion)
                {
                    heading.Text = release.Version == LauncherVersion ? "You’re up to date" : "This launcher is newer";
                    status.Text = "No launcher update is needed. You can keep playing.";
                    return;
                }
                heading.Text = $"Version {release.Version} is available";
                var target = await Task.Run(() => UpdateTarget.Inspect(game, Environment.ProcessPath, LauncherVersion,
                    release.Version, OpenWorldProfile.CheckPayload), request.Token);
                request.Token.ThrowIfCancellationRequested();
                PresentOffer(target);
            }
            catch (Exception error)
            {
                heading.Text = release == null ? "Couldn’t check for updates" : "Check your installation";
                status.Text = ErrorText(error, request);
            }
            finally { operation = null; SetBusy(false); }
        }

        private void PresentOffer(UpdateTarget target)
        {
            detail.Text = target.Guidance;
            if (target.Package is not { } kind || release?.Find(kind) is not { } file ||
                !release.HasManifest || !owner._updateClient.TrustedBuild)
            {
                status.Text = "Guided download unavailable. Review the release on GitHub before updating. Back up saves and configuration together.";
                return;
            }
            package = kind;
            download.Text = (kind == UpdatePackage.Setup ? "Download setup" : "Download ZIP") + $"   ·   {file.Size / 1048576.0:F1} MiB";
            status.Text = "Read the campaign changes first. Close the game and editors. Backups include Save and BepInEx/config under the game and its standard profiles. Back up external profiles separately.";
        }

        private static string ErrorText(Exception error, CancellationTokenSource request) =>
            request.IsCancellationRequested ? "Cancelled. No game files were changed." : error switch
            {
                OperationCanceledException => "The connection timed out. Try again later.",
                System.Net.Http.HttpRequestException => "GitHub is unavailable or limiting requests. You can still play offline.",
                _ => error.Message
            };

        private async Task DownloadAsync()
        {
            if (game == null || release == null || package is not { } kind) return;
            using var request = operation = new CancellationTokenSource();
            SetBusy(true);
            automatic.Enabled = false;
            progress.Style = ProgressBarStyle.Marquee;
            bool downloaded = false;
            try
            {
                owner.RequireReadyForUpdate();
                status.Text = "Checking the installed files and supported game build…";
                await Task.Run(() =>
                {
                    UpdateTarget.ValidateGame(game);
                    UpdateTarget.ValidateReceipt(game, kind, LauncherVersion);
                }, request.Token);
                request.Token.ThrowIfCancellationRequested();
                string destination = owner.UpdateDirectory;
                status.Text = "Verifying the release signature and downloading…";
                progress.Style = ProgressBarStyle.Continuous;
                var report = new Progress<int>(value => { if (operation == request) progress.Value = value; });
                var result = await owner._updateClient.DownloadAsync(release, kind, LauncherVersion,
                    Path.Combine(destination, "Downloads"), report, request.Token);
                downloaded = true;
                owner.RequireReadyForUpdate();
                string? archive = null;
                if (backup.Checked)
                {
                    progress.Style = ProgressBarStyle.Marquee;
                    status.Text = "Backing up local campaigns…";
                    archive = await Task.Run(() => UpdateStorage.BackupAsync(game, Path.Combine(destination, "Backups"),
                        request.Token), request.Token);
                }
                request.Token.ThrowIfCancellationRequested();
                owner.RequireReadyForUpdate();
                string folder = Path.GetDirectoryName(result.Path)!;
                string summary = archive == null ? "You selected no campaign backup." : "Campaign backup saved in\n" + archive;
                status.Text = "Download verified. " + summary;
                if (kind != UpdatePackage.Setup)
                {
                    owner.OpenPath(folder);
                    MessageBox.Show(this, "The ZIP has been verified. Close the launcher before replacing files.\n\n" +
                        detail.Text + "\n\n" + summary, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (MessageBox.Show(this, $"Close the launcher and start verified Windows Setup {release.Version}?\n\n" +
                    "Select this folder and choose Repair. Select Open Stars of Destiny Launcher on the finish page to verify the update.\n" +
                    game + "\n\n" + summary, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                    == DialogResult.Yes)
                    ConfirmedSetup = result;
                else owner.OpenPath(folder);
            }
            catch (Exception error)
            {
                status.Text = ErrorText(error, request);
                if (downloaded) status.Text += " Setup has not started.";
            }
            finally
            {
                operation = null;
                automatic.Enabled = true;
                SetBusy(false);
            }
            if (ConfirmedSetup != null) DialogResult = DialogResult.OK;
        }
    }
}
