using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace SaveBindingEditor.Core;

public static class ConvertedSaveTransactions
{
    internal const string Operation = "DonorStatConversion";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ApplyResult Apply(ConvertedSavePlan plan, string backupRoot, Func<bool>? gameRunning = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.IsReplacement) return ConvertedSaveReplacementTransactions.Apply(plan, backupRoot, gameRunning);
        Func<bool> running = gameRunning ?? BindingTransactions.IsGameRunning;
        RequireStopped(running); plan.EnsureAvailable();
        var source = NativeSaveDocument.Load(plan.Preview.Source.Path);
        if (!source.SourceBytes.SequenceEqual(plan.Preview.Source.SourceBytes)) throw new IOException("The source checkpoint changed. Preview it again.");
        var preview = DonorStatConversion.RebuildEncoded(source, plan.Preview.Profile.Seed, plan.Files[0].Bytes,
            plan.Preview.Algorithm, plan.Preview.Preset);
        var actual = ConvertedSavePlan.Build(preview, plan.ConfigRoot, plan.OutputPath, plan.Files[0].Bytes);
        if (actual.Files.Count != plan.Files.Count || actual.Files.Where((file, i) =>
            !file.Path.Equals(plan.Files[i].Path, StringComparison.OrdinalIgnoreCase) || !file.Bytes.SequenceEqual(plan.Files[i].Bytes)).Any())
            throw new InvalidDataException("The converted-save preview changed. Rebuild its preview before exporting.");
        actual.EnsureAvailable();
        return Commit(actual, backupRoot, running, false, true, actual.EnsureAvailable, true);
    }

    internal static ApplyResult Restore(string manifestPath, Func<bool> running)
    {
        RequireStopped(running);
        string path = Path.GetFullPath(manifestPath);
        byte[] data = BindingJson.Read(path, 131072); _ = BindingJson.Parse(data, 131072);
        var journal = JsonSerializer.Deserialize<Journal>(data) ?? throw new InvalidDataException("Empty conversion backup.");
        if (journal.Schema != 3 || journal.Tool != "StarsOfDestiny.SaveBindingEditor" || journal.Operation != Operation
            || journal.Algorithm is not (DonorStatConversion.LegacyAlgorithm or DonorStatConversion.CurrentAlgorithm) || !Enum.IsDefined(journal.Game) || journal.SourceBackupFile != "native-source.bin"
            || journal.Status is not ("Prepared" or "Applying" or "Complete" or "RolledBack" or "RecoveryRequired")
            || !BindingJson.IsDigest(journal.SourceSha256) || !BindingJson.IsDigest(journal.SaveIdentity)
            || !BindingJson.IsDigest(journal.Fingerprint) || journal.Files is null || journal.Files.Count is < 2 or > 7)
            throw new InvalidDataException("Unsupported converted-save backup.");
        string folder = Path.GetDirectoryName(path)!;
        string sourceFile = Path.Combine(folder, journal.SourceBackupFile);
        byte[] sourceBytes = BindingJson.Read(sourceFile, NativeSaveCodec.MaximumFileBytes);
        if (BindingJson.Hash(sourceBytes) != journal.SourceSha256) throw new InvalidDataException("The source checkpoint backup was changed or damaged.");
        var source = NativeSaveDocument.Load(sourceFile);
        // The first entry is always the encoded copy. Strict names prevent backup traversal.
        if (journal.Files[0].BackupFile != "created-000.bin") throw new InvalidDataException("Invalid converted native backup filename.");
        byte[] encoded = BindingJson.Read(Path.Combine(folder, "created-000.bin"), NativeSaveCodec.MaximumFileBytes);
        var preview = DonorStatConversion.RebuildEncoded(source, journal.Seed, encoded, journal.Algorithm,
            RebuildPreset.Restore(journal.Game, journal.Preset));
        if (source.Game != journal.Game || preview.Profile.Fingerprint != journal.Fingerprint)
            throw new InvalidDataException("Conversion backup game or seed does not match its original checkpoint.");
        var plan = ConvertedSavePlan.Build(preview, journal.ConfigRoot, journal.OutputPath, encoded);
        if (plan.Binding.Save.SaveIdentity != journal.SaveIdentity || !plan.MainPath.Equals(journal.MainPath, StringComparison.OrdinalIgnoreCase)
            || plan.Files.Count != journal.Files.Count || journal.OutputPath.Equals(journal.SourcePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Conversion backup identity or target layout is inconsistent.");
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var entry = journal.Files[i]; var file = plan.Files[i];
            if (!entry.Path.Equals(file.Path, StringComparison.OrdinalIgnoreCase) || entry.BackupFile != $"created-{i:D3}.bin"
                || entry.Sha256 != BindingJson.Hash(file.Bytes)) throw new InvalidDataException("Conversion backup contains an unrelated target or altered data.");
            if (!BindingJson.Read(Path.Combine(folder, entry.BackupFile), NativeSaveCodec.MaximumFileBytes).SequenceEqual(file.Bytes))
                throw new InvalidDataException("A converted checkpoint or policy backup was changed.");
        }
        CheckConflicts(plan); CheckOwned(plan);
        bool desiredPresent = journal.PresentBefore;
        if (plan.Files.All(file => File.Exists(file.Path) == desiredPresent)) return new ApplyResult(path, 0);
        return Commit(plan, Path.GetDirectoryName(folder)!, running, !desiredPresent, desiredPresent,
            () => { CheckConflicts(plan); CheckOwned(plan); }, false);
    }

    private static ApplyResult Commit(ConvertedSavePlan plan, string backupRoot, Func<bool> running,
        bool presentBefore, bool desiredPresent, Action ensureCurrent, bool requireAbsent)
    {
        RequireStopped(running); ensureCurrent();
        if (!desiredPresent) ConvertedSaveUndo.RequireUnshared(plan);
        string root = Path.GetFullPath(backupRoot); BindingJson.PlainPath(root, false);
        string config = plan.ConfigRoot.TrimEnd(Path.DirectorySeparatorChar);
        if (root.Equals(config, StringComparison.OrdinalIgnoreCase) || root.StartsWith(config + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Keep backups outside active randomizer config folders.");
        Directory.CreateDirectory(root); BindingJson.PlainPath(root, true);
        string folder = Path.Combine(root, "donor-stats-" + (desiredPresent ? "export-" : "undo-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string journalPath = Path.Combine(folder, "backup-manifest.json");
        plan.Preview.Source.EnsureUnchanged(); byte[] sourceBytes = plan.Preview.Source.SourceBytes;
        WriteNew(Path.Combine(folder, "native-source.bin"), sourceBytes);
        var journal = new Journal
        {
            Schema = 3,
            Tool = "StarsOfDestiny.SaveBindingEditor",
            Operation = Operation,
            Algorithm = plan.Preview.Algorithm,
            Preset = plan.Preview.Preset?.Snapshot(),
            Status = "Prepared",
            SourcePath = plan.Preview.Source.Path,
            SourceBackupFile = "native-source.bin",
            SourceSha256 = BindingJson.Hash(sourceBytes),
            ConfigRoot = plan.ConfigRoot,
            OutputPath = plan.OutputPath,
            MainPath = plan.MainPath,
            Game = plan.Preview.Source.Game,
            SaveIdentity = plan.Binding.Save.SaveIdentity,
            Seed = plan.Preview.Profile.Seed,
            Fingerprint = plan.Preview.Profile.Fingerprint,
            PresentBefore = presentBefore
        };
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var file = plan.Files[i]; string name = $"created-{i:D3}.bin"; WriteNew(Path.Combine(folder, name), file.Bytes);
            journal.Files.Add(new Entry { Path = file.Path, BackupFile = name, Sha256 = BindingJson.Hash(file.Bytes) });
        }
        SaveJournal(journalPath, journal);
        var committed = new List<(NewBindingFile File, bool WasPresent)>();
        var temporary = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            RequireStopped(running); ensureCurrent();
            // Publish the new native slot after every policy; hide it first during undo.
            var files = desiredPresent ? plan.Files.Reverse() : plan.Files;
            foreach (var file in files)
            {
                RequireStopped(running); plan.Preview.Source.EnsureUnchanged(); CheckConflicts(plan);
                if (requireAbsent || (desiredPresent && plan.Preview.Preset != null)) plan.EnsureConfiguredDestination();
                if (!desiredPresent && file != plan.Files[0] && OwnedExists(plan.Files[0]))
                    throw new IOException("The rebuilt save reappeared during undo. Pause syncing and try again.");
                bool exists = OwnedExists(file);
                if (requireAbsent && exists) throw new IOException("A destination appeared while exporting. Choose another unused slot.");
                if (exists == desiredPresent) continue;
                if (desiredPresent)
                {
                    string parent = Path.GetDirectoryName(file.Path)!;
                    BindingJson.PlainPath(parent, false); Directory.CreateDirectory(parent); BindingJson.PlainPath(parent, true);
                    string stage = file.Path + ".editor-" + Guid.NewGuid().ToString("N") + ".tmp";
                    WriteNew(stage, file.Bytes); temporary.Add(stage);
                    if (OwnedExists(file)) throw new IOException("A destination appeared while exporting. No existing save will be overwritten.");
                    if (file == plan.Files[0] && plan.Files.Skip(1).Any(companion => !OwnedExists(companion)))
                        throw new IOException("A required campaign file disappeared during export. The new save was not created.");
                    File.Move(stage, file.Path, false);
                }
                else
                {
                    // Recheck at the native move and before removing the first
                    // companion, even when recovering a partially removed bundle.
                    if (committed.Count == 0 || committed[^1].File == plan.Files[0]) ConvertedSaveUndo.RequireUnshared(plan);
                    RemoveOwned(file);
                }
                committed.Add((file, exists)); journal.Status = "Applying"; SaveJournal(journalPath, journal);
            }
            if (!desiredPresent)
            {
                CheckConflicts(plan);
                if (OwnedExists(plan.Files[0]))
                    throw new IOException("The rebuilt save reappeared during undo. Pause syncing and try again.");
                ConvertedSaveUndo.RequireUnshared(plan);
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
                    if (entry.WasPresent) { if (!OwnedExists(entry.File)) WriteNew(entry.File.Path, entry.File.Bytes); }
                    else if (OwnedExists(entry.File)) RemoveOwned(entry.File);
                }
                catch (Exception error) { errors.Add(error); }
            }
            journal.Status = errors.Count == 0 ? "RolledBack" : "RecoveryRequired";
            try { SaveJournal(journalPath, journal); } catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0) throw new AggregateException("Converted-save export needs recovery. Backups: " + journalPath, new[] { failure }.Concat(errors));
            throw new IOException("Converted-save export was cancelled and rolled back. Backups: " + journalPath, failure);
        }
        finally { foreach (string stage in temporary) if (File.Exists(stage)) File.Delete(stage); }
    }

    private static void CheckConflicts(ConvertedSavePlan plan)
    {
        foreach (string path in plan.Binding.ConflictingPaths.Concat(plan.OverridePaths()))
        {
            BindingJson.PlainPath(path, false);
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A conflicting fixed roster or decoded save override exists for the destination.");
        }
    }
    private static void CheckOwned(ConvertedSavePlan plan) { foreach (var file in plan.Files) _ = OwnedExists(file); }
    private static bool OwnedExists(NewBindingFile file)
    {
        BindingJson.PlainPath(file.Path, false);
        if (Directory.Exists(file.Path)) throw new IOException("A destination file path is a directory.");
        if (!File.Exists(file.Path)) return false;
        if (!BindingJson.Read(file.Path, NativeSaveCodec.MaximumFileBytes).SequenceEqual(file.Bytes))
            throw new IOException("A converted save or binding changed outside the editor. Its newer contents will not be removed or overwritten.");
        return true;
    }
    private static void RemoveOwned(NewBindingFile file)
    {
        if (!OwnedExists(file)) return;
        string stage = file.Path + ".editor-remove-" + Guid.NewGuid().ToString("N") + ".tmp";
        File.Move(file.Path, stage, false);
        try
        {
            if (!File.ReadAllBytes(stage).SequenceEqual(file.Bytes)) throw new IOException("The destination changed during removal.");
            File.Delete(stage);
        }
        catch { if (!File.Exists(file.Path)) File.Move(stage, file.Path, false); throw; }
    }
    private static void RequireStopped(Func<bool> running)
    { if (running()) throw new InvalidOperationException("Close Suikoden before exporting or restoring a converted save."); }
    private static void WriteNew(string path, byte[] bytes)
    {
        BindingJson.PlainPath(path, false);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(bytes); stream.Flush(true);
    }
    private static void SaveJournal(string path, Journal journal)
    {
        string stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { WriteNew(stage, JsonSerializer.SerializeToUtf8Bytes(journal, Json)); File.Move(stage, path, true); }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
    private sealed class Journal
    {
        public Journal() { }
        public int Schema { get; set; }
        public string Tool { get; set; } = "";
        public string Operation { get; set; } = "";
        public string Algorithm { get; set; } = "";
        public Dictionary<string, string>? Preset { get; set; }
        public string Status { get; set; } = "";
        public string ConfigRoot { get; set; } = "";
        public string OutputPath { get; set; } = "";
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
