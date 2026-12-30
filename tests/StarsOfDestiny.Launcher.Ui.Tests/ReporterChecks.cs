using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using StarsOfDestiny.Diagnostics;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Launcher.Reporting;

internal static partial class Program
{
    private static void CheckReporter(Form parent, string game, List<ProcessStartInfo> shell)
    {
        const string exact = "https://example.invalid/seed?a=1&body=fixture";
        string loader = new CampaignProfile(game, 1, PlayMode.Shuffle).Loader;
        string folder = Path.Combine(loader, RunEvidence.DirectoryName);
        var run = new RunEvidence
        {
            Game = 1,
            Mode = "Shuffle",
            Seed = exact,
            Room = "1/2/3",
            Action = "Treasure",
            Pid = 153,
            ProcessStart = 49875,
            Settings = "Shuffle, hero=True",
            Start = DateTime.UtcNow.AddMinutes(-5),
            Build = "1.1.0 / " + Guid.NewGuid().ToString("N")
        };
        Check(!run.Observe("Warning: InvalidDataException", false, false, false) && !run.Severe, "A warning prompted.");
        for (int i = 0; i < 9; i++) run.Observe("System.NullReferenceException: fixture", true, false, false);
        run.Observe("IndexOutOfRangeException", true, false, true);
        Check(run.ExceptionName == "NullReferenceException" && run.Occurrences == 9 && !run.Severe,
            "A recoverable error prompted or overwrote the first exception.");
        run.Observe("Engine stopped", true, true, true);

        Directory.CreateDirectory(folder);
        string shuffler = Path.Combine(loader, "config", "SuikodenRandomizer", "avatar-shuffle", "avatar-shuffle.log");
        Directory.CreateDirectory(Path.GetDirectoryName(shuffler)!);
        const string startup = "[Info: BepInEx] Loaded plugins and their versions\n";
        string rawLoader = startup + "[INFO] SOD run " + run.Id + "\n" +
            string.Concat(Enumerable.Repeat(new string('x', 1024) + "\n", 4100)) +
            "[Error] NullReferenceException: fixture@example.invalid\n  at Room.Load()";
        string loaderLog = Path.Combine(loader, "LogOutput.1.log");
        File.WriteAllText(loaderLog, rawLoader);
        File.WriteAllText(Path.Combine(loader, "LogOutput.log"), "unrelated loader session");
        string rawError = "Error log stack trace for the affected run";
        File.WriteAllText(Path.Combine(loader, "ErrorLog.log"), rawError);
        const string prior = "earlier shuffler session\n";
        string rawShuffler = "SOD run " + run.Id + "\nChest pickup details and complete exception";
        File.WriteAllText(shuffler, prior + rawShuffler);
        run.LoaderOffset = Encoding.UTF8.GetByteCount(startup);
        run.ShufflerOffset = Encoding.UTF8.GetByteCount(prior);
        string unity = Path.Combine(game, "Player.log");
        RunSnapshot.MarkUnity(run, Path.Combine(game, "missing", "Player.log"));
        Check(run.UnityLogPath == null && run.UnityLogCreatedUtcTicks == 0, "A missing log blocked a retry.");
        File.WriteAllText(unity, "Unity native stack details\nEngine initialized");
        RunSnapshot.MarkUnity(run, unity);
        Check(run.UnityLogPath == unity && run.UnityLogCreatedUtcTicks == File.GetCreationTimeUtc(unity).Ticks,
            "The recorder missed Player.log on retry.");
        run.Save(folder);
        var original = RunHistory.Read(loader).Single();
        Check(original.Pending, "A confirmed failure was lost.");
        RunHistory.Preserve(loader, original);
        string prefix = Path.Combine(folder, run.Id);
        Check(File.ReadAllText(prefix + ".BepInEx.private") == rawLoader &&
            rawLoader.Length > 4 * 1024 * 1024 &&
            File.ReadAllText(prefix + ".Shuffler.private") == rawShuffler &&
            File.ReadAllText(prefix + ".ErrorLog.private") == rawError &&
            File.ReadAllText(prefix + ".Unity.private") == File.ReadAllText(unity),
            "Original logs, startup details, long log tail or Unity log were lost.");
        File.WriteAllText(prefix + RunSnapshot.WindowsSuffix, "<Event>Matched synthetic application error</Event>");
        File.WriteAllText(Path.Combine(loader, "save-not-a-log.sav"), "inert save marker");
        File.WriteAllText(Path.Combine(loader, "custom.settings"), "unrelated config marker");

        // A later launch cannot replace an older run's original diagnostic files.
        var later = new RunEvidence { Game = 1, Mode = "Shuffle", Seed = "later seed", Build = run.Build, ShufflerOffset = -1 };
        string latestLog = "SOD run " + later.Id + "\nNewer session";
        File.WriteAllText(loaderLog, latestLog);
        File.WriteAllText(Path.Combine(loader, "ErrorLog.log"), "later error log");
        File.WriteAllText(shuffler, "later shuffler data");
        File.WriteAllText(unity, "later Unity data");
        later.Save(folder);
        RunHistory.Preserve(loader, original);
        Check(File.ReadAllText(prefix + ".BepInEx.private") == rawLoader &&
            File.ReadAllText(prefix + ".Shuffler.private") == rawShuffler &&
            File.ReadAllText(prefix + ".ErrorLog.private") == rawError &&
            File.ReadAllText(prefix + ".Unity.private") == "Unity native stack details\nEngine initialized",
            "The next boot replaced the affected session.");
        original.Dismiss();
        Check(!RunHistory.Read(loader).Any(r => r.Pending), "Dismissal was lost.");

        var hang = new RunEvidence { Game = 2, Mode = "Shuffle", Pid = 153, ProcessStart = 49875 };
        string xml = $"<Event><Data Name='AppName'>{GameInstallation.GameExeName}</Data><Data Name='ProcessID'>0x99</Data>" +
            "<Data Name='StartTime'>49875</Data></Event>";
        Check(!hang.Severe && !RunHistory.MatchWindowsIncident(hang, 1002, xml.Replace("49875", "49876")) &&
            !RunHistory.MatchWindowsIncident(hang, 1000, xml.Replace("0x99", "0x98")) &&
            !RunHistory.MatchWindowsIncident(hang, 1002, xml.Replace(GameInstallation.GameExeName, "another.exe")) &&
            RunHistory.MatchWindowsIncident(hang, 1002, xml) && hang.Hang && hang.Occurrences == 0,
            "A hang needs matching process evidence.");
        hang.Hang = false;
        Check(RunHistory.MatchWindowsIncident(hang, 1000, xml.Replace("StartTime", "ProcessCreationTime")) &&
            hang.Crash && !hang.Hang, "The matching crash was lost.");
        hang.Crash = false;
        hang.Closed = true;
        Check(!RunHistory.MatchWindowsIncident(hang, 1002, xml) && !hang.Severe, "A normal exit prompted.");

        Call(parent, "LoadInstallation", game);
        parent.Size = parent.MinimumSize;
        parent.Opacity = 0;
        parent.ShowInTaskbar = false;
        parent.GetType().GetField("Previewing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(parent, true);
        parent.Show();
        Application.DoEvents();
        var action = Descendants<Button>(parent).Single(button => button.Text == "Report a Bug");
        var exclude = Descendants<CheckBox>(parent).Single(box => box.Text == "Exclude campaign seed from ZIPs");
        Check(exclude.Visible && exclude.Checked && exclude.TabStop, "Seed exclusion must be visible, accessible and on by default.");
        CheckVisibleInPage(exclude, parent, exclude.Text);
        var features = Descendants<Button>(parent).Single(button => button.Text == "Feature requests");
        foreach (var button in new[] { action, features })
        {
            Check(button.Visible && button.TabStop, "Report and feature request actions must be accessible.");
            CheckVisibleInPage(button, parent, button.Text);
        }
        void CheckBrowserFirst()
        {
            Check(shell.Count == 1 && shell[0].FileName == BugReport.FormUrl && shell[0].UseShellExecute &&
                shell[0].Arguments == "", "The report form must open first, with no logs attached or folder competing for focus.");
        }
        void CheckSelectedArchive(string path)
        {
            var wait = Stopwatch.StartNew();
            while (shell.Count == 1 && wait.ElapsedMilliseconds < 15000)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            Check(shell.Count == 2 && shell[1].UseShellExecute && shell[1].WindowStyle == ProcessWindowStyle.Normal &&
                shell[1].FileName == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") &&
                shell[1].Arguments == $"/select,\"{path}\"" && File.Exists(path),
                "Explorer must be requested last with the affected ZIP selected.");
        }
        shell.Clear();
        action.PerformClick();
        CheckBrowserFirst();
        action.PerformClick();
        CheckBrowserFirst();
        string reports = Path.Combine(game, "StarsOfDestiny", "Bug Reports");
        Check(Application.OpenForms.Cast<Form>().All(f => f.GetType().Name != "ReportDialog"),
            "The launcher showed an internal report instead of the issue form.");
        string oldZip = Path.Combine(reports, BugReport.Name(run, true));
        string newZip = Path.Combine(reports, BugReport.Name(later, true));
        CheckSelectedArchive(newZip);
        using (var zip = ZipFile.OpenRead(oldZip))
        {
            Check(zip.Entries.Count == 6 && Read(zip, "Report.txt").Contains("Affected seed  Excluded") &&
                Read(zip, "Privacy.txt").Contains("Older ZIPs") &&
                Read(zip, "Report.txt").Contains("9 occurrences") &&
                Read(zip, "LogOutput.log") == rawLoader.Replace("fixture@example.invalid", "[email]") &&
                Read(zip, "ErrorLog.log") == rawError &&
                Read(zip, "avatar-shuffle.log") == rawShuffler &&
                Read(zip, "Player.log") == "Unity native stack details\nEngine initialized" &&
                zip.GetEntry("WindowsEvent.xml") == null,
                "The affected session lost useful diagnostics or retained private data.");
        }
        using (var zip = ZipFile.OpenRead(newZip))
            Check(!Read(zip, "Report.txt").Contains("later seed") && Read(zip, "LogOutput.log") == latestLog,
                "The latest run and previous affected archive were not kept separately.");

        shell.Clear();
        exclude.Checked = false;
        Call(parent, "OpenBugReport", original);
        CheckBrowserFirst();
        string withSeed = Path.Combine(reports, BugReport.Name(run, false));
        CheckSelectedArchive(withSeed);
        using (var zip = ZipFile.OpenRead(withSeed))
            Check(!Read(zip, "Report.txt").Contains("example.invalid"), "Seed opt-in bypassed sensitive URL filtering.");
        using (var zip = ZipFile.OpenRead(Path.Combine(reports, BugReport.Name(later, false))))
            Check(Read(zip, "Report.txt").Contains("later seed") && Directory.GetFiles(reports, "*.zip").Length == 4,
                "Seed choice was ignored or replaced another session's filtered ZIP.");
        shell.Clear();
        original.Data.Settings = "Invalid\0metadata";
        Call(parent, "OpenBugReport", original);
        CheckBrowserFirst();
        var timeout = Stopwatch.StartNew();
        while (!exclude.Enabled && timeout.ElapsedMilliseconds < 15000)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(10);
        }
        Check(exclude.Enabled && shell.Count == 1 && Field<Label>(parent, "_status").Text.Contains("without one"),
            "A filtering failure must leave the form open without selecting an old archive.");
        shell.Clear();
        features.PerformClick();
        Check(shell.Count == 1 && shell[0].FileName == BugReport.FeatureRequestsUrl &&
            shell[0].Arguments == "", "The independent feature request button did not open GitHub Discussions.");
        shell.Clear();

        // Startup problems and older versions may have logs without a recorded run.
        string unbound = Path.Combine(game, "Unbound", "BepInEx");
        Directory.CreateDirectory(unbound);
        File.WriteAllText(Path.Combine(unbound, "LogOutput.log"), "Unbound startup failure");
        File.WriteAllText(Path.Combine(unbound, "LogOutput.2.log"), "Numbered fallback log");
        File.WriteAllText(Path.Combine(unbound, "ErrorLog.2.log"), "Numbered exception log");
        File.WriteAllText(Path.Combine(unbound, "private-save.sav"), "save marker");
        string fallback = BugReport.ExportLatest(reports, new RunEvidence { Game = 2, Mode = "Shuffle" }, unbound, null);
        using (var zip = ZipFile.OpenRead(fallback))
            Check(zip.Entries.Count == 5 && Read(zip, "Report.txt").Contains("Affected seed  Excluded") &&
                Read(zip, "Privacy.txt").Contains("filtering is on") &&
                Read(zip, "Profile/LogOutput.log") == "Unbound startup failure" &&
                Read(zip, "Profile/LogOutput.2.log") == "Numbered fallback log" &&
                Read(zip, "Profile/ErrorLog.2.log") == "Numbered exception log",
                "An older or unbound run could not report available logs.");

        if (Environment.GetEnvironmentVariable("STARS_REPORT_PREVIEW") is { Length: > 0 } output)
            File.Copy(oldZip, Path.Combine(output, "synthetic-sanitized-diagnostic.zip"), true);

        static string Read(ZipArchive zip, string name)
        {
            using var reader = new StreamReader(zip.GetEntry(name)!.Open());
            return reader.ReadToEnd();
        }
    }
}
