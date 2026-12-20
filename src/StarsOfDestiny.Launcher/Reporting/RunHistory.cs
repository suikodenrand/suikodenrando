using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using StarsOfDestiny.Diagnostics;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher.Reporting;

internal sealed record ReportRun(string Folder, RunEvidence Data)
{
    public override string ToString() => $"{Data.Start.ToLocalTime():yyyy-MM-dd HH:mm:ss}   {BugReport.Game(Data)}   {BugReport.Mode(Data)}" +
        (Data.Severe ? "   •   " + BugReport.Incident(Data) : "");
    internal string Reviewed => Path.Combine(Folder, Data.Id + ".seen");
    internal bool Pending => Data.Severe && !File.Exists(Reviewed);
    internal void Dismiss()
    {
        if (!Pending) return;
        using var stream = new FileStream(Reviewed, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }
}

internal static class RunHistory
{
    internal static List<ReportRun> Read(string loader)
    {
        var result = new List<ReportRun>();
        string directory = Path.Combine(loader, RunEvidence.DirectoryName);
        if (!Directory.Exists(directory) || !RunSnapshot.Local(directory)) return result;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Take(48))
        {
            if (file.Length is 0 or > 131072 || !RunSnapshot.Local(file.FullName)) continue;
            try
            {
                var run = JsonSerializer.Deserialize<RunEvidence>(File.ReadAllBytes(file.FullName));
                if (run == null || !Guid.TryParseExact(run.Id, "N", out _) || file.Name != run.Id + ".json" ||
                    run.Start.Kind != DateTimeKind.Utc || run.Start.Year < 2020 || run.Start > DateTime.UtcNow.AddMinutes(1) ||
                    run.Game is < 0 or > 2 || run.Seed?.Length > 4096 || run.Shuffler == null || run.Loader == null) continue;
                result.Add(new(directory, run));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }
        return result.OrderByDescending(r => r.Data.Start).ToList();
    }

    // A slow load, a warning and an absent clean-exit marker are not hang evidence.
    // Windows must identify this executable, PID AND creation time.
    internal static bool MatchWindowsIncident(RunEvidence run, int eventId, string xml)
    {
        if (run.Closed || run.Pid <= 0 || run.ProcessStart <= 0 || eventId is not (1000 or 1002)) return false;
        var items = XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName == "Data").ToList();
        string Field(params string[] keys) => items.FirstOrDefault(e => keys.Contains((string?)e.Attribute("Name"),
            StringComparer.OrdinalIgnoreCase))?.Value ?? "";
        static bool Same(string value, long target)
        {
            return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) && n == target ||
                long.TryParse(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value,
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) && n == target;
        }
        if (!string.Equals(Field("AppName", "ExeFileName"), GameInstallation.GameExeName, StringComparison.OrdinalIgnoreCase) ||
            !Same(Field("ProcessId", "ProcessID"), run.Pid) ||
            !Same(Field("ProcessCreationTime", "StartTime"), run.ProcessStart)) return false;
        run.Hang = eventId == 1002;
        run.Crash = eventId == 1000;
        return true;
    }

    internal static void CheckWindows(ReportRun selected)
    {
        var run = selected.Data;
        if (run.Closed || run.Severe || run.ProcessStart <= 0 || run.Pid <= 0) return;
        try
        {
            var query = new EventLogQuery("Application", PathType.LogName,
                "*[System[(EventID=1000 or EventID=1002)]]")
            { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            for (int i = 0; i < 100; i++)
            {
                using var item = reader.ReadEvent();
                if (item == null || item.TimeCreated?.ToUniversalTime() < run.Start) break;
                if (item.ProviderName is "Application Error" or "Application Hang" &&
                    MatchWindowsIncident(run, item.Id, item.ToXml()))
                {
                    run.Save(selected.Folder);
                    string incident = Path.Combine(selected.Folder, run.Id + RunSnapshot.WindowsSuffix);
                    if (!File.Exists(incident) && RunSnapshot.Local(incident, allowMissing: true))
                    {
                        using var output = new FileStream(incident, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        using var writer = new StreamWriter(output);
                        writer.Write(item.ToXml());
                    }
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or System.Security.SecurityException
            or System.Xml.XmlException or IOException or PlatformNotSupportedException)
        { }
    }

    internal static void Preserve(string loader, ReportRun selected) =>
        RunSnapshot.Preserve(loader, selected.Folder, selected.Data);
}
