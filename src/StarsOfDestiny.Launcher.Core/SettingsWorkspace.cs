using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

namespace StarsOfDestiny.Launcher.Core;

public sealed record SettingsSaveResult(string? BackupDirectory, IReadOnlyList<string> ChangedFiles);

/// <summary>Owns one optimistic snapshot of the supported configuration files.</summary>
public sealed class SettingsWorkspace
{
    // Store the last ordinary values alongside the runtime configs in the same save transaction.
    private const string InheritanceFile = "StarsOfDestiny.OpenWorld.inherited.ini";
    private const string WeaponSetting = "world.ShuffleRecruitWeaponLevels";
    private const string WeaponKey = nameof(OpenWorldOptions.ShuffleRecruitWeaponLevels);
    private const string Missing = "\0";
    private readonly Func<bool> _isGameRunning;
    private readonly Dictionary<string, Snapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IniDocument> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _loadedText = new(StringComparer.OrdinalIgnoreCase);
    private IniDocument _inheritance = IniDocument.Parse("");
    private bool Liberation => OpenWorld?.IsLiberation == true;
    private IEnumerable<SettingDefinition> CampaignRules => SettingsCatalog.All.Where(d => d.CampaignRule && (Liberation || !d.LiberationOnly) && (!Liberation || !d.SevenSealsOnly));
    // Older standalone tooling can still inspect the preview. A launch profile never reads or writes it.
    private IEnumerable<string> ManagedFiles
    {
        get
        {
            var files = SettingsCatalog.FileNames.Where(name => Campaign == null || name != SettingsCatalog.AtbFile);
            return OpenWorld is null ? files : files.Append(InheritanceFile);
        }
    }
    private IniDocument ManagedDocument(string file) => file == InheritanceFile ? _inheritance : _documents[file];
    private sealed record Snapshot(byte[]? Bytes, string Text, Encoding Encoding, byte[] Preamble);
    private sealed record Pending(string Name, string Target, string Temporary, byte[] Bytes, Snapshot Original);

    private SettingsWorkspace(string gameFolder, Func<bool> isGameRunning, OpenWorldProfile? openWorld = null, CampaignProfile? campaign = null)
    {
        GameFolder = gameFolder;
        OpenWorld = openWorld;
        Campaign = campaign;
        ConfigDirectory = campaign?.Config ?? openWorld?.ConfigDirectory ?? Path.Combine(gameFolder, "BepInEx", "config");
        _isGameRunning = isGameRunning;
        Documents = new ReadOnlyDictionary<string, IniDocument>(_documents);
        Reload();
    }

    public CampaignProfile? Campaign { get; }
    // One editable set of Shuffle options. Only the selected save profile is
    // launched. Keep the selection available to the folder buttons and spoilers
    // even before Apply, without creating a profile on a cancelled edit.
    public CampaignProfile? PlayProfile => Campaign is { Mode: PlayMode.Shuffle, PermanentDeath: false } story &&
        GetBoolean($"s{story.Game}.story.{StoryRandomizerRules.PermanentLossesKey}")
        ? story.PermanentDeathProfile() : Campaign;

    public ProfilePlugins SaveForPlay(ProfilePlugins plugins, Action? refreshExternalSettings = null, bool launch = true)
    {
        if (Campaign is null || Campaign.Root != plugins.Profile.Root)
            throw new InvalidOperationException("Select the plugins for this profile.");
        // Seven Seals pins Enabled when saving. Applying settings alone never starts the game.
        if (launch && Campaign.Randomized && OpenWorld == null)
        {
            Campaign.RequireRandomizer(Get("shared.enabled"));
            RequireUnchanged(SettingsCatalog.SharedFile);
        }
        SaveChanges(refreshExternalSettings);
        plugins.Save();
        var target = PlayProfile!;
        if (target.Root == Campaign.Root) return plugins;
        target.Initialize();
        // Only project launch settings. No recursive copy: configuration
        // subdirectories contain the actual per-save randomizer records.
        foreach (string name in ManagedFiles)
        {
            if (name == (target.Game == 1 ? SettingsCatalog.S2File : SettingsCatalog.S1File)) continue;
            string source = Path.Combine(ConfigDirectory, name);
            string destination = Path.Combine(target.Config, name);
            CampaignProfile.Plain(source);
            CampaignProfile.Plain(destination);
            RequireUnchanged(name);
            if (File.Exists(source)) OpenWorldProfile.CopyIfChanged(source, destination, OpenWorldProfile.Hash(source));
        }
        var selection = new ProfilePlugins(target);
        foreach (var choice in selection.Choices.Where(choice => choice.Installed))
            selection.Set(choice.Key, plugins.Enabled(choice.Key));
        selection.Save();
        return selection;
    }
    public static SettingsWorkspace LoadProfile(CampaignProfile profile, Func<bool>? running = null)
    {
        profile.Initialize();
        return new SettingsWorkspace(profile.GameFolder, running ?? GameIsRunning, profile.World, profile);
    }

    public string GameFolder { get; }
    public OpenWorldProfile? OpenWorld { get; }
    public string ConfigDirectory { get; }
    public IReadOnlyDictionary<string, IniDocument> Documents { get; }
    public bool IsDirty => _documents.Any(pair => pair.Value.Render() != _loadedText[pair.Key]);
    public bool IsGameRunning => _isGameRunning();

    public static SettingsWorkspace Load(string gameFolder, Func<bool>? isGameRunning = null)
    {
        if (string.IsNullOrWhiteSpace(gameFolder)) throw new ArgumentException("Select the Suikoden game folder.", nameof(gameFolder));
        string full = Path.GetFullPath(gameFolder);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("Game folder does not exist.");
        return new SettingsWorkspace(full, isGameRunning ?? GameIsRunning);
    }

    public static SettingsWorkspace LoadOpenWorld(OpenWorldProfile profile, Func<bool>? isGameRunning = null) =>
        new(profile.GameFolder, isGameRunning ?? GameIsRunning, profile);

    public void Reload()
    {
        var snapshots = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in ManagedFiles) snapshots.Add(name, Read(Path.Combine(ConfigDirectory, name)));
        _snapshots.Clear();
        _documents.Clear();
        foreach (var snapshot in snapshots)
        {
            _snapshots.Add(snapshot.Key, snapshot.Value);
            var document = IniDocument.Parse(snapshot.Value.Text);
            if (snapshot.Key == InheritanceFile) _inheritance = document;
            else _documents.Add(snapshot.Key, document);
        }
        if (OpenWorld is not null) InheritOrdinarySettings();
        Campaign?.PinMode(this);
        foreach (var pair in _documents) _loadedText[pair.Key] = pair.Value.Render();
    }

    public string Get(string id)
    {
        var setting = SettingsCatalog.Find(id);
        return ReadValue(setting, Documents[setting.FileName]);
    }

    public bool CustomDifficulty => OpenWorld is { IsLiberation: false } &&
        Get("world.Difficulty").Trim().Equals(nameof(SevenSealsDifficulty.Custom), StringComparison.OrdinalIgnoreCase);

    public bool ChallengeWeaponLock
    {
        get
        {
            if (!CustomDifficulty ||
                !bool.TryParse(Get("world.NearVanilla"), out bool nearVanilla) || nearVanilla) return false;
            string Raw(string key) => Get("world." + key);
            try
            {
                return EncounterDifficulty.IsChallenge(SettingsCatalog.ReadDifficulty(false, Raw), SettingsCatalog.ReadDifficulty(true, Raw));
            }
            catch (ArgumentException) { return false; } // A bound is still being edited. Apply validates it.
        }
    }

    private string ReadValue(SettingDefinition setting, IniDocument document)
    {
        // Seven Seals and Liberation share the catalog. Only missing Seven Seals XP
        // settings start at the native rate. Preserve every explicit multiplier.
        string fallback = setting.Id == "world.ExperienceMultiplier" && OpenWorld is { IsLiberation: false }
            ? "1" : setting.DefaultValue;
        string raw = document.Get(setting.Section, setting.Key, fallback);
        if (setting.Id == "world.AirshipMap") return SettingsCatalog.ResolveFlightMap(raw);
        if (setting.Id == WeaponSetting && OpenWorld is { IsLiberation: false })
        {
            if (ChallengeWeaponLock) return "false";
            return _inheritance.Get("SevenSeals", WeaponKey, raw);
        }
        if (setting.Id == "world.RecruitmentMode" && OpenWorld is not null && !Liberation &&
            setting.Choices!.Any(choice => choice.Equals(raw, StringComparison.OrdinalIgnoreCase)))
            return OpenWorldOptions.ForNewSevenSeals(Enum.Parse<OpenWorldRecruitmentMode>(raw, ignoreCase: true)).ToString();
        return setting.Kind == SettingKind.Seed ? SettingsCatalog.DecodeSeed(raw) : raw;
    }
    public bool GetBoolean(string id) => bool.Parse(Get(id));

    public string GenerateOpenWorldSpoiler()
    {
        if (OpenWorld is null) throw new InvalidOperationException("Select Suikoden I Open World to preview a seed.");
        string Value(string id) => SettingsCatalog.Normalize(SettingsCatalog.Find(id), Get(id));
        var features = OpenWorldFeatures.None;
        foreach (var (key, feature) in StoryRandomizerRules.FeatureKeys)
            if (GetBoolean("world." + key)) features |= feature;
        if (GetBoolean("world.ShuffleRecruits")) features |= OpenWorldFeatures.Recruits;
        if (GetBoolean("world.GasparInKaku")) features |= OpenWorldFeatures.GasparInKaku;
        var recruitment = Enum.Parse<OpenWorldRecruitmentMode>(Value("world.RecruitmentMode"));
        int experience = int.Parse(Value("world.ExperienceMultiplier"), CultureInfo.InvariantCulture);
        int potch = int.Parse(Value("world.PotchMultiplier"), CultureInfo.InvariantCulture);
        bool matchLevels = GetBoolean("world.MatchRecruitLevelsToTir");
        string Raw(string key) => Get("world." + key);
        var options = OpenWorld.IsLiberation
            ? new OpenWorldOptions(features, recruitment, experience, potchMultiplier: potch, matchRecruitLevelsToTir: matchLevels)
            : new OpenWorldOptions(features, recruitment, experience, potch, matchLevels,
                CustomDifficulty ? SettingsCatalog.ReadDifficulty(false, Raw) : EncounterDifficulty.Enemies,
                CustomDifficulty ? SettingsCatalog.ReadDifficulty(true, Raw) : EncounterDifficulty.Bosses,
                GetBoolean("world.ExpandedBossPool") ? EncounterVariety.ExpandedBosses : EncounterVariety.None,
                sevenSealsV12: true, difficulty: Enum.Parse<SevenSealsDifficulty>(Value("world.Difficulty")),
                graduatedExperience: GetBoolean("world.GraduatedExperience"), nearVanilla: CustomDifficulty && GetBoolean("world.NearVanilla"),
                extras: OpenWorldOptions.ReadExtras(key => key != nameof(CampaignExtras.MoreBosses) && GetBoolean("world." + key)));
        var profile = AvatarShuffleProfile.CreateOpenWorld(Value("s1.seed"), options.ShuffleRecruits);
        var treasure = GetBoolean("s1.chests") ? TreasureShuffleProfile.Create(profile.Seed) : null;
        if (OpenWorld.IsLiberation)
            return OpenWorldSpoiler.Write(ConfigDirectory, profile, options, treasure,
                Value("world.LiberationStart"), Value("world.LiberationFlight"), GetBoolean("world.PannuYakuta"));
        return OpenWorldSpoiler.Write(ConfigDirectory, profile, options, treasure,
            travel: GetBoolean("world.ProgressiveTravel") ? SealTravel.Progressive : SealTravel.Free,
            reusableTalisman: true, fortressLayout: true, wideTalismanPlacement: true);
    }

    public void Set(string id, string value)
    {
        var setting = SettingsCatalog.Find(id);
        StageValue(setting, SettingsCatalog.Normalize(setting, value));
    }
    // Text controls can contain an unfinished value until Apply validates it.
    public void StageValue(SettingDefinition setting, string value)
    {
        if (Campaign != null && (setting.FileName == SettingsCatalog.AtbFile || setting.Kind == SettingKind.Companions))
            throw new ArgumentException("This setting is unavailable in this profile.");
        if (setting.TrackerPreference && OpenWorld is null)
            throw new ArgumentException("Tracking is available in Suikoden I Open World campaigns.");
        if (setting.Id == WeaponSetting && OpenWorld is { IsLiberation: false })
        {
            if (ChallengeWeaponLock) return;
            _inheritance.Remove("SevenSeals", WeaponKey);
        }
        if (OpenWorld is not null && ((!setting.OpenWorldPreference && !setting.CampaignRule && !setting.SharedWithOpenWorld) || (setting.LiberationOnly && !Liberation) || (setting.SevenSealsOnly && Liberation)))
            throw new ArgumentException("This setting does not apply to Open World: " + setting.Key);
        Documents[setting.FileName].Set(setting.Section, setting.Key,
            setting.Kind == SettingKind.Seed ? value.Replace("\\", "\\\\") : value);
    }
    public void SetBoolean(string id, bool value) => Set(id, value ? "true" : "false");

    /// <summary>Retires the old global pause switch when explicitly applying launcher settings.</summary>
    public void PrepareTreasureSettingsForApply()
    {
        // A missing key already defaults to enabled. Do not create an S1 file
        // during a no-op or S2-only apply, or alter new-campaign/saved policies.
        var document = Documents[SettingsCatalog.S1File];
        if (bool.TryParse(document.Get("Treasure", "Enabled", ""), out bool enabled) && !enabled)
            document.Set("Treasure", "Enabled", "true");
    }

    public IReadOnlyList<string> Validate() => SettingsCatalog.Validate(Documents, OpenWorld is not null, Liberation);
    public string PresetSchema => OpenWorld is null ? "stars-of-destiny-settings-v1" :
        OpenWorld.IsLiberation ? "stars-of-destiny-liberation-settings-v1" : "stars-of-destiny-open-world-settings-v1";

    private int? PresetGame => Campaign?.Game ?? (OpenWorld is null ? null : 1);

    // Start with empty documents. Copying the originals would also share comments
    // and values from plugins that the launcher knows nothing about.
    public string ExportPreset(bool includeSeed = false)
    {
        var files = new Dictionary<string, IniDocument>();
        foreach (var setting in SettingsCatalog.All)
        {
            if (!ShareSetting(setting, includeSeed)) continue;
            var document = Documents[setting.FileName];
            bool campaignFile = setting.FileName is SettingsCatalog.S1File or SettingsCatalog.S2File;
            bool campaignRule = OpenWorld != null ? setting.CampaignRule : campaignFile;
            if (!campaignRule && document.Get(setting.Section, setting.Key, Missing) == Missing) continue;

            string value = ReadValue(setting, document);
            _ = SettingsCatalog.Normalize(setting, value);
            if (setting.Kind == SettingKind.Seed)
                value = document.Get(setting.Section, setting.Key, setting.DefaultValue);
            if (!files.TryGetValue(setting.FileName, out var target))
                files.Add(setting.FileName, target = IniDocument.Parse(""));
            target.Set(setting.Section, setting.Key, value);
        }
        return SerializePreset(files.ToDictionary(pair => pair.Key, pair => pair.Value.Render()));
    }

    private bool ShareSetting(SettingDefinition setting, bool includeSeed)
    {
        if (setting.Kind == SettingKind.Seed && !includeSeed) return false;
        if (OpenWorld != null)
            return SettingsCatalog.IsOpenWorldSetting(setting.FileName, setting.Section, setting.Key, Liberation);

        if (setting.TrackerPreference || setting.Section == "OpenWorld" || setting.FileName == SettingsCatalog.AtbFile ||
            setting is { Section: "Shuffle", Key: "Mode" or "Companions" }) return false;
        return PresetGame switch
        {
            1 => setting.FileName != SettingsCatalog.S2File,
            2 => setting.FileName != SettingsCatalog.S1File && setting.Id != S1ShopEquipmentOptions.SettingId,
            _ => true
        };
    }

    private string SerializePreset(Dictionary<string, string> files) =>
        JsonSerializer.Serialize(new { schema = PresetSchema, game = PresetGame, configFiles = files },
            new JsonSerializerOptions { WriteIndented = true });

    // Keep the old settings-file format available for private use.
    public string ExportConfiguration()
    {
        if (OpenWorld is null)
        {
            var standardFiles = Documents.ToDictionary(pair => pair.Key, pair => pair.Value.Render());
            foreach (string file in new[] { SettingsCatalog.S1File, SettingsCatalog.S2File })
            {
                var story = IniDocument.Parse(standardFiles[file]);
                foreach (var entry in story.Entries().Where(e => SettingsCatalog.IsRetiredSetting(file, e.Section, e.Key)).ToArray())
                    story.Remove(entry.Section, entry.Key);
                if (Campaign != null)
                {
                    story.Remove("Shuffle", "Mode");
                    story.Remove("Shuffle", "Companions");
                }
                foreach (var setting in SettingsCatalog.All.Where(s => s.FileName == file && (s.Section == StoryRandomizerRules.Section || s.Key == "ShuffleChests")))
                    story.Set(setting.Section, setting.Key, story.Get(setting.Section, setting.Key, setting.DefaultValue));
                standardFiles[file] = story.Render();
            }
            return SerializePreset(standardFiles);
        }
        var files = new Dictionary<string, string>();
        foreach (var (name, document) in _documents)
        {
            var settings = IniDocument.Parse("");
            foreach (var entry in document.Entries().Where(e => SettingsCatalog.IsOpenWorldSetting(name, e.Section, e.Key, Liberation)))
                settings.Set(entry.Section, entry.Key, entry.Value);
            foreach (var definition in CampaignRules.Where(d => d.FileName == name))
                settings.Set(definition.Section, definition.Key, definition.Kind == SettingKind.Seed
                    ? document.Get(definition.Section, definition.Key, definition.DefaultValue)
                    : ReadValue(definition, document));
            if (settings.Entries().Any()) files.Add(name, settings.Render());
        }
        return SerializePreset(files);
    }

    private static InvalidDataException InvalidPreset() =>
        new("The launcher can’t read this settings file. Choose a JSON file made with Export current… in Shuffle or Save settings… in Seven Seals.");

    private List<(string Name, IniDocument Source)> PresetFiles(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw InvalidPreset();
        try
        {
            using var preset = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 5 });
            var root = preset.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("configFiles", out var files) || files.ValueKind != JsonValueKind.Object)
                throw InvalidPreset();
            if (schema.GetString() != PresetSchema)
                throw new InvalidDataException("Choose a settings file saved for the selected campaign type.");
            // Older v1 exports can contain both games and have no game number.
            if (root.TryGetProperty("game", out var number) && number.ValueKind != JsonValueKind.Null)
            {
                if (number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out int game) || game is not (1 or 2))
                    throw InvalidPreset();
                if (PresetGame is int selected && game != selected)
                    throw new InvalidDataException("Choose a settings file for the selected game.");
            }

            // Check every file before asking whether to use a seed, including files after it.
            var result = new List<(string Name, IniDocument Source)>();
            foreach (var file in files.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String) throw InvalidPreset();
                result.Add((file.Name, IniDocument.Parse(file.Value.GetString()!)));
            }
            return result;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            // JSON errors can include private file contents, including a seed.
            throw InvalidPreset();
        }
    }

    private bool SelectedSeed(SettingDefinition setting) =>
        setting.Kind == SettingKind.Seed && (PresetGame is null || setting.Id == $"s{PresetGame}.seed");

    public bool PresetContainsSeed(string json) => PresetFiles(json).Any(file =>
        file.Source.Entries().Any(entry => SettingsCatalog.Find(file.Name, entry.Section, entry.Key,
            StringComparison.OrdinalIgnoreCase) is { } setting && SelectedSeed(setting)));

    public void StagePreset(string json, bool useSeed = false) => MergePreset(json, apply: true, useSeed);

    // Use the same migrations, mode restrictions and validation for the editor
    // as the preset picker. A preview never changes pending launcher settings.
    internal Func<string, string> PreviewPreset(string json)
    {
        var merged = MergePreset(json, apply: false, useSeed: false);
        return id =>
        {
            var setting = SettingsCatalog.Find(id);
            return ReadValue(setting, merged[setting.FileName]);
        };
    }

    private Dictionary<string, IniDocument> MergePreset(string json, bool apply, bool useSeed)
    {
        var merged = new Dictionary<string, IniDocument>(_documents, StringComparer.OrdinalIgnoreCase);
        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasSettings = false;
        bool importsWeapon = false;
        foreach (var file in PresetFiles(json))
        {
            if (OpenWorld is not null && !new[] { SettingsCatalog.S1File, SettingsCatalog.SharedFile, SettingsCatalog.FixFile }
                .Contains(file.Name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("This config file does not belong to an Open World preset.");
            // Older presets contained the whole preview configuration. Leave the archived files alone.
            if (Campaign != null && file.Name.Equals(SettingsCatalog.AtbFile, StringComparison.OrdinalIgnoreCase)) continue;
            if (!_documents.TryGetValue(file.Name, out var current) || !included.Add(file.Name))
                throw new InvalidDataException("The preset contains an unknown or repeated config file.");
            var target = IniDocument.Parse(current.Render());
            var keys = new HashSet<(string, string)>();
            foreach (var entry in file.Source.Entries())
            {
                if (SettingsCatalog.IsRetiredSetting(file.Name, entry.Section, entry.Key)) continue;
                var known = SettingsCatalog.Find(file.Name, entry.Section, entry.Key, StringComparison.OrdinalIgnoreCase);
                if (OpenWorld is not null && !SettingsCatalog.IsOpenWorldSetting(file.Name, entry.Section, entry.Key, Liberation))
                    throw new InvalidDataException("Choose a settings file that contains only options for this Open World campaign.");
                if (Campaign != null && known is { Section: "Shuffle", Key: "Mode" or "Companions" }) continue;
                string section = known?.Section ?? entry.Section;
                string key = known?.Key ?? entry.Key;
                if (known?.Id == WeaponSetting) importsWeapon = true;
                if (!keys.Add((section, key)))
                    throw new InvalidDataException("The file lists a setting twice. Save a new copy and try again.");
                // A selected seed counts even when the player chooses to keep their current seed.
                // Private copies may include extra plugin keys alongside recognized settings.
                if (known != null && (Campaign == null || ShareSetting(known, includeSeed: true))) hasSettings = true;
                if (known?.Kind == SettingKind.Seed && (!useSeed || !SelectedSeed(known))) continue;
                try { target.Set(section, key, entry.Value); }
                catch (ArgumentException) { throw InvalidPreset(); }
            }
            bool first = file.Name.Equals(SettingsCatalog.S1File, StringComparison.OrdinalIgnoreCase);
            if (!Liberation && (first || OpenWorld == null && file.Name.Equals(SettingsCatalog.S2File, StringComparison.OrdinalIgnoreCase)))
                ImportEncounterSettings(target, keys, OpenWorld != null);
            merged[file.Name] = target;
        }

        if (!hasSettings)
            throw new InvalidDataException("This file has no settings for this campaign. Choose a file saved for the selected game and mode.");
        if (Campaign is { World: null, Randomized: true } campaign &&
            included.Contains(campaign.Game == 1 ? SettingsCatalog.S1File : SettingsCatalog.S2File))
            campaign.PinMode(merged);
        var errors = SettingsCatalog.Validate(merged, OpenWorld is not null, Liberation);
        if (errors.Count != 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        if (!apply) return merged;
        string previousWeapon = _documents[SettingsCatalog.S1File].Get("OpenWorld", WeaponKey, "false");
        foreach (string name in included) _documents[name] = merged[name];
        if (importsWeapon && OpenWorld is { IsLiberation: false })
        {
            if (ChallengeWeaponLock) _documents[SettingsCatalog.S1File].Set("OpenWorld", WeaponKey, previousWeapon);
            else _inheritance.Remove("SevenSeals", WeaponKey);
        }
        return merged;
    }

    // Earlier full exports contain both complete sets of ranges and both stat switches.
    // A partial import must not change unrelated settings just because e.g. EnemyVariants
    // shares a prefix with EnemyLevelMin.
    private static void ImportEncounterSettings(IniDocument target, HashSet<(string, string)> keys, bool world)
    {
        string section = world ? "OpenWorld" : StoryRandomizerRules.Section;
        bool Imported(string key) => keys.Contains((section, key));
        string[] switches = ["ShuffleEnemyStats", "ShuffleBossStats"];
        var controls = new[] { false, true }.SelectMany(boss => EncounterDifficulty.Settings(boss)
            .Select(field => field.Key).Append(EncounterDifficulty.AdaptiveKey(boss))).ToArray();
        bool complete = controls.All(Imported) && switches.All(Imported) &&
            Imported("ExperienceMultiplier") && Imported("PotchMultiplier") &&
            StoryRandomizerRules.FeatureKeys.All(option => Imported(option.Key));
        if (complete)
        {
            // Importing a v1.0.4 preset on top of a newer one must not opt it into new rolls.
            foreach (var key in Enum.GetNames<CampaignExtras>().Skip(1))
                if (!Imported(key) && (!world || key != nameof(CampaignExtras.MoreBosses)))
                    target.Set(section, key, OpenWorldOptions.ExtraDefault(key) ? "true" : "false");
            if (!world)
                foreach (string key in new[] { "UseHeroBaseStats", "ShuffleHeroStats" })
                    if (!Imported(key)) target.Set(section, key, "false");
            if (!world && !Imported("EndgameBossScaling")) target.Set(section, "EndgameBossScaling", "false");
            if (!world && !Imported("GraduatedExperience")) target.Set(section, "GraduatedExperience", "false");
        }
        if (!controls.Any(Imported) && (world || !switches.Any(Imported))) return;
        if (!Imported("Difficulty"))
        {
            bool original = !world && complete && switches.All(key =>
                bool.TryParse(target.Get(section, key), out bool enabled) && !enabled);
            target.Set(section, "Difficulty", original ? nameof(SevenSealsDifficulty.Original) : nameof(SevenSealsDifficulty.Custom));
        }
        if (world && !Imported("NearVanilla")) target.Set(section, "NearVanilla", "false");
    }

    public SettingsSaveResult Save() => SaveChanges();

    public SettingsSaveResult SaveChanges() => SaveChanges(null);

    public SettingsSaveResult SaveChanges(Action? refreshExternalSettings)
    {
        string directory = Path.TrimEndingDirectorySeparator(ConfigDirectory).ToUpperInvariant();
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)));
        using var mutex = new Mutex(false, "StarsOfDestiny.Settings." + key);
        try
        {
            if (!mutex.WaitOne(0)) throw new IOException("Another launcher is applying settings. Retry Apply when it finishes.");
        }
        catch (AbandonedMutexException) { /* This thread now owns the mutex. Re-read the files below. */ }
        try { return SaveUnderLock(refreshExternalSettings); }
        finally { mutex.ReleaseMutex(); }
    }

    private SettingsSaveResult SaveUnderLock(Action? refreshExternalSettings)
    {
        if (IsGameRunning) throw new InvalidOperationException("Close Suikoden before applying settings.");
        Campaign?.PinMode(this);
        string[] changed = ManagedFiles.Where(name => ManagedDocument(name).Render() != _snapshots[name].Text).ToArray();
        foreach (string name in changed) RequireUnchanged(name);
        // Validate disjoint edits against the actual settings another window wrote.
        // Keep this window's staged documents available if the combination conflicts.
        bool refreshed = false;
        foreach (string name in ManagedFiles.Except(changed))
        {
            var current = Read(Path.Combine(ConfigDirectory, name));
            if (_snapshots[name].Text != current.Text)
            {
                if (name == InheritanceFile) _inheritance = IniDocument.Parse(current.Text);
                else
                {
                    _documents[name] = IniDocument.Parse(current.Text);
                    _loadedText[name] = current.Text;
                }
                refreshed = true;
            }
            _snapshots[name] = current;
        }
        if (OpenWorld is not null)
        {
            refreshed |= InheritOrdinarySettings();
            PrepareOpenWorldSettings();
            changed = ManagedFiles.Where(name => ManagedDocument(name).Render() != _snapshots[name].Text).ToArray();
        }
        if (refreshed) refreshExternalSettings?.Invoke();
        var errors = Validate();
        if (errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        if (changed.Length == 0) return new SettingsSaveResult(null, Array.Empty<string>());
        bool changesS2 = changed.Contains(SettingsCatalog.S2File, StringComparer.OrdinalIgnoreCase);
        bool requestsCtb = changed.Contains(SettingsCatalog.AtbFile, StringComparer.OrdinalIgnoreCase) && GetBoolean("ctb.Enabled");
        if (requestsCtb) GameInstallation.RequireCtbSupport(GameFolder);
        if (changesS2) GameInstallation.RequireRiouJoiningWeaponSupport(GameFolder, Get("s2.joiningWeaponLevel"));
        RequireJoiningEquipmentSupport(changed);
        Directory.CreateDirectory(ConfigDirectory);
        string transaction = Guid.NewGuid().ToString("N");
        string? backup = null;
        var pending = new List<Pending>();
        var committed = new List<Pending>();
        try
        {
            foreach (string name in changed)
            {
                Snapshot original = _snapshots[name];
                string target = Path.Combine(ConfigDirectory, name);
                string temporary = target + "." + transaction + ".tmp";
                byte[] content = original.Encoding.GetBytes(ManagedDocument(name).Render());
                byte[] bytes = original.Preamble.Concat(content).ToArray();
                var file = new Pending(name, target, temporary, bytes, original);
                pending.Add(file);
                WriteDurably(temporary, bytes);
            }
            if (IsGameRunning) throw new InvalidOperationException("Suikoden started while settings were being prepared. Close it and try again.");
            if (requestsCtb) GameInstallation.RequireCtbSupport(GameFolder);
            if (changesS2) GameInstallation.RequireRiouJoiningWeaponSupport(GameFolder, Get("s2.joiningWeaponLevel"));
            RequireJoiningEquipmentSupport(changed);
            foreach (string name in ManagedFiles) RequireUnchanged(name);
            foreach (var file in pending)
            {
                RequireUnchanged(file.Name);
                if (file.Original.Bytes is null) File.Move(file.Temporary, file.Target);
                else
                {
                    backup ??= Directory.CreateDirectory(Path.Combine(ConfigDirectory, "StarsOfDestiny.Launcher", "backups", "previous")).FullName;
                    File.Replace(file.Temporary, file.Target, Path.Combine(backup, file.Name));
                }
                committed.Add(file);
            }
            Reload();
            return new SettingsSaveResult(backup, Array.AsReadOnly(changed));
        }
        catch (Exception failure)
        {
            var rollbackErrors = new List<Exception>();
            foreach (var file in committed.AsEnumerable().Reverse())
            {
                try
                {
                    if (!File.Exists(file.Target) || !File.ReadAllBytes(file.Target).SequenceEqual(file.Bytes))
                        throw new IOException("Configuration changed during rollback: " + file.Target);
                    if (file.Original.Bytes is null) File.Delete(file.Target);
                    else
                    {
                        string restore = file.Target + "." + transaction + ".restore";
                        try { WriteDurably(restore, file.Original.Bytes); File.Move(restore, file.Target, true); }
                        finally { if (File.Exists(restore)) File.Delete(restore); }
                    }
                }
                catch (Exception error) { rollbackErrors.Add(error); }
            }
            if (rollbackErrors.Count != 0)
                throw new AggregateException("Settings could not be saved or fully restored." + (backup is null ? "" : " Previous settings are in " + backup),
                    new[] { failure }.Concat(rollbackErrors));
            throw;
        }
        finally
        {
            foreach (var file in pending) if (File.Exists(file.Temporary)) File.Delete(file.Temporary);
        }
    }

    private void RequireJoiningEquipmentSupport(string[] changed)
    {
        if (OpenWorld is not null) return; // The private runtime is validated when the launcher provisions or opens its profile.
        foreach (string name in new[] { SettingsCatalog.S1File, SettingsCatalog.S2File })
        {
            if (!changed.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            // Legacy files without this option remain untouched when editing
            // another setting. Only an explicit feature request is gated.
            string explicitPolicy = Documents[name].Get("Shuffle", "JoiningEquipment", "");
            GameInstallation.RequireJoiningEquipmentSupport(GameFolder, explicitPolicy);
        }
    }

    private void PrepareOpenWorldSettings()
    {
        var s1 = Documents[SettingsCatalog.S1File];
        s1.Set("Start", "Point", "ToranDiscovery");
        s1.Set("OpenWorld", "Objective", OpenWorld!.IsLiberation ? "liberation" : "seals");
        s1.Set("Shuffle", "Mode", "Shuffle");
        s1.Set("Shuffle", "IncludeTir", "false");
        // Save only the effective value to the game config and exported presets.
        // The launcher keeps a suppressed preference alongside its other local settings.
        if (ChallengeWeaponLock && bool.TryParse(s1.Get("OpenWorld", WeaponKey, "false"), out bool requested) && requested)
            _inheritance.Set("SevenSeals", WeaponKey, "true");
        foreach (var setting in CampaignRules.Concat(SettingsCatalog.All.Where(d => d.TrackerPreference)))
        {
            string value = ReadValue(setting, s1);
            s1.Set(setting.Section, setting.Key, setting.LiberationOnly || setting.TrackerPreference ? SettingsCatalog.Normalize(setting, value) : value);
        }
        if (!Liberation && !ChallengeWeaponLock) _inheritance.Remove("SevenSeals", WeaponKey);
        Documents[SettingsCatalog.SharedFile].Set("General", "Enabled", "true");
        // Open World applies its saved campaign multipliers itself.
        Documents[SettingsCatalog.FixFile].Set("Cheat", "ExperienceMultiplier", "1");
        Documents[SettingsCatalog.FixFile].Set("Cheat", "MoneyMultiplier", "1");
    }

    private bool InheritOrdinarySettings()
    {
        bool changed = false;
        foreach (string file in new[] { SettingsCatalog.S1File, SettingsCatalog.SharedFile, SettingsCatalog.FixFile })
        {
            var source = IniDocument.Parse(Read(Path.Combine(GameFolder, "BepInEx", "config", file)).Text);
            var target = Documents[file];
            var nativeDefaults = target.NativeDefaults();
            string prefix = file + "/";
            var keys = source.Entries().Select(e => (e.Section, e.Key)).Concat(_inheritance.Entries()
                .Where(e => e.Section.StartsWith(prefix, StringComparison.Ordinal))
                .Select(e => (Section: e.Section[prefix.Length..], e.Key))).Distinct().ToArray();
            foreach (var (section, key) in keys)
            {
                var definition = SettingsCatalog.Find(file, section, key);
                if (!(definition?.SharedWithOpenWorld ?? (file == SettingsCatalog.FixFile))) continue;
                string from = source.Get(section, key, Missing);
                string previous = _inheritance.Get(prefix + section, key, Missing);
                string local = target.Get(section, key, Missing);
                // Older builds generated native defaults even though the launcher offered no
                // controls for them. Adopt the ordinary choice and keep any customized local value.
                string baseline = previous == Missing
                    ? nativeDefaults.GetValueOrDefault((section, key), definition?.DefaultValue ?? Missing) : previous;
                if ((local == Missing || SameSettingValue(local, baseline, definition)) && !SameSettingValue(local, from, definition))
                {
                    if (from == Missing) target.Remove(section, key);
                    else target.Set(section, key, from);
                    changed = true;
                }
                if (from == previous) continue;
                if (from == Missing) _inheritance.Remove(prefix + section, key);
                else _inheritance.Set(prefix + section, key, from);
            }
        }
        return changed;
    }

    private static bool SameSettingValue(string value, string previous, SettingDefinition? definition)
    {
        if (value == previous) return true;
        if (value == Missing || previous == Missing || definition is null) return false;
        // BepInEx may rewrite e.g. a boolean's casing or a float's decimal representation.
        try { return SettingsCatalog.Normalize(definition, value) == SettingsCatalog.Normalize(definition, previous); }
        catch (ArgumentException) { return false; } // Apply presents the field's validation error.
    }

    private void RequireUnchanged(string name)
    {
        string path = Path.Combine(ConfigDirectory, name);
        byte[]? expected = _snapshots[name].Bytes;
        bool matches = expected is null ? !File.Exists(path)
            : File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(expected);
        if (!matches) throw new IOException(name + " changed since it was loaded. Reload settings before applying changes.");
    }

    private static Snapshot Read(string path)
    {
        if (!File.Exists(path)) return new Snapshot(null, "", new UTF8Encoding(false, true), Array.Empty<byte>());
        byte[] bytes = File.ReadAllBytes(path);
        Encoding encoding;
        byte[] preamble;
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) { encoding = new UTF8Encoding(false, true); preamble = new byte[] { 0xEF, 0xBB, 0xBF }; }
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) { encoding = new UnicodeEncoding(false, false, true); preamble = new byte[] { 0xFF, 0xFE }; }
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF })) { encoding = new UnicodeEncoding(true, false, true); preamble = new byte[] { 0xFE, 0xFF }; }
        else { encoding = new UTF8Encoding(false, true); preamble = Array.Empty<byte>(); }
        string text = encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
        return new Snapshot(bytes, text, encoding, preamble);
    }

    private static void WriteDurably(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }

    public static bool GameIsRunning()
    {
        var processes = Process.GetProcessesByName("Suikoden I and II HD Remaster");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}
