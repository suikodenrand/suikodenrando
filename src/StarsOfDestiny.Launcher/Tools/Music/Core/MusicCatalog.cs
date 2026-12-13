using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace StarsOfDestiny.Music.Core;

public static class MusicCatalog
{
    public static IReadOnlyList<MusicCatalogEntry> All { get; } = Load();
    public static MusicCatalogEntry? Find(MusicGame game, string bank) =>
        All.FirstOrDefault(entry => entry.Game == game && string.Equals(entry.Bank, bank, StringComparison.Ordinal));

    private static IReadOnlyList<MusicCatalogEntry> Load()
    {
        using Stream stream = typeof(MusicCatalog).Assembly.GetManifestResourceStream("StarsOfDestiny.Music.Catalog.json")
            ?? throw new InvalidDataException("The music catalog is missing.");
        var entries = JsonSerializer.Deserialize<List<MusicCatalogEntry>>(stream, MusicManifestCodec.Options)
            ?? throw new InvalidDataException("The music catalog is empty.");
        if (entries.Count != 256 || entries.Select(entry => (entry.Game, entry.Bank)).Distinct().Count() != entries.Count)
            throw new InvalidDataException("The music catalog is incomplete or duplicated.");
        return entries.AsReadOnly();
    }
}
