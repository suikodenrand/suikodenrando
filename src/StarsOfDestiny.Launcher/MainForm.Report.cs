using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using StarsOfDestiny.Diagnostics;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Launcher.Reporting;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private readonly HashSet<string> _inspectedRuns = new();
    private bool _reviewing;
    private bool _openingReport;
    private long _nextIncidentCheck;

    private Button ReportButton()
    {
        var button = Button("Report a Bug");
        button.Click += (_, _) => OpenBugReport(null);
        return Tip(button, "Collect the relevant logs in Bug Reports and open the GitHub issue form.");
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
        try
        {
            string? archive = CollectReport(affected);
            // A control can lose keyboard focus without another window activating.
            // Listen before opening the URL so an existing browser can switch immediately.
            var deactivated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnHandoff(object? sender, EventArgs args) => deactivated.TrySetResult();
            Deactivate += OnHandoff;
            try
            {
                OpenInDefaultApp(BugReport.FormUrl);
                if (archive == null) return;
                await Task.WhenAny(deactivated.Task, Task.Delay(4000));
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
        finally { _openingReport = false; }
    }

    private string? CollectReport(ReportRun? affected)
    {
        try
        {
            string directory = BugReport.DirectoryFor(_gameFolder);
            var runs = ReportFolders().Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(RunHistory.Read).OrderByDescending(item => item.Data.Start).ToList();
            var selected = affected ?? runs.FirstOrDefault(item => item.Data.Game != 0 || item.Data.Severe) ?? runs.FirstOrDefault();
            string archive;
            if (selected != null)
            {
                string loader = Path.GetDirectoryName(selected.Folder)!;
                if (!SettingsWorkspace.GameIsRunning()) RunHistory.CheckWindows(selected);
                RunHistory.Preserve(loader, selected);
                archive = BugReport.Export(directory, selected);
                // Keep dated archives for earlier sessions whose original logs survived.
                foreach (var earlier in runs.Where(item => item.Data.Id != selected.Data.Id && BugReport.HasLogs(item)))
                {
                    try { BugReport.Export(directory, earlier, refresh: false); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                }
            }
            else
            {
                var context = new RunEvidence
                {
                    Game = GameNumber,
                    Mode = Mode == PlayMode.OpenWorld ? "Seven Seals" : Mode.ToString(),
                    Build = typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "Unknown"
                };
                archive = BugReport.ExportLatest(directory, context, Profile?.Loader,
                    _gameFolder == null ? null : Path.Combine(_gameFolder, "BepInEx"));
            }
            _status.Text = $"Optional attachment — {Path.GetFileName(archive)}. You can submit the issue without it.";
            return archive;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = $"You can report the issue without a ZIP. Windows could not collect the logs. {error.Message}";
        }
        return null;
    }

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
                    $"A serious problem was recorded in {pending}.\n\nCollect the logs and open the GitHub bug report?",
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
