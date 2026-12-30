using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

namespace StarsOfDestiny.Launcher.Core;

public enum SettingKind { Boolean, Seed, Choice, Companions, Integer, Number, ReserveRoles }

public sealed record SettingDefinition(string Id, string FileName, string Section, string Key,
    string DefaultValue, SettingKind Kind, IReadOnlyList<string>? Choices = null, double Minimum = 0, double Maximum = 100)
{
    internal bool TrackerPreference => Section == "Tracker";
    internal bool OpenWorldPreference => TrackerPreference || Id is EquipmentLockOptions.SettingId or S1ShopEquipmentOptions.SettingId;
    internal bool CampaignRule => Id is "s1.seed" or "s1.chests" || Section == "OpenWorld";
    internal bool SevenSealsOnly => Id is "world.ExpandedBossPool" or "world.NearVanilla" or "world.Difficulty" or "world.GraduatedExperience"
        || Section == "OpenWorld" && Enum.TryParse<CampaignExtras>(Key, out _);
    internal bool LiberationOnly => Id is "world.LiberationStart" or "world.LiberationFlight" or "world.PannuYakuta";
    internal bool SharedWithOpenWorld => FileName == SettingsCatalog.FixFile
        ? Id is not ("fix.ExperienceMultiplier" or "fix.MoneyMultiplier")
        : Id is "s1.SharedBattleItems" or "s1.OptimizeEquipment" or "s1.OptimizeSources" or "s1.unites" or "s1.talismanPreview"
            or "shared.dialogue" or "shared.view";
    public string Game => FileName == SettingsCatalog.S1File ? "S1" : FileName == SettingsCatalog.S2File ? "S2"
        : FileName == SettingsCatalog.AtbFile ? "ATB" : FileName == SettingsCatalog.FixFile ? "Fix" : "Shared";
}

public static class SettingsCatalog
{
    public const string S1File = "agilen.suikoden.recruitment_randomizer.cfg";
    public const string S2File = "agilen.suikoden2.recruitment_randomizer.cfg";
    public const string SharedFile = "agilen.starsofdestiny.cfg";
    public const string AtbFile = "agilen.suikoden1.battle-preview.cfg";
    public const string FixFile = "d3xMachina.suikoden_fix.cfg";
    public static IReadOnlyList<string> FileNames { get; } = Array.AsReadOnly(new[] { S1File, S2File, SharedFile, AtbFile, FixFile, EquipmentLockOptions.FileName });
    public static IReadOnlyList<SettingDefinition> All { get; } = Array.AsReadOnly(Build().ToArray());

    public static SettingDefinition Find(string id) => All.FirstOrDefault(setting => setting.Id == id)
        ?? throw new ArgumentException("Unknown launcher setting " + id, nameof(id));
    public static SettingDefinition? Find(string file, string section, string key, StringComparison comparison = StringComparison.Ordinal) =>
        All.FirstOrDefault(setting => setting.FileName.Equals(file, StringComparison.OrdinalIgnoreCase)
            && setting.Section.Equals(section, comparison) && setting.Key.Equals(key, comparison));

    // Ignore the retired setting in existing files and imported presets.
    public static bool IsRetiredSetting(string file, string section, string key) =>
        file.Equals(S1File, StringComparison.OrdinalIgnoreCase) &&
        section.Equals("OpenWorld", StringComparison.OrdinalIgnoreCase) &&
        (key.Equals("VaryEnemyAttacks", StringComparison.OrdinalIgnoreCase) ||
         key.Equals("SharpContinuousMap", StringComparison.OrdinalIgnoreCase));

    public static bool IsOpenWorldSetting(string file, string section, string key, bool liberation = false)
    {
        var definition = Find(file, section, key, StringComparison.OrdinalIgnoreCase);
        return definition is null ? file.Equals(FixFile, StringComparison.OrdinalIgnoreCase)
            : (liberation || !definition.LiberationOnly) && (!liberation || !definition.SevenSealsOnly) &&
                (definition.CampaignRule || definition.SharedWithOpenWorld);
    }

    // BepInEx 6 build 697 preserves unescaped drive paths and decodes these
    // escapes in other strings. Its own writer escapes quotes but keeps backslashes.
    internal static string DecodeSeed(string raw)
    {
        if (!raw.Contains('\\') || Regex.IsMatch(raw, @"^""?\w:\\(?!\\)(?!.+\\\\)")) return raw;
        return Regex.Replace(raw, @"\\([0abtnvfr'""\\])", match => match.Value[1] switch
        {
            '0' => "\0",
            'a' => "\a",
            'b' => "\b",
            't' => "\t",
            'n' => "\n",
            'v' => "\v",
            'f' => "\f",
            'r' => "\r",
            var literal => literal.ToString()
        });
    }

    // Match BepInEx when reading hand-edited profiles and old presets. Leave
    // unknown choices intact so validation can surface them to the player.
    internal static string ResolveFlightMap(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return OpenWorldOptions.DefaultFlightMap.ToString();
        return !value.Contains(',') && Enum.TryParse<AirshipMap>(value, true, out var map) && Enum.IsDefined(map)
            ? map.ToString() : value;
    }

    public static string Normalize(SettingDefinition setting, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string trimmed = value.Trim();
        switch (setting.Kind)
        {
            case SettingKind.Boolean:
                if (!bool.TryParse(trimmed, out bool flag)) throw Invalid(setting);
                return flag ? "true" : "false";
            case SettingKind.Seed:
                if (value.Length > 128 || value.Any(char.IsControl)) throw Invalid(setting);
                if (setting.FileName == S2File) return Gsd2AvatarProfile.NormalizeSeed(value);
                string seed = trimmed.Normalize(NormalizationForm.FormC);
                if (seed.Length is 0 or > 128) throw Invalid(setting);
                string nativeValue = seed.Replace("'", @"\'").Replace("\"", "\\\"");
                if (DecodeSeed(nativeValue) != seed)
                    throw new ArgumentException("This seed contains an escape sequence the game changes when saving its settings.");
                return seed;
            case SettingKind.Choice:
                if (setting.Id == "world.AirshipMap") trimmed = ResolveFlightMap(trimmed);
                return setting.Choices!.FirstOrDefault(choice => string.Equals(choice, trimmed, StringComparison.OrdinalIgnoreCase))
                    ?? throw Invalid(setting);
            case SettingKind.Companions:
                if (trimmed.Length == 0) return "";
                string[] values = trimmed.Split(',');
                if (values.Length != 5 || values.Any(part => !int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                    throw Invalid(setting);
                int[] ids = values.Select(part => int.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
                if (setting.FileName == S1File) _ = FixedRosterProfile.CreateChosen(ids);
                else _ = Gsd2AvatarProfile.CreateChosen("launcher-validation", ids);
                return string.Join(",", ids);
            case SettingKind.ReserveRoles:
                if (trimmed.Length == 0) return "";
                string[] reserveParts = trimmed.Split(',');
                if (reserveParts.Length > 2 || reserveParts.Any(part => !int.TryParse(part.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int role) || role < 0 || role >= 108)) throw Invalid(setting);
                int[] reserves = reserveParts.Select(part => int.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
                if (reserves.Distinct().Count() != reserves.Length) throw Invalid(setting);
                return string.Join(",", reserves);
            case SettingKind.Integer:
                if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer)
                    || integer < setting.Minimum || integer > setting.Maximum) throw Invalid(setting);
                if (setting.Id == "fix.SaveSlots" && integer != -1 && integer < 16) throw Invalid(setting);
                return integer.ToString(CultureInfo.InvariantCulture);
            case SettingKind.Number:
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    || !double.IsFinite(number) || number < setting.Minimum || number > setting.Maximum) throw Invalid(setting);
                return number.ToString("G", CultureInfo.InvariantCulture);
            default: throw Invalid(setting);
        }
    }

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, IniDocument> documents, bool openWorld = false, bool liberation = false)
    {
        var errors = new List<string>();
        foreach (var setting in All)
        {
            if (setting.FileName == AtbFile && !documents.ContainsKey(AtbFile)) continue;
            if (setting.LiberationOnly && !liberation || setting.SevenSealsOnly && liberation) continue;
            if (openWorld ? !setting.OpenWorldPreference && !setting.CampaignRule && !setting.SharedWithOpenWorld : setting.Section == "OpenWorld" || setting.TrackerPreference)
                continue;
            if (setting.Kind == SettingKind.Companions && !documents[setting.FileName].Get("Shuffle", "Mode", "Shuffle")
                .Equals("FixedChosen", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                string raw = documents[setting.FileName].Get(setting.Section, setting.Key, setting.DefaultValue);
                _ = Normalize(setting, setting.Kind == SettingKind.Seed ? DecodeSeed(raw) : raw);
            }
            catch (ArgumentException) when (setting.Id is "s1.start" or "s2.start")
            {
                string game = setting.FileName == S1File ? "Suikoden I" : "Suikoden II";
                string choices = string.Join(" or ", setting.Choices!.Select(ShuffleLabels.Start));
                errors.Add($"{game} has an invalid starting point. Under “New game starts”, choose {choices}.");
            }
            catch (ArgumentException exception) { errors.Add(setting.Id + ": " + exception.Message); }
            catch (InvalidOperationException exception) { errors.Add(setting.Id + ": " + exception.Message); }
        }
        if (openWorld)
        {
            if (!liberation && errors.Count == 0) ValidateDifficulty("world.", S1File, "OpenWorld");
            return errors.AsReadOnly();
        }
        if (errors.Count == 0)
        {
            ValidateDifficulty("s1.story.", S1File, StoryRandomizerRules.Section);
            ValidateDifficulty("s2.story.", S2File, StoryRandomizerRules.Section);
        }
        foreach (string file in new[] { S1File, S2File })
        {
            if (documents[file].Get("Shuffle", "Mode", "Shuffle").Equals("FixedChosen", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(documents[file].Get("Shuffle", "Companions")))
                errors.Add((file == S1File ? "S1" : "S2") + " fixed roster requires five companions.");
            string hero = file == S1File ? "Tir" : "Riou";
            if (Enabled(file, StoryRandomizerRules.Section, StoryRandomizerRules.PermanentLossesKey)
                && (!documents[file].Get("Shuffle", "Mode", "Shuffle").Equals("Shuffle", StringComparison.OrdinalIgnoreCase)
                    || Enabled(file, "Shuffle", file == S1File ? "IncludeTir" : "IncludeProtagonist")))
                errors.Add($"Permanent Death requires Shuffle with {hero} in his original role. Turn off Include {hero} in character shuffle.");
        }
        bool Enabled(string file, string section, string key) =>
            bool.TryParse(documents[file].Get(section, key, Find(file, section, key)?.DefaultValue ?? "false"), out bool enabled) && enabled;
        if (!documents.ContainsKey(AtbFile)) return errors.AsReadOnly();
        if (Enabled(AtbFile, "Preview", "Enabled")
            && (Enabled(AtbFile, "Preview", "ActiveAtb") || Enabled(AtbFile, "Preview", "OneShotAttack") || Enabled(AtbFile, "CTB", "Enabled"))
            && (Enabled(S1File, "Battle", "ShuffledUnitesPreview") || Enabled(S1File, "Battle", "ShuffledTalismanPreview")))
            errors.Add("S1 shuffled Unite attacks require standard turn-based combat. Turn off S1 shuffled-character Unite attacks (and legacy Talisman preview) before enabling ATB, CTB or the one-action test.");
        if (Enabled(AtbFile, "CTB", "Enabled") && !Enabled(AtbFile, "Preview", "Enabled"))
            errors.Add("CTB requires the battle preview component. Select Enable battle preview component in Battle & ATB.");
        return errors.AsReadOnly();

        void ValidateDifficulty(string prefix, string file, string section)
        {
            foreach (bool boss in new[] { false, true })
            {
                try { _ = ReadDifficulty(boss, key => documents[file].Get(section, key, Find(prefix + key).DefaultValue), prefix); }
                catch (ArgumentOutOfRangeException error)
                { errors.Add((file == S2File ? "S2 " : "S1 ") + (boss ? "boss" : "ordinary enemy") + " difficulty. " + error.Message); }
            }
        }
    }

    internal static EncounterDifficulty ReadDifficulty(bool boss, Func<string, string> raw, string prefix = "world.")
    {
        string Value(string key) => Normalize(Find(prefix + key), raw(key));
        return EncounterDifficulty.Read(boss, bool.Parse(Value(EncounterDifficulty.AdaptiveKey(boss))),
            key => int.Parse(Value(key), CultureInfo.InvariantCulture));
    }

    private static ArgumentException Invalid(SettingDefinition setting) => new("Invalid value for " + setting.Section + " / " + setting.Key + ".");

    private static IEnumerable<SettingDefinition> Build()
    {
        foreach (var game in new[] { (Prefix: "s1", File: S1File), (Prefix: "s2", File: S2File) })
        {
            string seed = game.File == S1File ? AvatarShuffleProfile.DefaultSeed : Gsd2AvatarProfile.DefaultSeed;
            yield return new(game.Prefix + ".seed", game.File, "Shuffle", "Seed", seed, SettingKind.Seed);
            yield return new(game.Prefix + ".mode", game.File, "Shuffle", "Mode", "Shuffle", SettingKind.Choice, new[] { "Shuffle", "FixedChosen", "FixedRandom" });
            yield return new(game.Prefix + ".companions", game.File, "Shuffle", "Companions", "", SettingKind.Companions);
            yield return new(game.Prefix + ".joiningWeaponLevel", game.File, "Shuffle", "JoiningWeaponLevel", game.Prefix == "s1" ? "TirVariance" : "RiouVariance", SettingKind.Choice,
                game.Prefix == "s1" ? new[] { "TirVariance", "MatchRole", "Level1" } : new[] { "RiouVariance", "MatchRole", "Level1" });
            yield return new(game.Prefix + ".joiningEquipment", game.File, "Shuffle", "JoiningEquipment", "MatchRole", SettingKind.Choice,
                new[] { "MatchRole", "Donor" });
            yield return new(game.Prefix + ".unites", game.File, "Battle", "ShuffledUnitesPreview", "true", SettingKind.Boolean);
            yield return new(game.Prefix + ".includeHero", game.File, "Shuffle", game.Prefix == "s1" ? "IncludeTir" : "IncludeProtagonist", "false", SettingKind.Boolean);
            yield return new(game.Prefix + ".start", game.File, "Start", "Point", "Opening", SettingKind.Choice,
                game.Prefix == "s1" ? new[] { "Opening", "BeforeViktor" } : new[] { "Opening", "ViktorCamp" });
            yield return new(game.Prefix + ".chests", game.File, "Treasure", "ShuffleChests", "false", SettingKind.Boolean);
            string story = game.Prefix + ".story.";
            yield return new(story + "Difficulty", game.File, StoryRandomizerRules.Section, "Difficulty",
                nameof(SevenSealsDifficulty.Original), SettingKind.Choice, Enum.GetNames<SevenSealsDifficulty>());
            foreach (string key in new[] { "UseHeroBaseStats", "ShuffleHeroStats" })
                yield return new(story + key, game.File, StoryRandomizerRules.Section, key, "false", SettingKind.Boolean);
            yield return new(story + "EndgameBossScaling", game.File, StoryRandomizerRules.Section, "EndgameBossScaling", "false", SettingKind.Boolean);
            yield return new(story + "GraduatedExperience", game.File, StoryRandomizerRules.Section, "GraduatedExperience", "false", SettingKind.Boolean);
            foreach (string key in Enum.GetNames<CampaignExtras>().Skip(1))
                yield return new(story + key, game.File, StoryRandomizerRules.Section, key, OpenWorldOptions.ExtraDefault(key) ? "true" : "false", SettingKind.Boolean);
            foreach (var (key, _) in StoryRandomizerRules.FeatureKeys)
                yield return new(story + key, game.File, StoryRandomizerRules.Section, key, "false", SettingKind.Boolean);
            yield return new(story + StoryRandomizerRules.PermanentLossesKey, game.File, StoryRandomizerRules.Section, StoryRandomizerRules.PermanentLossesKey, "false", SettingKind.Boolean);
            foreach (string key in new[] { "ExperienceMultiplier", "PotchMultiplier" })
                yield return new(story + key, game.File, StoryRandomizerRules.Section, key, "1", SettingKind.Integer, Minimum: 1, Maximum: 4);
            foreach (var setting in DifficultySettings(story, game.File, StoryRandomizerRules.Section, story: true)) yield return setting;
        }
        yield return new("s1.treasureEnabled", S1File, "Treasure", "Enabled", "true", SettingKind.Boolean);
        yield return new("s1.talismanPreview", S1File, "Battle", "ShuffledTalismanPreview", "false", SettingKind.Boolean);
        foreach (string key in new[] { "WarehouseMenu", "SharedBattleItems", "OptimizeEquipment", "MatchViktorStarterLevels" })
            yield return new("s1." + key, S1File, "QualityOfLife", key, "true", SettingKind.Boolean);
        yield return new("s1.OptimizeSources", S1File, "Inventory", "OptimizeSources", "PartyAndWarehouse", SettingKind.Choice,
            new[] { "Personal", "Party", "Warehouse", "PartyAndWarehouse" });
        // Tracker privacy and auto-start are local preferences, never shared via campaign presets.
        yield return new("tracker.enabled", S1File, "Tracker", "Enabled", "true", SettingKind.Boolean);
        yield return new("tracker.autoOpen", S1File, "Tracker", "AutoOpen", "false", SettingKind.Boolean);
        yield return new("tracker.mode", S1File, "Tracker", "Mode", "standard", SettingKind.Choice, new[] { "standard", "blind", "developer" });
        yield return new("world.ProgressiveTravel", S1File, "OpenWorld", "ProgressiveTravel", "true", SettingKind.Boolean);
        yield return new("world.AirshipMap", S1File, "OpenWorld", "AirshipMap", OpenWorldOptions.DefaultFlightMap.ToString(), SettingKind.Choice,
            Enum.GetNames<AirshipMap>());
        yield return new("world.PannuYakuta", S1File, "OpenWorld", "PannuYakuta", "false", SettingKind.Boolean);
        yield return new("world.LiberationStart", S1File, "OpenWorld", "LiberationStart", "gregminster", SettingKind.Choice,
            new[] { "gregminster", "toran" });
        yield return new("world.LiberationFlight", S1File, "OpenWorld", "LiberationFlight", "earned", SettingKind.Choice,
            new[] { "earned", "start" });
        var world = OpenWorldOptions.Default;
        foreach (var (key, enabled) in new[] {
            (nameof(world.ShuffleItemShops), world.ShuffleItemShops), (nameof(world.ShuffleEquipmentShops), world.ShuffleEquipmentShops),
            (nameof(world.ShufflePrices), world.ShufflePrices), (nameof(world.ShuffleRecruits), world.ShuffleRecruits),
            (nameof(world.ShuffleRecruitRunes), world.ShuffleRecruitRunes), (nameof(world.ShuffleRecruitEquipment), world.ShuffleRecruitEquipment),
            (nameof(world.ShuffleRecruitItems), world.ShuffleRecruitItems), (nameof(world.ShuffleRecruitStats), world.ShuffleRecruitStats),
            (nameof(world.ShuffleRecruitWeaponLevels), world.ShuffleRecruitWeaponLevels),
            (nameof(world.MatchRecruitLevelsToTir), world.MatchRecruitLevelsToTir),
            (nameof(world.ShuffleEnemies), world.ShuffleEnemies), (nameof(world.ShuffleBosses), world.ShuffleBosses),
            (nameof(world.ShuffleEnemyStats), world.ShuffleEnemyStats), (nameof(world.ShuffleBossStats), world.ShuffleBossStats),
            (nameof(world.ShuffleEnemyDrops), world.ShuffleEnemyDrops), (nameof(world.ShuffleDropRarity), world.ShuffleDropRarity),
            (nameof(world.GasparInKaku), world.GasparInKaku) })
            yield return new("world." + key, S1File, "OpenWorld", key, enabled ? "true" : "false", SettingKind.Boolean);
        yield return new("world.ExpandedBossPool", S1File, "OpenWorld", nameof(world.ExpandedBossPool), "true", SettingKind.Boolean);
        yield return new("world.NearVanilla", S1File, "OpenWorld", nameof(world.NearVanilla), "false", SettingKind.Boolean);
        yield return new("world.Difficulty", S1File, "OpenWorld", nameof(world.Difficulty),
            nameof(SevenSealsDifficulty.Original), SettingKind.Choice, Enum.GetNames<SevenSealsDifficulty>());
        yield return new("world.GraduatedExperience", S1File, "OpenWorld", nameof(world.GraduatedExperience), "true", SettingKind.Boolean);
        foreach (string key in Enum.GetNames<CampaignExtras>().Skip(1).Where(key => key != nameof(CampaignExtras.MoreBosses)))
            yield return new("world." + key, S1File, "OpenWorld", key, OpenWorldOptions.ExtraDefault(key) ? "true" : "false", SettingKind.Boolean);
        yield return new("world.RecruitmentMode", S1File, "OpenWorld", nameof(world.RecruitmentMode), world.RecruitmentMode.ToString(), SettingKind.Choice,
            Enum.GetNames<OpenWorldRecruitmentMode>());
        yield return new("world.ExperienceMultiplier", S1File, "OpenWorld", nameof(world.ExperienceMultiplier), world.ExperienceMultiplier.ToString(CultureInfo.InvariantCulture),
            SettingKind.Integer, Minimum: 1, Maximum: 4);
        yield return new("world.PotchMultiplier", S1File, "OpenWorld", nameof(world.PotchMultiplier), world.PotchMultiplier.ToString(CultureInfo.InvariantCulture),
            SettingKind.Integer, Minimum: 1, Maximum: 4);
        foreach (var setting in DifficultySettings("world.", S1File, "OpenWorld", story: false)) yield return setting;
        yield return new("shared.enabled", SharedFile, "General", "Enabled", "true", SettingKind.Boolean);
        yield return new(EquipmentLockOptions.SettingId, EquipmentLockOptions.FileName, EquipmentLockOptions.Section,
            EquipmentLockOptions.Key, EquipmentLockOptions.DefaultEnabled ? "true" : "false", SettingKind.Boolean);
        yield return new(EquipmentLockOptions.UnrestrictedId, EquipmentLockOptions.FileName, EquipmentLockOptions.Section,
            EquipmentLockOptions.UnrestrictedKey, EquipmentLockOptions.UnrestrictedDefault ? "true" : "false", SettingKind.Boolean);
        yield return new(S1ShopEquipmentOptions.SettingId, EquipmentLockOptions.FileName, EquipmentLockOptions.Section,
            S1ShopEquipmentOptions.Key, S1ShopEquipmentOptions.DefaultEnabled ? "true" : "false", SettingKind.Boolean);
        yield return new("shared.dialogue", SharedFile, "Dialogue", "ReplaceCharacterMentions", "true", SettingKind.Boolean);
        yield return new("shared.view", SharedFile, "Interface", "ViewMode", "Hidden", SettingKind.Choice, new[] { "Full", "Compact", "Hidden" });
        foreach (string key in new[] { "Enabled", "OneShotAttack", "ActiveAtb", "RepeatTurns", "ReadyCommands", "NativeReadyMenus", "NativeSpdMeters", "ActiveInput", "EnemyDexCharge", "OpeningCharge" })
            yield return new("atb." + key, AtbFile, "Preview", key, key is "ActiveInput" or "EnemyDexCharge" or "OpeningCharge" ? "true" : "false", SettingKind.Boolean);
        yield return new("ctb.Enabled", AtbFile, "CTB", "Enabled", "false", SettingKind.Boolean);
        yield return new("ctb.Break", AtbFile, "CTB", "Break", "true", SettingKind.Boolean);
        yield return new("ctb.ReserveSupport", AtbFile, "CTB", "ReserveSupport", "true", SettingKind.Boolean);
        yield return new("ctb.ReserveRoleIds", AtbFile, "CTB", "ReserveRoleIds", "", SettingKind.ReserveRoles);
        foreach (var group in new[]
        {
            (Section: "Misc", Keys: new[] { "RememberBattleSpeed", "ExitApplication", "ResetGame", "PauseGame", "UncapMoney", "StallionBoons" }),
            (Section: "Movement", Keys: new[] { "DisableDiagonalMovements", "ToggleDash" }),
            (Section: "Skip", Keys: new[] { "SkipSplashscreens", "SkipMovies", "InstantMessage", "InstantRichmondInvestigation", "InstantShop" }),
            (Section: "Visual", Keys: new[] { "DisableVignette", "DisableMaskedVignette", "DisableDepthOfField", "SmoothSprites", "DisableAutoSaveNotification" }),
            (Section: "Cheat", Keys: new[] { "RecoverHpAfterBattle", "RecoverMpAfterBattle", "RareFindsAlwaysInStock", "EasyMinigames", "BetterLeona", "BetterSanchez", "MoreTeleportLocations" })
        })
            foreach (string key in group.Keys)
                yield return new("fix." + key, FixFile, group.Section, key,
                    key is "ExitApplication" or "ResetGame" or "PauseGame" or "ToggleDash" or "SkipSplashscreens" or "SkipMovies" or "InstantMessage" or "InstantShop" ? "true" : "false", SettingKind.Boolean);
        yield return new("fix.SaveAnywhere", FixFile, "Misc", "SaveAnywhere", "-1", SettingKind.Integer, Minimum: -1, Maximum: 99);
        yield return new("fix.SaveSlots", FixFile, "Misc", "SaveSlots", "-1", SettingKind.Integer, Minimum: -1, Maximum: 99);
        foreach (string key in new[] { "PlayerDamageMultiplier", "MonsterDamageMultiplier", "MonsterHealthMultiplier", "ExperienceMultiplier", "MoneyMultiplier", "LootMultiplier", "EncounterRateMultiplier" })
            yield return new("fix." + key, FixFile, "Cheat", key, "1", SettingKind.Number, Minimum: 0, Maximum: 100);
        yield return new("fix.SpeedHackFactor", FixFile, "Skip", "SpeedHackFactor", "1", SettingKind.Integer, Minimum: 1, Maximum: 100);
        yield return new("fix.FPS", FixFile, "Display", "FPS", "-1", SettingKind.Integer, Minimum: -1, Maximum: 360);
        yield return new("fix.Vsync", FixFile, "Display", "Vsync", "-1", SettingKind.Integer, Minimum: -1, Maximum: 1);
        foreach (string key in new[] { "Width", "Height" })
            yield return new("fix." + key, FixFile, "Display", key, "-1", SettingKind.Integer, Minimum: -1, Maximum: 16384);
        yield return new("fix.Fullscreen", FixFile, "Display", "Fullscreen", "-1", SettingKind.Integer, Minimum: -1, Maximum: 3);
        yield return new("fix.NoFrameSkip", FixFile, "Display", "NoFrameSkip", "false", SettingKind.Boolean);
        yield return new("fix.BloomMultiplier", FixFile, "Visual", "BloomMultiplier", "1", SettingKind.Number, Minimum: 0, Maximum: 10);
        yield return new("fix.SpedUpMusic", FixFile, "Audio", "SpedUpMusic", "-1", SettingKind.Integer, Minimum: -1, Maximum: 3);
        yield return new("fix.SpedUpSoundEffect", FixFile, "Audio", "SpedUpSoundEffect", "-1", SettingKind.Integer, Minimum: -1, Maximum: 1);
        foreach (string key in new[] { "DisableMessageWindowSound", "DisableStartledSound" })
            yield return new("fix." + key, FixFile, "Audio", key, "false", SettingKind.Boolean);
        yield return new("fix.EditSave", FixFile, "Advanced", "EditSave", "false", SettingKind.Boolean);
        yield return new("fix.BackupSave", FixFile, "Advanced", "BackupSave", "0", SettingKind.Integer, Minimum: 0, Maximum: 100);
    }

    private static IEnumerable<SettingDefinition> DifficultySettings(string prefix, string file, string section, bool story)
    {
        foreach (bool boss in new[] { false, true })
        {
            string adaptive = EncounterDifficulty.AdaptiveKey(boss);
            var defaults = EncounterDifficulty.Default(boss, story);
            yield return new(prefix + adaptive, file, section, adaptive, defaults.Adaptive ? "true" : "false", SettingKind.Boolean);
            foreach (var (key, standard, minimum, maximum) in EncounterDifficulty.Settings(boss, defaults))
                yield return new(prefix + key, file, section, key, standard.ToString(CultureInfo.InvariantCulture),
                    SettingKind.Integer, Minimum: minimum, Maximum: maximum);
        }
    }
}
