using System;
using System.IO;
using System.Linq;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;

namespace SaveBindingEditor.Core;

// Conversion writes a fresh Shuffle binding. It cannot reconstruct the other
// modes' progression, roster or permanent-loss records for a new save identity.
public static class SaveConversionScope
{
    private const string Unsupported = "Rebuilding requires standard Shuffle. Other modes need extra campaign data. You can still inspect bindings and restore backups.";
    internal const string EquippedRuneWarning = "Remove the extra rune at a Rune Master and save again before rebuilding or changing the protagonist. The story rune stays equipped.";

    public static void CheckFolder(string folder, RebuildPreset? preset = null) =>
        RequireProfile(VanillaBindingPlan.ResolveConfigRoot(folder), preset?.Game switch
        {
            1 => BindingGame.SuikodenI,
            2 => BindingGame.SuikodenII,
            _ => null
        }, preset?.PermanentDeath == true);

    internal static DirectoryInfo? Installation(string configRoot)
    {
        var config = new DirectoryInfo(configRoot);
        return config.Parent?.Name.Equals("config", StringComparison.OrdinalIgnoreCase) == true &&
            config.Parent.Parent?.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) == true
            ? config.Parent.Parent.Parent : null;
    }

    internal static void RequireProfile(string configRoot, BindingGame? game, bool permanentDeath = false)
    {
        const string isolated = "Choose an initialized Permanent Death profile for this game. Start it once from the launcher and close the game first.";
        if (Installation(configRoot) is not { } root)
        {
            if (permanentDeath) throw new InvalidDataException(isolated);
            return; // A standalone copy of a binding folder.
        }
        string loader = Path.Combine(root.FullName, "BepInEx");
        string stamp = Path.Combine(loader, CampaignProfile.Marker);
        BindingJson.PlainPath(stamp, false);
        if (File.Exists(Path.Combine(loader, OpenWorldSaveSlots.DiscoveryMarker)) ||
            File.Exists(Path.Combine(loader, OpenWorldSaveSlots.LauncherMarker)) ||
            File.Exists(Path.Combine(loader, "ToranSurvey.playtest")))
            throw new InvalidDataException(Unsupported);
        if (!File.Exists(stamp))
        {
            if (permanentDeath) throw new InvalidDataException(isolated);
            if (root.Parent?.Parent?.Name.Equals("StarsOfDestiny", StringComparison.OrdinalIgnoreCase) == true)
                throw new InvalidDataException("Open the selected campaign in the launcher to initialize its profile first.");
            return; // Older installations use the main BepInEx directory.
        }
        string mode = File.ReadAllText(stamp).Trim();
        if (permanentDeath)
        {
            if (mode != (game == BindingGame.SuikodenI ? "s1/PermanentDeath" : "s2/PermanentDeath"))
                throw new InvalidDataException(isolated);
            return;
        }
        if (mode is not ("s1/Shuffle" or "s2/Shuffle")) throw new InvalidDataException(Unsupported);
        if (game != null && (mode == "s1/Shuffle") != (game == BindingGame.SuikodenI))
            throw new InvalidDataException("Choose the Shuffle profile for the same game as the source save.");
    }

    internal static void RequireSnapshot(string configRoot, BindingGame game, string identity, string? fixedIdentity = null,
        bool sameSnapshotEdit = false, bool replaceRulesOnCopy = false, bool permanentDeath = false,
        VanillaBindingPlan? exporting = null)
    {
        RequireProfile(configRoot, game, permanentDeath);
        string folder = Path.Combine(configRoot, game == BindingGame.SuikodenI ? "avatar-shuffle" : "gsd2-campaigns");
        bool rulesSource = replaceRulesOnCopy && !permanentDeath;
        RequireNoCampaignRecords(folder, identity, fixedIdentity, rulesSource, exporting);
        // Native checkpoint rebuilds create a new binding from native save bytes.
        // Only edits of the original binding can carry its extra equipment across.
        string binding = Path.Combine(game == BindingGame.SuikodenI ? Path.Combine(folder, "save-bindings") : folder, identity + ".json");
        BindingJson.PlainPath(binding, false);
        if (Directory.Exists(binding)) throw new IOException("A campaign binding path is occupied by a directory.");
        if (File.Exists(binding))
        {
            var record = BindingJson.Parse(BindingJson.Read(binding, 4 * 1024 * 1024), 4 * 1024 * 1024);
            if (game == BindingGame.SuikodenII && BindingJson.Text(record, "Mode") != "Shuffle") throw new InvalidDataException(Unsupported);
            if (!sameSnapshotEdit && BindingJson.EquippedRune(record, game) != 0)
                throw new InvalidDataException(EquippedRuneWarning);
        }
        if (rulesSource)
        {
            string rules = StoryRandomizerRules.BindingPath(folder, identity);
            BindingJson.PlainPath(rules, false);
            if (Directory.Exists(rules) || File.Exists(rules) && (!File.Exists(binding) || new FileInfo(rules).Length > 65536))
                throw new InvalidDataException("The original Shuffle settings need their matching save binding.");
            if (!File.Exists(binding)) return;
            var profile = BindingDocument.Load(binding).OriginalProfile;
            if (StoryRandomizerRules.Load(folder, identity, profile.Fingerprint, profile.Seed).PermanentLosses)
                throw new InvalidDataException("This save already tracks permanent losses. Its roster cannot be rebuilt from a native checkpoint.");
        }
    }

    internal static void RequireNoCampaignRecords(string folder, string identity, string? fixedIdentity = null,
        bool rulesSource = false, VanillaBindingPlan? exporting = null)
    {
        // A new save identity would lose the old rules and recruitment history.
        // Even an Original Shuffle profile can have a bound rules record.
        if (!rulesSource && Occupied(StoryRandomizerRules.BindingPath(folder, identity)))
            throw new InvalidDataException("This save has campaign rules that rebuilding cannot preserve, even on Original difficulty. You can preview the cast or use a found seed for a new game.");
        if (Occupied(Path.Combine(folder, "story-rosters", identity + ".roster")) ||
            Occupied(Path.Combine(folder, "toran-discovery-v2", identity + ".txt")) ||
            Occupied(Path.Combine(folder, "fixed-roster-save-bindings", identity + ".json")) ||
            (fixedIdentity != null && Occupied(Path.Combine(folder, "fixed-roster-save-bindings", fixedIdentity + ".json"))))
            throw new InvalidDataException("This save has roster or campaign progress that cannot be transferred to a new seed.");

        bool Occupied(string path)
        {
            BindingJson.PlainPath(path, false);
            if (Directory.Exists(path)) return true;
            if (!File.Exists(path)) return false;
            // While exporting the native slot last, only our own matching companion
            // files can already exist. Other files remain conflicts.
            var owned = exporting?.Files.SingleOrDefault(file => file.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            return owned == null || !BindingJson.Read(path, 65536).SequenceEqual(owned.Bytes);
        }
    }

    // A copied Data file or decoded export can sit outside the original Save
    // folder. Check its exact identity in the selected profile as well.
    public static string? CheckSource(NativeSaveDocument source, string destinationConfigRoot, RebuildPreset? preset = null)
    {
        RequireSnapshot(destinationConfigRoot, source.Game, source.SaveIdentity, source.FixedRosterIdentity,
            replaceRulesOnCopy: preset != null, permanentDeath: preset?.PermanentDeath == true);
        return CheckSource(source, preset);
    }

    // External JSON exports may have no Steam account associated with them.
    public static string? CheckSource(NativeSaveDocument source, RebuildPreset? preset = null)
    {
        var file = new FileInfo(source.Path);
        if (file.Name.StartsWith("OpenWorld_v1_", StringComparison.OrdinalIgnoreCase) ||
            file.Name.StartsWith("ToranDiscovery_v2_", StringComparison.OrdinalIgnoreCase) ||
            file.Name.StartsWith("ToranSurvey_v1_", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Unsupported);
        var parent = file.Directory?.Parent;
        DirectoryInfo? root = null;
        string? account = null;
        if (parent?.Parent?.Name.Equals("Save", StringComparison.OrdinalIgnoreCase) == true)
        {
            root = parent.Parent.Parent;
            if (parent.Name.All(char.IsAsciiDigit)) account = parent.Name;
        }
        else if (parent?.Name.Equals("Decrypted", StringComparison.OrdinalIgnoreCase) == true &&
            parent.Parent?.Name.Equals("SuikodenFix", StringComparison.OrdinalIgnoreCase) == true)
            root = parent.Parent.Parent;
        if (root != null)
            RequireSnapshot(Path.Combine(root.FullName, "BepInEx", "config", "SuikodenRandomizer"),
                source.Game, source.SaveIdentity, source.FixedRosterIdentity, replaceRulesOnCopy: preset != null);
        return account;
    }
}
