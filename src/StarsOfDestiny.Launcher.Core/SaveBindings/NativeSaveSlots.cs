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

    // A profile can retain the old CFG and its last staged DLL even after Fix
    // has been disabled or uninstalled. Match the launcher's next sync.
    private static bool UsesFix(string root)
    {
        var install = SaveConversionScope.Installation(root);
        if (install == null) return false;
        string marker = Path.Combine(install.FullName, "BepInEx", CampaignProfile.Marker);
        BindingJson.PlainPath(marker, false);
        if (File.Exists(marker))
        {
            var game = install.Parent?.Parent?.Parent;
            if (game == null) return false;
            string mode = File.ReadAllText(marker).Trim();
            int id = mode switch { "s1/Shuffle" or "s1/PermanentDeath" => 1, "s2/Shuffle" or "s2/PermanentDeath" => 2, _ => 0 };
            if (id == 0) return false;
            var profile = new CampaignProfile(game.FullName, id, PlayMode.Shuffle);
            if (mode.EndsWith("/PermanentDeath", StringComparison.Ordinal)) profile = profile.PermanentDeathProfile();
            if (!profile.Root.Equals(install.FullName, StringComparison.OrdinalIgnoreCase)) return false;
            try { return new ProfilePlugins(profile).UseFix; }
            catch (System.Text.Json.JsonException error) { throw new InvalidDataException("Invalid plugin preferences for this profile.", error); }
        }
        string plugins = Path.Combine(install.FullName, "BepInEx", "plugins");
        BindingJson.PlainPath(plugins, false);
        return Directory.Exists(plugins) && Directory.EnumerateFiles(plugins, "Suikoden_Fix.dll",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Any();
    }

    public static SaveSlotLayout Read(string gameOrConfigFolder)
    {
        string full = Path.GetFullPath(gameOrConfigFolder);
        string root = new DirectoryInfo(full).Name.Equals("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase)
            ? full : VanillaBindingPlan.ResolveConfigRoot(full);
        BindingJson.PlainPath(root, false);
        string path = Path.Combine(Path.GetDirectoryName(root)!, "d3xMachina.suikoden_fix.cfg");
        BindingJson.PlainPath(path, false);
        if (!File.Exists(path) || !UsesFix(root)) return new(DefaultManualSlots, "Manual slots 1-16 (game default); Data0 is autosave.");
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
            if (configured is not null || !int.TryParse(line[(separator + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                throw new InvalidDataException("Suikoden Fix [Misc] SaveSlots is duplicated or invalid. Correct the setting before choosing an output slot.");
            configured = count;
        }
        int slots = Math.Max(DefaultManualSlots, configured ?? -1);
        return new(slots, configured is >= DefaultManualSlots
            ? $"Manual slots 1–{slots} (Suikoden Fix); Data0 is autosave."
            : "Manual slots 1–16 (game default); Data0 is autosave.");
    }

    internal static int ParseManualFile(string path)
    {
        string name = Path.GetFileName(path);
        if (!TryIndex(name, out int slot)) throw new IOException("Choose a numbered native save file such as Data1. Data0 is reserved for autosave.");
        return slot;
    }

    internal static void ValidateOutput(string path, SaveSlotLayout layout)
    {
        int slot = ParseManualFile(path);
        if (slot > layout.ManualSlots) throw new IOException($"Data{slot} is outside the configured manual slot range 1–{layout.ManualSlots}. Update Suikoden Fix's SaveSlots setting or choose a supported destination.");
    }

    public static int? FindUnsavedSlot(SaveSlotLayout layout, string saveFolder, string decodedOverrideFolder)
    {
        BindingJson.PlainPath(saveFolder, true); BindingJson.PlainPath(decodedOverrideFolder, false);
        if (layout.ManualSlots < 1) throw new ArgumentOutOfRangeException(nameof(layout));
        var written = new HashSet<int>();
        Scan(saveFolder, allowNative: true); Scan(decodedOverrideFolder, allowNative: false);
        // The first gap is no greater than written.Count+1. This handles large
        // configured counts without iterating over every possible slot number.
        long last = Math.Min((long)layout.ManualSlots, (long)written.Count + 1);
        for (long slot = 1; slot <= last; slot++) if (!written.Contains((int)slot)) return (int)slot;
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
