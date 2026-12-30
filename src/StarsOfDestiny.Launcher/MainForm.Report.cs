using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Diagnostics;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Launcher.Reporting;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private readonly HashSet<string> _inspectedRuns = new();
    private readonly CheckBox _excludeReportSeed = new()
    {
        Text = "Exclude campaign seed from ZIPs",
        AutoSize = true,
        Checked = true,
        Margin = Padding.Empty,
        Anchor = AnchorStyles.Right
    };
    private bool _reviewing;
    private bool _openingReport;
    private long _nextIncidentCheck;

    private Button ReportButton()
    {
        var button = Button("Report a Bug");
        button.Click += (_, _) => OpenBugReport(null);
        return Tip(button, "Open the public GitHub form. The launcher can create filtered ZIPs for several sessions, including the other game. Nothing uploads automatically. Check the game, time and contents before sharing. Older ZIPs may contain personal information.");
    }

    private Button FeatureRequestsButton()
    {
        var button = Button("Feature requests");
        button.Click += (_, _) => OpenInDefaultApp(BugReport.FeatureRequestsUrl);
        return Tip(button, "Suggest and discuss new features on GitHub.");
    }

    private IEnumerable<string> ReportFolders()
    {
        if (_gameFolder == null) yield break;
        if (Profile is { } profile) yield return profile.Loader;
        yield return Path.Combine(_gameFolder, "BepInEx");
        yield return new CampaignProfile(_gameFolder, 1, PlayMode.Shuffle).Loader;
        yield return new CampaignProfile(_gameFolder, 2, PlayMode.Shuffle).Loader;
        foreach (int game in new[] { 1, 2 })
            yield return new CampaignProfile(_gameFolder, game, PlayMode.Shuffle).PermanentDeathProfile().Loader;
        yield return new CampaignProfile(_gameFolder, 1, PlayMode.OpenWorld).Loader;
        if (ReadProfileChoice(_gameFolder) is { Length: > 0 } world)
            yield return new CampaignProfile(_gameFolder, 1, PlayMode.OpenWorld, world).Loader;
        foreach (int game in new[] { 1, 2 })
            yield return new CampaignProfile(_gameFolder, game, PlayMode.Nuzlocke).Loader;
    }

    private async void OpenBugReport(ReportRun? affected)
    {
        if (_openingReport) return;
        _openingReport = true;
        _excludeReportSeed.Enabled = false;
        try
        {
            _status.Text = "Preparing local reports. You can file a bug without attaching anything.";
            var collection = CollectReport(affected);
            string? archive;
            // A control can lose keyboard focus without another window activating.
            // Listen before opening the URL so an existing browser can switch immediately.
            var deactivated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnHandoff(object? sender, EventArgs args) => deactivated.TrySetResult();
            Deactivate += OnHandoff;
            try
            {
                OpenInDefaultApp(BugReport.FormUrl);
                var handoff = Task.WhenAny(deactivated.Task, Task.Delay(4000));
                archive = await collection;
                if (IsDisposed || Disposing) return;
                if (archive == null)
                {
                    _status.Text = "Couldn’t create a filtered ZIP. You can report the bug without one. Keep older ZIPs private.";
                    return;
                }
                _status.Text = "Check the game and time on the selected ZIP. Read Privacy.txt and review the files before attaching it to a public report.";
                await handoff;
            }
            finally { Deactivate -= OnHandoff; }

            // Let the browser settle before selecting the archive, even on a warm start.
            await Task.Delay(450);
            if (IsDisposed || Disposing || !Visible) return;

            try
            {
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                _openWithShell(new ProcessStartInfo(explorer, $"/select,\"{archive}\"")
                {
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Normal
                });
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                OpenInDefaultApp(Path.GetDirectoryName(archive)!);
            }
        }
        finally
        {
            _openingReport = false;
            if (!IsDisposed && !Disposing) _excludeReportSeed.Enabled = true;
        }
    }

    private async Task<string?> CollectReport(ReportRun? affected)
    {
        try
        {
            // Capture UI state once. Filtering several sessions must not block the form.
            bool excludeSeed = _excludeReportSeed.Checked;
            string? game = _gameFolder;
            string? profileLoader = Profile?.Loader;
            var folders = ReportFolders().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var context = new RunEvidence
            {
                Game = GameNumber,
                Mode = Mode == PlayMode.OpenWorld ? "Seven Seals" : Mode.ToString(),
                Build = typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "Unknown"
            };
            return await Task.Run(() =>
            {
                string directory = BugReport.DirectoryFor(game);
                var runs = folders.SelectMany(RunHistory.Read).OrderByDescending(item => item.Data.Start).ToList();
                var selected = affected ?? runs.FirstOrDefault(item => item.Data.Game != 0 || item.Data.Severe) ?? runs.FirstOrDefault();
                if (selected == null)
                    return BugReport.ExportLatest(directory, context, profileLoader,
                        game == null ? null : Path.Combine(game, "BepInEx"), excludeSeed);

                if (!SettingsWorkspace.GameIsRunning()) RunHistory.CheckWindows(selected);
                RunHistory.Preserve(Path.GetDirectoryName(selected.Folder)!, selected);
                string archive = BugReport.Export(directory, selected, excludeSeed);
                foreach (var earlier in runs.Where(item => item.Data.Id != selected.Data.Id))
                {
                    try
                    {
                        if (BugReport.HasLogs(earlier)) BugReport.Export(directory, earlier, excludeSeed);
                    }
                    catch (Exception error) when (ReportUnavailable(error)) { }
                }
                return archive;
            });
        }
        catch (Exception error) when (ReportUnavailable(error)) { return null; }
    }

    private static bool ReportUnavailable(Exception error) => error is IOException or UnauthorizedAccessException or
        ArgumentException or InvalidDataException or RegexMatchTimeoutException or InvalidOperationException or System.Security.SecurityException;

    private void CheckIncidents()
    {
        if (_reviewing || _openingReport || Previewing || !Visible || !Enabled || _workspace == null || Environment.TickCount64 < _nextIncidentCheck) return;
        _nextIncidentCheck = Environment.TickCount64 + 6000;
        _reviewing = true;
        try
        {
            bool running = _workspace.IsGameRunning;
            foreach (string folder in ReportFolders().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var runs = RunHistory.Read(folder);
                if (runs.Count == 0) continue;
                var last = runs[0];
                if (!running && _inspectedRuns.Add(last.Data.Id))
                {
                    RunHistory.CheckWindows(last);
                    if (last.Data.Severe) RunHistory.Preserve(folder, last);
                }
                var pending = runs.FirstOrDefault(item => item.Pending);
                if (pending == null || (running && !ContainsFocus)) continue;
                var answer = MessageBox.Show(this,
                    $"A serious problem was recorded in {pending}.\n\nOpen the public GitHub form and prepare diagnostic ZIPs on this computer?\n\n" +
                    $"The launcher may also create ZIPs for earlier sessions in either game. Seed filtering is {(_excludeReportSeed.Checked ? "on" : "off")}. Nothing is uploaded automatically. Check the game, time and contents before attaching a ZIP. Keep older ZIPs private.",
                    "Stars of Destiny", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                pending.Dismiss();
                if (answer == DialogResult.Yes) OpenBugReport(pending);
                return;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { _status.Text = "Automatic incident reporting is unavailable. You can still use Report a Bug."; }
        finally { _reviewing = false; }
    }

    internal static bool PreserveRun(CampaignProfile profile)
    {
        if (!profile.Randomized || SettingsWorkspace.GameIsRunning()) return false;
        var runs = RunHistory.Read(profile.Loader);
        if (runs.Count == 0) return false;
        RunHistory.CheckWindows(runs[0]);
        RunHistory.Preserve(profile.Loader, runs[0]);
        return runs.Any(run => run.Pending);
    }
}
