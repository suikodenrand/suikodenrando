using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Core.Treasure;
using SuikodenRandomizer.Serialization;

namespace SaveBindingEditor.Core;

/// <summary>A verified read-only snapshot of one native-save binding and its existing companions.</summary>
public sealed class BindingDocument
{
    public const string SupportedBuild = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a";
    private static readonly string[] Sidecars = ["joining-weapon-save-bindings", "joining-equipment-save-bindings", "treasure-save-bindings"];
    private readonly Dictionary<string, byte[]> _originals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, JsonObject> _objects = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _missing = [];
    private readonly JsonObject _root;
    private byte EquippedRune => BindingJson.EquippedRune(_root, Game);
    public string Path { get; }
    public BindingGame Game { get; }
    public string SaveIdentity { get; }
    public string Seed => OriginalProfile.Seed;
    public ShuffleProfile OriginalProfile { get; }
    public IReadOnlyList<AssignmentConstraint> RequiredLocks => ShuffleProfiles.RequiredLocks(OriginalProfile);
    internal IReadOnlyList<string> MissingPaths => _missing;

    // Report readers need the exact validated fields without reopening a potentially changed file.
    internal JsonObject? Snapshot(string path) =>
        _objects.TryGetValue(path, out var value) ? value.DeepClone().AsObject() : null;

    private BindingDocument(string path, byte[] bytes)
    {
        Path = System.IO.Path.GetFullPath(path);
        BindingJson.PlainPath(Path, true);
        _root = BindingJson.Parse(bytes, 4 * 1024 * 1024);
        if (_root.ContainsKey("avatarShuffleVersion"))
        {
            Game = BindingGame.SuikodenI;
            SaveIdentity = BindingJson.Text(_root, "saveIdentity");
            ValidateBindingPath(Path, Game, SaveIdentity);
            var state = AvatarShuffleBindingJson.Deserialize(BindingJson.TextBytes(bytes), SaveIdentity, SupportedBuild);
            var profile = state.Profile ?? throw new InvalidDataException("The S1 shuffle profile is missing.");
            OriginalProfile = ShuffleProfiles.Create(Game, profile.Seed, profile.IncludesTir);
        }
        else if (_root["Game"]?.GetValue<string>() == "GSD2")
        {
            Game = BindingGame.SuikodenII;
            SaveIdentity = BindingJson.Text(_root, "SaveIdentity");
            ValidateBindingPath(Path, Game, SaveIdentity);
            string mode = BindingJson.Text(_root, "Mode");
            if (mode != "Shuffle") throw BindingErrors.Explain(new NotSupportedException("This editor searches Shuffle-mode seeds. Fixed-roster bindings are read-only."),
                "You can only search for a new cast in Shuffle. Choose a Shuffle campaign to continue.");
            OriginalProfile = ShuffleProfiles.Create(Game, BindingJson.Text(_root, "Seed"), BindingJson.Boolean(_root, "IncludeProtagonist", false));
            ValidateS2(_root, SaveIdentity, OriginalProfile);
        }
        else throw BindingErrors.Explain(new NotSupportedException("Select an S1 Shuffle or S2 Shuffle save binding, not a native save or fixed-roster file."),
            "Choose the campaign file for your Suikoden I or II Shuffle save. To start from a save slot, use Import / rebuild save…");
        _originals.Add(Path, (byte[])bytes.Clone()); _objects.Add(Path, _root);
        if (Game == BindingGame.SuikodenI)
        {
            string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(Path))!;
            if (File.Exists(System.IO.Path.Combine(folder, "fixed-roster-save-bindings", SaveIdentity + ".json")))
                throw BindingErrors.Explain(new InvalidDataException("This snapshot also has a fixed-roster binding. Resolve that conflicting snapshot before editing."),
                    "This save has both Shuffle and fixed roster settings. Open a copy with only its original campaign files.");
            foreach (string type in Sidecars)
            {
                string sibling = System.IO.Path.Combine(folder, type, SaveIdentity + ".json");
                BindingJson.PlainPath(sibling, false);
                if (Directory.Exists(sibling))
                    throw BindingErrors.Explain(new IOException("A companion binding path is a directory."),
                        "The editor found a folder where it expected a campaign file. Check the folder layout against your backup.");
                if (!File.Exists(sibling)) { _missing.Add(sibling); continue; }
                byte[] data = BindingJson.Read(sibling, type == "joining-equipment-save-bindings" ? 262144 : type == "joining-weapon-save-bindings" ? 4096 : 65536);
                JsonObject obj = BindingJson.Parse(data, 262144);
                ValidateS1Sidecar(obj, type, SaveIdentity, OriginalProfile);
                _originals.Add(sibling, data); _objects.Add(sibling, obj);
            }
        }
    }

    public static BindingDocument Load(string path)
    {
        try { return new(path, BindingJson.Read(path, 4 * 1024 * 1024)); }
        catch (Exception error) when (BindingErrors.IsInvalidRecord(error))
        {
            BindingErrors.Explain(error, BindingErrors.Unreadable);
            throw;
        }
    }

    public static IReadOnlyList<BindingSummary> Discover(string gameOrConfigOrBindingsFolder)
    {
        string folder = System.IO.Path.GetFullPath(gameOrConfigOrBindingsFolder);
        BindingJson.PlainPath(folder, true);
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("Choose the game, config, or bindings folder.");
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] bases = ["", "avatar-shuffle", "SuikodenRandomizer", "config/SuikodenRandomizer", "BepInEx/config/SuikodenRandomizer"];
        foreach (string prefix in bases)
        {
            string basis = System.IO.Path.Combine(folder, prefix.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (new[] { "save-bindings", "fixed-roster-save-bindings", "gsd2-campaigns" }.Contains(new DirectoryInfo(basis).Name)) roots.Add(basis);
            foreach (string suffix in new[] { "save-bindings", "fixed-roster-save-bindings", "gsd2-campaigns", "avatar-shuffle/save-bindings", "avatar-shuffle/fixed-roster-save-bindings" })
                roots.Add(System.IO.Path.Combine(basis, suffix.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        }
        var summaries = new List<BindingSummary>();
        foreach (string root in roots.Where(Directory.Exists).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            BindingJson.PlainPath(root, true);
            foreach (string file in Directory.EnumerateFiles(root, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                BindingGame? game = null; string seed = "", identity = System.IO.Path.GetFileNameWithoutExtension(file), status;
                try
                {
                    JsonObject obj = BindingJson.Parse(BindingJson.Read(file, 4 * 1024 * 1024), 4 * 1024 * 1024);
                    game = obj.ContainsKey("avatarShuffleVersion") || new DirectoryInfo(root).Name == "fixed-roster-save-bindings"
                        ? BindingGame.SuikodenI : obj["Game"]?.GetValue<string>() == "GSD2" ? BindingGame.SuikodenII : null;
                    seed = obj["seed"]?.GetValue<string>() ?? obj["Seed"]?.GetValue<string>() ?? obj["State"]?["Seed"]?.GetValue<string>() ?? "";
                    var document = Load(file); game = document.Game; seed = document.Seed; identity = document.SaveIdentity;
                    status = "Ready — Shuffle";
                }
                catch (Exception error) when (error is IOException or NotSupportedException || BindingErrors.IsInvalidRecord(error))
                {
                    if (BindingErrors.IsInvalidRecord(error)) BindingErrors.Explain(error, BindingErrors.Unreadable);
                    status = "Unavailable — " + BindingErrors.ForPlayer(error);
                }
                summaries.Add(new BindingSummary(System.IO.Path.GetFullPath(file), game, seed, identity, File.GetLastWriteTimeUtc(file), status));
            }
        }
        return summaries.OrderByDescending(s => s.LastWriteTimeUtc).ThenBy(s => s.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public EditPlan Plan(ShuffleProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        EnsureUnchanged();
        if (profile.Game != Game || profile.IncludesProtagonist != OriginalProfile.IncludesProtagonist)
            throw new InvalidDataException("Choose the same game and keep the same protagonist shuffle setting.");
        ShuffleProfile verified = ShuffleProfiles.Create(Game, profile.Seed, profile.IncludesProtagonist);
        if (profile.Seed != verified.Seed || profile.Fingerprint != verified.Fingerprint
            || !profile.RoleIds.SequenceEqual(verified.RoleIds) || profile.Assignments.Count != verified.Assignments.Count
            || verified.Assignments.Any(pair => !profile.Assignments.TryGetValue(pair.Key, out int id) || pair.Value != id))
            throw new InvalidDataException("The character assignments don’t match this seed. Search again before applying changes.");
        foreach (int role in OriginalProfile.RoleIds)
            if (KeepsCanonical(OriginalProfile, role) != KeepsCanonical(verified, role))
                throw new InvalidDataException("This seed changes who plays the protagonist. Keep that pairing locked for this save.");
        int hero = Game == BindingGame.SuikodenI ? CombatCatalog.TirId : Gsd2CharacterCatalog.ProtagonistId;
        if (EquippedRune != 0 && verified.IncludesProtagonist && OriginalProfile.Assignments[hero] != verified.Assignments[hero])
            throw new InvalidDataException(SaveConversionScope.EquippedRuneWarning);
        int changes = OriginalProfile.RoleIds.Count(role => OriginalProfile.Assignments[role] != verified.Assignments[role]);
        if (verified.Fingerprint == OriginalProfile.Fingerprint)
            return new EditPlan(this, verified, [], ["This save already uses that seed."], 0);
        var edits = new List<FileEdit>();
        var notes = new List<string>
        {
            $"This seed changes {changes} character assignments for the selected save.",
            "Your save files, slots, stats, gear, runes and story progress stay as they are. Other saves keep their own settings."
        };
        if (Game == BindingGame.SuikodenI)
        {
            var native = (AvatarShuffleProfile)verified.NativeProfile;
            var state = AvatarShuffleCampaignState.CreateNew(native); state.ApplyNewGame(() => true);
            state.EquippedRune = EquippedRune;
            byte[] main = Encoding.UTF8.GetBytes(AvatarShuffleBindingJson.Serialize(native, state, SaveIdentity, SupportedBuild));
            _ = AvatarShuffleBindingJson.Deserialize(Encoding.UTF8.GetString(main), SaveIdentity, SupportedBuild);
            edits.Add(new FileEdit(Path, (byte[])_originals[Path].Clone(), main));
            foreach (var pair in _objects.Where(p => !p.Key.Equals(Path, StringComparison.OrdinalIgnoreCase)))
            {
                string kind = new DirectoryInfo(System.IO.Path.GetDirectoryName(pair.Key)!).Name;
                JsonObject updated = (JsonObject)pair.Value.DeepClone();
                updated["campaignFingerprint"] = verified.Fingerprint; updated["seed"] = verified.Seed;
                if (kind == "treasure-save-bindings" && BindingJson.Boolean(updated, "enabled"))
                {
                    WriteTreasure(updated, TreasureShuffleProfile.Create(verified.Seed));
                    notes.Add("Only unopened chests use the new seed. You keep the items you’ve already found.");
                }
                ValidateS1Sidecar(updated, kind, SaveIdentity, verified);
                edits.Add(new FileEdit(pair.Key, (byte[])_originals[pair.Key].Clone(), BindingJson.Bytes(updated)));
            }
            if (_missing.Count != 0) notes.Add("This save is missing some optional campaign files. The editor won’t add them or change how the game handles them.");
        }
        else
        {
            JsonObject updated = (JsonObject)_root.DeepClone();
            var donorMap = OriginalProfile.RoleIds.ToDictionary(role => OriginalProfile.Assignments[role], role => verified.Assignments[role]);
            updated["Seed"] = verified.Seed; updated["ProfileFingerprint"] = verified.Fingerprint;
            foreach (string key in new[] { "JoiningWeaponInitializedDonors", "JoiningEquipmentInitializedDonors" })
                if (updated.ContainsKey(key)) updated[key] = BindingJson.Array(BindingJson.Ids(updated[key], 79, 1, 79).Select(id => donorMap[id]).OrderBy(id => id));
            if (updated["PendingJoiningEquipment"] is JsonObject pending)
            {
                var mapped = new JsonObject();
                foreach (var pair in pending) mapped.Add(donorMap[BindingJson.IdKey(pair.Key)].ToString(System.Globalization.CultureInfo.InvariantCulture), pair.Value?.DeepClone());
                updated["PendingJoiningEquipment"] = mapped;
            }
            ValidateS2(updated, SaveIdentity, verified);
            edits.Add(new FileEdit(Path, (byte[])_originals[Path].Clone(), BindingJson.Bytes(updated)));
            notes.Add("The game remembers which story roles already joined. Their gear stays the same, including gear waiting to be handed out.");
        }
        foreach (FileEdit edit in edits)
        {
            string kind = new DirectoryInfo(System.IO.Path.GetDirectoryName(edit.Path)!).Name;
            int maximum = Game == BindingGame.SuikodenII ? 4 * 1024 * 1024
                : kind == "joining-weapon-save-bindings" ? 4096 : kind == "joining-equipment-save-bindings" ? 262144 : 65536;
            if (edit.EditedBytes.Length > maximum) throw new InvalidDataException("The edited binding exceeds its runtime size bound.");
        }
        return new EditPlan(this, verified, edits.AsReadOnly(), notes.AsReadOnly(), changes);
    }

    // Search can preview a cast without issuing an editable plan. Callers
    // must still revalidate the native checkpoint separately before export.
    public string? RebuildRestriction(bool presetCopy = false)
    {
        try { EnsureUnchanged(presetCopy); }
        catch (InvalidDataException error) { return BindingErrors.ForPlayer(error); }
        if (EquippedRune != 0) return SaveConversionScope.EquippedRuneWarning;
        return OriginalProfile.IncludesProtagonist && !presetCopy
            ? "Rebuilding requires the standard character pool without protagonist shuffle."
            : null;
    }

    internal void EnsureUnchanged() => EnsureUnchanged(false);

    private void EnsureUnchanged(bool presetCopy)
    {
        foreach (var pair in _originals)
        {
            BindingJson.PlainPath(pair.Key, true);
            if (!File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)) throw new IOException("A binding changed since it was opened. Reload it before applying.");
        }
        foreach (string path in _missing)
        {
            BindingJson.PlainPath(path, false);
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A new campaign file appeared. Reload this save’s settings before applying changes.");
        }
        var directory = new FileInfo(Path).Directory!;
        var campaign = Game == BindingGame.SuikodenI ? directory.Parent! : directory;
        if (campaign.Parent is { } config) SaveConversionScope.RequireSnapshot(config.FullName, Game, SaveIdentity,
            sameSnapshotEdit: true, replaceRulesOnCopy: presetCopy);
        // A standalone copy can name its parent differently from the installed layout.
        if (campaign.Parent is null || Game == BindingGame.SuikodenI && campaign.Name != "avatar-shuffle")
            SaveConversionScope.RequireNoCampaignRecords(campaign.FullName, SaveIdentity);
    }

    internal static bool KeepsCanonical(ShuffleProfile profile, int role) => profile.Game == BindingGame.SuikodenI
        ? ((AvatarShuffleProfile)profile.NativeProfile).KeepsCanonicalLoadout(role)
        : role == 1 || profile.Assignments[role] == 1 || role >= 80;

    internal static void ValidateBindingPath(string path, BindingGame game, string identity)
    {
        if (!BindingJson.IsDigest(identity) || System.IO.Path.GetFileName(path) != identity + ".json")
            throw BindingErrors.Explain(new InvalidDataException("The binding filename must equal its lowercase native-save SHA-256 identity."),
                "The editor can’t match this filename to the save. Open the original binding with its name unchanged.");
        string parent = new DirectoryInfo(System.IO.Path.GetDirectoryName(path)!).Name;
        if (parent != (game == BindingGame.SuikodenI ? "save-bindings" : "gsd2-campaigns"))
            throw BindingErrors.Explain(new InvalidDataException("Keep the save-bindings or gsd2-campaigns folder layout when editing copied bindings."),
                game == BindingGame.SuikodenI ? "Open the original Suikoden I binding in its save-bindings folder."
                    : "Open the original Suikoden II binding in its gsd2-campaigns folder.");
    }

    internal static HashSet<string> AllowedPaths(string mainPath, BindingGame game, string identity)
    {
        mainPath = System.IO.Path.GetFullPath(mainPath); ValidateBindingPath(mainPath, game, identity);
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { mainPath };
        if (game == BindingGame.SuikodenI)
        {
            string root = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(mainPath))!;
            foreach (string sidecar in Sidecars) result.Add(System.IO.Path.Combine(root, sidecar, identity + ".json"));
        }
        return result;
    }

    internal static ShuffleProfile ValidateMainBytes(byte[] bytes, BindingGame game, string identity)
    {
        if (game == BindingGame.SuikodenI)
        {
            var state = AvatarShuffleBindingJson.Deserialize(BindingJson.TextBytes(bytes), identity, SupportedBuild);
            var native = state.Profile ?? throw new InvalidDataException("Backup S1 profile is missing.");
            return ShuffleProfiles.Create(game, native.Seed, native.IncludesTir);
        }
        JsonObject root = BindingJson.Parse(bytes, 4 * 1024 * 1024);
        var profile = ShuffleProfiles.Create(game, BindingJson.Text(root, "Seed"), BindingJson.Boolean(root, "IncludeProtagonist", false));
        ValidateS2(root, identity, profile); return profile;
    }

    internal static void ValidateSidecarBytes(byte[] bytes, string path, string identity, ShuffleProfile profile)
    {
        string kind = new DirectoryInfo(System.IO.Path.GetDirectoryName(path)!).Name;
        int maximum = kind == "joining-weapon-save-bindings" ? 4096 : kind == "joining-equipment-save-bindings" ? 262144 : 65536;
        ValidateS1Sidecar(BindingJson.Parse(bytes, maximum), kind, identity, profile);
    }

    private static void ValidateS1Sidecar(JsonObject root, string kind, string identity, ShuffleProfile profile)
    {
        try { CheckS1Sidecar(root, kind, identity, profile); }
        catch (Exception error) when (BindingErrors.IsInvalidRecord(error))
        {
            string part = kind switch
            {
                "joining-equipment-save-bindings" => "the items and equipment recruits start with",
                "joining-weapon-save-bindings" => "the weapon levels recruits start with",
                "treasure-save-bindings" => "the treasure chest rewards",
                _ => "the campaign settings"
            };
            BindingErrors.Explain(error, $"The editor couldn’t verify {part} in Suikoden I. Use the campaign files saved together with this save.");
            throw;
        }
    }

    private static void CheckS1Sidecar(JsonObject root, string kind, string identity, ShuffleProfile profile)
    {
        if (BindingJson.Text(root, "saveIdentity") != identity || BindingJson.Text(root, "gameBuildSha256") != SupportedBuild
            || BindingJson.Text(root, "campaignFingerprint") != profile.Fingerprint || BindingJson.Text(root, "seed") != profile.Seed)
            throw new InvalidDataException("One of the Suikoden I campaign files belongs to a different save, game version or profile.");
        var allowed = profile.RoleIds.Where(role => !KeepsCanonical(profile, role)).ToHashSet();
        switch (kind)
        {
            case "joining-weapon-save-bindings":
                int version = BindingJson.Integer(root, "joiningWeaponVersion");
                if (version is not (1 or 2)) throw new InvalidDataException("Unsupported S1 joining-weapon schema.");
                BindingJson.Exact(root, ["joiningWeaponVersion", "saveIdentity", "gameBuildSha256", "campaignFingerprint", "seed", "policy", "initializedFighters", .. (version == 2 ? new[] { "initializedRoles" } : Array.Empty<string>())]);
                string policy = BindingJson.Text(root, "policy");
                if (policy is not ("Donor" or "MatchRole" or "Level1" or "TirVariance") || policy == "TirVariance" && version < 2)
                    throw new InvalidDataException("Unsupported S1 weapon policy.");
                if (BindingJson.Ids(root["initializedFighters"], 5, 0, 109).Length != 0) throw new InvalidDataException("Shuffle cannot contain fixed-roster fighter history.");
                int[] roles = version == 2 ? BindingJson.Ids(root["initializedRoles"], 76, 0, 109) : [];
                if (roles.Any(id => !allowed.Contains(id)) || policy != "TirVariance" && roles.Length != 0)
                    throw new InvalidDataException("S1 weapon history does not match the Shuffle policy.");
                break;
            case "joining-equipment-save-bindings":
                BindingJson.Exact(root, ["joiningEquipmentVersion", "saveIdentity", "gameBuildSha256", "campaignFingerprint", "seed", "policy", "initializedFighters", "initializedRoles", "canonicalRoleInventories"]);
                if (BindingJson.Integer(root, "joiningEquipmentVersion") != 1) throw new InvalidDataException("Unsupported S1 equipment schema.");
                string equipment = BindingJson.Text(root, "policy");
                if (equipment is not ("Donor" or "MatchRole")) throw new InvalidDataException("Unsupported S1 equipment policy.");
                if (BindingJson.Ids(root["initializedFighters"], 5, 0, 109).Length != 0) throw new InvalidDataException("Shuffle cannot contain fixed-roster fighter history.");
                int[] initialized = BindingJson.Ids(root["initializedRoles"], 76, 0, 109);
                JsonArray inventories = root["canonicalRoleInventories"] as JsonArray ?? throw new InvalidDataException("Missing canonical inventories.");
                if (inventories.Count > 76) throw new InvalidDataException("Too many canonical inventories.");
                var ids = new HashSet<int>();
                foreach (JsonNode? item in inventories)
                {
                    JsonObject value = item as JsonObject ?? throw new InvalidDataException("Invalid canonical inventory.");
                    BindingJson.Exact(value, ["role", "count", "items"]);
                    int id = BindingJson.Integer(value, "role"), count = BindingJson.Integer(value, "count");
                    if (!ids.Add(id) || id < 0 || id > 109 || value["items"] is not JsonArray items || items.Count is < 9 or > 255 || count < 0 || count > items.Count)
                        throw new InvalidDataException("Invalid canonical inventory dimensions or role.");
                    foreach (JsonNode? node in items)
                    {
                        JsonObject entry = node as JsonObject ?? throw new InvalidDataException("Invalid inventory item.");
                        BindingJson.Exact(entry, ["id", "equipped", "data"]);
                        BindingJson.Range(entry, "id", 0, 65535); BindingJson.Range(entry, "equipped", 0, 255); BindingJson.Range(entry, "data", 0, 255);
                    }
                }
                if (equipment == "Donor" ? initialized.Length != 0 || inventories.Count != 0
                    : initialized.Any(id => !allowed.Contains(id)) || !ids.SetEquals(allowed))
                    throw new InvalidDataException("S1 inventory history does not match its policy.");
                break;
            case "treasure-save-bindings":
                BindingJson.Exact(root, ["treasureBindingVersion", "saveIdentity", "gameBuildSha256", "campaignFingerprint", "seed", "enabled", "treasureVersion", "algorithm", "catalogDigest", "profileFingerprint", "assignments"]);
                if (BindingJson.Integer(root, "treasureBindingVersion") != 1) throw new InvalidDataException("Unsupported chest binding schema.");
                JsonArray assignments = root["assignments"] as JsonArray ?? throw new InvalidDataException("Missing chest assignments.");
                if (!BindingJson.Boolean(root, "enabled"))
                {
                    if (assignments.Count != 0 || new[] { "treasureVersion", "algorithm", "catalogDigest", "profileFingerprint" }.Any(k => root[k] is not null))
                        throw new InvalidDataException("Disabled chest policy contains an active mapping.");
                }
                else
                {
                    var treasure = TreasureShuffleProfile.Create(profile.Seed);
                    if (BindingJson.Integer(root, "treasureVersion") != TreasureShuffleProfile.CurrentVersion || BindingJson.Text(root, "algorithm") != TreasureShuffleProfile.AlgorithmId
                        || BindingJson.Text(root, "catalogDigest") != treasure.CatalogDigest || BindingJson.Text(root, "profileFingerprint") != treasure.Fingerprint
                        || assignments.Count != treasure.Assignments.Count) throw new InvalidDataException("Chest profile does not match its seed.");
                    var locations = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonNode? item in assignments)
                    {
                        JsonObject pair = item as JsonObject ?? throw new InvalidDataException("Invalid chest assignment.");
                        BindingJson.Exact(pair, ["locationId", "itemId"]); string location = BindingJson.Text(pair, "locationId");
                        if (!locations.Add(location) || !treasure.TryGetReward(location, out int reward) || reward != BindingJson.Integer(pair, "itemId"))
                            throw new InvalidDataException("Changed or duplicated chest reward.");
                    }
                }
                break;
            default: throw new InvalidDataException("Unrecognized S1 companion binding.");
        }
    }

    internal static void WriteTreasure(JsonObject root, TreasureShuffleProfile profile)
    {
        root["treasureVersion"] = TreasureShuffleProfile.CurrentVersion; root["algorithm"] = TreasureShuffleProfile.AlgorithmId;
        root["catalogDigest"] = profile.CatalogDigest; root["profileFingerprint"] = profile.Fingerprint;
        var assignments = new JsonArray();
        foreach (var pair in profile.Assignments.OrderBy(p => p.Key, StringComparer.Ordinal)) assignments.Add(new JsonObject { ["locationId"] = pair.Key, ["itemId"] = pair.Value });
        root["assignments"] = assignments;
    }

    private static void ValidateS2(JsonObject root, string identity, ShuffleProfile profile)
    {
        try { CheckS2(root, identity, profile); }
        catch (Exception error) when (BindingErrors.IsInvalidRecord(error))
        {
            BindingErrors.Explain(error, "The editor couldn’t verify this Suikoden II campaign. Open the Shuffle binding saved with this save and check that your game version is supported.");
            throw;
        }
    }

    private static void CheckS2(JsonObject root, string identity, ShuffleProfile profile)
    {
        _ = BindingJson.EquippedRune(root, BindingGame.SuikodenII);
        if (BindingJson.Integer(root, "Schema") != 1 || BindingJson.Text(root, "Game") != "GSD2" || !BindingJson.Boolean(root, "Initialized")
            || BindingJson.Text(root, "SaveIdentity") != identity || BindingJson.Text(root, "Build") != SupportedBuild
            || BindingJson.Text(root, "Mode") != "Shuffle" || BindingJson.Text(root, "Seed") != profile.Seed
            || BindingJson.Text(root, "ProfileFingerprint") != profile.Fingerprint)
            throw new InvalidDataException("S2 binding identity, game build or seeded fingerprint is invalid.");
        if (root.ContainsKey("StartPoint") && BindingJson.Text(root, "StartPoint") is not ("Opening" or "ViktorCamp")) throw new InvalidDataException("Unknown S2 start policy.");
        foreach (string name in new[] { "Assignments", "Fighters", "CanonicalRoles" })
            if (root.ContainsKey(name) && (root[name] is not JsonObject obj || obj.Count != 0))
                throw new InvalidDataException("S2 Shuffle contains unsupported fixed-roster state.");
        if (root.ContainsKey("Companions") && BindingJson.Ids(root["Companions"], 5, 1, 83).Length != 0)
            throw new InvalidDataException("S2 Shuffle unexpectedly contains fixed companions.");
        string weapons = root["JoiningWeaponLevel"]?.GetValue<string>() ?? "Donor";
        if (weapons is not ("Donor" or "MatchRole" or "Level1" or "RiouVariance")) throw new InvalidDataException("Unknown S2 weapon policy.");
        int[] initializedWeapons = root.ContainsKey("JoiningWeaponInitializedDonors") ? BindingJson.Ids(root["JoiningWeaponInitializedDonors"], 79, 1, 79) : [];
        if (initializedWeapons.Any(id => !profile.Assignments.Values.Contains(id)) || weapons == "Donor" && initializedWeapons.Length != 0
            || weapons is "MatchRole" or "Level1" && profile.Assignments.Any(pair => !KeepsCanonical(profile, pair.Key) && !initializedWeapons.Contains(pair.Value)))
            throw new InvalidDataException("S2 weapon initialization history is invalid or incomplete.");
        string equipment = root["JoiningEquipment"]?.GetValue<string>() ?? "Donor";
        if (equipment is not ("Donor" or "MatchRole")) throw new InvalidDataException("Unknown S2 equipment policy.");
        int[] initialized = root.ContainsKey("JoiningEquipmentInitializedDonors") ? BindingJson.Ids(root["JoiningEquipmentInitializedDonors"], 79, 1, 79) : [];
        JsonObject original = root["OriginalRoleEquipment"] as JsonObject ?? (root.ContainsKey("OriginalRoleEquipment") ? throw new InvalidDataException("Invalid S2 original loadouts.") : new JsonObject());
        JsonObject pending = root["PendingJoiningEquipment"] as JsonObject ?? (root.ContainsKey("PendingJoiningEquipment") ? throw new InvalidDataException("Invalid S2 pending loadouts.") : new JsonObject());
        var allowed = profile.Assignments.Where(pair => !KeepsCanonical(profile, pair.Key)).Select(pair => pair.Value).ToHashSet();
        if (initialized.Any(id => !allowed.Contains(id)) || equipment == "Donor" && (initialized.Length != 0 || original.Count != 0 || pending.Count != 0))
            throw new InvalidDataException("S2 equipment history does not match its policy.");
        if (equipment == "MatchRole" && !original.Select(p => BindingJson.IdKey(p.Key)).OrderBy(id => id).SequenceEqual(profile.RoleIds))
            throw new InvalidDataException("S2 original role loadouts are incomplete.");
        foreach (var pair in original) ValidateS2Loadout(pair.Value);
        foreach (var pair in pending)
        {
            int donor = BindingJson.IdKey(pair.Key);
            JsonObject value = pair.Value as JsonObject ?? throw new InvalidDataException("Invalid S2 pending loadout.");
            int role = BindingJson.Integer(value, "OriginalRole");
            if (!allowed.Contains(donor) || initialized.Contains(donor) || !profile.Assignments.TryGetValue(role, out int expected) || expected != donor || KeepsCanonical(profile, role))
                throw new InvalidDataException("S2 pending loadout donor does not match its original role.");
            ValidateS2Loadout(value["Loadout"]); ValidateS2Loadout(value["ObservedLoadout"]);
        }
    }

    private static void ValidateS2Loadout(JsonNode? value)
    {
        if (value is not JsonObject obj) throw new InvalidDataException("Missing S2 loadout.");
        foreach (string key in new[] { "Armor", "Items", "ItemUses" })
            if (obj[key] is not JsonValue item || !item.TryGetValue<string>(out string? text) || text is null || Convert.FromBase64String(text).Length != 3)
                throw new InvalidDataException("S2 loadout must contain native three-byte arrays.");
    }
}

internal static class BindingJson
{
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool IsDigest(string text) => Regex.IsMatch(text, "\\A[0-9a-f]{64}\\z", RegexOptions.CultureInvariant);
    internal static string TextBytes(byte[] bytes) => new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    internal static byte[] Bytes(JsonObject obj) => Encoding.UTF8.GetBytes(obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    internal static byte[] Read(string path, int maximum)
    {
        PlainPath(path, true);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 || stream.Length > maximum) throw new InvalidDataException("Binding is empty or exceeds its supported size.");
        byte[] bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes); return bytes;
    }
    internal static JsonObject Parse(byte[] bytes, int maximum)
    {
        if (bytes.Length == 0 || bytes.Length > maximum) throw new InvalidDataException("JSON file exceeds its supported bound.");
        string text = TextBytes(bytes);
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 24 });
        CheckDuplicates(document.RootElement);
        return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = 24 }) as JsonObject ?? throw new InvalidDataException("Expected a JSON object.");
    }
    private static void CheckDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in value.EnumerateObject())
            { if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate or aliased JSON property: " + property.Name); CheckDuplicates(property.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) CheckDuplicates(item);
    }
    internal static string Text(JsonObject root, string name) => root[name]?.GetValue<string>() ?? throw new InvalidDataException("Missing string: " + name);
    internal static int Integer(JsonObject root, string name) => root[name]?.GetValue<int>() ?? throw new InvalidDataException("Missing integer: " + name);
    internal static byte EquippedRune(JsonObject root, BindingGame game)
    {
        string field = game == BindingGame.SuikodenI ? "equippedRune" : "EquippedRune";
        if (!root.TryGetPropertyValue(field, out var node))
        {
            if (root.Any(pair => pair.Key.Equals(field, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Unexpected rune slot field name.");
            return 0;
        }
        if (node is not JsonValue value || !value.TryGetValue<int>(out int rune) ||
            rune != 0 && !(game == BindingGame.SuikodenI ? AvatarShuffleCampaignState.SupportsRune(rune) : Gsd2CharacterCatalog.SupportsRune(rune)))
            throw new InvalidDataException("Invalid equipped rune in the campaign binding.");
        return (byte)rune;
    }
    internal static bool Boolean(JsonObject root, string name, bool? fallback = null) => root.ContainsKey(name)
        ? root[name]?.GetValue<bool>() ?? throw new InvalidDataException("Missing Boolean: " + name)
        : fallback ?? throw new InvalidDataException("Missing Boolean: " + name);
    internal static void Range(JsonObject root, string name, int min, int max)
    { int value = Integer(root, name); if (value < min || value > max) throw new InvalidDataException("Out-of-range " + name); }
    internal static int IdKey(string name) => int.TryParse(name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id)
        && name == id.ToString(System.Globalization.CultureInfo.InvariantCulture) ? id : throw new InvalidDataException("Noncanonical numeric key.");
    internal static int[] Ids(JsonNode? node, int maximum, int min, int max)
    {
        if (node is not JsonArray array || array.Count > maximum) throw new InvalidDataException("Invalid history array.");
        int[] ids = array.Select(value => value?.GetValue<int>() ?? throw new InvalidDataException("Missing history ID.")).ToArray();
        if (ids.Distinct().Count() != ids.Length || ids.Any(id => id < min || id > max)) throw new InvalidDataException("Invalid or repeated history ID.");
        return ids;
    }
    internal static JsonArray Array(IEnumerable<int> ids) { var array = new JsonArray(); foreach (int id in ids) array.Add(id); return array; }
    internal static void Exact(JsonObject root, IEnumerable<string> names)
    { if (!root.Select(p => p.Key).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(names.OrderBy(x => x, StringComparer.Ordinal))) throw new InvalidDataException("Unknown or missing JSON fields."); }
    internal static void PlainPath(string path, bool requireExists)
    {
        string full = System.IO.Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal))
            throw new IOException("Use local binding and backup paths, not network shares.");
        string? current = full;
        while (current is not null)
        {
            if (File.Exists(current) || Directory.Exists(current))
            { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked files and directories cannot be edited."); }
            current = System.IO.Path.GetDirectoryName(current);
        }
        if (requireExists && !File.Exists(full) && !Directory.Exists(full)) throw new FileNotFoundException("Binding path does not exist.", full);
    }
}
