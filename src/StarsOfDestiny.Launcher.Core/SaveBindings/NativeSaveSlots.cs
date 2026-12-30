using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using StarsOfDestiny.Launcher.Core;

namespace SaveBindingEditor.Core;

public sealed record SaveSlotLayout(int ManualSlots, string Description);

/// <summary>Configured slot numbers and written save files are separate facts.</summary>
public static class NativeSaveSlots
{
    public const int DefaultManualSlots = 16;
    private const int MaximumManualSlots = 99;

    // SaveForPlay projects Shuffle's installed plugin choices into Permanent Death.
    // Only an existing source CFG replaces the isolated profile's previous copy.
    private static string? FixConfig(string root)
    {
        var install = SaveConversionScope.Installation(root);
        if (install == null) return null;
        string path = Path.Combine(Path.GetDirectoryName(root)!, SettingsCatalog.FixFile);
        BindingJson.PlainPath(path, false);
        string marker = Path.Combine(install.FullName, "BepInEx", CampaignProfile.Marker);
        BindingJson.PlainPath(marker, false);
        if (File.Exists(marker))
        {
            var game = install.Parent?.Parent?.Parent;
            if (game == null) return null;
            string mode = File.ReadAllText(marker).Trim();
            int id = mode switch { "s1/Shuffle" or "s1/PermanentDeath" => 1, "s2/Shuffle" or "s2/PermanentDeath" => 2, _ => 0 };
            if (id == 0) return null;
            var shuffle = new CampaignProfile(game.FullName, id, PlayMode.Shuffle);
            var target = mode == shuffle.Id ? shuffle : shuffle.PermanentDeathProfile();
            if (!target.Root.Equals(install.FullName, StringComparison.OrdinalIgnoreCase)) return null;
            if (target.PermanentDeath)
            {
                string source = Path.Combine(shuffle.Config, SettingsCatalog.FixFile);
                BindingJson.PlainPath(source, false);
                if (File.Exists(source)) path = source;
            }
            try { return File.Exists(path) && new ProfilePlugins(shuffle).UseFix ? path : null; }
            catch (System.Text.Json.JsonException error) { throw new InvalidDataException("Invalid plugin preferences for the Shuffle profile.", error); }
        }
        if (!File.Exists(path)) return null;
        string plugins = Path.Combine(install.FullName, "BepInEx", "plugins");
        BindingJson.PlainPath(plugins, false);
        return Directory.Exists(plugins) && Directory.EnumerateFiles(plugins, "Suikoden_Fix.dll",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Any() ? path : null;
    }

    public static SaveSlotLayout Read(string gameOrConfigFolder)
    {
        string full = Path.GetFullPath(gameOrConfigFolder);
        string root = new DirectoryInfo(full).Name.Equals("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase)
            ? full : VanillaBindingPlan.ResolveConfigRoot(full);
        BindingJson.PlainPath(root, false);
        string? path = FixConfig(root);
        if (path == null || new FileInfo(path).Length == 0) return new(DefaultManualSlots, "Manual slots 1–16 (game default); Data0 is autosave.");
        string text = BindingJson.TextBytes(BindingJson.Read(path, 512 * 1024));
        string section = ""; int? configured = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';') continue;
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim(); continue; }
            if (section != "Misc") continue;
            int separator = line.IndexOf('=');
            if (separator < 0 || line[..separator].Trim() != "SaveSlots") continue;
            if (configured is not null || !int.TryParse(line[(separator + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) ||
                count != -1 && count is < DefaultManualSlots or > MaximumManualSlots)
                throw new InvalidDataException("Set Suikoden Fix [Misc] SaveSlots once to -1 for the game default or a number from 16 to 99.");
            configured = count;
        }
        int slots = Math.Max(DefaultManualSlots, configured ?? -1);
        return new(slots, configured is >= DefaultManualSlots
            ? $"Manual slots 1–{slots} (Suikoden Fix); Data0 is autosave."
            : "Manual slots 1–16 (game default); Data0 is autosave.");
    }

    // The launcher can still have unsaved changes while the editor is open.
    // Only offer slots available both now and after applying those changes.
    public static SaveSlotLayout ReadForRebuild(string folder, SettingsWorkspace? workspace, ProfilePlugins? plugins, bool stagePreset)
    {
        var saved = Read(folder);
        if (saved.ManualSlots == DefaultManualSlots || workspace?.Campaign is not { Mode: PlayMode.Shuffle } campaign)
            return saved;
        string? root = SaveConversionScope.Installation(VanillaBindingPlan.ResolveConfigRoot(folder))?.FullName;
        if (!campaign.Root.Equals(root, StringComparison.OrdinalIgnoreCase) &&
            !campaign.PermanentDeathProfile().Root.Equals(root, StringComparison.OrdinalIgnoreCase)) return saved;

        int pending = DefaultManualSlots;
        if (plugins == null || plugins.UseFix)
        {
            // An absent Shuffle CFG leaves the existing Permanent Death CFG in place
            // until the first Fix setting (including preset cheats) creates a file.
            if (!stagePreset && workspace.Documents[SettingsCatalog.FixFile].Render().Length == 0 &&
                !File.Exists(Path.Combine(campaign.Config, SettingsCatalog.FixFile))) return saved;
            if (!int.TryParse(workspace.Get("fix.SaveSlots"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int slots) ||
                slots != -1 && slots is < DefaultManualSlots or > MaximumManualSlots)
                throw new InvalidDataException("Choose Game default or 16 to 99 save slots in the launcher.");
            pending = Math.Max(DefaultManualSlots, slots);
        }
        return pending < saved.ManualSlots
            ? new(pending, $"Use slots 1–{pending} with the pending launcher settings. Data0 is autosave.")
            : saved;
    }

    internal static int ParseManualFile(string path)
    {
        string name = Path.GetFileName(path);
        if (!TryIndex(name, out int slot)) throw new IOException("Choose a numbered native save file such as Data1. Data0 is reserved for autosave.");
        return slot;
    }

    public static void ValidateOutput(string path, SaveSlotLayout layout)
    {
        int slot = ParseManualFile(path);
        if (slot > layout.ManualSlots) throw new IOException($"Data{slot} is outside the configured manual slot range 1–{layout.ManualSlots}. Update Suikoden Fix's SaveSlots setting or choose a supported destination.");
    }

    public static int? FindUnsavedSlot(SaveSlotLayout layout, string saveFolder, string decodedOverrideFolder)
    {
        BindingJson.PlainPath(saveFolder, true); BindingJson.PlainPath(decodedOverrideFolder, false);
        if (layout.ManualSlots is < DefaultManualSlots or > MaximumManualSlots) throw new ArgumentOutOfRangeException(nameof(layout));
        var written = new HashSet<int>();
        Scan(saveFolder, allowNative: true); Scan(decodedOverrideFolder, allowNative: false);
        for (int slot = 1; slot <= layout.ManualSlots; slot++) if (!written.Contains(slot)) return slot;
        return null;

        void Scan(string folder, bool allowNative)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "Data*"))
            {
                string name = Path.GetFileName(entry);
                bool decoded = name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                if (decoded) name = name[..^5];
                if ((allowNative || decoded) && TryIndex(name, out int slot) && slot <= layout.ManualSlots) written.Add(slot);
            }
        }
    }

    private static bool TryIndex(string name, out int slot)
    {
        slot = 0;
        return name.StartsWith("Data", StringComparison.Ordinal) && int.TryParse(name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out slot)
            && slot > 0 && name == "Data" + slot.ToString(CultureInfo.InvariantCulture);
    }
}
