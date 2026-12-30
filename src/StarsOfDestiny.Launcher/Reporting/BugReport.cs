using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        RunEvidence.PendingShuffle or RunEvidence.PermanentDeathShuffle
            or "Shuffle" or "Seven Seals" or "Fixed roster" or "FixedChosen" or "FixedRandom" or "Startup"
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

    // Only the fixed text log slots are shareable. Raw event XML can contain account
    // information and arbitrary binary or third-party payloads. Report the incident instead.
    private static IEnumerable<(string Path, string Name)> SavedLogs(ReportRun run) =>
        RunSnapshot.SavedFiles(run.Folder, run.Data.Id).Where(file =>
            file.Name.EndsWith(".log", StringComparison.Ordinal) &&
            (file.Name != "Player.log" || RunSnapshot.IsPlayerLog(run.Data.UnityLogPath)) &&
            File.Exists(file.Path) && RunSnapshot.Local(file.Path));

    internal static bool HasLogs(ReportRun run) => SavedLogs(run).Any();

    internal static string Name(RunEvidence run, bool excludeSeed)
    {
        if (!Guid.TryParseExact(run.Id, "N", out var id)) throw new InvalidDataException("Invalid session identifier.");
        string tag = Convert.ToHexString(SHA256.HashData(id.ToByteArray()))[..12];
        string policy = excludeSeed ? "NoSeed" : "WithSeed";
        return FormattableString.Invariant($"StarsOfDestiny-Sanitized-{policy}-{run.Start.ToLocalTime():yyyyMMdd-HHmmss}-{Game(run).Replace(' ', '-')}-{Mode(run).Replace(' ', '-')}-{tag}.zip");
    }

    internal static string Export(string directory, ReportRun run, bool excludeSeed = true) =>
        WriteArchive(Path.Combine(directory, Name(run.Data, excludeSeed)), run.Data, SavedLogs(run), true, excludeSeed);

    internal static string ExportLatest(string directory, RunEvidence context, string? profileLoader, string? gameLoader,
        bool excludeSeed = true)
    {
        var logs = new List<(string Path, string Name)>();
        if (profileLoader != null) Add(profileLoader, "Profile/");
        if (gameLoader != null && !string.Equals(profileLoader, gameLoader, StringComparison.OrdinalIgnoreCase))
            Add(gameLoader, "Game/");
        return WriteArchive(Path.Combine(directory, Name(context, excludeSeed)), context, logs, false, excludeSeed);

        void Add(string loader, string prefix)
        {
            foreach (var (path, name) in RunSnapshot.LatestFiles(loader))
                if (File.Exists(path) && RunSnapshot.Local(path)) logs.Add((path, prefix + name));
        }
    }

    private static string WriteArchive(string path, RunEvidence run, IEnumerable<(string Path, string Name)> files,
        bool recorded, bool excludeSeed)
    {
        string directory = Path.GetDirectoryName(path)!;
        if (!RunSnapshot.Local(directory)) throw new IOException("Cannot write to the bug reports directory.");
        var sanitizer = new DiagnosticSanitizer(excludeSeed, run.Seed, Environment.UserName, Environment.MachineName);
        var entries = new List<(string Name, byte[] Content)>();
        var collected = new List<string>();
        int remaining = 64 * 1024 * 1024;
        foreach (var (source, name) in files)
        {
            try
            {
                byte[] content = sanitizer.Log(source, remaining);
                entries.Add((name, content));
                remaining -= content.Length;
                collected.Add(name);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                or DecoderFallbackException or RegexMatchTimeoutException)
            {
                collected.Add(name + " (omitted)");
            }
        }
        entries.Add(("Report.txt", Encoding.UTF8.GetBytes(Summary(run, recorded, collected, sanitizer, excludeSeed))));
        entries.Add(("Privacy.txt", Encoding.UTF8.GetBytes(Privacy(excludeSeed))));

        // Nothing is written until sanitization completes. Never reuse a previous archive.
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                foreach (var (name, content) in entries)
                {
                    using var entry = zip.CreateEntry(name).Open();
                    entry.Write(content);
                }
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

    private static string Privacy(bool excludeSeed) => $"""
        Sharing this ZIP is optional. The launcher uploads nothing. GitHub issues and attachments are public.
        Review every file before sharing. Automatic filtering can miss personal details, especially in custom text.
        Older ZIPs may contain unfiltered logs. Keep those and your original logs private.

        Campaign seed filtering is {(excludeSeed ? "on. The launcher removes recognized seed fields and known seed values." : "off. Logs and the report may include campaign seeds.")}
        The launcher filters usernames, computer names, personal paths, Steam IDs, emails, IP addresses,
        credentials and URLs from copies of the logs and report fields. Your original logs stay on your computer.
        Versions, times, game IDs, settings, errors and stack frames help diagnose the problem.

        Only selected text logs are eligible. Saves, dumps, raw Windows events and configuration files stay out.
        Report.txt marks files omitted because they were unreadable, too large or could not be filtered safely.
        """;

    private static string Summary(RunEvidence run, bool recorded, List<string> files, DiagnosticSanitizer sanitizer, bool excludeSeed)
    {
        string Value(string? text) => string.IsNullOrEmpty(text) ? "Unknown" : sanitizer.Text(text);
        var text = new StringBuilder()
            .AppendLine("Stars of Destiny | " + Game(run) + " | " + Mode(run))
            .AppendLine("Session time  " + (recorded ? run.Start.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz") : "Unknown (latest available logs)"))
            .AppendLine(sanitizer.Text((recorded ? "Loaded build  " : "Launcher version  ") +
                (string.IsNullOrEmpty(run.Build) ? "Unknown" : run.Build)))
            .AppendLine("Affected seed  " + (excludeSeed ? "Excluded" : Value(run.Seed)))
            .AppendLine("Campaign settings  " + Value(run.Settings))
            .AppendLine("Last room  " + Value(run.Room) + " | " + Value(run.Action))
            .AppendLine("Incident  " + Incident(run));
        if (run.Occurrences > 0)
            text.AppendLine($"First exception  {Value(run.ExceptionName)} | {run.Occurrences} occurrences");
        text.AppendLine().AppendLine("Diagnostic files");
        foreach (string file in files) text.AppendLine(file);
        if (files.Count == 0) text.AppendLine("No log files were available for this report.");
        if (!recorded) text.AppendLine("No recorded run was found. The latest available logs may cover multiple sessions.");
        return text.ToString();
    }
}
