using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Dialogue;

public sealed class DialogueEntry(string key, string category, string name, string defaultText, string hint)
{
    public string Key { get; } = key;
    public string Category { get; } = category;
    public string Name { get; } = name;
    public string DefaultText { get; } = defaultText;
    public string Hint { get; } = hint;
}

// Store only overrides. New entries inherit their shipped lines, and an older
// editor can round-trip keys from a newer build without losing the user's work.
public static partial class OpenWorldDialogue
{
    public static IReadOnlyList<DialogueEntry> Entries { get; } = Array.AsReadOnly(Build().ToArray());
    private static readonly Dictionary<string, DialogueEntry> ByKey = Entries.ToDictionary(e => e.Key, StringComparer.Ordinal);
    public const string FileName = "Dialogue.json";
    private const int FileLimit = 512 * 1024;
    public const string CourierLocationSample = "Dragon Knights' Fortress"; // Longest chest area name.

    public static string PathFor(string gameRoot) =>
        Path.Combine(gameRoot, "StarsOfDestiny", "Suikoden I", "Open World", FileName);

    public static bool IsPaged(string key) =>
        key is not ("choice.recruit" or "choice.decline" or "arrows.description" or "seal.description") &&
        !key.StartsWith("joined.", StringComparison.Ordinal);

    public static int MaxColumns(string key) => key switch
    {
        "choice.recruit" or "choice.decline" => 22,
        _ when key.StartsWith("joined.", StringComparison.Ordinal) => 22,
        "arrows.description" or "seal.description" => 76,
        _ when key.StartsWith("recruit.", StringComparison.Ordinal) => 28,
        _ when key.StartsWith("fountain.", StringComparison.Ordinal) => 30,
        _ => 36
    };

    public static string Get(IReadOnlyDictionary<string, string> overrides, string key, string fallback = "") =>
        overrides.TryGetValue(key, out string? line) ? line :
        ByKey.TryGetValue(key, out var entry) ? entry.DefaultText : fallback;

    private static string Normalize(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');

    public static string? Validate(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || key.Any(char.IsControl)) return "Invalid dialogue key.";
        if (string.IsNullOrWhiteSpace(value)) return "Enter text or reset this entry.";
        if (!ByKey.TryGetValue(key, out var entry)) return null;
        string text = Normalize(value);
        if (text.Any(c => c != '\n' && char.IsControl(c) || c is '<' or '>' or '\u2220' or '\u2228' or '\u2028' or '\u2029'))
            return "Use plain text and Enter for new lines. Game commands and text tags are reserved.";
        // Event_c interprets these as commands. The star and male sign also
        // consume following characters. Direct keeper and pickup notices skip
        // this parser.
        if ((key.StartsWith("recruit.", StringComparison.Ordinal) || key.StartsWith("joined.", StringComparison.Ordinal) ||
            key.StartsWith("choice.", StringComparison.Ordinal) || key.StartsWith("fountain.", StringComparison.Ordinal)) &&
            (text.Contains('\u2606') || text.Contains('\u2642') || text.Contains('\u039b')))
            return "The game reads \u2606, \u2642 and \u039b as commands. Replace those symbols with plain text.";
        foreach (string token in new[] { "{seal}", "{count}", "{location}" })
        {
            if (!entry.DefaultText.Contains(token, StringComparison.Ordinal)) continue;
            if (!text.Contains(token, StringComparison.Ordinal)) return $"Keep {token} so the game can show the correct value.";
            text = text.Replace(token, string.Empty);
        }
        if (text.Contains('{') || text.Contains('}')) return "Use only the placeholders shown for this entry.";
        if (IsPaged(key))
        {
            // Never break a composed character across native lines. A malformed
            // sequence of hundreds of combining marks could overflow a message.
            if (text.Length > MaxColumns(key) && text.Any(c => c > 127))
            {
                var glyphs = System.Globalization.StringInfo.GetTextElementEnumerator(text);
                int previous = 0;
                while (glyphs.MoveNext())
                {
                    if (glyphs.ElementIndex - previous > MaxColumns(key)) return "A single character is too wide to display.";
                    previous = glyphs.ElementIndex;
                }
                if (text.Length - previous > MaxColumns(key)) return "A single character is too wide to display.";
            }
            return null;
        }
        if (text.Contains('\n')) return "Use a single line for this entry.";
        if (text.Length > MaxColumns(key)) return $"Use up to {MaxColumns(key)} characters per line.";
        return null;
    }

    private static DataContractJsonSerializer Serializer() => new(typeof(Dictionary<string, string>),
        new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true, MaxItemsInObjectGraph = 4096 });

    private static Dictionary<string, string> Checked(IReadOnlyDictionary<string, string> values)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in values.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (Validate(pair.Key, pair.Value) is string error) throw new InvalidDataException($"{pair.Key} — {error}");
            result.Add(pair.Key, ByKey.ContainsKey(pair.Key) ? Normalize(pair.Value) : pair.Value);
        }
        return result;
    }

    public static Dictionary<string, string> Load(string path)
    {
        if (!File.Exists(path)) return new(StringComparer.Ordinal);
        using var file = File.OpenRead(path);
        if (file.Length > FileLimit) throw new InvalidDataException("Dialogue file exceeds 512 KiB.");
        using var reader = new StreamReader(file, new UTF8Encoding(false, true), true);
        string data = reader.ReadToEnd().Trim();
        if (!data.StartsWith("{", StringComparison.Ordinal) || !data.EndsWith("}", StringComparison.Ordinal))
            throw new InvalidDataException("Expected a JSON object containing dialogue entries.");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data));
        var entries = (Dictionary<string, string>?)Serializer().ReadObject(stream) ??
            throw new InvalidDataException("Missing dialogue entries.");
        // Old clues could point at a fixed mountain. Keep their original wording
        // for editing, but let the dynamic default guide this seed's player.
        if (entries.TryGetValue("seal.courier", out string? clue) && !string.IsNullOrWhiteSpace(clue) &&
            !clue.Contains("{location}", StringComparison.Ordinal))
        {
            entries.Remove("seal.courier");
            string archived = "legacy.seal.courier";
            for (int i = 2; entries.ContainsKey(archived); i++) archived = "legacy.seal.courier." + i;
            entries.Add(archived, clue);
        }
        return Checked(entries);
    }

    public static void Save(string path, IReadOnlyDictionary<string, string> overrides)
    {
        var values = Checked(overrides);
        using var stream = new MemoryStream();
        Serializer().WriteObject(stream, values);
        if (stream.Length > FileLimit) throw new InvalidDataException("Dialogue file exceeds 512 KiB.");
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, stream.ToArray());
            if (File.Exists(full)) File.Replace(temp, full, null);
            else File.Move(temp, full);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static IEnumerable<DialogueEntry> Build()
    {
        foreach (int id in CombatCatalog.NormalCombatIds.OrderBy(CombatCatalog.GetName, StringComparer.Ordinal))
            yield return new($"recruit.{id}", "Recruits", CombatCatalog.GetName(id), Invitation(id),
                "Shown after the character's name, wherever this fighter appears in a new field meeting.");
        foreach (int id in CombatCatalog.NormalCombatIds.OrderBy(CombatCatalog.GetName, StringComparer.Ordinal))
            yield return new($"joined.{id}", "Join messages", CombatCatalog.GetName(id), "has joined your group!",
                "The recruitment popup places the character's name before this phrase.");
        yield return new("choice.recruit", "Choices", "Accept invitation", "Recruit.", "First answer for all new field meetings.");
        yield return new("choice.decline", "Choices", "Decline invitation", "Not now.", "Second answer. The fighter remains available.");
        for (int stars = 1; stars <= 7; stars++)
        {
            string seal = LiberationSealPlan.Name(stars);
            yield return new($"seal.{stars}.keeper", "Seals", seal + " · Keeper", "Odessa had my word. Now you have it too. Received the {seal}.",
                "When a keeper gives you this seal. Keep {seal} for its name.");
            yield return new($"seal.{stars}.chest", "Seals", seal + " · Chest", "Found {seal}.",
                "When a chest gives you this seal. Keep {seal} for its name.");
        }
        yield return new("seal.return", "Seals", "Keeper · Return visit", "Gregminster can count on us.", "After collecting the keeper's seal.");
        yield return new("seal.courier", "Seals", "Keeper · Courier", "My courier hid a seal at {location}.\nOpen the chest and come back.",
            "Keep {location} for this seed's seal chest area. The preview shows an example.");
        yield return new("seal.guardian", "Seals", "Keeper · Guardian", "Our boats need safe passage. Deal with the guardian beneath Toran Castle, then come back.", "Hint before defeating the guardian.");
        yield return new("seal.description", "Seals", "Party Items · Seals", "One of the seven seals that open the upper floor of Gregminster Castle.", "Description in Party Items.");
        yield return new("arrows.chest", "10 arrows", "Chest · 10 arrows", "Found 10 arrows.", "The keepsake pickup message.");
        yield return new("arrows.description", "10 arrows", "Party Items · 10 arrows", "A bundle of ten arrows.", "Description in Party Items.");
        yield return new("fountain.progress", "Fountain", "Seal count", "Find Odessa's seven seals\nand meet me here again.\nYou have {count} of 7.", "Keep {count} to show the current number of seals.");
        const string reminder = "\nWith all seven seals, you can\nmeet any remaining fighters\nout in the world, even if\nyou missed their first offer.";
        yield return new("fountain.open", "Fountain", "Open the palace", "Seven seals. Our friends will\ndraw the garrison away.\nThe palace stairs are yours,\nMcDohl." + reminder, "First visit with all seven seals.");
        yield return new("fountain.return", "Fountain", "After opening the palace", "The palace stair is open.\nAin Gide swore he would stand\nby the Emperor." + reminder, "Subsequent visits to the old man.");
    }
}
