using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarsOfDestiny.Music.Core;

public static class MusicManifestCodec
{
    internal static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions { WriteIndented = true, MaxDepth = 12 };
        options.Converters.Add(new JsonStringEnumConverter(null, false));
        return options;
    }

    public static MusicManifest Read(string json)
    {
        if (json.Length > 4 * 1024 * 1024) throw new InvalidDataException("The music manifest is too large.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("SchemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1 ||
            !root.TryGetProperty("Assignments", out var assignments) || assignments.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Unsupported music manifest schema.");
        foreach (var assignment in assignments.EnumerateArray())
            if (assignment.ValueKind != JsonValueKind.Object || !assignment.TryGetProperty("Game", out var game) ||
                game.ValueKind != JsonValueKind.String || game.GetString() is not ("S1" or "S2"))
                throw new InvalidDataException("An assignment must explicitly identify S1 or S2.");
        var manifest = JsonSerializer.Deserialize<MusicManifest>(json, Options)
            ?? throw new InvalidDataException("The music manifest is empty.");
        Validate(manifest);
        return manifest;
    }

    public static string Write(MusicManifest manifest)
    {
        Validate(manifest);
        return JsonSerializer.Serialize(manifest, Options) + Environment.NewLine;
    }

    public static void Validate(MusicManifest manifest, bool checkFiles = false, string? libraryRoot = null)
    {
        if (manifest is null || manifest.SchemaVersion != 1 || manifest.Settings is null || manifest.Assignments is null ||
            manifest.Assignments.Count > 256 || manifest.Generation is null ||
            (manifest.Generation.Length != 0 && !Guid.TryParseExact(manifest.Generation, "N", out _)))
            throw new InvalidDataException("Invalid music manifest.");
        ValidateSettings(manifest.Settings);
        var seen = new HashSet<(MusicGame, string)>();
        foreach (var entry in manifest.Assignments)
        {
            if (entry is null || MusicCatalog.Find(entry.Game, entry.Bank) is null || !seen.Add((entry.Game, entry.Bank)) ||
                !Enum.IsDefined(typeof(MusicLoopMode), entry.LoopMode) ||
                !string.Equals(entry.RelativePath, CanonicalPath(entry.Game, entry.Bank), StringComparison.Ordinal) ||
                entry.Sha256 is null || entry.Sha256.Length != 64 || !entry.Sha256.All(Uri.IsHexDigit) ||
                entry.SourceName is null || entry.SourceName.Length > 255 || entry.SourceName.IndexOfAny(new[] { '\0', '\r', '\n', '/', '\\' }) >= 0 ||
                entry.Normalization is null)
                throw new InvalidDataException("An assignment has an invalid game, bank, path or fingerprint.");
            ValidateNumber(entry.Normalization.InputLufs, -200, 100, "input loudness");
            ValidateNumber(entry.Normalization.OutputLufs, -200, 100, "output loudness");
            ValidateNumber(entry.Normalization.OutputTruePeakDb, -200, 100, "true peak");
            ValidateNumber(entry.Normalization.DurationSeconds, 0, 86400, "duration");
            if (checkFiles)
            {
                if (libraryRoot is null) throw new ArgumentNullException(nameof(libraryRoot));
                string path = MusicPaths.Resolve(libraryRoot, entry.RelativePath);
                if (!File.Exists(path) || !string.Equals(MusicPaths.Sha256(path), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("A managed track is missing or has changed: " + entry.Bank);
            }
        }
    }

    public static string CanonicalPath(MusicGame game, string bank) => game + "/" + bank + ".ogg";

    public static void ValidateSettings(MusicSettings settings)
    {
        if (settings is null) throw new InvalidDataException("Missing loudness settings.");
        ValidateNumber(settings.TargetLufs, -70, -5, "LUFS target");
        ValidateNumber(settings.TruePeakDb, -9, 0, "true-peak target");
        ValidateNumber(settings.LoudnessRange, 1, 50, "loudness range");
    }

    private static void ValidateNumber(double? value, double minimum, double maximum, string name)
    {
        if (value is double number && (!double.IsFinite(number) || number < minimum || number > maximum))
            throw new InvalidDataException("Invalid " + name + ".");
    }
}
