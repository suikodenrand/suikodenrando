using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Library;

namespace StarsOfDestiny.Music.Manager;

internal sealed record ImportRequest(string Source, RetroRenderPlan? RetroPlan)
{
    public string SourceName
    {
        get
        {
            string name = Path.GetFileName(Source);
            return RetroPlan?.Metadata.SubsongCount > 1
                ? name[..Math.Min(210, name.Length)] + $" [song {RetroPlan.SelectedTrack.Index}]"
                : name;
        }
    }
}

internal sealed record DraftTrack(PlaylistTrack? Saved, ImportRequest? Queued)
{
    public string Name => Saved?.SourceName ?? Queued!.SourceName;

    public override string ToString() => Queued == null ? Name : $"Queued · {Name}";
}

internal sealed class DraftCue
{
    public DraftCue(MusicCatalogEntry entry, MusicLoopMode loopMode, IEnumerable<DraftTrack> tracks)
    {
        Entry = entry;
        LoopMode = loopMode;
        Tracks = tracks.ToList();
    }

    public MusicCatalogEntry Entry { get; }
    public MusicLoopMode LoopMode { get; set; }
    public List<DraftTrack> Tracks { get; }
}

internal static class MusicLibraryEditor
{
    public static string ProfilesDirectory(MusicLibrary library) => MusicPaths.Resolve(library.RootDirectory, "Profiles");

    public static string ProfilePath(MusicLibrary library, string path)
    {
        string profiles = ProfilesDirectory(library);
        string fullPath = Path.GetFullPath(path);
        if (!string.Equals(Path.GetDirectoryName(fullPath), profiles, StringComparison.OrdinalIgnoreCase) ||
            !fullPath.EndsWith(".sodmusic.json", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .sodmusic.json profile in this installation's Profiles folder.");
        MusicPaths.AssertPlain(fullPath);
        return fullPath;
    }

    public static MusicProgram Commit(MusicLibrary library, MusicProgram draft,
        IReadOnlyDictionary<PlaylistTrack, string> renderedPaths, string? profile, CancellationToken cancellation)
    {
        MusicProgramFile.Validate(draft);
        string destination = profile == null ? library.ManifestPath : ProfilePath(library, profile);
        if (profile == null) MusicLibrary.AssertGameClosed();

        Directory.CreateDirectory(library.RootDirectory);
        string lockPath = MusicPaths.Resolve(library.RootDirectory, ".library.lock");
        using var libraryLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (profile == null && MusicProgramFile.Load(library).Generation != draft.Generation)
            throw new IOException("The active library changed in another window. Reload it before applying this draft.");

        // Audio files are immutable and can be shared by any number of profiles. The active
        // manifest only changes after every reference is available and verified.
        var verified = new HashSet<(MusicGame, string)>();
        foreach (CuePlaylist cue in draft.Playlists)
            foreach (PlaylistTrack track in cue.Tracks)
            {
                cancellation.ThrowIfCancellationRequested();
                string hash = track.Sha256.ToLowerInvariant();
                if (!verified.Add((cue.Game, hash))) continue;
                string target = MusicProgramFile.ManagedPath(library, cue.Game, hash);
                if (File.Exists(target))
                {
                    AssertHash(target, hash, track.SourceName);
                    continue;
                }
                string source = renderedPaths.TryGetValue(track, out string? staged)
                    ? staged : MusicProgramFile.Resolve(library, cue.Game, track, verifyHash: false);
                CopyTrack(source, target, hash, track.SourceName, cancellation);
            }

        var committed = new MusicProgram
        {
            Generation = Guid.NewGuid().ToString("N"),
            Settings = draft.Settings,
            NormalizeImports = draft.NormalizeImports,
            Playlists = draft.Playlists.Select(cue => new CuePlaylist
            {
                Game = cue.Game,
                Bank = cue.Bank,
                LoopMode = cue.LoopMode,
                Tracks = cue.Tracks.Select(track => new PlaylistTrack
                {
                    Sha256 = track.Sha256.ToLowerInvariant(),
                    SourceName = track.SourceName,
                    Normalization = track.Normalization,
                }).ToList(),
            }).ToList(),
        };

        byte[] bytes = MusicProgramFile.Encode(committed);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + committed.Generation + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            cancellation.ThrowIfCancellationRequested();
            if (profile == null) MusicLibrary.AssertGameClosed();
            if (File.Exists(destination))
            {
                string backup = MusicPaths.Resolve(library.RootDirectory,
                    $"Backups/{DateTime.UtcNow:yyyyMMdd-HHmmss}-{committed.Generation}/{(profile == null ? "library.json" : "profile.sodmusic.json")}");
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                File.Replace(temporary, destination, backup);
            }
            else File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return committed;
    }

    private static void CopyTrack(string source, string target, string hash, string name, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string incoming = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(source, incoming);
            AssertHash(incoming, hash, name);
            cancellation.ThrowIfCancellationRequested();
            File.Move(incoming, target);
        }
        finally
        {
            if (File.Exists(incoming)) File.Delete(incoming);
        }
    }

    private static void AssertHash(string path, string hash, string name)
    {
        if (!string.Equals(MusicPaths.Sha256(path), hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The managed audio for {name} has changed. Restore or replace that track before saving.");
    }
}
