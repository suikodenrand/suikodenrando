using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SaveBindingEditor.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

namespace StarsOfDestiny.Launcher.Core;

public sealed record ShuffleSpoilerInput(
    int Game,
    bool IsPreview,
    string? SaveIdentity,
    ShuffleProfile Profile,
    StoryRandomizerRules Rules,
    bool? ShuffleChests,
    IReadOnlyDictionary<string, int>? S1Treasure,
    string WeaponPolicy,
    string EquipmentPolicy,
    string? StartPoint,
    bool S1TreasurePaused)
{
    internal bool CastleFounder(int role) => Game == 1 && Rules.PermanentLosses &&
        StartPoint == "Toran Castle after naming" && role is 2 or 1 or 35 or 3 or 32 or 38;
}

/// <summary>Reads one selected snapshot or previews a new campaign. Never adopts missing policies.</summary>
public static class ShuffleSpoilerSource
{
    public static IReadOnlyList<BindingSummary> Discover(SettingsWorkspace workspace)
    {
        var campaign = Selected(workspace);
        string folder = BindingFolder(campaign);
        if (!Directory.Exists(folder)) return [];
        return BindingDocument.Discover(folder).Where(s => s.Game == Game(campaign)
            && string.Equals(Path.GetDirectoryName(s.Path), folder, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public static ShuffleSpoilerInput Read(SettingsWorkspace workspace, string? bindingPath = null)
    {
        var campaign = Selected(workspace);
        if (bindingPath is null) return Preview(workspace, campaign);
        return ReadSaved(campaign, bindingPath);
    }

    public static ShuffleSpoilerInput ReadSaved(CampaignProfile campaign, string bindingPath)
    {
        if (campaign.Mode != PlayMode.Shuffle) throw new InvalidOperationException("Select a Shuffle profile.");
        string path = Path.GetFullPath(bindingPath);
        string folder = BindingFolder(campaign);
        if (!string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a Shuffle binding from the current profile.");

        var document = BindingDocument.Load(path);
        var profile = document.OriginalProfile;
        var main = document.Snapshot(path)!;
        if (profile.Game != Game(campaign) || campaign.Game == 1 &&
            (main["profileId"]?.GetValue<string>() is not (AvatarShuffleProfile.CurrentProfileId or AvatarShuffleProfile.IncludeTirProfileId)
            || main["profileFingerprint"]?.GetValue<string>() != profile.Fingerprint))
            throw new InvalidDataException("This binding does not belong to the selected Shuffle mode.");

        string identity = document.SaveIdentity;
        string root = campaign.Game == 1 ? Path.GetDirectoryName(folder)! : folder;
        string rulesPath = StoryRandomizerRules.BindingPath(root, identity);
        BindingJson.PlainPath(rulesPath, false);
        if (File.Exists(rulesPath) && new FileInfo(rulesPath).Length > 65536)
            throw new InvalidDataException("The saved Shuffle settings file is too large.");
        var rules = StoryRandomizerRules.Load(root, identity, profile.Fingerprint, profile.Seed, campaign.PermanentDeath);
        if (campaign.Game == 2)
            return new(2, false, identity, profile, rules, rules.ShuffleChests, null,
                main["JoiningWeaponLevel"]?.GetValue<string>() ?? "Donor",
                main["JoiningEquipment"]?.GetValue<string>() ?? "Donor",
                main["StartPoint"]?.GetValue<string>() ?? "Opening", false);

        // The S1 treasure sidecar is authoritative independently of the story options.
        // If absent, the runtime will decide at the next load. Do not simulate that adoption.
        string Companion(string kind) => Path.Combine(root, kind + "-save-bindings", identity + ".json");
        string Policy(string kind) => document.Snapshot(Companion(kind))?["policy"]?.GetValue<string>() ?? "Donor";
        var treasure = document.Snapshot(Companion("treasure"));
        bool? shuffle = treasure?["enabled"]?.GetValue<bool>();
        var items = shuffle == true ? new ReadOnlyDictionary<string, int>(
            treasure!["assignments"]!.AsArray().ToDictionary(entry => entry!["locationId"]!.GetValue<string>(),
                entry => entry!["itemId"]!.GetValue<int>(), StringComparer.Ordinal)) : null;
        bool paused = shuffle == true && TreasurePaused(campaign.Config);
        return new(1, false, identity, profile, rules, shuffle, items,
            Policy("joining-weapon"), Policy("joining-equipment"),
            campaign.PermanentDeath && rules.PermanentLosses ? "Toran Castle after naming" : null, paused);
    }

    // This legacy global switch is independent of the save and can be cleared by Apply.
    // Only the previously applied value can pause the saved assignment.
    public static bool TreasurePaused(string configFolder)
    {
        string path = Path.Combine(configFolder, SettingsCatalog.S1File);
        BindingJson.PlainPath(path, false);
        return File.Exists(path) && bool.TryParse(IniDocument.Parse(File.ReadAllText(path))
            .Get("Treasure", "Enabled"), out bool enabled) && !enabled;
    }

    // Match the two runtimes' JoiningWeaponDelta streams. The absolute level depends
    // on Tir's or Riou's live sharpening at first join and cannot be inferred here.
    internal static int? WeaponOffset(ShuffleSpoilerInput input, int role, int donor)
    {
        var profile = input.Profile;
        if (input.CastleFounder(role) || input.Rules.Options.ShuffleRecruitWeaponLevels ||
            input.WeaponPolicy != (input.Game == 1 ? "TirVariance" : "RiouVariance") ||
            !profile.Assignments.TryGetValue(role, out int assigned) || assigned != donor ||
            BindingDocument.KeepsCanonical(profile, role) || (input.Game == 2 && S2DonorWeapons.IsNatural(donor)))
            return null;
        string stream = input.Game == 1 ? "srr-s1-tir-weapon-v1" : "srr-s2-riou-weapon-v1";
        string key = FormattableString.Invariant($"{stream}|{profile.Seed.Length}:{profile.Seed}|{profile.Fingerprint}|{role}|{donor}|");
        for (int counter = 0; ; counter++)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(key + counter.ToString(CultureInfo.InvariantCulture));
            foreach (byte value in SHA256.HashData(bytes))
                if (value < 252) return value % 7 - 3;
        }
    }

    private static ShuffleSpoilerInput Preview(SettingsWorkspace workspace, CampaignProfile campaign) =>
        Preview(campaign.Game, workspace.Get, campaign.PermanentDeath);

    // A rebuilt checkpoint and a new campaign must use the same gates and seed streams.
    internal static ShuffleSpoilerInput Preview(int game, Func<string, string> get, bool permanentDeath = false, bool legacyVariants = false)
    {
        string prefix = game == 1 ? "s1." : "s2.";
        string story = prefix + "story.";
        string Value(string id) => SettingsCatalog.Normalize(SettingsCatalog.Find(prefix + id), get(prefix + id));
        bool Flag(string key) => bool.Parse(get(story + key));
        int Multiplier(string key) => int.Parse(Value("story." + key), CultureInfo.InvariantCulture);
        var features = OpenWorldFeatures.None;
        foreach (var (key, feature) in StoryRandomizerRules.FeatureKeys)
            if (Flag(key)) features |= feature;

        // Same gates as StoryRandomizerConfiguration.Read, including hero protection.
        EncounterDifficulty Difficulty(bool boss) =>
            SettingsCatalog.ReadDifficulty(boss, key => get(story + key), story);
        bool shuffle = bool.Parse(Value("chests"));
        var rules = new StoryRandomizerRules(features, Flag(StoryRandomizerRules.PermanentLossesKey),
            Multiplier("ExperienceMultiplier"), Multiplier("PotchMultiplier"), game == 2 && shuffle,
            Difficulty(false), Difficulty(true), Enum.Parse<SevenSealsDifficulty>(Value("story.Difficulty")),
            Flag("GraduatedExperience"), OpenWorldOptions.ReadExtras(Flag, legacyVariants), Flag("EndgameBossScaling"),
            Flag("UseHeroBaseStats"), Flag("ShuffleHeroStats"));
        var profile = ShuffleProfiles.Create(game == 1 ? BindingGame.SuikodenI : BindingGame.SuikodenII,
            Value("seed"), rules.IncludeHeroInNewShuffle(bool.Parse(Value("includeHero"))));
        var items = game == 1 && shuffle ? TreasureShuffleProfile.Create(profile.Seed).Assignments : null;
        string weapon = rules.Options.ShuffleRecruitWeaponLevels ? "Donor" : Value("joiningWeaponLevel");
        return new(game, true, null, profile, rules, shuffle, items,
            weapon, Value("joiningEquipment"), game == 1 && permanentDeath
                ? "Toran Castle after naming" : Value("start"), false);
    }

    private static CampaignProfile Selected(SettingsWorkspace workspace) =>
        workspace.PlayProfile is { Mode: PlayMode.Shuffle } campaign ? campaign :
            throw new InvalidOperationException("Select a Shuffle profile to view its spoilers.");

    private static BindingGame Game(CampaignProfile campaign) =>
        campaign.Game == 1 ? BindingGame.SuikodenI : BindingGame.SuikodenII;

    private static string BindingFolder(CampaignProfile campaign) => campaign.Game == 1
        ? Path.Combine(campaign.Config, "SuikodenRandomizer", "avatar-shuffle", "save-bindings")
        : Path.Combine(campaign.Config, "SuikodenRandomizer", "gsd2-campaigns");
}
