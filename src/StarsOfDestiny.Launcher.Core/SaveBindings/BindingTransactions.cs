using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SaveBindingEditor.Core;

/// <summary>Scoped, optimistic binding-file transactions with durable exact-byte backups.</summary>
public static class BindingTransactions
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static bool IsGameRunning()
    {
        var processes = Process.GetProcessesByName("Suikoden I and II HD Remaster");
        try { return processes.Length != 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    public static ApplyResult Apply(EditPlan plan, string backupRoot, Func<bool>? gameRunning = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Func<bool> running = gameRunning ?? IsGameRunning;
        RequireStopped(running);
        EditPlan actual = plan.Document.Plan(plan.Profile);
        if (actual.Files.Count != plan.Files.Count || actual.Files.Where((file, index) =>
            !file.Path.Equals(plan.Files[index].Path, StringComparison.OrdinalIgnoreCase)
            || !file.OriginalBytes.SequenceEqual(plan.Files[index].OriginalBytes)
            || !file.EditedBytes.SequenceEqual(plan.Files[index].EditedBytes)).Any())
            throw new InvalidDataException("The edit plan was changed. Preview the selected seeded profile again.");
        if (actual.Files.Count == 0) return new ApplyResult("", 0);
        return Commit(actual.Document.Path, actual.Document.Game, actual.Document.SaveIdentity,
            actual.Document.Seed, actual.Profile.Seed, actual.Document.OriginalProfile.Fingerprint, actual.Profile.Fingerprint,
            actual.Files, actual.Document.MissingPaths, backupRoot, running, actual.Document.EnsureUnchanged, "Apply");
    }

    public static ApplyResult Restore(string backupManifestPath, Func<bool>? gameRunning = null)
    {
        Func<bool> running = gameRunning ?? IsGameRunning;
        RequireStopped(running);
        try { return RestoreBackup(backupManifestPath, running); }
        catch (Exception error) when (error is InvalidDataException or JsonException or FormatException)
        {
            BindingErrors.Explain(error, "The editor couldn’t verify this backup. Choose backup-manifest.json from the original backup folder. Keep the other files with it.");
            throw;
        }
    }

    private static ApplyResult RestoreBackup(string backupManifestPath, Func<bool> running)
    {
        string path = Path.GetFullPath(backupManifestPath);
        byte[] manifestBytes = BindingJson.Read(path, 131072);
        var root = BindingJson.Parse(manifestBytes, 131072); // Reject duplicate/aliased fields before POCO deserialization.
        if (root["Operation"]?.GetValue<string>() == VanillaBindingTransactions.Operation)
            return VanillaBindingTransactions.Restore(path, running);
        if (root["Operation"]?.GetValue<string>() == ConvertedSaveTransactions.Operation)
            return ConvertedSaveTransactions.Restore(path, running);
        if (root["Operation"]?.GetValue<string>() == ConvertedSaveReplacementTransactions.Operation)
            return ConvertedSaveReplacementTransactions.Restore(path, running);
        var manifest = JsonSerializer.Deserialize<BackupManifest>(manifestBytes)
            ?? throw new InvalidDataException("Backup manifest is empty.");
        if (manifest.Schema != 1 || manifest.Tool != "StarsOfDestiny.SaveBindingEditor" || !Enum.IsDefined(manifest.Game)
            || manifest.Operation is not ("Apply" or "Restore") || manifest.Status is not ("Prepared" or "Applying" or "Complete" or "RolledBack" or "RecoveryRequired")
            || !BindingJson.IsDigest(manifest.SaveIdentity) || manifest.Files is null || manifest.MissingPaths is null
            || manifest.Files.Count is < 1 or > 4 || !BindingJson.IsDigest(manifest.OldFingerprint) || !BindingJson.IsDigest(manifest.NewFingerprint))
            throw new InvalidDataException("Unsupported or incomplete editor backup manifest.");
        string main = Path.GetFullPath(manifest.MainPath);
        var allowed = BindingDocument.AllowedPaths(main, manifest.Game, manifest.SaveIdentity);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string folder = Path.GetDirectoryName(path)!;
        var entries = new List<FileEdit>();
        byte[]? oldMain = null;
        for (int index = 0; index < manifest.Files.Count; index++)
        {
            BackupEntry entry = manifest.Files[index];
            string target = Path.GetFullPath(entry.Path);
            if (!allowed.Contains(target) || !seen.Add(target) || entry.BackupFile != $"original-{index:D3}.bin"
                || !BindingJson.IsDigest(entry.OriginalSha256) || !BindingJson.IsDigest(entry.EditedSha256))
                throw new InvalidDataException("Backup contains an unrelated, repeated or unsafe target.");
            string originalFile = Path.Combine(folder, entry.BackupFile);
            byte[] original = BindingJson.Read(originalFile, 4 * 1024 * 1024);
            if (BindingJson.Hash(original) != entry.OriginalSha256) throw new InvalidDataException("An original backup file was changed or damaged.");
            if (target.Equals(main, StringComparison.OrdinalIgnoreCase)) oldMain = original;
            BindingJson.PlainPath(target, true);
            byte[] current = File.ReadAllBytes(target);
            string hash = BindingJson.Hash(current);
            // Prepared/partially committed journals can be recovered without deleting or
            // overwriting external edits. Already-restored originals are left alone.
            if (hash != entry.EditedSha256 && hash != entry.OriginalSha256)
                throw new IOException("A binding changed after this backup. Restore refuses to overwrite that newer file.");
            entries.Add(new FileEdit(target, current, original));
        }
        if (oldMain is null) throw new InvalidDataException("Backup does not contain its selected primary binding.");
        foreach (string missing in manifest.MissingPaths)
        {
            string target = Path.GetFullPath(missing);
            if (!allowed.Contains(target) || !seen.Add(target)) throw new InvalidDataException("Backup absence records include an unrelated or repeated target.");
            BindingJson.PlainPath(target, false);
            if (File.Exists(target) || Directory.Exists(target))
                throw BindingErrors.Explain(new IOException("A previously absent sidecar path now exists. Restore will not delete or overwrite it."),
                    "A new file or folder appeared in this campaign after the backup. Restore stopped to protect it. Keep it in place and choose a backup that matches your current files.");
        }
        // The manifest must account for every recognized companion, including
        // absent companions, so an omitted sidecar cannot escape the guard.
        if (!seen.SetEquals(allowed)) throw new InvalidDataException("Backup does not account for the complete binding bundle.");
        ShuffleProfile oldProfile = BindingDocument.ValidateMainBytes(oldMain, manifest.Game, manifest.SaveIdentity);
        if (oldProfile.Seed != manifest.OldSeed || oldProfile.Fingerprint != manifest.OldFingerprint)
            throw new InvalidDataException("Backup profile metadata does not match its original primary file.");
        ShuffleProfile expectedNew = ShuffleProfiles.Create(manifest.Game, manifest.NewSeed, oldProfile.IncludesProtagonist);
        if (expectedNew.Fingerprint != manifest.NewFingerprint || oldProfile.RoleIds.Any(role =>
            BindingDocument.KeepsCanonical(oldProfile, role) != BindingDocument.KeepsCanonical(expectedNew, role)))
            throw new InvalidDataException("Backup destination profile metadata or protagonist protection is invalid.");
        foreach (FileEdit entry in entries.Where(e => !e.Path.Equals(main, StringComparison.OrdinalIgnoreCase)))
            BindingDocument.ValidateSidecarBytes(entry.EditedBytes, entry.Path, manifest.SaveIdentity, oldProfile);
        byte[] currentMain = entries.Single(e => e.Path.Equals(main, StringComparison.OrdinalIgnoreCase)).OriginalBytes;
        ShuffleProfile currentProfile = BindingDocument.ValidateMainBytes(currentMain, manifest.Game, manifest.SaveIdentity);
        if (currentProfile.Fingerprint != manifest.NewFingerprint && currentProfile.Fingerprint != manifest.OldFingerprint)
            throw new InvalidDataException("Current primary mapping does not belong to this transaction.");
        if (entries.All(e => e.OriginalBytes.SequenceEqual(e.EditedBytes))) return new ApplyResult(path, 0);
        // Restore itself receives a complete reversible backup before its first write.
        return Commit(main, manifest.Game, manifest.SaveIdentity, currentProfile.Seed, oldProfile.Seed,
            currentProfile.Fingerprint, oldProfile.Fingerprint, entries, manifest.MissingPaths,
            Path.GetDirectoryName(folder)!, running, () => CheckCurrent(entries, manifest.MissingPaths), "Restore");
    }

    private static ApplyResult Commit(string main, BindingGame game, string identity, string oldSeed, string newSeed,
        string oldFingerprint, string newFingerprint, IReadOnlyList<FileEdit> files, IReadOnlyList<string> missing,
        string backupRoot, Func<bool> running, Action ensureSnapshot, string operation)
    {
        RequireStopped(running); ensureSnapshot();
        var allowed = BindingDocument.AllowedPaths(main, game, identity);
        if (files.Select(e => Path.GetFullPath(e.Path)).Concat(missing.Select(Path.GetFullPath)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != allowed.Count
            || !files.Select(e => Path.GetFullPath(e.Path)).Concat(missing.Select(Path.GetFullPath)).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(allowed))
            throw new InvalidDataException("The transaction contains an unrelated or incomplete binding bundle.");
        string root = Path.GetFullPath(backupRoot);
        BindingJson.PlainPath(root, false);
        string bindingRoot = game == BindingGame.SuikodenI ? Path.GetDirectoryName(Path.GetDirectoryName(main))! : Path.GetDirectoryName(main)!;
        if (root.Equals(bindingRoot, StringComparison.OrdinalIgnoreCase) || root.StartsWith(bindingRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Keep editor backups outside the active binding folders.");
        Directory.CreateDirectory(root); BindingJson.PlainPath(root, true);
        string transaction = Path.Combine(root, "binding-" + operation.ToLowerInvariant() + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(transaction);
        string manifestPath = Path.Combine(transaction, "backup-manifest.json");
        var manifest = new BackupManifest
        {
            Schema = 1,
            Tool = "StarsOfDestiny.SaveBindingEditor",
            Operation = operation,
            Status = "Prepared",
            MainPath = Path.GetFullPath(main),
            Game = game,
            SaveIdentity = identity,
            OldSeed = oldSeed,
            NewSeed = newSeed,
            OldFingerprint = oldFingerprint,
            NewFingerprint = newFingerprint,
            MissingPaths = missing.Select(Path.GetFullPath).ToList()
        };
        for (int index = 0; index < files.Count; index++)
        {
            FileEdit edit = files[index];
            string name = $"original-{index:D3}.bin";
            WriteNew(Path.Combine(transaction, name), edit.OriginalBytes);
            manifest.Files.Add(new BackupEntry
            {
                Path = Path.GetFullPath(edit.Path),
                BackupFile = name,
                OriginalSha256 = BindingJson.Hash(edit.OriginalBytes),
                EditedSha256 = BindingJson.Hash(edit.EditedBytes)
            });
        }
        SaveJournal(manifestPath, manifest); // Durable before creating or publishing any changed binding.
        var staged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var committed = new List<FileEdit>();
        try
        {
            foreach (FileEdit edit in files.Where(e => !e.OriginalBytes.SequenceEqual(e.EditedBytes)))
            {
                BindingJson.PlainPath(edit.Path, true);
                string temporary = edit.Path + ".editor-" + Guid.NewGuid().ToString("N") + ".tmp";
                WriteNew(temporary, edit.EditedBytes); staged.Add(edit.Path, temporary);
            }
            RequireStopped(running); ensureSnapshot();
            foreach (FileEdit edit in files.Where(e => staged.ContainsKey(e.Path)))
            {
                RequireStopped(running); RequireCurrent(edit.Path, edit.OriginalBytes);
                File.Move(staged[edit.Path], edit.Path, true); committed.Add(edit);
                manifest.Status = "Applying"; manifest.AppliedPaths.Add(edit.Path); SaveJournal(manifestPath, manifest);
            }
            manifest.Status = "Complete"; SaveJournal(manifestPath, manifest);
            return new ApplyResult(manifestPath, committed.Count);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception>();
            foreach (FileEdit edit in committed.AsEnumerable().Reverse())
            {
                try
                {
                    RequireCurrent(edit.Path, edit.EditedBytes);
                    string temporary = edit.Path + ".editor-rollback-" + Guid.NewGuid().ToString("N") + ".tmp";
                    try { WriteNew(temporary, edit.OriginalBytes); File.Move(temporary, edit.Path, true); }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                catch (Exception e) { errors.Add(e); }
            }
            manifest.Status = errors.Count == 0 ? "RolledBack" : "RecoveryRequired";
            try { SaveJournal(manifestPath, manifest); } catch (Exception e) { errors.Add(e); }
            if (errors.Count != 0) throw new AggregateException("The transaction needs recovery. Exact originals remain at " + manifestPath,
                new[] { failure }.Concat(errors));
            throw new IOException("Binding edit was cancelled and rolled back. Backups remain at " + manifestPath, failure);
        }
        finally { foreach (string temporary in staged.Values) if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void RequireStopped(Func<bool> running)
    { if (running()) throw new InvalidOperationException("Close Suikoden before changing or restoring save bindings."); }
    private static void RequireCurrent(string path, byte[] expected)
    {
        BindingJson.PlainPath(path, true);
        if (!File.ReadAllBytes(path).SequenceEqual(expected)) throw new IOException("A binding changed outside the editor. Reload before applying or restoring.");
    }
    private static void CheckCurrent(IEnumerable<FileEdit> files, IEnumerable<string> missing)
    {
        foreach (FileEdit file in files) RequireCurrent(file.Path, file.OriginalBytes);
        foreach (string path in missing)
        { BindingJson.PlainPath(path, false); if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A previously absent companion binding path now exists."); }
    }
    private static void WriteNew(string path, byte[] bytes)
    {
        BindingJson.PlainPath(path, false);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(bytes); stream.Flush(true);
    }
    private static void SaveJournal(string path, BackupManifest manifest)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { WriteNew(temporary, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, Json) + "\n")); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private sealed class BackupManifest
    {
        public BackupManifest() { }
        public int Schema { get; set; }
        public string Tool { get; set; } = "";
        public string Operation { get; set; } = "";
        public string Status { get; set; } = "";
        public string MainPath { get; set; } = "";
        public BindingGame Game { get; set; }
        public string SaveIdentity { get; set; } = "";
        public string OldSeed { get; set; } = "";
        public string NewSeed { get; set; } = "";
        public string OldFingerprint { get; set; } = "";
        public string NewFingerprint { get; set; } = "";
        public List<BackupEntry> Files { get; set; } = [];
        public List<string> MissingPaths { get; set; } = [];
        public List<string> AppliedPaths { get; set; } = [];
    }
    private sealed class BackupEntry
    {
        public BackupEntry() { }
        public string Path { get; set; } = "";
        public string BackupFile { get; set; } = "";
        public string OriginalSha256 { get; set; } = "";
        public string EditedSha256 { get; set; } = "";
    }
}
