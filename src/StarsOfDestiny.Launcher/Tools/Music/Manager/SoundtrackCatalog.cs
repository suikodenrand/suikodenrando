using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using StarsOfDestiny.Music.Core;

namespace StarsOfDestiny.Music.Manager;

internal sealed class SoundtrackEntry
{
    public MusicGame Game { get; set; }
    public string Bank { get; set; } = "";
    public int? SoundtrackDisc { get; set; }
    public int? SoundtrackTrack { get; set; }
    public int? SoundtrackGlobalOrder { get; set; }
    public int? SoundtrackRelatedGlobalOrder { get; set; }
    public string SoundtrackTitle { get; set; } = "";
    public string SoundtrackDisplayTitle { get; set; } = "";
    public string SoundtrackUsage { get; set; } = "";
    public string SoundtrackChapter { get; set; } = "";
    public string SoundtrackEntryKind { get; set; } = "";
    public string SoundtrackMatchEvidence { get; set; } = "";
    public int SoundtrackVariantOrder { get; set; }
    public string ConfirmedTitle { get; set; } = "";
    public string ConfirmedUsage { get; set; } = "";
    public string ReviewNotes { get; set; } = "";
    public bool Reviewed { get; set; }
    public bool ReviewUncertain { get; set; }
}

internal static class SoundtrackCatalog
{
    internal static IReadOnlyList<SoundtrackEntry> All { get; } = Read();
    private static readonly IReadOnlyDictionary<(MusicGame, string), SoundtrackEntry> Index =
        All.ToDictionary(row => (row.Game, row.Bank));

    internal static SoundtrackEntry? Find(MusicCatalogEntry entry) =>
        Index.TryGetValue((entry.Game, entry.Bank), out var value) ? value : null;

    internal static bool HasSoundtrackMatch(MusicCatalogEntry entry) => Find(entry)?.SoundtrackGlobalOrder != null;

    internal static int SortPosition(MusicCatalogEntry entry)
    {
        var row = Find(entry);
        return row?.SoundtrackGlobalOrder ?? row?.SoundtrackRelatedGlobalOrder ?? int.MaxValue;
    }

    internal static IEnumerable<MusicCatalogEntry> Ordered(IEnumerable<MusicCatalogEntry> entries, int order)
    {
        if (order == 1) return entries.OrderBy(row => row.Bank, StringComparer.Ordinal);
        if (order == 2) return entries.OrderBy(DisplayTitle, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Bank, StringComparer.Ordinal);
        return entries.OrderBy(SortPosition)
            .ThenBy(row => Find(row)?.SoundtrackVariantOrder ?? 0)
            .ThenBy(row => row.Bank, StringComparer.Ordinal);
    }

    internal static string DisplayTitle(MusicCatalogEntry entry)
    {
        var row = Find(entry);
        if (!string.IsNullOrWhiteSpace(row?.ConfirmedTitle)) return row.ConfirmedTitle;
        var nativeTitle = MusicDescriptions.Find(entry.Game, entry.Bank)?.Title;
        if (!string.IsNullOrWhiteSpace(nativeTitle)) return nativeTitle;
        if (!string.IsNullOrWhiteSpace(row?.SoundtrackTitle)) return row.SoundtrackTitle;
        return "Unidentified track";
    }

    internal static string DisplayUsage(MusicCatalogEntry entry)
    {
        var row = Find(entry);
        if (!string.IsNullOrWhiteSpace(row?.ConfirmedUsage)) return row.ConfirmedUsage;
        var original = MusicDescriptions.Find(entry.Game, entry.Bank);
        if (row?.SoundtrackEntryKind == "Exact audio alias") return original?.Usage ?? "Alternate bank with identical audio";
        if (!string.IsNullOrWhiteSpace(row?.SoundtrackUsage)) return row.SoundtrackUsage;
        return original?.Usage ?? "Outside the matched soundtrack listing";
    }

    internal static bool Matches(MusicCatalogEntry entry, string query)
    {
        if (query.Length == 0) return true;
        var row = Find(entry);
        var original = MusicDescriptions.Find(entry.Game, entry.Bank);
        string?[] terms = { entry.Bank, entry.CueName, DisplayTitle(entry), DisplayUsage(entry),
            row?.SoundtrackTitle, row?.SoundtrackDisplayTitle, row?.SoundtrackChapter, row?.ReviewNotes,
            row?.SoundtrackGlobalOrder?.ToString("000", CultureInfo.InvariantCulture),
            original?.Title, original?.Usage, original?.GalleryTitle };
        return terms.Any(term => term?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
    }

    internal static string DiscTrack(MusicCatalogEntry entry)
    {
        var row = Find(entry);
        if (row?.SoundtrackDisc != null && row.SoundtrackTrack != null)
            return $"{row.SoundtrackDisc} / {row.SoundtrackTrack:00}";
        if (row?.SoundtrackRelatedGlobalOrder is int related)
        {
            var primary = All.FirstOrDefault(item => item.SoundtrackGlobalOrder == related && item.SoundtrackEntryKind == "Primary");
            if (primary != null) return $"{primary.SoundtrackDisc} / {primary.SoundtrackTrack:00}";
        }
        return "Extra";
    }

    internal static string Details(MusicCatalogEntry entry)
    {
        var row = Find(entry);
        if (row == null) return "";
        var lines = new List<string>();
        if (row.SoundtrackGlobalOrder is int order)
        {
            lines.Add($"Soundtrack: Disc {row.SoundtrackDisc}, track {row.SoundtrackTrack:00} (#{order:000})");
            lines.Add(row.SoundtrackDisplayTitle ?? row.SoundtrackTitle);
            if (!string.IsNullOrWhiteSpace(row.SoundtrackChapter)) lines.Add(row.SoundtrackChapter);
            if (row.SoundtrackEntryKind == "Exact audio alias") lines.Add("Alternate bank: identical recording; scene/cue use can differ.");
        }
        else if (row.SoundtrackRelatedGlobalOrder is int related)
            lines.Add($"Reviewed variant, grouped with soundtrack #{related:000}; not a separate soundtrack entry.");
        else lines.Add("Extra / unmatched: no confirmed position in the supplied main soundtrack.");
        if (row.Reviewed) lines.Add(row.ReviewUncertain ? "Reviewed by you; title, location or notes still contain uncertainty." : "Identification reviewed by you.");
        if (!string.IsNullOrWhiteSpace(row.ConfirmedTitle)) lines.Add("Your title: " + row.ConfirmedTitle);
        if (!string.IsNullOrWhiteSpace(row.ConfirmedUsage)) lines.Add("Your location / use: " + row.ConfirmedUsage);
        if (!string.IsNullOrWhiteSpace(row.ReviewNotes)) lines.Add("Review notes: " + row.ReviewNotes);
        return string.Join("\n", lines) + "\n\n";
    }

    private static IReadOnlyList<SoundtrackEntry> Read()
    {
        using var stream = typeof(SoundtrackCatalog).Assembly.GetManifestResourceStream("StarsOfDestiny.Music.Soundtrack.json")
            ?? throw new InvalidDataException("The soundtrack order catalog is missing.");
        var options = new JsonSerializerOptions { MaxDepth = 8 };
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        var rows = JsonSerializer.Deserialize<List<SoundtrackEntry>>(stream, options) ?? throw new InvalidDataException("Invalid soundtrack order catalog.");
        var seen = new HashSet<(MusicGame, string)>();
        foreach (var row in rows)
        {
            if (row == null || MusicCatalog.Find(row.Game, row.Bank) == null || !seen.Add((row.Game, row.Bank)))
                throw new InvalidDataException("A soundtrack row has an unknown or duplicate bank.");
            if (row.SoundtrackGlobalOrder is int order &&
                (order < 1 || order > 165 || (row.Game == MusicGame.S1 ? order > 58 : order < 59) ||
                 row.SoundtrackDisc is not (>= 1 and <= 6) || row.SoundtrackTrack is not (>= 1)))
                throw new InvalidDataException("A soundtrack row has an invalid main-album position.");
            if (row.SoundtrackRelatedGlobalOrder is int related && (related < 1 || related > 165))
                throw new InvalidDataException("A soundtrack variant has an invalid related position.");
            foreach (var text in new[] { row.ConfirmedTitle, row.ConfirmedUsage, row.ReviewNotes })
                if (text != null && (text.Length > 2000 || text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))))
                    throw new InvalidDataException("An identification contains invalid text.");
        }
        if (rows.Count != MusicCatalog.All.Count) throw new InvalidDataException("The soundtrack order catalog does not cover every music bank.");
        return rows.AsReadOnly();
    }
}
