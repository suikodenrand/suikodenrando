using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StarsOfDestiny.Diagnostics;

// Keep the original diagnostics for each attempt, even after BepInEx rotates the log.
internal static class RunSnapshot
{
    private const int KeepPerLog = 12;
    private const string LoaderSuffix = ".BepInEx.private";
    private const string ShufflerSuffix = ".Shuffler.private";
    private const string UnitySuffix = ".Unity.private";
    internal const string WindowsSuffix = ".WindowsEvent.xml";
    private const string MarkerText = "SOD run ";
    private static string Shuffler(string loader) =>
        Path.Combine(loader, "config", "SuikodenRandomizer", "avatar-shuffle", "avatar-shuffle.log");

    internal static bool Local(string path, bool allowMissing = false)
    {
        if (path.Length < 3 || !Path.IsPathFullyQualified(path) || path[1] != ':' || path.AsSpan(2).Contains(':')) return false;
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full)!;
        if (new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable)) return false;
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            try { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false; }
            catch (Exception error) when (allowMissing && error is FileNotFoundException or DirectoryNotFoundException) { return true; }
        }
        return true;
    }

    // The loader retries numbered files when LogOutput.log is already open.
    private static string LoaderLog(string loader, int index) =>
        Path.Combine(loader, index == 0 ? "LogOutput.log" : $"LogOutput.{index}.log");

    private static string ErrorLogName(int index) => index == 0 ? "ErrorLog.log" : $"ErrorLog.{index}.log";
    private static string ErrorLogSuffix(int index) => index == 0 ? ".ErrorLog.private" : $".ErrorLog.{index}.private";

    internal static IEnumerable<(string Path, string Name)> LatestFiles(string loader)
    {
        for (int index = 0; index <= 5; index++)
        {
            string path = LoaderLog(loader, index);
            yield return (path, Path.GetFileName(path));
            string errorName = ErrorLogName(index);
            yield return (Path.Combine(loader, errorName), errorName);
        }
        yield return (Shuffler(loader), "avatar-shuffle.log");
    }

    internal static IEnumerable<(string Path, string Name)> SavedFiles(string folder, string id)
    {
        string prefix = Path.Combine(folder, id);
        yield return (prefix + LoaderSuffix, "LogOutput.log");
        for (int index = 0; index <= 5; index++)
            yield return (prefix + ErrorLogSuffix(index), ErrorLogName(index));
        yield return (prefix + ShufflerSuffix, "avatar-shuffle.log");
        yield return (prefix + UnitySuffix, "Player.log");
        yield return (prefix + WindowsSuffix, "WindowsEvent.xml");
    }

    private static long FindBoundary(string source, string id)
    {
        try
        {
            if (!File.Exists(source) || !Local(source)) return -1;
            using var input = OpenLog(source);
            long start = Math.Max(0, input.Length - 8192);
            input.Position = start;
            Span<byte> buffer = stackalloc byte[8192];
            int read = input.Read(buffer);
            int marker = buffer[..read].LastIndexOf(Encoding.ASCII.GetBytes(MarkerText + id));
            if (marker >= 0) return start + buffer[..marker].LastIndexOf((byte)'\n') + 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return -1;
    }

    // Called just after writing and flushing the BepInEx marker. S1's separate
    // shuffler log appends across launches; S2 uses BepInEx for both.
    internal static void Mark(string loader, RunEvidence run)
    {
        run.LoaderOffset = run.ShufflerOffset = -1;
        try
        {
            for (int index = 0; index <= 5 && run.LoaderOffset < 0; index++)
                run.LoaderOffset = FindBoundary(LoaderLog(loader, index), run.Id);
            if (run.Game != 1) return;
            string path = Shuffler(loader);
            if (!Local(path, allowMissing: true)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!Local(path, allowMissing: true)) return;
            using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            long offset = file.Length;
            file.Write(Encoding.UTF8.GetBytes($"{DateTime.UtcNow:O} SOD run {run.Id}{Environment.NewLine}"));
            run.ShufflerOffset = offset;
        }
        catch { } // An unavailable diagnostic log cannot prevent loading.
    }

    internal static bool IsPlayerLog(string? path) =>
        string.Equals(Path.GetFileName(path), "Player.log", StringComparison.OrdinalIgnoreCase);

    internal static void MarkUnity(RunEvidence run, string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || !Local(path) ||
                !IsPlayerLog(path)) return;
            // A path tells the recorder to stop retrying. The log can disappear after File.Exists.
            var created = File.GetCreationTimeUtc(path);
            if (created <= DateTime.FromFileTimeUtc(0)) return;
            run.UnityLogCreatedUtcTicks = created.Ticks;
            run.UnityLogPath = path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    internal static void Preserve(string loader, string folder, RunEvidence run)
    {
        try
        {
            if (!Guid.TryParseExact(run.Id, "N", out _) ||
                !string.Equals(Path.GetFullPath(folder), Path.GetFullPath(Path.Combine(loader, RunEvidence.DirectoryName)),
                    StringComparison.OrdinalIgnoreCase) || !Local(folder)) return;
            string prefix = Path.Combine(folder, run.Id);
            bool matched = false;
            for (int index = 0; index <= 5 && !matched && run.LoaderOffset >= 0; index++)
            {
                try { matched = CopyOwned(LoaderLog(loader, index), prefix + LoaderSuffix, run.LoaderOffset, run.Id, wholeLog: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            if (matched)
            {
                Trim(folder, LoaderSuffix);
                PreserveErrorLogs(loader, folder, prefix, run);
            }
            if (run.Game == 1 && CopyOwned(Shuffler(loader), prefix + ShufflerSuffix, run.ShufflerOffset, run.Id,
                legacy: matched && run.LoaderOffset == 0)) Trim(folder, ShufflerSuffix);
            if (matched && (!run.Closed || !File.Exists(prefix + UnitySuffix)) &&
                run.UnityLogPath is { Length: > 0 } unity && run.UnityLogCreatedUtcTicks > 0 &&
                IsPlayerLog(unity) && File.Exists(unity) && Local(unity) &&
                File.GetCreationTimeUtc(unity).Ticks == run.UnityLogCreatedUtcTicks)
            {
                using var input = OpenLog(unity);
                CopySnapshot(input, prefix + UnitySuffix, 0, null);
                Trim(folder, UnitySuffix);
            }
        }
        catch { } // Diagnostics must never prevent a launch or lifecycle callback.
    }

    private static void PreserveErrorLogs(string loader, string folder, string prefix, RunEvidence run)
    {
        if (run.ProcessStart <= 0) return;
        DateTime processStart;
        try { processStart = DateTime.FromFileTimeUtc(run.ProcessStart); }
        catch (ArgumentOutOfRangeException) { return; }
        for (int index = 0; index <= 5; index++)
        {
            string suffix = ErrorLogSuffix(index);
            string source = Path.Combine(loader, ErrorLogName(index));
            try
            {
                if (run.Closed && File.Exists(prefix + suffix)) continue;
                if (!File.Exists(source) || !Local(source) || File.GetLastWriteTimeUtc(source) < processStart) continue;
                using var input = OpenLog(source);
                if (CopySnapshot(input, prefix + suffix, 0, null)) Trim(folder, suffix);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static FileStream OpenLog(string source) =>
        new(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static bool CopyOwned(string source, string destination, long offset, string id, bool legacy = false, bool wholeLog = false)
    {
        if (offset < 0 || !File.Exists(source) || !Local(source)) return false;
        using var input = OpenLog(source);
        if (input.Length <= offset) return false;
        long start = wholeLog ? 0 : offset;
        return CopySnapshot(input, destination, start, copy =>
        {
            // Validate the bytes copied, not a separately opened source. Preserve
            // the whole BepInEx start-up log; isolate the append-only shuffler log.
            copy.Position = offset - start;
            using var reader = new StreamReader(copy, Encoding.UTF8, true, 4096, leaveOpen: true);
            string? line = reader.ReadLine();
            if (line == null) return false;
            int marker = line.IndexOf(MarkerText, StringComparison.Ordinal);
            if (marker >= 0 ? !line.AsSpan(marker + MarkerText.Length).SequenceEqual(id.AsSpan()) : !legacy) return false;
            while ((line = reader.ReadLine()) != null)
                if (line.Contains(MarkerText, StringComparison.Ordinal)) return false;
            return true;
        });
    }

    private static bool CopySnapshot(FileStream input, string destination, long start, Func<FileStream, bool>? verify)
    {
        if (!Local(destination, allowMissing: true)) return false;
        string temporary = destination + "." + Guid.NewGuid().ToString("N");
        try
        {
            long remaining = input.Length - start;
            input.Position = start;
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                byte[] buffer = new byte[65536];
                while (remaining > 0)
                {
                    int count = input.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (count == 0) return false;
                    output.Write(buffer, 0, count);
                    remaining -= count;
                }
                output.Flush();
                if (verify != null && !verify(output)) return false;
            }
            if (!File.Exists(destination) || new FileInfo(temporary).Length > new FileInfo(destination).Length)
                File.Move(temporary, destination, true);
            return true;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Trim(string folder, string suffix)
    {
        foreach (var old in new DirectoryInfo(folder).EnumerateFiles("*" + suffix)
            .Where(f => f.Name.Length == 32 + suffix.Length && Guid.TryParseExact(f.Name[..32], "N", out _))
            .OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeepPerLog))
            if (Local(old.FullName)) old.Delete();
    }
}
