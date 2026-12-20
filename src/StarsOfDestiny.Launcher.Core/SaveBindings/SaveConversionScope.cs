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

    public static void CheckFolder(string folder) => RequireProfile(VanillaBindingPlan.ResolveConfigRoot(folder), null);

    internal static DirectoryInfo? Installation(string configRoot)
    {
        var config = new DirectoryInfo(configRoot);
        return config.Parent?.Name.Equals("config", StringComparison.OrdinalIgnoreCase) == true &&
            config.Parent.Parent?.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) == true
            ? config.Parent.Parent.Parent : null;
    }

    internal static void RequireProfile(string configRoot, BindingGame? game)
    {
        if (Installation(configRoot) is not { } root) return; // A standalone copy of a binding folder.
        string loader = Path.Combine(root.FullName, "BepInEx");
        string stamp = Path.Combine(loader, CampaignProfile.Marker);
        BindingJson.PlainPath(stamp, false);
        if (File.Exists(Path.Combine(loader, OpenWorldSaveSlots.DiscoveryMarker)) ||
            File.Exists(Path.Combine(loader, OpenWorldSaveSlots.LauncherMarker)) ||
            File.Exists(Path.Combine(loader, "ToranSurvey.playtest")))
            throw new InvalidDataException(Unsupported);
        if (!File.Exists(stamp))
        {
            if (root.Parent?.Parent?.Name.Equals("StarsOfDestiny", StringComparison.OrdinalIgnoreCase) == true)
                throw new InvalidDataException("Open the selected campaign in the launcher to initialize its profile first.");
            return; // Older installations use the main BepInEx directory.
        }
        string mode = File.ReadAllText(stamp).Trim();
        if (mode is not ("s1/Shuffle" or "s2/Shuffle")) throw new InvalidDataException(Unsupported);
        if (game != null && (mode == "s1/Shuffle") != (game == BindingGame.SuikodenI))
            throw new InvalidDataException("Choose the Shuffle profile for the same game as the source save.");
    }

    internal static void RequireSnapshot(string configRoot, BindingGame game, string identity, string? fixedIdentity = null,
        bool sameSnapshotEdit = false)
    {
        RequireProfile(configRoot, game);
        string folder = Path.Combine(configRoot, game == BindingGame.SuikodenI ? "avatar-shuffle" : "gsd2-campaigns");
        RequireNoCampaignRecords(folder, identity, fixedIdentity);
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
    }

    internal static void RequireNoCampaignRecords(string folder, string identity, string? fixedIdentity = null)
    {
        // A new save identity would lose the old rules and recruitment history.
        // Even an Original Shuffle profile can have a bound rules record.
        if (Occupied(StoryRandomizerRules.BindingPath(folder, identity)))
            throw new InvalidDataException("This save has campaign rules that rebuilding cannot preserve, even on Original difficulty. You can preview the cast or use a found seed for a new game.");
        if (Occupied(Path.Combine(folder, "story-rosters", identity + ".roster")) ||
            Occupied(Path.Combine(folder, "toran-discovery-v2", identity + ".txt")) ||
            Occupied(Path.Combine(folder, "fixed-roster-save-bindings", identity + ".json")) ||
            (fixedIdentity != null && Occupied(Path.Combine(folder, "fixed-roster-save-bindings", fixedIdentity + ".json"))))
            throw new InvalidDataException("This save has roster or campaign progress that cannot be transferred to a new seed.");

        static bool Occupied(string path)
        {
            BindingJson.PlainPath(path, false);
            return File.Exists(path) || Directory.Exists(path);
        }
    }

    // A copied Data file or decoded export can sit outside the original Save
    // folder. Check its exact identity in the selected profile as well.
    public static string? CheckSource(NativeSaveDocument source, string destinationConfigRoot)
    {
        RequireSnapshot(destinationConfigRoot, source.Game, source.SaveIdentity, source.FixedRosterIdentity);
        return CheckSource(source);
    }

    // External JSON exports may have no Steam account associated with them.
    public static string? CheckSource(NativeSaveDocument source)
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
                source.Game, source.SaveIdentity, source.FixedRosterIdentity);
        return account;
    }
}
