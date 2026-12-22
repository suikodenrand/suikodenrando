using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Launcher.Core;

public sealed record PluginChoice(string Key, string Name, string Description, bool Installed = true);

// Each top-level plugin directory is one unit, including its support libraries.
// Never switch a plugin in the common Steam installation to change a profile.
public sealed class ProfilePlugins
{
    private const string Fix = "Suikoden_Fix.dll", Music = "StarsOfDestinyMusic", Pk = "PKCore.dll";
    private const string Battle = "SuikodenRandomizer.S1BattlePreview.dll";
    private const string Atlas = "ShuffleAnimations.dll", ForcedFlik = "FlikRunPreview.dll";
    private readonly HashSet<string> _off = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _file;
    private string _saved;
    private string _original;
    private string Source => Path.Combine(Profile.GameFolder, "BepInEx", "plugins");
    public CampaignProfile Profile { get; }
    public IReadOnlyList<PluginChoice> Choices { get; }
    public bool IsDirty => Render() != _saved;
    public bool Enabled(string key) => Profile.Mode != PlayMode.Vanilla && !key.Equals(Battle, StringComparison.OrdinalIgnoreCase) && !_off.Contains(key);
    internal bool UseFix => Enabled(Fix) && _files.ContainsKey(Fix);
    internal static bool? EquipmentUnlockPreference(string config)
    {
        string path = Path.Combine(config, EquipmentLockOptions.FileName);
        CampaignProfile.Plain(path);
        if (!File.Exists(path)) return null;
        string value = IniDocument.Parse(File.ReadAllText(path)).Get(EquipmentLockOptions.Section, EquipmentLockOptions.Key);
        return value.Length == 0 ? null : bool.Parse(value);
    }

    private bool ShopEquipmentEnabled()
    {
        if (Profile.Game != 1 || Profile.Mode != PlayMode.PluginsOnly) return false;
        string path = Path.Combine(Profile.Config, EquipmentLockOptions.FileName);
        CampaignProfile.Plain(path);
        if (!File.Exists(path)) return S1ShopEquipmentOptions.DefaultEnabled;
        return bool.Parse(IniDocument.Parse(File.ReadAllText(path))
            .Get(EquipmentLockOptions.Section, S1ShopEquipmentOptions.Key, S1ShopEquipmentOptions.DefaultEnabled ? "true" : "false"));
    }

    private bool UnrestrictedEquipmentEnabled()
    {
        if (Profile.Mode != PlayMode.Shuffle) return false;
        string path = Path.Combine(Profile.Config, EquipmentLockOptions.FileName);
        CampaignProfile.Plain(path);
        return File.Exists(path) && bool.Parse(IniDocument.Parse(File.ReadAllText(path))
            .Get(EquipmentLockOptions.Section, EquipmentLockOptions.UnrestrictedKey, "false"));
    }

    public ProfilePlugins(CampaignProfile profile)
    {
        Profile = profile;
        _file = Path.Combine(profile.Root, "plugins.json");
        CampaignProfile.Plain(_file);
        _original = File.Exists(_file) ? File.ReadAllText(_file) : "";
        if (_original.Length > 0) _off.UnionWith(JsonSerializer.Deserialize<string[]>(_original) ?? throw new InvalidDataException("Invalid plugin preferences."));
        _saved = Render();
        if (profile.Mode != PlayMode.Vanilla && Directory.Exists(Source)) Discover();
        if (profile.Mode != PlayMode.Shuffle) _files.Remove(Atlas);
        List<PluginChoice> choices = new();
        Add(Music, "Music Manager", "Play replacements from your music library.");
        Add(Pk, "PKCore", "Load your PKCore mods and game resources.");
        Add(Fix, "Suikoden Fix", "Use display, audio and quality-of-life fixes.");
        if (_files.ContainsKey(Atlas))
        {
            bool hasFlikPreview = _files.ContainsKey(ForcedFlik);
            const string description = "Use your shuffled heroes for movement and story scenes.";
            Add(Atlas, "Shuffle Animations", hasFlikPreview ? description + " Takes priority over FlikRunPreview." : description);
            if (hasFlikPreview)
                Add(ForcedFlik, "FlikRunPreview", "Forces Flik. Only runs when Shuffle Animations is off.");
        }
        foreach (string key in _files.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            if (!choices.Any(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
                Add(key, Path.GetFileNameWithoutExtension(key), "Installed in BepInEx/plugins/" + key);
        Choices = choices;
        void Add(string key, string name, string description) => choices.Add(new PluginChoice(key, name, description, _files.ContainsKey(key)));
    }

    private static readonly EnumerationOptions Tree = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
    private void Discover()
    {
        CampaignProfile.Plain(Source);
        foreach (string dll in Directory.EnumerateFiles(Source, "*.dll"))
        {
            CampaignProfile.Plain(dll);
            string name = Path.GetFileName(dll);
            if (name.StartsWith("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase)) continue;
            _files[name] = new[] { dll };
        }
        foreach (var folder in new DirectoryInfo(Source).EnumerateDirectories())
        {
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0 ||
                folder.Name.Equals("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase) ||
                folder.Name.Equals("CTBAssets", StringComparison.OrdinalIgnoreCase)) continue;
            var dlls = folder.GetFiles("*.dll", Tree);
            if (dlls.Length == 0 || dlls.Any(f => f.Name.StartsWith("SuikodenRandomizer.", StringComparison.OrdinalIgnoreCase))) continue;
            string key = dlls.Any(f => f.Name.Equals(Fix, StringComparison.OrdinalIgnoreCase)) ? Fix :
                dlls.Any(f => f.Name.Equals(Pk, StringComparison.OrdinalIgnoreCase)) ? Pk :
                dlls.Any(f => f.Name.Equals("StarsOfDestiny.Music.Plugin.dll", StringComparison.OrdinalIgnoreCase)) ? Music : folder.Name;
            if (!_files.TryAdd(key, Directory.GetFiles(folder.FullName, "*", Tree)))
                throw new InvalidDataException("Multiple copies of " + key + " were found in the main plugin folder.");
        }
    }

    public void Set(string key, bool enabled)
    {
        if (!_files.ContainsKey(key)) throw new ArgumentException("Select an installed plugin.");
        if (enabled) _off.Remove(key);
        else _off.Add(key);
    }
    private string Render() => JsonSerializer.Serialize(_off.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

    private void CheckCurrent()
    {
        CampaignProfile.Plain(_file);
        if ((File.Exists(_file) ? File.ReadAllText(_file) : "") != _original)
            throw new IOException("The plugin list changed in another window. Reload this profile first.");
    }

    public void Save()
    {
        if (Profile.Mode == PlayMode.Vanilla) return;
        Profile.Initialize();
        CheckCurrent();
        if (!IsDirty && File.Exists(_file)) return;
        if (SettingsWorkspace.GameIsRunning()) throw new InvalidOperationException("Close Suikoden before changing plugins.");
        string value = Render();
        OpenWorldProfile.WriteReceipt(_file, value);
        _saved = _original = value;
    }

    internal void PrepareStandalone()
    {
        string normal = Path.Combine(Profile.GameFolder, "BepInEx");
        string target = Profile.Loader;
        if (!File.Exists(Path.Combine(normal, "core", "BepInEx.Unity.IL2CPP.dll")) ||
            !File.Exists(Path.Combine(Profile.GameFolder, "winhttp.dll")) ||
            !File.Exists(Path.Combine(Profile.GameFolder, "dotnet", "coreclr.dll")))
            throw new FileNotFoundException("Install the Stars of Destiny loader before launching a modded profile.");
        foreach (string part in new[] { "core", "interop", "unity-libs" })
        {
            string directory = Path.Combine(normal, part);
            if (!Directory.Exists(directory)) continue;
            CampaignProfile.Plain(directory);
            foreach (string file in Directory.EnumerateFiles(directory, "*", Tree))
            {
                string destination = Path.Combine(target, Path.GetRelativePath(normal, file));
                CampaignProfile.Plain(destination);
                OpenWorldProfile.CopyIfChanged(file, destination);
            }
        }
        string host = Path.Combine(target, "plugins", "SuikodenRandomizer");
        bool? unlockPreference = EquipmentUnlockPreference(Profile.Config);
        bool unlockEquipment = unlockPreference ?? EquipmentLockOptions.DefaultEnabled;
        bool shopEquipment = ShopEquipmentEnabled();
        if (Profile.Randomized || unlockEquipment || shopEquipment)
        {
            string[] installed = Directory.Exists(Source) ? Directory.GetFiles(Source, "SuikodenRandomizer.dll", Tree) : [];
            string? payload = installed.Length == 1 ? Path.GetDirectoryName(installed[0]) : null;
            string hint = OpenWorldSelection.PortableHintPath(AppContext.BaseDirectory);
            string bundle = Path.Combine(Path.GetDirectoryName(hint)!, "OpenWorldRuntime");
            if (File.Exists(hint) && Directory.Exists(bundle)) payload = bundle;
            if (unlockPreference is null)
                unlockEquipment = unlockEquipment && payload is not null && SupportsEquipmentUnlock(payload);
            shopEquipment = shopEquipment && payload is not null
                && File.Exists(Path.Combine(payload, "SuikodenRandomizer.dll"))
                && OpenWorldProfile.HasType(Path.Combine(payload, "SuikodenRandomizer.dll"), "SuikodenRandomizer.Unified", "S1ShopEquipment");
            if (Profile.Randomized || unlockEquipment || shopEquipment)
            {
                if (payload == null) throw new IOException("Install one copy of the combined Stars of Destiny runtime.");
                OpenWorldProfile.CheckPayload(payload);
                if (Profile.Randomized) RequireSaveSupport(payload);
                if (Profile is { PermanentDeath: true, Game: 1 } &&
                    !OpenWorldProfile.HasType(Path.Combine(payload, "SuikodenRandomizer.dll"),
                        "SuikodenRandomizer.AvatarPlugin", "ToranStoryStart"))
                    throw new InvalidDataException("This game plugin lacks the Toran Castle start. Update the launcher and game plugin together.");
                if (unlockEquipment) RequireEquipmentLockSupport(payload);
                if (UnrestrictedEquipmentEnabled() &&
                    !OpenWorldProfile.HasType(Path.Combine(payload, "SuikodenRandomizer.dll"),
                        "SuikodenRandomizer.Unified", "UnrestrictedEquipment"))
                    throw new InvalidDataException("Update the game plugin to use Unlock all gear and rune slots.");
                foreach (string name in OpenWorldProfile.Payload)
                {
                    string source = Path.Combine(payload, name);
                    CampaignProfile.Plain(Path.Combine(host, name));
                    OpenWorldProfile.CopyIfChanged(source, Path.Combine(host, name), OpenWorldProfile.Hash(source));
                }
            }
        }
        Sync(keepQualityOfLifeRuntime: unlockEquipment || shopEquipment);
    }

    internal static void RequireSaveSupport(string path)
    {
        if (!OpenWorldProfile.HasType(Path.Combine(path, "SuikodenRandomizer.dll"), "SuikodenRandomizer.AvatarPlugin", "ProfileSaveDirectory"))
            throw new InvalidDataException("This runtime cannot isolate profile saves. Update the launcher and game plugin together.");
    }

    internal static void RequireEquipmentLockSupport(string payload)
    {
        if (!SupportsEquipmentUnlock(payload))
            throw new InvalidDataException("This runtime cannot unlock character equipment and runes. Update the launcher and game plugin together.");
    }

    private static bool SupportsEquipmentUnlock(string payload)
    {
        string host = Path.Combine(payload, "SuikodenRandomizer.dll");
        return File.Exists(host) && OpenWorldProfile.HasType(host, "SuikodenRandomizer.Unified", "CharacterEquipmentLocks");
    }

    internal void Sync(bool keepQualityOfLifeRuntime = false)
    {
        // Preparing the runtime may have taken a while since Save().
        CheckCurrent();
        string root = Path.Combine(Profile.Loader, "plugins");
        CampaignProfile.Plain(root);
        Directory.CreateDirectory(root);
        var selected = _files.Where(pair => Enabled(pair.Key));
        // Both previews are opt-out plugins. Keep the old choice and source
        // intact, but never load the conflicting forced actor in this profile.
        if (_files.ContainsKey(Atlas) && Enabled(Atlas))
            selected = selected.Where(pair => !pair.Key.Equals(ForcedFlik, StringComparison.OrdinalIgnoreCase));
        var desired = selected.SelectMany(pair => pair.Value)
            .ToDictionary(path => Path.GetRelativePath(Source, path), path => path, StringComparer.OrdinalIgnoreCase);
        string record = Path.Combine(Profile.Loader, "managed-plugins.json");
        CampaignProfile.Plain(record);
        var old = File.Exists(record) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(record))! : new();
        var next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(root, "*", Tree))
        {
            string relative = Path.GetRelativePath(root, file);
            if (desired.ContainsKey(relative)) continue;
            if (relative.StartsWith("SuikodenRandomizer" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                if (Profile.Randomized && !Path.GetFileName(file).Equals(Battle, StringComparison.OrdinalIgnoreCase)) continue;
                if (keepQualityOfLifeRuntime && OpenWorldProfile.Payload.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
                    && Path.GetDirectoryName(relative) == "SuikodenRandomizer") continue;
            }
            if (!old.ContainsKey(relative) && !relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            // Keep discontinued and locally edited extras recoverable outside the loader's search path.
            Preserve(file, relative);
        }
        foreach (var (relative, source) in desired)
        {
            string target = Path.Combine(root, relative);
            CampaignProfile.Plain(target);
            CampaignProfile.Plain(source);
            string hash = OpenWorldProfile.Hash(source);
            if (File.Exists(target) && OpenWorldProfile.Hash(target) is string current && current != hash && old.GetValueOrDefault(relative) != current)
                Preserve(target, relative);
            OpenWorldProfile.CopyIfChanged(source, target, hash);
            next[relative] = hash;
        }
        OpenWorldProfile.WriteReceipt(record, JsonSerializer.Serialize(next));

        void Preserve(string source, string relative)
        {
            string archive = Path.Combine(Profile.Root, "Disabled plugins", OpenWorldProfile.Hash(source), relative);
            CampaignProfile.Plain(archive);
            Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
            if (File.Exists(archive) && OpenWorldProfile.Hash(archive) != OpenWorldProfile.Hash(source))
                throw new IOException("A preserved plugin changed. Check " + archive);
            File.Move(source, archive, true);
        }
    }
}
