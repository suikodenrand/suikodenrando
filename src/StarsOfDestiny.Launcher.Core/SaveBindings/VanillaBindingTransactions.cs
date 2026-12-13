using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace SaveBindingEditor.Core;

/// <summary>Durable creation/removal journals for previously absent save bindings.</summary>
public static class VanillaBindingTransactions
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal const string Operation = "VanillaBinding";

    public static ApplyResult Apply(VanillaBindingPlan plan, string backupRoot, Func<bool>? gameRunning = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Func<bool> running = gameRunning ?? BindingTransactions.IsGameRunning;
        RequireStopped(running);
        plan.EnsureAvailable();
        // Regenerate from disk: a caller cannot mutate exposed preview bytes to write arbitrary files.
        var source = NativeSaveDocument.Load(plan.Save.Path);
        var actual = VanillaBindingPlan.Build(source, plan.ConfigRoot, plan.Profile.Seed);
        if (!actual.Save.SourceBytes.SequenceEqual(plan.Save.SourceBytes)
            || actual.Profile.Fingerprint != plan.Profile.Fingerprint || actual.Save.SaveIdentity != plan.Save.SaveIdentity
            || actual.Files.Count != plan.Files.Count || actual.Files.Where((f, i) =>
                !f.Path.Equals(plan.Files[i].Path, StringComparison.OrdinalIgnoreCase) || !f.Bytes.SequenceEqual(plan.Files[i].Bytes)).Any())
            throw new InvalidDataException("The vanilla preview changed. Open the save and preview its seed again.");
        actual.EnsureAvailable();
        return Commit(actual, backupRoot, running, false, true, actual.EnsureAvailable, requireAbsent: true);
    }

    internal static ApplyResult Restore(string manifestPath, Func<bool> running)
    {
        RequireStopped(running);
        string path = Path.GetFullPath(manifestPath);
        byte[] bytes = BindingJson.Read(path, 131072);
        _ = BindingJson.Parse(bytes, 131072);
        var manifest = JsonSerializer.Deserialize<Journal>(bytes) ?? throw new InvalidDataException("Empty vanilla backup.");
        if (manifest.Schema != 2 || manifest.Tool != "StarsOfDestiny.SaveBindingEditor" || manifest.Operation != Operation
            || manifest.Status is not ("Prepared" or "Applying" or "Complete" or "RolledBack" or "RecoveryRequired")
            || !Enum.IsDefined(manifest.Game) || manifest.SourceBackupFile != "native-source.bin"
            || !BindingJson.IsDigest(manifest.SourceSha256) || !BindingJson.IsDigest(manifest.SaveIdentity)
            || !BindingJson.IsDigest(manifest.Fingerprint) || manifest.Files is null || manifest.Files.Count is < 1 or > 4)
            throw new InvalidDataException("Unsupported vanilla binding backup.");
        string folder = Path.GetDirectoryName(path)!;
        string sourcePath = Path.Combine(folder, manifest.SourceBackupFile);
        byte[] sourceBytes = BindingJson.Read(sourcePath, NativeSaveCodec.MaximumFileBytes);
        if (BindingJson.Hash(sourceBytes) != manifest.SourceSha256) throw new InvalidDataException("The backed-up native source was changed or damaged.");
        var source = NativeSaveDocument.Load(sourcePath);
        var plan = VanillaBindingPlan.Build(source, manifest.ConfigRoot, manifest.Seed);
        if (plan.Save.Game != manifest.Game || plan.Save.SaveIdentity != manifest.SaveIdentity || plan.Profile.Fingerprint != manifest.Fingerprint
            || !plan.MainPath.Equals(manifest.MainPath, StringComparison.OrdinalIgnoreCase) || plan.Files.Count != manifest.Files.Count)
            throw new InvalidDataException("Vanilla backup identity, destination or profile does not match its source.");
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var entry = manifest.Files[i]; var expected = plan.Files[i];
            if (!expected.Path.Equals(entry.Path, StringComparison.OrdinalIgnoreCase) || entry.BackupFile != $"binding-{i:D3}.json"
                || entry.Sha256 != BindingJson.Hash(expected.Bytes)) throw new InvalidDataException("Vanilla backup contains an unrelated target or changed binding.");
            if (!BindingJson.Read(Path.Combine(folder, entry.BackupFile), 4 * 1024 * 1024).SequenceEqual(expected.Bytes))
                throw new InvalidDataException("A backed-up binding was changed or damaged.");
        }
        CheckConflicts(plan);
        // A partial journal can contain either state. Never remove or replace newer external bytes.
        CheckOwnedFiles(plan);
        bool desiredPresent = manifest.PresentBefore;
        if (plan.Files.All(f => File.Exists(f.Path) == desiredPresent)) return new ApplyResult(path, 0);
        return Commit(plan, Path.GetDirectoryName(folder)!, running, !desiredPresent, desiredPresent,
            () => { CheckConflicts(plan); CheckOwnedFiles(plan); });
    }

    private static ApplyResult Commit(VanillaBindingPlan plan, string backupRoot, Func<bool> running,
        bool presentBefore, bool desiredPresent, Action ensureCurrent, bool requireAbsent = false)
    {
        RequireStopped(running); ensureCurrent();
        string root = Path.GetFullPath(backupRoot);
        BindingJson.PlainPath(root, false);
        string config = plan.ConfigRoot.TrimEnd(Path.DirectorySeparatorChar);
        if (root.Equals(config, StringComparison.OrdinalIgnoreCase) || root.StartsWith(config + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Keep editor backups outside the active randomizer config folders.");
        Directory.CreateDirectory(root); BindingJson.PlainPath(root, true);
        string folder = Path.Combine(root, "vanilla-" + (desiredPresent ? "bind-" : "unbind-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string journalPath = Path.Combine(folder, "backup-manifest.json");
        plan.Save.EnsureUnchanged();
        byte[] sourceBytes = plan.Save.SourceBytes;
        WriteNew(Path.Combine(folder, "native-source.bin"), sourceBytes);
        var journal = new Journal
        {
            Schema = 2,
            Tool = "StarsOfDestiny.SaveBindingEditor",
            Operation = Operation,
            Status = "Prepared",
            ConfigRoot = plan.ConfigRoot,
            MainPath = plan.MainPath,
            SourcePath = plan.Save.Path,
            SourceSha256 = BindingJson.Hash(sourceBytes),
            SourceBackupFile = "native-source.bin",
            SaveIdentity = plan.Save.SaveIdentity,
            Game = plan.Save.Game,
            Seed = plan.Profile.Seed,
            Fingerprint = plan.Profile.Fingerprint,
            PresentBefore = presentBefore
        };
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var file = plan.Files[i]; string name = $"binding-{i:D3}.json";
            WriteNew(Path.Combine(folder, name), file.Bytes);
            journal.Files.Add(new Entry { Path = file.Path, BackupFile = name, Sha256 = BindingJson.Hash(file.Bytes) });
        }
        SaveJournal(journalPath, journal); // Both native reference and every new binding durable before any live change.
        var committed = new List<(NewBindingFile File, bool WasPresent)>();
        var temporaryFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            RequireStopped(running); ensureCurrent();
            // Publish S1 main last; remove it first. A partial bundle cannot become an admitted campaign during normal creation.
            var files = desiredPresent ? plan.Files.Reverse() : plan.Files;
            foreach (var file in files)
            {
                RequireStopped(running);
                plan.Save.EnsureUnchanged();
                CheckConflicts(plan);
                bool exists = OwnedFileExists(file);
                if (requireAbsent && exists) throw new IOException("A binding appeared while importing. Reload before continuing.");
                if (exists == desiredPresent) continue;
                if (desiredPresent)
                {
                    string parent = Path.GetDirectoryName(file.Path)!;
                    BindingJson.PlainPath(parent, false); Directory.CreateDirectory(parent); BindingJson.PlainPath(parent, true);
                    string temporary = file.Path + ".editor-" + Guid.NewGuid().ToString("N") + ".tmp";
                    WriteNew(temporary, file.Bytes); temporaryFiles.Add(temporary);
                    if (OwnedFileExists(file)) throw new IOException("A binding appeared while applying. Reload before continuing.");
                    File.Move(temporary, file.Path, false);
                }
                else
                {
                    RemoveOwned(file);
                }
                committed.Add((file, exists));
                journal.Status = "Applying"; SaveJournal(journalPath, journal);
            }
            journal.Status = "Complete"; SaveJournal(journalPath, journal);
            return new ApplyResult(journalPath, committed.Count);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception>();
            foreach (var entry in committed.AsEnumerable().Reverse())
            {
                try
                {
                    if (entry.WasPresent)
                    {
                        if (OwnedFileExists(entry.File)) continue;
                        WriteNew(entry.File.Path, entry.File.Bytes);
                    }
                    else if (OwnedFileExists(entry.File)) RemoveOwned(entry.File);
                }
                catch (Exception error) { errors.Add(error); }
            }
            journal.Status = errors.Count == 0 ? "RolledBack" : "RecoveryRequired";
            try { SaveJournal(journalPath, journal); } catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0) throw new AggregateException("The import needs recovery. Backups remain at " + journalPath, new[] { failure }.Concat(errors));
            throw new IOException("The vanilla binding change was cancelled and rolled back. Backups remain at " + journalPath, failure);
        }
        finally { foreach (string path in temporaryFiles) if (File.Exists(path)) File.Delete(path); }
    }

    private static void CheckConflicts(VanillaBindingPlan plan)
    {
        foreach (string path in plan.ConflictingPaths)
        {
            BindingJson.PlainPath(path, false);
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A conflicting fixed-roster binding now exists.");
        }
    }
    private static void CheckOwnedFiles(VanillaBindingPlan plan)
    { foreach (var file in plan.Files) _ = OwnedFileExists(file); }
    private static bool OwnedFileExists(NewBindingFile file)
    {
        BindingJson.PlainPath(file.Path, false);
        if (Directory.Exists(file.Path)) throw new IOException("A binding path is occupied by a directory.");
        if (!File.Exists(file.Path)) return false;
        if (!BindingJson.Read(file.Path, 4 * 1024 * 1024).SequenceEqual(file.Bytes))
            throw new IOException("A binding changed outside the editor. Its newer contents will not be overwritten or removed.");
        return true;
    }
    private static void RemoveOwned(NewBindingFile file)
    {
        if (!OwnedFileExists(file)) return;
        string temporary = file.Path + ".editor-remove-" + Guid.NewGuid().ToString("N") + ".tmp";
        File.Move(file.Path, temporary, false);
        try
        {
            if (!File.ReadAllBytes(temporary).SequenceEqual(file.Bytes)) throw new IOException("The binding changed during removal.");
            File.Delete(temporary);
        }
        catch
        {
            if (!File.Exists(file.Path)) File.Move(temporary, file.Path, false);
            throw;
        }
    }
    private static void RequireStopped(Func<bool> running)
    { if (running()) throw new InvalidOperationException("Close Suikoden before assigning or removing a save seed."); }
    private static void WriteNew(string path, byte[] bytes)
    {
        BindingJson.PlainPath(path, false);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(bytes); stream.Flush(true);
    }
    private static void SaveJournal(string path, Journal journal)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { WriteNew(temporary, JsonSerializer.SerializeToUtf8Bytes(journal, Json)); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private sealed class Journal
    {
        public Journal() { }
        public int Schema { get; set; }
        public string Tool { get; set; } = "";
        public string Operation { get; set; } = "";
        public string Status { get; set; } = "";
        public string ConfigRoot { get; set; } = "";
        public string MainPath { get; set; } = "";
        public string SourcePath { get; set; } = "";
        public string SourceBackupFile { get; set; } = "";
        public string SourceSha256 { get; set; } = "";
        public BindingGame Game { get; set; }
        public string SaveIdentity { get; set; } = "";
        public string Seed { get; set; } = "";
        public string Fingerprint { get; set; } = "";
        public bool PresentBefore { get; set; }
        public List<Entry> Files { get; set; } = [];
    }
    private sealed class Entry
    {
        public Entry() { }
        public string Path { get; set; } = "";
        public string BackupFile { get; set; } = "";
        public string Sha256 { get; set; } = "";
    }
}
