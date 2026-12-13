using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StarsOfDestiny.Music.Core;

namespace StarsOfDestiny.Music.Library;

internal sealed class MusicProgram
{
    public int SchemaVersion { get; set; } = 2;
    public string Generation { get; set; } = "";
    public MusicSettings Settings { get; set; } = new();
    public bool NormalizeImports { get; set; } = true;
    public List<CuePlaylist> Playlists { get; set; } = new();
}

internal sealed class CuePlaylist
{
    public MusicGame Game { get; set; }
    public string Bank { get; set; } = "";
    public MusicLoopMode LoopMode { get; set; }
    public List<PlaylistTrack> Tracks { get; set; } = new();
}

internal sealed class PlaylistTrack
{
    public string Sha256 { get; set; } = "";
    public string SourceName { get; set; } = "";
    public NormalizationReport Normalization { get; set; } = new();

    [JsonIgnore]
    public string? LegacyPath { get; set; }
}

internal static class MusicProgramFile
{
    public const int TracksPerCue = 32;
    private const int MaxBytes = 8 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        MaxDepth = 12,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static MusicProgram Load(MusicLibrary library, bool normalizeLegacy = true)
    {
        MusicPaths.AssertPlain(library.ManifestPath);
        return File.Exists(library.ManifestPath)
            ? Read(library.ManifestPath, allowLegacy: true, normalizeLegacy: normalizeLegacy)
            : new MusicProgram { NormalizeImports = normalizeLegacy };
    }

    public static MusicProgram ReadProfile(string path) => Read(path, allowLegacy: false, normalizeLegacy: true);

    private static MusicProgram Read(string path, bool allowLegacy, bool normalizeLegacy)
    {
        MusicPaths.AssertPlain(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (file.Length > MaxBytes) throw new InvalidDataException("The music library file is too large.");
        using var reader = new StreamReader(file, Encoding.UTF8);
        return Parse(reader.ReadToEnd(), allowLegacy, normalizeLegacy);
    }

    private static MusicProgram Parse(string text, bool allowLegacy, bool normalizeLegacy)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 12 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("SchemaVersion", out var schema) ||
            schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version))
            throw new InvalidDataException("The music library file has no supported version.");

        if (version == 1 && allowLegacy)
        {
            MusicManifest legacy = MusicManifestCodec.Read(text);
            return new MusicProgram
            {
                Generation = legacy.Generation,
                Settings = legacy.Settings,
                NormalizeImports = normalizeLegacy,
                Playlists = legacy.Assignments.Select(assignment => new CuePlaylist
                {
                    Game = assignment.Game,
                    Bank = assignment.Bank,
                    LoopMode = assignment.LoopMode,
                    Tracks = new List<PlaylistTrack>
                    {
                        new PlaylistTrack
                        {
                            Sha256 = assignment.Sha256.ToLowerInvariant(),
                            SourceName = assignment.SourceName,
                            Normalization = assignment.Normalization,
                            LegacyPath = assignment.RelativePath,
                        },
                    },
                }).ToList(),
            };
        }

        if (version != 2 || !root.TryGetProperty("Playlists", out var playlists) ||
            playlists.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Unsupported music library or profile format.");
        foreach (JsonElement cue in playlists.EnumerateArray())
        {
            if (cue.ValueKind != JsonValueKind.Object || !cue.TryGetProperty("Game", out var game) ||
                game.ValueKind != JsonValueKind.String || game.GetString() is not ("S1" or "S2") ||
                !cue.TryGetProperty("LoopMode", out _))
                throw new InvalidDataException("Every playlist must identify its game and playback option.");
        }

        MusicProgram program = JsonSerializer.Deserialize<MusicProgram>(text, Options)
            ?? throw new InvalidDataException("The music library file is empty.");
        Validate(program);
        return program;
    }

    public static void Validate(MusicProgram program)
    {
        if (program.SchemaVersion != 2 || program.Playlists == null || program.Playlists.Count > MusicCatalog.All.Count ||
            program.Generation == null || (program.Generation.Length != 0 && !Guid.TryParseExact(program.Generation, "N", out _)))
            throw new InvalidDataException("Invalid music library data.");
        MusicManifestCodec.ValidateSettings(program.Settings);
        var cues = new HashSet<(MusicGame, string)>();
        foreach (CuePlaylist cue in program.Playlists)
        {
            if (cue == null || cue.Bank == null || MusicCatalog.Find(cue.Game, cue.Bank) == null ||
                !cues.Add((cue.Game, cue.Bank)) || !Enum.IsDefined(typeof(MusicLoopMode), cue.LoopMode) ||
                cue.Tracks == null || cue.Tracks.Count < 1 || cue.Tracks.Count > TracksPerCue)
                throw new InvalidDataException("A cue has an invalid or duplicate playlist.");
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PlaylistTrack track in cue.Tracks)
            {
                if (track == null || !IsHash(track.Sha256) || !hashes.Add(track.Sha256))
                    throw new InvalidDataException($"{cue.Bank} contains a duplicate or invalid audio fingerprint.");
                MusicManifestCodec.Validate(new MusicManifest
                {
                    Assignments =
                    {
                        new MusicAssignment
                        {
                            Game = cue.Game,
                            Bank = cue.Bank,
                            RelativePath = track.LegacyPath ?? MusicManifestCodec.CanonicalPath(cue.Game, cue.Bank),
                            LoopMode = cue.LoopMode,
                            Sha256 = track.Sha256,
                            SourceName = track.SourceName,
                            Normalization = track.Normalization,
                        },
                    },
                });
            }
        }
    }

    public static byte[] Encode(MusicProgram program)
    {
        Validate(program);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(program, Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("The music library is too large to save.");
        return bytes;
    }

    public static bool IsHash(string hash) => hash != null && hash.Length == 64 && hash.All(Uri.IsHexDigit);

    public static string ManagedPath(MusicLibrary library, MusicGame game, string hash)
    {
        if (!IsHash(hash) || game is not (MusicGame.S1 or MusicGame.S2))
            throw new InvalidDataException("Invalid managed audio path.");
        return MusicPaths.Resolve(library.RootDirectory, $"{game}/Tracks/{hash.ToLowerInvariant()}.ogg");
    }

    public static string Resolve(MusicLibrary library, MusicGame game, PlaylistTrack track, bool verifyHash)
    {
        string path = track.LegacyPath == null
            ? ManagedPath(library, game, track.Sha256)
            : MusicPaths.Resolve(library.RootDirectory, track.LegacyPath);
        if (!File.Exists(path)) throw new FileNotFoundException($"Missing managed audio for {track.SourceName}.", path);
        if (verifyHash && !string.Equals(MusicPaths.Sha256(path), track.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Managed audio has changed for {track.SourceName}.");
        return path;
    }

    public static int[] ShuffleOrder(int count, int previous, Random random)
    {
        int[] choices = Enumerable.Range(0, count).Where(index => index != previous).ToArray();
        for (int i = choices.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (choices[i], choices[j]) = (choices[j], choices[i]);
        }
        // Try the last song again only if all the other choices are unavailable.
        return previous >= 0 && previous < count ? choices.Append(previous).ToArray() : choices;
    }
}
