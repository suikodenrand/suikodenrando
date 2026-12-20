using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using StarsOfDestiny.Diagnostics;

namespace StarsOfDestiny.Launcher.Reporting;

internal static class BugReport
{
    internal const string Repository = "https://github.com/suikodenrand/suikodenrando";
    internal const string FormUrl = Repository + "/issues/new?template=bug-report.yml";
    internal const string FeatureRequestsUrl = Repository + "/discussions/categories/ideas";
    private const string FolderName = "Bug Reports";

    internal static string Mode(RunEvidence run) => run.Mode switch
    {
        "Shuffle" or "Seven Seals" or "Fixed roster" or "FixedChosen" or "FixedRandom" or "Startup"
            or "Nuzlocke" or "RandomRoster" or "FixedRoster" or "Liberation" or "PluginsOnly" or "Vanilla" => run.Mode,
        _ => "Unknown"
    };

    internal static string Game(RunEvidence run) => run.Game switch { 1 => "Suikoden I", 2 => "Suikoden II", _ => "Unknown" };
    internal static string Incident(RunEvidence run) => run.Hang ? "Windows hang" :
        run.Crash ? "Windows crash" : run.Fatal ? "Engine failure" : "Manual report";

    internal static string DirectoryFor(string? gameFolder)
    {
        string root = gameFolder == null ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : gameFolder;
        string path = Path.Combine(root, "StarsOfDestiny", FolderName);
        if (!RunSnapshot.Local(path, allowMissing: true)) throw new IOException("Cannot use the bug reports directory.");
        Directory.CreateDirectory(path);
        return path;
    }

    private static IEnumerable<(string Path, string Name)> SavedLogs(ReportRun run) =>
        RunSnapshot.SavedFiles(run.Folder, run.Data.Id).Where(file => File.Exists(file.Path) && RunSnapshot.Local(file.Path));

    internal static bool HasLogs(ReportRun run) => SavedLogs(run).Any();

    private static string Name(RunEvidence run) =>
        $"StarsOfDestiny-{run.Start.ToLocalTime():yyyyMMdd-HHmmss}-{Game(run).Replace(' ', '-')}-{Mode(run).Replace(' ', '-')}-{run.Id[..8]}.zip";

    internal static string Export(string directory, ReportRun run, bool refresh = true)
    {
        string path = Path.Combine(directory, Name(run.Data));
        if (!refresh && File.Exists(path)) return path;
        return WriteArchive(path, run.Data, SavedLogs(run), recorded: true);
    }

    internal static string ExportLatest(string directory, RunEvidence context, string? profileLoader, string? gameLoader)
    {
        var logs = new List<(string Path, string Name)>();
        if (profileLoader != null) Add(profileLoader, "Profile/");
        if (gameLoader != null && !string.Equals(profileLoader, gameLoader, StringComparison.OrdinalIgnoreCase))
            Add(gameLoader, "Game/");
        return WriteArchive(Path.Combine(directory, Name(context)), context, logs, recorded: false);

        void Add(string loader, string prefix)
        {
            foreach (var (path, name) in RunSnapshot.LatestFiles(loader))
                if (File.Exists(path) && RunSnapshot.Local(path)) logs.Add((path, prefix + name));
        }
    }

    private static string WriteArchive(string path, RunEvidence run, IEnumerable<(string Path, string Name)> files, bool recorded)
    {
        string directory = Path.GetDirectoryName(path)!;
        if (!RunSnapshot.Local(directory)) throw new IOException("Cannot write to the bug reports directory.");
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                var collected = new List<string>();
                foreach (var (source, name) in files)
                {
                    try
                    {
                        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var entry = zip.CreateEntry(name).Open();
                        input.CopyTo(entry);
                        collected.Add(name);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    { collected.Add(name + " (unavailable or incomplete)"); }
                }
                using var report = new StreamWriter(zip.CreateEntry("Report.txt").Open(), new UTF8Encoding(false));
                report.Write(Summary(run, recorded, collected));
            }
            try { File.Move(temporary, path, true); }
            catch (IOException) when (File.Exists(path))
            {
                // A previous ZIP may be open in Explorer or being attached.
                path = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + "-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                File.Move(temporary, path);
            }
            return path;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string Summary(RunEvidence run, bool recorded, List<string> files)
    {
        static string Value(string? text) => string.IsNullOrEmpty(text) ? "Unknown" : text;
        var text = new StringBuilder()
            .AppendLine("Stars of Destiny | " + Game(run) + " | " + Mode(run))
            .AppendLine("Session time  " + (recorded ? run.Start.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz") : "Unknown (latest available logs)"))
            .AppendLine((recorded ? "Loaded build  " : "Launcher version  ") + Value(run.Build))
            .AppendLine("Affected seed  " + Value(run.Seed))
            .AppendLine("Campaign settings  " + Value(run.Settings))
            .AppendLine("Last room  " + Value(run.Room) + " | " + Value(run.Action))
            .AppendLine("Incident  " + Incident(run));
        if (run.Occurrences > 0)
            text.AppendLine($"First exception  {run.ExceptionName} | {run.Occurrences} occurrences");
        text.AppendLine().AppendLine("Included diagnostic files");
        foreach (string file in files) text.AppendLine(file);
        if (files.Count == 0) text.AppendLine("No log files were available for this report.");
        if (!recorded) text.AppendLine("No recorded run was found. The ZIP contains the latest available logs; enter the affected seed and session information on GitHub.");
        return text.ToString();
    }
}
