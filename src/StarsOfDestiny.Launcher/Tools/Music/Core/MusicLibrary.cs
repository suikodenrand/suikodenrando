using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace StarsOfDestiny.Music.Core;

public sealed class MusicLibrary
{
    public string GameDirectory { get; }
    public string RootDirectory { get; }
    public string ManifestPath => Path.Combine(RootDirectory, "library.json");

    public MusicLibrary(string gameDirectory)
    {
        GameDirectory = Path.GetFullPath(gameDirectory);
        MusicPaths.AssertPlain(GameDirectory);
        if (!File.Exists(Path.Combine(GameDirectory, "Suikoden I and II HD Remaster.exe")) ||
            !File.Exists(Path.Combine(GameDirectory, "GameAssembly.dll")))
            throw new DirectoryNotFoundException("Choose the Suikoden I and II HD Remaster game folder.");
        RootDirectory = Path.Combine(GameDirectory, "StarsOfDestiny Music");
        MusicPaths.AssertPlain(RootDirectory);
    }

    public static void AssertGameClosed()
    {
        var processes = Process.GetProcessesByName("Suikoden I and II HD Remaster");
        try
        {
            if (processes.Length > 0) throw new IOException("Close Suikoden I and II HD Remaster before changing music assignments.");
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    public MusicManifest Load()
    {
        MusicPaths.AssertPlain(ManifestPath);
        if (!File.Exists(ManifestPath)) return new MusicManifest();
        if (new FileInfo(ManifestPath).Length > 4 * 1024 * 1024) throw new InvalidDataException("The music library manifest is too large.");
        return MusicManifestCodec.Read(File.ReadAllText(ManifestPath, Encoding.UTF8));
    }

    public string ResolveTrack(MusicAssignment assignment, bool verifyHash = false)
    {
        var check = new MusicManifest();
        check.Assignments.Add(assignment);
        MusicManifestCodec.Validate(check, verifyHash, RootDirectory);
        string path = MusicPaths.Resolve(RootDirectory, assignment.RelativePath);
        if (!File.Exists(path)) throw new FileNotFoundException("The assigned track is missing.", path);
        return path;
    }

    public void Save(MusicManifest manifest)
    {
        AssertGameClosed();
        MusicManifestCodec.Validate(manifest);
        using var guard = Lock();
        AssertGameClosed();
        var current = Load();
        if (!string.Equals(manifest.Generation, current.Generation, StringComparison.Ordinal))
            throw new IOException("The library changed in another window. Reload before saving.");
        // Missing or externally edited unrelated tracks must not prevent
        // disabling the mod or repairing assignments one at a time. Only an
        // added/changed audio identity is newly admitted by a general save.
        foreach (var assignment in manifest.Assignments)
            if (!current.Assignments.Any(old => old.Game == assignment.Game && old.Bank == assignment.Bank &&
                old.RelativePath == assignment.RelativePath && old.Sha256 == assignment.Sha256))
                ResolveTrack(assignment, verifyHash: true);
        SaveLocked(manifest);
    }

    public MusicAssignment CommitTrack(MusicGame game, string bank, string preparedOgg,
        NormalizationReport normalization, MusicLoopMode loopMode = MusicLoopMode.Original, string sourceName = "")
    {
        AssertGameClosed();
        if (MusicCatalog.Find(game, bank) is null) throw new ArgumentException("Unknown game music bank.", nameof(bank));
        MusicPaths.AssertPlain(preparedOgg);
        using (var stream = File.OpenRead(preparedOgg))
        {
            var header = new byte[4];
            if (stream.Read(header, 0, 4) != 4 || Encoding.ASCII.GetString(header) != "OggS")
                throw new InvalidDataException("Import must produce an Ogg audio file before committing.");
        }
        var assignment = new MusicAssignment
        {
            Game = game,
            Bank = bank,
            RelativePath = MusicManifestCodec.CanonicalPath(game, bank),
            Sha256 = MusicPaths.Sha256(preparedOgg),
            SourceName = Path.GetFileName(sourceName),
            LoopMode = loopMode,
            Normalization = normalization
        };
        var validation = new MusicManifest();
        validation.Assignments.Add(assignment);
        MusicManifestCodec.Validate(validation);
        using var guard = Lock();
        AssertGameClosed();
        var manifest = Load();
        string target = MusicPaths.Resolve(RootDirectory, assignment.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string staged = Path.Combine(RootDirectory, ".import-" + Guid.NewGuid().ToString("N") + ".ogg");
        string? backup = null;
        bool installed = false;
        try
        {
            File.Copy(preparedOgg, staged, false);
            if (!string.Equals(MusicPaths.Sha256(staged), assignment.Sha256, StringComparison.Ordinal))
                throw new IOException("The staged track failed its checksum.");
            if (File.Exists(target))
            {
                backup = NewBackupPath(assignment.RelativePath);
                File.Replace(staged, target, backup);
            }
            else File.Move(staged, target);
            installed = true;
            manifest.Assignments.RemoveAll(entry => entry.Game == game && entry.Bank == bank);
            manifest.Assignments.Add(assignment);
            SaveLocked(manifest);
            return assignment;
        }
        catch
        {
            if (installed && backup is not null) File.Replace(backup, target, null);
            else if (installed) File.Delete(target);
            else if (backup is not null && File.Exists(backup) && !File.Exists(target)) File.Move(backup, target);
            throw;
        }
        finally { if (File.Exists(staged)) File.Delete(staged); }
    }

    public void UseOriginal(MusicGame game, string bank)
    {
        AssertGameClosed();
        if (MusicCatalog.Find(game, bank) is null) throw new ArgumentException("Unknown game music bank.", nameof(bank));
        using var guard = Lock();
        AssertGameClosed();
        var manifest = Load();
        if (manifest.Assignments.RemoveAll(entry => entry.Game == game && entry.Bank == bank) > 0)
            SaveLocked(manifest);
    }

    private FileStream Lock()
    {
        MusicPaths.AssertPlain(RootDirectory);
        Directory.CreateDirectory(RootDirectory);
        string path = Path.Combine(RootDirectory, ".library.lock");
        MusicPaths.AssertPlain(path);
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private string NewBackupPath(string relative)
    {
        string folder = Path.Combine(RootDirectory, "Backups", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        string path = MusicPaths.Resolve(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private void SaveLocked(MusicManifest manifest)
    {
        MusicManifestCodec.Validate(manifest);
        MusicPaths.AssertPlain(ManifestPath);
        string generation = Guid.NewGuid().ToString("N");
        string priorGeneration = manifest.Generation;
        manifest.Generation = generation;
        string temporary = Path.Combine(RootDirectory, ".manifest-" + generation + ".tmp");
        try
        {
            string json = MusicManifestCodec.Write(manifest);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(ManifestPath)) File.Replace(temporary, ManifestPath, NewBackupPath("library.json"));
            else File.Move(temporary, ManifestPath);
        }
        catch { manifest.Generation = priorGeneration; throw; }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
