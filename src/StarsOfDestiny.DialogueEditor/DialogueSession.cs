using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using StarsOfDestiny.Dialogue;

namespace StarsOfDestiny.DialogueEditor;

// Keep a separate draft so switching characters, searching and importing never write a live profile.
internal sealed class DialogueSession
{
    private readonly Dictionary<string, string> _draft;
    private Dictionary<string, string> _saved;
    private string? _fingerprint;
    internal string FileName { get; }
    internal int ChangedCount => _saved.Keys.Union(_draft.Keys).Count(key => _saved.GetValueOrDefault(key) != _draft.GetValueOrDefault(key));
    internal int CustomCount => OpenWorldDialogue.Entries.Count(IsCustom);
    internal bool IsCustom(DialogueEntry entry) => _draft.ContainsKey(entry.Key);
    internal string TextFor(DialogueEntry entry) => _draft.GetValueOrDefault(entry.Key, entry.DefaultText);
    internal string? Error(DialogueEntry entry) => IsCustom(entry) ? OpenWorldDialogue.Validate(entry.Key, TextFor(entry)) : null;
    internal DialogueEntry? FirstInvalid => OpenWorldDialogue.Entries.FirstOrDefault(entry => Error(entry) != null);

    internal DialogueSession(string fileName)
    {
        FileName = Path.GetFullPath(fileName);
        _saved = File.Exists(FileName) ? OpenWorldDialogue.Load(FileName) : new(StringComparer.Ordinal);
        _draft = new(_saved, StringComparer.Ordinal);
        _fingerprint = Fingerprint();
    }

    internal IEnumerable<DialogueEntry> Filter(string search, string? category, bool customOnly)
    {
        search = search.Trim();
        return OpenWorldDialogue.Entries.Where(e =>
            (category == null || category == e.Category) &&
            (!customOnly || IsCustom(e)) &&
            (e.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                e.Key.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                e.Category.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                TextFor(e).Contains(search, StringComparison.OrdinalIgnoreCase)));
    }

    internal void Update(DialogueEntry entry, string text)
    {
        var value = text.ReplaceLineEndings("\n");
        if (entry.DefaultText == value) Reset(entry);
        else _draft[entry.Key] = value;
    }

    internal void Reset(DialogueEntry entry) => _draft.Remove(entry.Key);

    internal void Import(string path)
    {
        var incoming = OpenWorldDialogue.Load(path);
        foreach (var (key, value) in incoming) _draft[key] = value;
    }

    internal void Export(string path)
    {
        if (Path.GetFullPath(path).Equals(FileName, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a separate file to export. Use Save changes to update the Open World profile.");
        Write(path);
    }

    internal void Save()
    {
        if (_fingerprint != Fingerprint())
            throw new IOException("The dialogue file changed outside this window. Export your edits to another file, then reopen the editor.");
        Write(FileName);
        _saved = new(_draft, StringComparer.Ordinal);
        _fingerprint = Fingerprint();
    }

    private string? Fingerprint()
    {
        if (!File.Exists(FileName)) return null;
        using var stream = File.OpenRead(FileName);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private void Write(string path)
    {
        if (FirstInvalid is { } entry) throw new InvalidDataException($"{entry.Name} — {Error(entry)}");
        OpenWorldDialogue.Save(path, _draft);
    }
}
