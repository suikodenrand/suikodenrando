using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StarsOfDestiny.Diagnostics;

// Snapshot per admitted campaign. Never reconstruct it from launcher preferences.
// The Unity log path and creation time identify the current player log.
internal sealed class RunEvidence
{
    public const string DirectoryName = "StarsOfDestiny-Runs";
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Start { get; set; } = DateTime.UtcNow;
    public long ProcessStart { get; set; }
    public long ShufflerOffset { get; set; }
    public long LoaderOffset { get; set; }
    public string? UnityLogPath { get; set; }
    public long UnityLogCreatedUtcTicks { get; set; }
    public int Pid { get; set; }
    public string Build { get; set; } = "";
    public int Game { get; set; }
    public string Mode { get; set; } = "";
    public string? Seed { get; set; }
    public string Settings { get; set; } = "";
    public string Room { get; set; } = "";
    public string Action { get; set; } = "";
    public string ExceptionName { get; set; } = "";
    public int Occurrences { get; set; }
    public bool Fatal { get; set; }
    public bool Crash { get; set; }
    public bool Hang { get; set; }
    public bool Closed { get; set; }
    public List<string> Loader { get; set; } = new();
    public List<string> Shuffler { get; set; } = new();
    public bool Severe => Fatal || Crash || Hang;
    private static readonly Regex KnownException = new(
        @"\b(NullReference|IndexOutOfRange|AccessViolation|ArgumentOutOfRange|InvalidOperation|KeyNotFound|MissingMethod|MissingField|ArgumentNull|NotSupported|FileNotFound|TypeLoad|OutOfMemory|InvalidCast|Format|IO|Overflow|DivideByZero|Argument|InvalidData|ObjectDisposed|Arithmetic|StackOverflow)Exception\b",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(40));

    internal const string PendingShuffle = "Shuffle (rules unknown)";
    internal const string PermanentDeathShuffle = "Shuffle with Permanent Death";

    // The profile is available before the new or saved campaign rules are known.
    internal void IdentifyCampaign(string mode, string seed)
    {
        Mode = mode == "Shuffle" ? PendingShuffle : mode;
        Seed = seed;
    }

    internal void CaptureSettings(bool permanentLosses, string settings)
    {
        if (Mode == PendingShuffle)
            Mode = permanentLosses ? PermanentDeathShuffle : "Shuffle";
        Settings = settings;
    }

    internal static void Add(List<string> log, string value)
    {
        if (log.Count > 0 && log[^1] == value) return;
        if (log.Count >= 64) log.RemoveAt(0);
        log.Add(value);
    }

    internal bool Observe(string message, bool error, bool fatal, bool shuffler)
    {
        var changed = false;
        var output = shuffler ? Shuffler : Loader;
        if (fatal && !Fatal)
        {
            Fatal = changed = true;
            Add(output, "Fatal error");
        }
        if (error || fatal)
        {
            var match = KnownException.Match(message.Length > 8192 ? message[..8192] : message);
            if (match.Success)
            {
                if (Occurrences == 0) ExceptionName = match.Value;
                if (ExceptionName == match.Value)
                {
                    if (Occurrences < int.MaxValue) Occurrences++;
                    changed = true;
                }
                Add(output, match.Value);
            }
        }
        return changed;
    }

    internal void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return;
        string file = Path.Combine(directory, Id + ".json");
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, this);
            bool first = !File.Exists(file);
            File.Move(temp, file, true);
            if (first) TrimHistory(directory);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static void TrimHistory(string directory)
    {
        // Only prune our session records. Keep the most recent 48 in each profile.
        foreach (var entry in new DirectoryInfo(directory).EnumerateFiles("*.json")
            .Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out _))
            .OrderByDescending(f => f.LastWriteTimeUtc).Skip(48))
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            string seen = Path.ChangeExtension(entry.FullName, ".seen");
            if (File.Exists(seen) && (File.GetAttributes(seen) & FileAttributes.ReparsePoint) == 0)
                File.Delete(seen);
            entry.Delete();
        }
    }
}
