using System;

namespace SuikodenRandomizer.Unified;

// Presentation only. The roster has no link to an add, heal or swap command.
internal static class FallenRoster
{
    internal const int PageSize = 8;
    internal static string Format(string[] names, ref int page)
    {
        if (names.Length == 0) { page = 0; return ""; }
        int pages = (names.Length + PageSize - 1) / PageSize;
        page = (page % pages + pages) % pages;
        int start = page * PageSize;
        string pagesLabel = pages > 1 ? $"  |  {page + 1}/{pages}  PgUp / PgDn" : "";
        return $"Fallen ({names.Length})  |  Unavailable for battle{pagesLabel}\n" +
            string.Join("  ·  ", names, start, Math.Min(PageSize, names.Length - start));
    }
}
