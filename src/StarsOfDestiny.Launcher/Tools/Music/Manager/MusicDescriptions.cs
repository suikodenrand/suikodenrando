using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using StarsOfDestiny.Music.Core;

namespace StarsOfDestiny.Music.Manager;

// Display metadata is separate from the exact bank keys used for assignments.
internal sealed class MusicDescription
{
    public MusicGame Game { get; set; }
    public string Bank { get; set; } = "";
    public string Title { get; set; } = "";
    public string GalleryTitle { get; set; } = "";
    public string Usage { get; set; } = "";
    public int? GalleryNumber { get; set; }
    public string Evidence { get; set; } = "";
}

internal static class MusicDescriptions
{
    internal static IReadOnlyList<MusicDescription> All { get; } = Read();
    internal static MusicDescription? Find(MusicGame game, string bank)
        => All.FirstOrDefault(item => item.Game == game && string.Equals(item.Bank, bank, StringComparison.Ordinal));

    private static IReadOnlyList<MusicDescription> Read()
    {
        using Stream stream = typeof(MusicDescriptions).Assembly.GetManifestResourceStream("StarsOfDestiny.Music.Descriptions.json")
            ?? throw new InvalidDataException("The music description catalog is missing.");
        var options = new JsonSerializerOptions { MaxDepth = 8 };
        options.Converters.Add(new JsonStringEnumConverter(null, false));
        var entries = JsonSerializer.Deserialize<List<MusicDescription>>(stream, options)
            ?? throw new InvalidDataException("Invalid music descriptions.");
        var seen = new HashSet<(MusicGame, string)>();
        foreach (MusicDescription entry in entries)
        {
            if (entry is null || MusicCatalog.Find(entry.Game, entry.Bank) is null || !seen.Add((entry.Game, entry.Bank)) ||
                string.IsNullOrWhiteSpace(entry.Title) || entry.Title.Length > 250 || entry.Title.Any(char.IsControl) ||
                entry.GalleryTitle is null || entry.GalleryTitle.Length > 500 || entry.GalleryTitle.Any(char.IsControl) ||
                entry.Usage is null || entry.Usage.Length > 500 || entry.Usage.Any(char.IsControl) ||
                entry.Evidence is null || string.IsNullOrWhiteSpace(entry.Evidence) || entry.Evidence.Length > 500 ||
                entry.GalleryNumber is <= 0)
                throw new InvalidDataException("A music description has an invalid bank, title or evidence reference.");
        }
        return entries.AsReadOnly();
    }
}
