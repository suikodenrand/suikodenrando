using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Launcher.Core;

public sealed class ShufflePreset
{
    public string Name { get; }
    public string Description { get; }
    public bool BuiltIn => FileName == null;
    internal string? FileName { get; }
    internal IReadOnlyDictionary<string, string> Settings { get; }
    internal ShufflePreset(string name, string description, Dictionary<string, string> settings, string? file = null)
    {
        Name = name;
        Description = description;
        Settings = settings;
        FileName = file;
    }
    public override string ToString() => Name;
}

// Keep personal presets separate from the files that bind a save to its campaign.
public sealed class ShufflePresets
{
    private readonly SettingsWorkspace _workspace;
    private readonly string _directory;
    private readonly string _prefix;
    private readonly Dictionary<string, SettingDefinition> _allowed;
    private readonly List<ShufflePreset> _entries = [];
    private sealed record Stored(int Version, int Game, string Name, Dictionary<string, string> Settings);
    public IReadOnlyList<ShufflePreset> Entries => _entries.AsReadOnly();
    public int Skipped { get; private set; }
    private int Game => _workspace.Campaign!.Game;

    public ShufflePresets(SettingsWorkspace workspace)
    {
        if (workspace.Campaign is not { Mode: PlayMode.Shuffle } campaign)
            throw new ArgumentException("Choose Shuffle to use this library.");
        _workspace = workspace;
        _directory = Path.Combine(campaign.Root, "Presets");
        _prefix = $"s{Game}.";
        _allowed = SettingsCatalog.All.Where(setting =>
            setting.Id.StartsWith(_prefix, StringComparison.Ordinal) &&
            setting.Key is not ("Seed" or "Mode" or "Companions") && setting.Id != "s1.treasureEnabled" ||
            setting.FileName == SettingsCatalog.SharedFile && setting.Key != "Enabled" ||
            setting.Id is EquipmentLockOptions.SettingId or EquipmentLockOptions.UnrestrictedId ||
            Game == 1 && setting.Id == S1ShopEquipmentOptions.SettingId ||
            setting.FileName == SettingsCatalog.FixFile && setting.Section == "Cheat")
            .ToDictionary(setting => setting.Id, StringComparer.Ordinal);
        Add("Characters only", "Shuffle the cast. Keep native encounters, enemy stats, rewards and treasure.", "Original");
        Add("Treasure hunt", "Shuffle the cast, chests, drops and shops. Enemy formations and levels stay native.",
            "Original", "chests", "story.ShuffleEnemyDrops", "story.ShuffleItemShops", "story.ShuffleEquipmentShops");
        Add("New encounters", "Shuffle ordinary formations and bosses. Keep normal rewards and skip stronger variants.",
            "Original", "story.ShuffleEnemies", "story.ShuffleBosses");
        Add("Veteran journey", "Hard difficulty with tougher enemy variants and shuffled chests. Bosses stay in place.",
            "Hard", "chests", "story.EnemyVariants");
        Add("Expert challenge", "Shuffle enemies and bosses with stronger variants, the expanded boss pool and late-game scaling.",
            "Expert", "story.ShuffleEnemies", "story.ShuffleBosses", "story.MoreBosses", "story.EnemyVariants",
            "story.BossVariants", "story.EndgameBossScaling");
        Reload();
    }

    private void Add(string name, string description, string difficulty, params string[] switches)
    {
        var values = _allowed.Values.Where(d => d.Id.StartsWith(_prefix, StringComparison.Ordinal) &&
            d.Section is "StoryRandomizer" or "Shuffle" or "Treasure" or "Start" or "Battle" ||
            d.FileName == SettingsCatalog.FixFile && (d.Key.EndsWith("Multiplier", StringComparison.Ordinal) ||
                d.Key is "RecoverHpAfterBattle" or "RecoverMpAfterBattle"))
            .ToDictionary(d => d.Id, d => d.DefaultValue);
        values[_prefix + "story.Difficulty"] = difficulty;
        values[_prefix + "joiningWeaponLevel"] = "MatchRole";
        foreach (string id in switches) values[_prefix + id] = "true";
        _entries.Add(new(name, description, values));
    }

    private static string CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 48 || name.Any(char.IsControl))
            throw new InvalidDataException("Enter a preset name of 1 to 48 characters.");
        return name.Trim();
    }

    private void Reload()
    {
        _entries.RemoveAll(e => !e.BuiltIn);
        Skipped = 0;
        CampaignProfile.Plain(_directory);
        if (!Directory.Exists(_directory)) return;
        var saved = new List<ShufflePreset>();
        foreach (string file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) continue;
            try
            {
                CampaignProfile.Plain(file);
                if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException();
                var preset = JsonSerializer.Deserialize<Stored>(File.ReadAllBytes(file));
                if (preset is not { Version: 1, Settings.Count: > 0 } || preset.Game != Game ||
                    preset.Settings.Any(pair => !_allowed.ContainsKey(pair.Key) || pair.Value == null || pair.Value.Any(char.IsControl)))
                    throw new InvalidDataException();
                string name = CheckName(preset.Name);
                foreach (var pair in preset.Settings) _ = SettingsCatalog.Normalize(_allowed[pair.Key], pair.Value);
                preset.Settings.TryAdd(_prefix + "story.VariantAbilities", "true");
                saved.Add(new(name, "Your saved Shuffle, battle and launcher settings for this game.", preset.Settings, file));
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or FormatException)
            { Skipped++; }
        }
        _entries.AddRange(saved.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase));
    }

    private void Require(ShufflePreset preset, bool personal = false)
    {
        if (!_entries.Contains(preset) || personal && preset.BuiltIn) throw new InvalidOperationException("Choose a valid preset.");
    }

    public string Summary(ShufflePreset preset)
    {
        Require(preset);
        string Value(string suffix) => preset.Settings.GetValueOrDefault(_prefix + suffix, "—");
        string On(string suffix) => Value("story." + suffix).Equals("true", StringComparison.OrdinalIgnoreCase) ? "On" : "Off";
        var difficulty = Value("story.Difficulty");
        var scaling = difficulty == "Custom" ? "Custom ranges" : On("EndgameBossScaling");
        return $"{difficulty}   ·   {Value("story.ExperienceMultiplier")}× XP   ·   {Value("story.PotchMultiplier")}× potch\r\n" +
            $"Enemy shuffle    {On("ShuffleEnemies")}     /     Boss shuffle    {On("ShuffleBosses")}\r\n" +
            $"Endgame boss scaling    {scaling}";
    }

    public SaveBindingEditor.Core.RebuildPreset ForRebuild(ShufflePreset? preset = null)
    {
        return new(Game, preset == null ? _workspace.Get : _workspace.PreviewPreset(ImportJson(preset)));
    }

    public IEnumerable<string> Changes(ShufflePreset preset, SaveBindingEditor.Core.RebuildPreset? excludeBound = null)
    {
        Require(preset);
        static string Display(string text) => bool.TryParse(text, out bool enabled)
            ? enabled ? "On" : "Off" : Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " ");
        foreach (var pair in preset.Settings)
        {
            if (excludeBound?.Contains(pair.Key) == true) continue;
            string current = _workspace.Get(pair.Key);
            if (!string.Equals(current, pair.Value, StringComparison.OrdinalIgnoreCase))
            {
                var definition = _allowed[pair.Key];
                string scope = definition.FileName == SettingsCatalog.FixFile ? "Fix · " : "";
                yield return $"{scope}{Display(definition.Key)}    {Display(current)} → {Display(pair.Value)}";
            }
        }
    }

    public void Stage(ShufflePreset preset) => _workspace.StagePreset(ImportJson(preset));

    public void Stage(ShufflePreset preset, SaveBindingEditor.Core.RebuildPreset copy)
    {
        if (copy.Game != Game) throw new ArgumentException("Choose settings for the same game.");
        Stage(preset);
        _workspace.SetBoolean(_prefix + "story.UseHeroBaseStats", copy.UseHeroBaseStats);
        _workspace.SetBoolean(_prefix + "story.ShuffleHeroStats", copy.ShuffleHeroStats);
    }

    private string ImportJson(ShufflePreset preset)
    {
        Require(preset);
        var files = new Dictionary<string, IniDocument>();
        foreach (var pair in preset.Settings)
        {
            var def = _allowed[pair.Key];
            // Story imports need complete ranges and switches. Leave unrelated implicit
            // defaults implicit, especially joining equipment on older installations.
            if (def.Section != "StoryRandomizer" &&
                string.Equals(_workspace.Get(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase)) continue;
            if (!files.TryGetValue(def.FileName, out var ini)) files[def.FileName] = ini = IniDocument.Parse("");
            ini.Set(def.Section, def.Key, SettingsCatalog.Normalize(def, pair.Value));
        }
        // StagePreset validates the complete merged configuration before swapping any document.
        return JsonSerializer.Serialize(new
        {
            schema = _workspace.PresetSchema,
            configFiles = files.ToDictionary(pair => pair.Key, pair => pair.Value.Render())
        });
    }

    public ShufflePreset Save(string name, ShufflePreset? replace = null)
    {
        if (replace != null) Require(replace, true);
        name = CheckName(name);
        if (_entries.Any(e => e != replace && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("That name is already in the list. Use a different name or update a personal preset.");
        var errors = _workspace.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        var data = new Stored(1, Game, name, _allowed.ToDictionary(p => p.Key, p => SettingsCatalog.Normalize(p.Value, _workspace.Get(p.Key))));
        string path = replace?.FileName ?? Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
        CampaignProfile.Plain(_directory);
        CampaignProfile.Plain(path);
        Directory.CreateDirectory(_directory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, data, new JsonSerializerOptions { WriteIndented = true });
            File.Move(temp, path, replace != null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        Reload();
        return _entries.Single(item => item.FileName == path);
    }

    public void Delete(ShufflePreset preset)
    {
        Require(preset, true);
        CampaignProfile.Plain(_directory);
        CampaignProfile.Plain(preset.FileName!);
        File.Delete(preset.FileName!);
        Reload();
    }
}
