using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json.Nodes;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Serialization;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;

namespace SaveBindingEditor.Core;

public sealed record NewBindingFile(string Path, byte[] Bytes);

/// <summary>A seed for one previously unbound native snapshot. Never rewrites native game data.</summary>
public sealed class VanillaBindingPlan
{
    public NativeSaveDocument Save { get; }
    public ShuffleProfile Profile { get; }
    public string ConfigRoot { get; }
    public string MainPath => Files[0].Path;
    public IReadOnlyList<NewBindingFile> Files { get; }
    public IReadOnlyList<string> Notes { get; }
    internal IReadOnlyList<string> ConflictingPaths { get; }

    private VanillaBindingPlan(NativeSaveDocument save, string configRoot, string seed, ShuffleSpoilerInput? campaign)
    {
        Save = save;
        ConfigRoot = configRoot;
        Profile = campaign?.Profile ?? ShuffleProfiles.Create(save.Game, seed, false);
        var files = new List<NewBindingFile>();
        var conflicts = new List<string>();
        if (save.Game == BindingGame.SuikodenI)
        {
            string root = Path.Combine(configRoot, "avatar-shuffle");
            string main = Path.Combine(root, "save-bindings", save.SaveIdentity + ".json");
            var native = (AvatarShuffleProfile)Profile.NativeProfile;
            var state = AvatarShuffleCampaignState.CreateNew(native);
            state.ApplyNewGame(() => true); // Metadata only: native stats are never initialized by this editor.
            files.Add(new(main, Encoding.UTF8.GetBytes(AvatarShuffleBindingJson.Serialize(native, state, save.SaveIdentity, BindingDocument.SupportedBuild))));
            var weapon = Sidecar("joiningWeaponVersion", 2);
            weapon["policy"] = "Donor"; weapon["initializedFighters"] = new JsonArray(); weapon["initializedRoles"] = new JsonArray();
            var gear = Sidecar("joiningEquipmentVersion", 1);
            gear["policy"] = "Donor"; gear["initializedFighters"] = new JsonArray(); gear["initializedRoles"] = new JsonArray(); gear["canonicalRoleInventories"] = new JsonArray();
            var treasure = Sidecar("treasureBindingVersion", 1);
            treasure["enabled"] = false; treasure["treasureVersion"] = null; treasure["algorithm"] = null;
            treasure["catalogDigest"] = null; treasure["profileFingerprint"] = null; treasure["assignments"] = new JsonArray();
            if (campaign != null) RebuildProgress.First(save, campaign, weapon, gear, treasure);
            files.Add(new(Path.Combine(root, "joining-weapon-save-bindings", save.SaveIdentity + ".json"), BindingJson.Bytes(weapon)));
            files.Add(new(Path.Combine(root, "joining-equipment-save-bindings", save.SaveIdentity + ".json"), BindingJson.Bytes(gear)));
            files.Add(new(Path.Combine(root, "treasure-save-bindings", save.SaveIdentity + ".json"), BindingJson.Bytes(treasure)));
            conflicts.Add(Path.Combine(root, "fixed-roster-save-bindings", save.SaveIdentity + ".json"));
            if (save.FixedRosterIdentity is not null)
                conflicts.Add(Path.Combine(root, "fixed-roster-save-bindings", save.FixedRosterIdentity + ".json"));
        }
        else
        {
            var main = new JsonObject
            {
                ["Schema"] = 1,
                ["Game"] = "GSD2",
                ["Initialized"] = true,
                ["SaveIdentity"] = save.SaveIdentity,
                ["Build"] = BindingDocument.SupportedBuild,
                ["Seed"] = Profile.Seed,
                ["Mode"] = "Shuffle",
                ["IncludeProtagonist"] = false,
                ["Companions"] = new JsonArray(),
                ["ProfileFingerprint"] = Profile.Fingerprint,
                ["StartPoint"] = "Opening",
                ["JoiningWeaponLevel"] = "Donor",
                ["JoiningWeaponInitializedDonors"] = new JsonArray(),
                ["JoiningEquipment"] = "Donor",
                ["JoiningEquipmentInitializedDonors"] = new JsonArray(),
                ["OriginalRoleEquipment"] = new JsonObject(),
                ["PendingJoiningEquipment"] = new JsonObject(),
                ["Assignments"] = new JsonObject(),
                ["Fighters"] = new JsonObject(),
                ["CanonicalRoles"] = new JsonObject()
            };
            if (campaign != null) RebuildProgress.Second(save, campaign, main);
            files.Add(new(Path.Combine(configRoot, "gsd2-campaigns", save.SaveIdentity + ".json"), BindingJson.Bytes(main)));
        }
        _ = BindingDocument.ValidateMainBytes(files[0].Bytes, save.Game, save.SaveIdentity);
        foreach (var file in files.Skip(1)) BindingDocument.ValidateSidecarBytes(file.Bytes, file.Path, save.SaveIdentity, Profile);
        if (campaign != null)
        {
            string root = Path.Combine(configRoot, save.Game == BindingGame.SuikodenI ? "avatar-shuffle" : "gsd2-campaigns");
            files.Add(new(StoryRandomizerRules.BindingPath(root, save.SaveIdentity),
                campaign.Rules.SerializeBinding(save.SaveIdentity, Profile.Fingerprint, Profile.Seed)));
            if (campaign.Rules.PermanentLosses)
                files.Add(new(Path.Combine(root, "story-rosters", save.SaveIdentity + ".roster"),
                    RebuildProgress.StartingRoster(save, Profile.Fingerprint)));
        }
        Files = files.AsReadOnly();
        ConflictingPaths = conflicts.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Notes = campaign != null ? Array.Empty<string>() : new[]
        {
            "Keep saved stats and equipment: levels, HP, runes, items, weapon levels and story progress remain in the native save.",
            "Shuffles cast identities and static character templates. It does not apply fresh donor starting stats or gear.",
            "Retained gear/runes may differ from the replacement's usual permissions. Test the imported party in battle.",
            "Existing and future joining gear/weapon policies use Donor; no retroactive balancing is attempted.",
            save.Game == BindingGame.SuikodenI ? "Chest shuffle is explicitly disabled for this imported campaign; opened chests stay open." : "The saved position is retained; no camp quick-start is applied.",
            "Load this exact native snapshot after applying. Identical copies share the binding. New saves made afterward retain the campaign seed."
        };
    }

    public static VanillaBindingPlan Create(NativeSaveDocument save, string gameOrConfigFolder, string seed)
    {
        ArgumentNullException.ThrowIfNull(save);
        save.EnsureUnchanged();
        var plan = Build(save, ResolveConfigRoot(gameOrConfigFolder), seed);
        plan.EnsureAvailable();
        return plan;
    }

    internal static VanillaBindingPlan Build(NativeSaveDocument save, string configRoot, string seed,
        ShuffleSpoilerInput? campaign = null)
    {
        string root = Path.GetFullPath(configRoot);
        BindingJson.PlainPath(root, false);
        if (!new DirectoryInfo(root).Name.Equals("SuikodenRandomizer", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Select the game's SuikodenRandomizer config root.");
        return new VanillaBindingPlan(save, root, seed, campaign);
    }

    public static string ResolveConfigRoot(string folder)
    {
        string full = Path.GetFullPath(folder);
        BindingJson.PlainPath(full, true);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("Choose the destination game or config folder.");
        string name = new DirectoryInfo(full).Name.ToLowerInvariant();
        if (name is "save-bindings" or "joining-weapon-save-bindings" or "joining-equipment-save-bindings" or "treasure-save-bindings" or "fixed-roster-save-bindings" or "gsd2-campaigns")
        { full = Path.GetDirectoryName(full)!; name = new DirectoryInfo(full).Name.ToLowerInvariant(); }
        if (name == "avatar-shuffle") { full = Path.GetDirectoryName(full)!; name = new DirectoryInfo(full).Name.ToLowerInvariant(); }
        if (name == "suikodenrandomizer") return full;
        if (name == "config") return Path.Combine(full, "SuikodenRandomizer");
        if (name == "bepinex") return Path.Combine(full, "config", "SuikodenRandomizer");
        return Path.Combine(full, "BepInEx", "config", "SuikodenRandomizer");
    }

    internal void EnsureAvailable()
    {
        Save.EnsureUnchanged();
        SaveConversionScope.CheckSource(Save);
        SaveConversionScope.RequireSnapshot(ConfigRoot, Save.Game, Save.SaveIdentity, Save.FixedRosterIdentity);
        foreach (string path in Files.Select(f => f.Path).Concat(ConflictingPaths))
        {
            BindingJson.PlainPath(path, false);
            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException("This save already has a binding, companion policy or fixed roster. Open its existing binding instead of importing it as vanilla.");
        }
    }

    private JsonObject Sidecar(string versionName, int version) => new()
    {
        [versionName] = version,
        ["saveIdentity"] = Save.SaveIdentity,
        ["gameBuildSha256"] = BindingDocument.SupportedBuild,
        ["campaignFingerprint"] = Profile.Fingerprint,
        ["seed"] = Profile.Seed
    };
}
