using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace StarsOfDestiny.Dialogue;

public static partial class OpenWorldDialogue
{
    // The game reads different control characters for line and page advances.
    // Only the renderer inserts these. The portable format stays plain text.
    public static IReadOnlyList<string> PreviewPages(string key, string text)
    {
        string seal = key.StartsWith("seal.", StringComparison.Ordinal) && key.Length > 6 &&
            key[5] is >= '1' and <= '7' && key[6] == '.' ? key[5] + "-Star Seal" : "3-Star Seal";
        string expanded = Normalize(text).Replace("{seal}", seal).Replace("{count}", "3")
            .Replace("{location}", CourierLocationSample);
        if (!IsPaged(key)) return new[] { expanded };
        return WindowPages(key, expanded).Select(page => string.Join("\n", page))
            .DefaultIfEmpty(string.Empty).ToArray();
    }

    public static string NativeMessage(string key, string text) =>
        string.Join("\u2228", WindowPages(key, text).Select(page => string.Join("\u2220", page)));

    private static IEnumerable<string[]> WindowPages(string key, string text)
    {
        int columns = MaxColumns(key);
        return Wrap(text, 2, line => line.Length <= columns);
    }

    // Enter ends a line, a blank line ends a page. Consecutive, leading and
    // trailing breaks never generate empty windows or extra button presses.
    public static IEnumerable<string[]> Wrap(string text, int rows, Func<string, bool> fits)
    {
        if (rows <= 0) throw new ArgumentOutOfRangeException(nameof(rows));
        var page = new List<string>(rows);
        foreach (string paragraph in Normalize(text).Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(paragraph))
            {
                if (page.Count == 0) continue;
                yield return page.ToArray();
                page.Clear();
                continue;
            }
            foreach (string line in Lines(paragraph, fits))
            {
                page.Add(line);
                if (page.Count < rows) continue;
                yield return page.ToArray();
                page.Clear();
            }
        }
        if (page.Count != 0) yield return page.ToArray();
    }

    private static IEnumerable<string> Lines(string paragraph, Func<string, bool> fits)
    {
        string line = string.Empty;
        foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length != 0)
            {
                if (word.Length <= 128)
                {
                    string next = line + " " + word;
                    if (fits(next)) { line = next; continue; }
                }
                yield return line;
                line = string.Empty;
            }
            if (word.Length <= 128 && fits(word)) { line = word; continue; }

            // A long name or pasted URL still has to fit. Split only between
            // text elements and always advance, even for a single wide glyph.
            var glyphs = StringInfo.GetTextElementEnumerator(word);
            while (glyphs.MoveNext())
            {
                string glyph = glyphs.GetTextElement();
                string next = line + glyph;
                if (line.Length > 0 && !fits(next))
                {
                    yield return line;
                    line = glyph;
                }
                else line = next;
            }
        }
        if (line.Length != 0) yield return line;
    }
}
