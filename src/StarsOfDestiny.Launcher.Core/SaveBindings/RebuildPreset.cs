using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;

namespace SaveBindingEditor.Core;

// The editor freezes the campaign settings at preview time. The launcher can
// change or delete a personal preset without invalidating a backup.
public sealed class RebuildPreset
{
    private readonly Dictionary<string, string> _values;
    public int Game { get; }
    internal Dictionary<string, string> Snapshot() => new(_values, StringComparer.Ordinal);
    internal bool Contains(string id) => _values.ContainsKey(id);

    private static IEnumerable<SettingDefinition> Fields(int game) =>
        SettingsCatalog.All.Where(d => d.Id.StartsWith($"s{game}.", StringComparison.Ordinal) &&
            (d.Section == StoryRandomizerRules.Section ||
            d.Id is "s1.chests" or "s2.chests" or "s1.joiningWeaponLevel" or "s2.joiningWeaponLevel"
                or "s1.joiningEquipment" or "s2.joiningEquipment" or "s1.includeHero" or "s2.includeHero"));

    internal RebuildPreset(int game, Func<string, string> read)
    {
        Game = game;
        _values = Fields(game).ToDictionary(d => d.Id, d => SettingsCatalog.Normalize(d, read(d.Id)), StringComparer.Ordinal);
        if (PermanentDeath) _values[$"s{game}.includeHero"] = "false";
    }

    public bool PermanentDeath => bool.Parse(_values[$"s{Game}.story.{StoryRandomizerRules.PermanentLossesKey}"]);

    internal static RebuildPreset? Restore(BindingGame game, Dictionary<string, string>? snapshot)
    {
        if (snapshot is null) return null;
        int number = game == BindingGame.SuikodenI ? 1 : 2;
        string[] fields = Fields(number).Select(d => d.Id).ToArray();
        if (snapshot.Count != fields.Length || fields.Any(key => !snapshot.TryGetValue(key, out string? value) ||
            string.IsNullOrEmpty(value) || value.Length > 128 || value.Any(char.IsControl)))
            throw new InvalidDataException("The backup has incomplete or unsupported Shuffle settings.");
        return new RebuildPreset(number, id => snapshot[id]);
    }

    internal ShuffleSpoilerInput Resolve(BindingGame game, string seed)
    {
        if ((Game == 1 ? BindingGame.SuikodenI : BindingGame.SuikodenII) != game)
            throw new InvalidDataException("Choose a Shuffle preset for the same game as the source save.");
        return ShuffleSpoilerSource.Preview(Game, id => id == $"s{Game}.seed" ? seed :
            id == $"s{Game}.start" ? "Opening" : _values[id]);
    }
}
