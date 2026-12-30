using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Launcher.Core;

public enum PlayMode { Shuffle, FixedRoster, RandomRoster, Nuzlocke, OpenWorld, PluginsOnly, Vanilla, Liberation }

// A profile is a game-shaped directory. The original Steam installation supplies
// the loader and plug-ins, while the game's own serializer owns Save/<account>.
public sealed class CampaignProfile
{
    public const string Marker = "StarsOfDestiny.profile";
    public string GameFolder { get; }
    public int Game { get; }
    public PlayMode Mode { get; }
    public string GameName => Game == 1 ? "Suikoden I" : "Suikoden II";
    public bool PermanentDeath { get; }
    public string Id => (Game == 1 ? "s1" : "s2") + "/" + (PermanentDeath ? "PermanentDeath" : Mode.ToString());
    public string Root { get; }
    public string Loader => Path.Combine(Root, "BepInEx");
    public string Config => Path.Combine(Loader, "config");
    public string Saves => Path.Combine(Randomized ? Root : GameFolder, "Save");
    public bool Randomized => Mode is not (PlayMode.Vanilla or PlayMode.PluginsOnly);
    public OpenWorldProfile? World { get; }
    public string Label => PermanentDeath ? "Permanent Death" : Title(Mode);
    public static bool IsWorldMode(PlayMode mode) => mode is PlayMode.OpenWorld or PlayMode.Liberation;
    // Keep the old enum values and titles for identifying archived profiles during migration.
    public static bool Offered(int game, PlayMode mode) =>
        mode is PlayMode.Shuffle or PlayMode.PluginsOnly or PlayMode.Vanilla ||
        game == 1 && mode == PlayMode.OpenWorld;
    public static string Title(PlayMode mode) => mode switch
    {
        PlayMode.FixedRoster => "Fixed Roster",
        PlayMode.RandomRoster => "Random Roster",
        PlayMode.OpenWorld => "Open World · Seven Seals",
        PlayMode.Liberation => "Liberation Campaign",
        PlayMode.PluginsOnly => "Plugins Only",
        _ => mode.ToString()
    };

    // A separate loader also separates automatic saves, quicksaves, backups and
    // all seed/party bindings. Never import a normal or legacy save into it.
    public CampaignProfile PermanentDeathProfile() => Mode == PlayMode.Shuffle
        ? new CampaignProfile(GameFolder, Game, Mode, null, true)
        : throw new InvalidOperationException("Permanent Death requires Shuffle.");

    public CampaignProfile(string folder, int game, PlayMode mode, string? customWorld = null)
        : this(folder, game, mode, customWorld, false) { }

    private CampaignProfile(string folder, int game, PlayMode mode, string? customWorld, bool permanentDeath)
    {
        if (game is not (1 or 2) || !Enum.IsDefined(mode) || (IsWorldMode(mode) && game != 1))
            throw new ArgumentException("This game does not support that campaign.");
        GameFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        Game = game;
        Mode = mode;
        PermanentDeath = permanentDeath;
        if (IsWorldMode(mode))
            World = new OpenWorldProfile(GameFolder, string.IsNullOrWhiteSpace(customWorld) ? null : customWorld, mode == PlayMode.Liberation);
        Root = World == null ? Path.Combine(GameFolder, "StarsOfDestiny", GameName, Label) : Path.GetDirectoryName(World.Root)!;
        if (Root.Equals(GameFolder, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Select an isolated profile.");
    }

    public static void CreateFolders(string gameFolder)
    {
        if (!File.Exists(Path.Combine(gameFolder, GameInstallation.GameExeName))) throw new DirectoryNotFoundException("Select the game folder first.");
        foreach (int game in new[] { 1, 2 })
            foreach (PlayMode mode in Enum.GetValues<PlayMode>())
            {
                if (mode == PlayMode.Vanilla || !Offered(game, mode)) continue;
                var profile = new CampaignProfile(gameFolder, game, mode);
                Plain(profile.Config);
                Directory.CreateDirectory(profile.Config);
                if (profile.Randomized)
                {
                    Plain(profile.Saves);
                    Directory.CreateDirectory(profile.Saves);
                }
            }
    }

    internal static void Plain(string path)
    {
        for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
        {
            if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot use a linked profile path. " + p);
        }
    }

    internal static void CopyNew(string source, string target)
    {
        if (!File.Exists(source) || File.Exists(target)) return;
        Plain(source);
        Plain(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.Copy(source, temp); File.Move(temp, target); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Initialize()
    {
        if (Mode == PlayMode.Vanilla) return;
        Plain(Config);
        Plain(Saves);
        string stamp = Path.Combine(Loader, Marker);
        Plain(stamp);
        if (File.Exists(stamp))
        {
            if (File.ReadAllText(stamp) != Id) throw new IOException("The selected folder belongs to a different campaign.");
            return;
        }
        if (SettingsWorkspace.GameIsRunning()) throw new InvalidOperationException("Close Suikoden before importing a profile for the first time.");
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())));
        using var gate = new Mutex(false, "StarsOfDestiny.Import." + key);
        try { if (!gate.WaitOne(TimeSpan.FromSeconds(20))) throw new IOException("Another launcher is importing the campaign."); }
        catch (AbandonedMutexException) { }
        try
        {
            if (File.Exists(stamp))
            {
                if (File.ReadAllText(stamp) != Id) throw new IOException("Profile identity changed.");
                return;
            }
            Directory.CreateDirectory(Config);
            if (Randomized) Directory.CreateDirectory(Saves);
            string ordinary = Path.Combine(GameFolder, "BepInEx", "config");
            if (World != null)
            {
                string legacy = Path.Combine(GameFolder, "StarsOfDestiny", "OpenWorld", "BepInEx", "config");
                if (Mode == PlayMode.OpenWorld && !World.IsCustom && Directory.Exists(legacy)) LegacyCampaignImport.CopyWorldConfig(legacy, Config);
            }
            if (Directory.Exists(ordinary))
            {
                foreach (string file in Directory.EnumerateFiles(ordinary, "*.cfg"))
                {
                    string name = Path.GetFileName(file);
                    if ((name == SettingsCatalog.S1File && (Game != 1 || World != null || !Randomized)) ||
                        (name == SettingsCatalog.S2File && (Game != 2 || !Randomized)) ||
                        name.Equals(SettingsCatalog.AtbFile, StringComparison.OrdinalIgnoreCase) ||
                        name.Equals(EquipmentLockOptions.FileName, StringComparison.OrdinalIgnoreCase) ||
                        (name == SettingsCatalog.SharedFile && (!Randomized || World != null))) continue;
                    if (World != null && name == SettingsCatalog.FixFile) continue;
                    CopyNew(file, Path.Combine(Config, name));
                }
            }
            if (Randomized && !PermanentDeath && Mode != PlayMode.Liberation) LegacyCampaignImport.Import(this, ordinary);
            OpenWorldProfile.WriteReceipt(stamp, Id);
        }
        finally { gate.ReleaseMutex(); }
    }

    public bool HasLegacyNuzlocke => Mode == PlayMode.Nuzlocke && (Directory.Exists(Root) || LegacyCampaignImport.HasStoryRosters(this));

    public void PinMode(SettingsWorkspace workspace) => PinMode(workspace.Documents);

    internal void PinMode(IReadOnlyDictionary<string, IniDocument> documents)
    {
        if (!Randomized || World != null) return;
        var doc = documents[Game == 1 ? SettingsCatalog.S1File : SettingsCatalog.S2File];
        string value = Mode == PlayMode.FixedRoster ? "FixedChosen" : Mode == PlayMode.RandomRoster ? "FixedRandom" : "Shuffle";
        if (doc.Get("Shuffle", "Mode", "Shuffle") != value) doc.Set("Shuffle", "Mode", value);
        string section = StoryRandomizerRules.Section;
        if (Mode == PlayMode.Shuffle && string.IsNullOrEmpty(doc.Get(section, "Difficulty")))
        {
            // Preserve existing variation choices from before Shuffle profiles existed.
            bool manual = new[] { "ShuffleEnemyStats", "ShuffleBossStats" }
                .Any(k => bool.TryParse(doc.Get(section, k), out bool active) && active);
            doc.Set(section, "Difficulty", manual ? "Custom" : "Original");
        }
        const string key = StoryRandomizerRules.PermanentLossesKey;
        if (Mode != PlayMode.Shuffle || PermanentDeath)
        {
            string pinned = PermanentDeath || Mode == PlayMode.Nuzlocke ? "true" : "false";
            if (!doc.Get(section, key, "false").Equals(pinned, StringComparison.OrdinalIgnoreCase))
                doc.Set(section, key, pinned);
        }
        string hero = Game == 1 ? "IncludeTir" : "IncludeProtagonist";
        if (bool.TryParse(doc.Get(section, key), out bool permanent) && permanent &&
            !doc.Get("Shuffle", hero, "false").Equals("false", StringComparison.OrdinalIgnoreCase))
            doc.Set("Shuffle", hero, "false");
    }

    private bool CanLaunch => Offered(Game, Mode) || HasLegacyNuzlocke;

    public ProcessStartInfo LaunchInfo(string steam)
    {
        return BuildLaunchInfo(steam, throughSteam: true);
    }

    public ProcessStartInfo DirectLaunchInfo(string gameExe)
    {
        string expected = Path.Combine(GameFolder, GameInstallation.GameExeName);
        if (!string.Equals(Path.GetFullPath(gameExe), expected, StringComparison.OrdinalIgnoreCase) || !File.Exists(expected))
            throw new FileNotFoundException("Choose the Suikoden executable in the selected game folder.", expected);
        return BuildLaunchInfo(expected, throughSteam: false);
    }

    private ProcessStartInfo BuildLaunchInfo(string executable, bool throughSteam)
    {
        if (!CanLaunch) throw new InvalidOperationException("This campaign is archived.");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = GameFolder };
        if (throughSteam)
        {
            info.ArgumentList.Add("-applaunch");
            info.ArgumentList.Add("1932640");
        }
        if (Mode == PlayMode.Vanilla)
        {
            info.ArgumentList.Add("--doorstop-enabled");
            info.ArgumentList.Add("false");
        }
        else
        {
            info.ArgumentList.Add("--doorstop-target-assembly");
            info.ArgumentList.Add(Path.Combine(Loader, "core", "BepInEx.Unity.IL2CPP.dll"));
        }
        return info;
    }

    internal void RequireRandomizer(string enabled)
    {
        if (Randomized && (!bool.TryParse(enabled, out bool active) || !active))
            throw new InvalidOperationException("Check Enable Stars of Destiny on the Characters tab to play this campaign. Choose Plugins Only or Vanilla to use your regular Steam saves.");
    }

    public void Prepare(ProfilePlugins plugins)
    {
        if (!CanLaunch) throw new InvalidOperationException("This campaign is archived.");
        if (SettingsWorkspace.GameIsRunning()) throw new InvalidOperationException("Close Suikoden before switching profiles.");
        if (Mode == PlayMode.Vanilla) return;
        Initialize();
        if (plugins.Profile.Root != Root) throw new InvalidOperationException("Plugin choices belong to a different campaign.");
        if (Randomized)
        {
            string shared = Path.Combine(Config, SettingsCatalog.SharedFile);
            Plain(shared);
            try { RequireRandomizer(IniDocument.Parse(File.ReadAllText(shared)).Get("General", "Enabled", "true")); }
            catch (FileNotFoundException) { } // The runtime defaults to enabled on first launch.
        }
        if (PermanentDeath)
        {
            string options = Path.Combine(Config, Game == 1 ? SettingsCatalog.S1File : SettingsCatalog.S2File);
            Plain(options);
            if (!File.Exists(options) || !bool.TryParse(IniDocument.Parse(File.ReadAllText(options))
                    .Get(StoryRandomizerRules.Section, StoryRandomizerRules.PermanentLossesKey), out bool losses) || !losses)
                throw new InvalidOperationException("Enable Stars of Destiny and Permanent Death before launching this save profile.");
        }
        plugins.Save();
        if (World != null) World.PrepareForLauncher(plugins);
        else plugins.PrepareStandalone();
    }

    public static string? FindSteamExecutable()
    {
        string? steam = null;
        if (OperatingSystem.IsWindows())
            steam = GameInstallation.ReadRegistry(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Valve\Steam", "SteamExe");
        if (string.IsNullOrEmpty(steam) || !File.Exists(steam))
            steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steam.exe");
        return File.Exists(steam) ? steam : null;
    }

    public void Launch(ProfilePlugins plugins, string? directExe = null)
    {
        var info = directExe is not null ? DirectLaunchInfo(directExe) : LaunchInfo(FindSteamExecutable()
            ?? throw new FileNotFoundException("Steam was not found. Use Launch EXE in the launcher to select the game."));
        Prepare(plugins);
        using var process = Process.Start(info);
    }
}
