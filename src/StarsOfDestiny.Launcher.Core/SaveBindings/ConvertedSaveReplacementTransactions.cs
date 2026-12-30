using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;

namespace SaveBindingEditor.Core;

/// <summary>Exact-byte, reversible replacement of one explicitly selected native destination.</summary>
public static class ConvertedSaveReplacementTransactions
{
    internal const string Operation = "DonorStatReplacement";
    private const string Original = "Original", Converted = "Converted";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ApplyResult Apply(ConvertedSavePlan plan, string backupRoot, Func<bool>? gameRunning = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Func<bool> running = gameRunning ?? BindingTransactions.IsGameRunning;
        RequireStopped(running); plan.EnsureAvailable();
        var source = NativeSaveDocument.Load(plan.Preview.Source.Path);
        if (!source.SourceBytes.SequenceEqual(plan.Preview.Source.SourceBytes)) throw new IOException("The source save changed. Preview it again.");
        var preview = DonorStatConversion.RebuildEncoded(source, plan.Preview.Profile.Seed, plan.Files[0].Bytes,
            plan.Preview.Algorithm, plan.Preview.Preset);
        var canonical = ConvertedSavePlan.Build(preview, plan.ConfigRoot, plan.OutputPath, plan.Files[0].Bytes);
        ConvertedSavePlan.RequireGameSaveDestination(plan.ConfigRoot, plan.OutputPath, source.Game);
        var entries = ValidateChanges(canonical, plan.ReplacementChanges);
        if (plan.Files.Count != entries.Count || plan.Files.Where((file, i) => !EqualPath(file.Path, entries[i].Path)
            || !file.Bytes.SequenceEqual(entries[i].ConvertedBytes)).Any())
            throw new InvalidDataException("The destination preview changed. Preview the selected save again.");
        var guards = Guards(canonical, entries);
        if (!guards.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(plan.Binding.ConflictingPaths.Concat(plan.MissingOverridePaths)))
            throw new InvalidDataException("The preview does not account for all decoded overrides and fixed-roster conflicts.");
        CheckGuards(guards); CheckCurrent(entries, entries.Select(_ => Original).ToArray());
        return Commit(canonical, entries, guards, plan.Preview.Source.Path, backupRoot, running,
            entries.Select(_ => Original).ToArray(), entries.Select(_ => Converted).ToArray(), validateConfiguredRange: true);
    }

    internal static ApplyResult Restore(string manifestPath, Func<bool> running)
    {
        RequireStopped(running);
        string path = Path.GetFullPath(manifestPath);
        byte[] bytes = BindingJson.Read(path, 131072); _ = BindingJson.Parse(bytes, 131072);
        Journal journal = JsonSerializer.Deserialize<Journal>(bytes) ?? throw new InvalidDataException("Empty destination backup.");
        if (journal.Schema != 4 || journal.Tool != "StarsOfDestiny.SaveBindingEditor" || journal.Operation != Operation
            || journal.Algorithm is not (DonorStatConversion.LegacyAlgorithm or DonorStatConversion.CurrentAlgorithm) || !Enum.IsDefined(journal.Game) || journal.SourceBackupFile != "native-source.bin"
            || journal.Status is not ("Prepared" or "Applying" or "Complete" or "RolledBack" or "RecoveryRequired")
            || !BindingJson.IsDigest(journal.SourceSha256) || !BindingJson.IsDigest(journal.SaveIdentity) || !BindingJson.IsDigest(journal.Fingerprint)
            || journal.Files is null || journal.Files.Count is < 2 or > 9 || journal.AbsentGuards is null
            || EqualPath(journal.SourcePath, journal.OutputPath))
            throw new InvalidDataException("Unsupported or incomplete destination replacement backup.");
        string folder = Path.GetDirectoryName(path)!;
        string sourceFile = Path.Combine(folder, journal.SourceBackupFile);
        byte[] sourceBytes = BindingJson.Read(sourceFile, NativeSaveCodec.MaximumFileBytes);
        if (BindingJson.Hash(sourceBytes) != journal.SourceSha256) throw new InvalidDataException("The original source backup was changed or damaged.");
        var source = NativeSaveDocument.Load(sourceFile);
        if (journal.Files[0].ConvertedBackupFile != "converted-000.bin") throw new InvalidDataException("Invalid encoded destination backup filename.");
        byte[] encoded = BindingJson.Read(Path.Combine(folder, "converted-000.bin"), NativeSaveCodec.MaximumFileBytes);
        var preview = DonorStatConversion.RebuildEncoded(source, journal.Seed, encoded, journal.Algorithm,
            RebuildPreset.Restore(journal.Game, journal.Preset));
        var plan = ConvertedSavePlan.Build(preview, journal.ConfigRoot, journal.OutputPath, encoded);
        ConvertedSavePlan.RequireGameSaveDestination(journal.ConfigRoot, journal.OutputPath, source.Game);
        if (source.Game != journal.Game || plan.Binding.Save.SaveIdentity != journal.SaveIdentity
            || preview.Profile.Fingerprint != journal.Fingerprint || !EqualPath(plan.MainPath, journal.MainPath))
            throw new InvalidDataException("Replacement backup identity, seed or destination does not match its source.");
        var changes = new List<ConvertedFileChange>();
        for (int i = 0; i < journal.Files.Count; i++)
        {
            Entry entry = journal.Files[i];
            if (entry.BeforeState is not (Original or Converted) || entry.AfterState is not (Original or Converted)
                || entry.ConvertedBackupFile != $"converted-{i:D3}.bin" || !BindingJson.IsDigest(entry.ConvertedSha256)
                || (entry.OriginalBackupFile is null ? entry.OriginalSha256 is not null
                    : entry.OriginalBackupFile != $"original-{i:D3}.bin" || entry.OriginalSha256 is null || !BindingJson.IsDigest(entry.OriginalSha256)))
                throw new InvalidDataException("Invalid or unsafe replacement backup entry.");
            byte[] converted = BindingJson.Read(Path.Combine(folder, entry.ConvertedBackupFile), NativeSaveCodec.MaximumFileBytes);
            if (BindingJson.Hash(converted) != entry.ConvertedSha256) throw new InvalidDataException("A converted destination backup was changed or damaged.");
            byte[]? original = entry.OriginalBackupFile is null ? null : BindingJson.Read(Path.Combine(folder, entry.OriginalBackupFile), NativeSaveCodec.MaximumFileBytes);
            if (original is not null && BindingJson.Hash(original) != entry.OriginalSha256) throw new InvalidDataException("An original destination backup was changed or damaged.");
            changes.Add(new ConvertedFileChange(entry.Path, original, converted));
        }
        var states = ValidateChanges(plan, changes);
        var guards = Guards(plan, states);
        if (journal.AbsentGuards.Count != guards.Count || !journal.AbsentGuards.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(guards))
            throw new InvalidDataException("Replacement backup does not account for the complete destination bundle.");
        CheckGuards(guards);
        string[] current = states.Select(StateOnDisk).ToArray(); // Supports interruption after any subset of moves.
        string[] desired = journal.Files.Select(entry => entry.BeforeState).ToArray();
        if (states.Where((state, i) => !SameBytes(BytesFor(state, current[i]), BytesFor(state, desired[i]))).Any() == false)
            return new ApplyResult(path, 0);
        return Commit(plan, states, guards, journal.SourcePath, Path.GetDirectoryName(folder)!, running, current, desired);
    }

    private static List<State> ValidateChanges(ConvertedSavePlan plan, IReadOnlyList<ConvertedFileChange> changes)
    {
        if (changes.Count < plan.Files.Count || changes.Count > plan.Files.Count + 2)
            throw new InvalidDataException("The replacement contains an incomplete or unrelated file bundle.");
        var result = new List<State>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var change = changes[i]; var expected = plan.Files[i];
            if (!EqualPath(change.Path, expected.Path) || !change.EditedBytes.SequenceEqual(expected.Bytes)
                || (i > 0 && change.OriginalBytes is not null) || !seen.Add(Path.GetFullPath(change.Path)))
                throw new InvalidDataException("A new campaign binding was changed or an existing binding would be overwritten.");
            result.Add(new State(expected.Path, Clone(change.OriginalBytes), (byte[])expected.Bytes.Clone()));
        }
        var overrides = plan.OverridePaths().ToHashSet(StringComparer.OrdinalIgnoreCase);
        byte[] expectedJson = Encoding.UTF8.GetBytes(plan.Preview.ConvertedJson);
        foreach (var change in changes.Skip(plan.Files.Count))
        {
            string target = Path.GetFullPath(change.Path);
            if (!overrides.Contains(target) || !seen.Add(target) || change.OriginalBytes is null || !change.EditedBytes.SequenceEqual(expectedJson))
                throw new InvalidDataException("The replacement contains an unrelated or invalid decoded override.");
            result.Add(new State(target, (byte[])change.OriginalBytes.Clone(), (byte[])expectedJson.Clone()));
        }
        if (result[0].OriginalBytes is null && result.Skip(plan.Files.Count).Count() == 0)
            throw new InvalidDataException("This transaction does not replace any occupied destination.");
        foreach (var state in result)
            if (EqualPath(state.Path, plan.Preview.Source.Path)) throw new InvalidDataException("The source checkpoint cannot be a replacement target.");
        return result;
    }

    private static IReadOnlyList<string> Guards(ConvertedSavePlan plan, IReadOnlyList<State> states)
    {
        var targets = states.Select(state => state.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return plan.Binding.ConflictingPaths.Concat(plan.OverridePaths().Where(path => !targets.Contains(path)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ApplyResult Commit(ConvertedSavePlan plan, IReadOnlyList<State> states, IReadOnlyList<string> guards,
        string originalSourcePath, string backupRoot, Func<bool> running, IReadOnlyList<string> before, IReadOnlyList<string> after, bool validateConfiguredRange = false)
    {
        RequireStopped(running); plan.Preview.Source.EnsureUnchanged(); CheckGuards(guards); CheckCurrent(states, before);
        // Recovery can start from a partially restored bundle. Only removing a
        // campaign file can take settings away from another slot.
        bool removesBinding = Enumerable.Range(1, plan.Binding.Files.Count).Any(i => before[i] == Converted && after[i] == Original);
        if (removesBinding) ConvertedSaveUndo.RequireUnshared(plan);
        string root = Path.GetFullPath(backupRoot); BindingJson.PlainPath(root, false);
        string config = plan.ConfigRoot.TrimEnd(Path.DirectorySeparatorChar);
        if (EqualPath(root, config) || root.StartsWith(config + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Keep backups outside active randomizer config folders.");
        Directory.CreateDirectory(root); BindingJson.PlainPath(root, true);
        string folder = Path.Combine(root, "donor-stats-replace-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string journalPath = Path.Combine(folder, "backup-manifest.json");
        byte[] sourceBytes = plan.Preview.Source.SourceBytes;
        WriteNew(Path.Combine(folder, "native-source.bin"), sourceBytes);
        var journal = new Journal
        {
            Schema = 4,
            Tool = "StarsOfDestiny.SaveBindingEditor",
            Operation = Operation,
            Algorithm = plan.Preview.Algorithm,
            Preset = plan.Preview.Preset?.Snapshot(),
            Status = "Prepared",
            SourcePath = originalSourcePath,
            SourceBackupFile = "native-source.bin",
            SourceSha256 = BindingJson.Hash(sourceBytes),
            ConfigRoot = plan.ConfigRoot,
            OutputPath = plan.OutputPath,
            MainPath = plan.MainPath,
            Game = plan.Preview.Source.Game,
            SaveIdentity = plan.Binding.Save.SaveIdentity,
            Seed = plan.Preview.Profile.Seed,
            Fingerprint = plan.Preview.Profile.Fingerprint,
            AbsentGuards = guards.ToList()
        };
        for (int i = 0; i < states.Count; i++)
        {
            State state = states[i];
            string? oldFile = state.OriginalBytes is null ? null : $"original-{i:D3}.bin";
            string newFile = $"converted-{i:D3}.bin";
            if (oldFile is not null) WriteNew(Path.Combine(folder, oldFile), state.OriginalBytes!);
            WriteNew(Path.Combine(folder, newFile), state.ConvertedBytes);
            journal.Files.Add(new Entry
            {
                Path = state.Path,
                OriginalBackupFile = oldFile,
                OriginalSha256 = state.OriginalBytes is null ? null : BindingJson.Hash(state.OriginalBytes),
                ConvertedBackupFile = newFile,
                ConvertedSha256 = BindingJson.Hash(state.ConvertedBytes),
                BeforeState = before[i],
                AfterState = after[i]
            });
        }
        SaveJournal(journalPath, journal); // Durable reference, exact originals and edited bytes precede every live move.
        var current = before.ToArray(); var committed = new List<int>();
        try
        {
            // Native destination is last for publishing converted data, first for restoring the old slot.
            bool publishesConverted = after[0] == Converted;
            var order = publishesConverted ? Enumerable.Range(0, states.Count).Reverse() : Enumerable.Range(0, states.Count);
            foreach (int i in order)
            {
                RequireStopped(running); plan.Preview.Source.EnsureUnchanged(); CheckGuards(guards); CheckCurrent(states, current);
                if (validateConfiguredRange || (publishesConverted && plan.Preview.Preset != null)) plan.EnsureConfiguredDestination();
                byte[]? expected = BytesFor(states[i], current[i]), desired = BytesFor(states[i], after[i]);
                if (SameBytes(expected, desired)) { current[i] = after[i]; continue; }
                if (removesBinding && (committed.Count == 0 || committed[^1] == 0)) ConvertedSaveUndo.RequireUnshared(plan);
                ChangeFile(states[i].Path, expected, desired);
                committed.Add(i); current[i] = after[i]; journal.Status = "Applying"; SaveJournal(journalPath, journal);
            }
            if (removesBinding)
            {
                CheckGuards(guards);
                CheckCurrent(states, current);
                ConvertedSaveUndo.RequireUnshared(plan);
            }
            journal.Status = "Complete"; SaveJournal(journalPath, journal);
            return new ApplyResult(journalPath, committed.Count);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception>();
            foreach (int i in committed.AsEnumerable().Reverse())
            {
                try { ChangeFile(states[i].Path, BytesFor(states[i], current[i]), BytesFor(states[i], before[i])); current[i] = before[i]; }
                catch (Exception error) { errors.Add(error); }
            }
            journal.Status = errors.Count == 0 ? "RolledBack" : "RecoveryRequired";
            try { SaveJournal(journalPath, journal); } catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0) throw new AggregateException("The destination replacement needs recovery. Exact backups remain at " + journalPath, new[] { failure }.Concat(errors));
            throw new IOException("The destination replacement was cancelled and rolled back. Backups remain at " + journalPath, failure);
        }
    }

    private static void ChangeFile(string path, byte[]? expected, byte[]? desired)
    {
        RequireBytes(path, expected);
        string stage = path + ".editor-replacement-" + Guid.NewGuid().ToString("N") + ".tmp";
        if (desired is null)
        {
            if (expected is null) return;
            File.Move(path, stage, false);
            try
            {
                if (!File.ReadAllBytes(stage).SequenceEqual(expected)) throw new IOException("The destination changed during removal.");
                File.Delete(stage);
            }
            catch { if (!File.Exists(path)) File.Move(stage, path, false); throw; }
            return;
        }
        string parent = Path.GetDirectoryName(path)!; BindingJson.PlainPath(parent, false);
        Directory.CreateDirectory(parent); BindingJson.PlainPath(parent, true);
        try
        {
            WriteNew(stage, desired); RequireBytes(path, expected);
            File.Move(stage, path, expected is not null);
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
    private static string StateOnDisk(State state)
    {
        byte[]? bytes = ReadCurrent(state.Path);
        if (SameBytes(bytes, state.OriginalBytes)) return Original;
        if (SameBytes(bytes, state.ConvertedBytes)) return Converted;
        throw new IOException("A destination save, decoded override or binding changed after the backup. Its newer contents will not be overwritten.");
    }
    private static byte[]? BytesFor(State state, string name) => name == Original ? state.OriginalBytes : state.ConvertedBytes;
    private static void CheckCurrent(IReadOnlyList<State> states, IReadOnlyList<string> names)
    { for (int i = 0; i < states.Count; i++) RequireBytes(states[i].Path, BytesFor(states[i], names[i])); }
    private static void RequireBytes(string path, byte[]? expected)
    { if (!SameBytes(ReadCurrent(path), expected)) throw new IOException("A destination changed since the preview. Preview again before replacing or restoring it."); }
    private static byte[]? ReadCurrent(string path)
    {
        BindingJson.PlainPath(path, false);
        if (Directory.Exists(path)) throw new IOException("A destination file path is occupied by a directory.");
        return File.Exists(path) ? BindingJson.Read(path, NativeSaveCodec.MaximumFileBytes) : null;
    }
    private static void CheckGuards(IEnumerable<string> guards)
    {
        foreach (string path in guards)
        { BindingJson.PlainPath(path, false); if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A previously absent decoded override or fixed-roster binding appeared: " + path); }
    }
    private static bool SameBytes(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.SequenceEqual(b);
    private static byte[]? Clone(byte[]? bytes) => bytes is null ? null : (byte[])bytes.Clone();
    private static bool EqualPath(string a, string b) => Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    private static void RequireStopped(Func<bool> running)
    { if (running()) throw new InvalidOperationException("Close Suikoden before replacing or restoring a destination save."); }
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
    private sealed record State(string Path, byte[]? OriginalBytes, byte[] ConvertedBytes);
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
        public List<string> AbsentGuards { get; set; } = [];
        public List<Entry> Files { get; set; } = [];
    }
    private sealed class Entry
    {
        public Entry() { }
        public string Path { get; set; } = "";
        public string? OriginalBackupFile { get; set; }
        public string? OriginalSha256 { get; set; }
        public string ConvertedBackupFile { get; set; } = "";
        public string ConvertedSha256 { get; set; } = "";
        public string BeforeState { get; set; } = "";
        public string AfterState { get; set; } = "";
    }
}
