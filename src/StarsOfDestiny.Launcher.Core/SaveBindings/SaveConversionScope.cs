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

    internal static void RequireSnapshot(string configRoot, BindingGame game, string identity, string? fixedIdentity = null)
    {
        RequireProfile(configRoot, game);
        string folder = Path.Combine(configRoot, game == BindingGame.SuikodenI ? "avatar-shuffle" : "gsd2-campaigns");
        if (File.Exists(StoryRandomizerRules.BindingPath(folder, identity)) ||
            File.Exists(Path.Combine(folder, "story-rosters", identity + ".roster")) ||
            File.Exists(Path.Combine(folder, "toran-discovery-v2", identity + ".txt")) ||
            File.Exists(Path.Combine(folder, "fixed-roster-save-bindings", identity + ".json")) ||
            (fixedIdentity != null && File.Exists(Path.Combine(folder, "fixed-roster-save-bindings", fixedIdentity + ".json"))))
            throw new InvalidDataException("This save has additional campaign rules or progress that cannot be transferred to a new seed.");
        string binding = Path.Combine(folder, identity + ".json");
        if (game == BindingGame.SuikodenII && File.Exists(binding))
        {
            var record = BindingJson.Parse(BindingJson.Read(binding, 4 * 1024 * 1024), 4 * 1024 * 1024);
            if (BindingJson.Text(record, "Mode") != "Shuffle") throw new InvalidDataException(Unsupported);
        }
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
