using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SaveBindingEditor.Core;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Core.Treasure;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;

namespace StarsOfDestiny.Launcher.Core;

public static class ShuffleSpoiler
{
    public static string DirectoryPath(SettingsWorkspace workspace) => OpenWorldSpoiler.DirectoryPath(workspace.ConfigDirectory);

    public static string Write(SettingsWorkspace workspace, string? bindingPath = null)
    {
        var input = ShuffleSpoilerSource.Read(workspace, bindingPath);
        string html = Render(input, workspace.GameFolder);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html)))[..16].ToLowerInvariant();
        string folder = DirectoryPath(workspace);
        Directory.CreateDirectory(folder);
        string kind = input.IsPreview ? "preview" : "saved";
        string path = Path.Combine(folder, $"S{input.Game}-Shuffle-{kind}-{digest}.html");
        if (File.Exists(path) && File.ReadAllText(path) == html) return path;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, html, new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return path;
    }

    internal static string Render(ShuffleSpoilerInput input, string gameFolder)
    {
        var page = new SpoilerPage();
        var profile = input.Profile;
        var rules = input.Rules.Options;
        ShuffleNativeData? data = null;
        ShuffleBattleData? battles = null;
        ShuffleShopData? shops = null;
        if (input.Game == 2)
        {
            data = TryRead(() => ShuffleNativeData.Load(gameFolder));
            var catalog = TryRead(() => new ShuffleBundleCatalog(gameFolder));
            if (catalog != null)
            {
                battles = TryRead(() => ShuffleBattleData.Load(catalog));
                shops = TryRead(() => ShuffleShopData.Load(catalog));
            }
        }
        static T? TryRead<T>(Func<T> read) where T : class
        {
            try { return read(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // A missing set should only affect sections that rely on it.
                return null;
            }
        }
        void Add(ShuffleSection section)
        {
            page.Start(section.Id, section.Title, section.Description, section.Headers);
            foreach (var (changed, cells) in section.Rows) page.Row(changed, cells);
            page.End();
        }
        string chestPolicy = ChestSetting(input);
        Add(Recruits(input));
        Add(StartingRolls(input, data));
        Add(input.Game == 1 ? FirstChests(input) : SecondChests(input, data));
        foreach (var section in ShuffleWorldTables.Build(input.Game, profile.Seed, rules,
            data is null ? null : data.ItemName, data is null ? null : data.ItemValue,
            battles, data is null ? null : data.Text, shops)) Add(section);
        Add(Settings(input, rebuild: false));

        string source = input.IsPreview ? "New campaign preview" : "Saved campaign";
        string version = typeof(ShuffleSpoiler).Assembly.GetName().Version!.ToString(3);
        return page.Page(input.Game == 1 ? "Suikoden I" : "Suikoden II", "Shuffle", profile.Seed,
            [source, ShuffleLabels.Start(input.StartPoint)],
            [$"Stars of Destiny {version}", $"{rules.ExperienceMultiplier}× XP", $"{rules.PotchMultiplier}× Potch",
                input.IsPreview ? "Uses the selected settings" : "Uses the selected save binding"],
            profile.Fingerprint, chestPolicy);
    }

    private static string Fighter(ShuffleSpoilerInput input, int id) => ShuffleProfiles.GetName(input.Profile.Game, id);

    private static bool HeroChanged(ShuffleSpoilerInput input)
    {
        int hero = input.Game == 1 ? CombatCatalog.TirId : Gsd2CharacterCatalog.ProtagonistId;
        return input.Profile.IncludesProtagonist && input.Profile.Assignments[hero] != hero;
    }

    private static string HeroWeaponLevel(ShuffleSpoilerInput input, int role, int donor)
    {
        if (input.Game == 2 && S2DonorWeapons.IsNatural(donor)) return "Natural weapon";
        if (!input.IsPreview) return "Saved sharpening (minimum 1)";
        return input.Game == 2 && S2DonorWeapons.IsNatural(role) ? "Level 1" : "Original role level";
    }

    private static ShuffleSection Recruits(ShuffleSpoilerInput input)
    {
        bool naturalHero = input.Game == 2 && input.Profile.IncludesProtagonist &&
            S2DonorWeapons.IsNatural(input.Profile.Assignments[Gsd2CharacterCatalog.ProtagonistId]);
        string reference = input.Game == 1 ? "Tir’s weapon level" : naturalHero ? "Riou’s saved weapon level" : "Riou’s weapon level";
        string JoiningLevel(int offset)
        {
            if (offset == 0) return $"Matches {reference} at recruitment";
            int levels = Math.Abs(offset);
            string unit = levels == 1 ? "level" : "levels";
            string direction = offset > 0 ? "above" : "below";
            return $"{levels} {unit} {direction} {reference} at recruitment";
        }
        var section = new ShuffleSection("recruits", "Recruits",
            "Find the original story role to see which fighter takes its place. Story conditions and recruitment timing still apply." +
            (input.WeaponPolicy is "TirVariance" or "RiouVariance" ? " Sharpenable weapons stay between levels 1 and 16." : "") +
            (HeroChanged(input) ? " The hero and the replacement each use their own weapon and range." : "") +
            (naturalHero && input.WeaponPolicy == "RiouVariance" && !input.Rules.Options.ShuffleRecruitWeaponLevels
                ? " The lead has a natural weapon. Joining levels use Riou's saved sharpening, with a minimum reference level of 1." : ""),
            "Original role", "Replacement", "Role ID", "Fighter ID", "Joining weapon");
        foreach (int role in input.Profile.RoleIds)
        {
            int donor = input.Profile.Assignments[role];
            int? offset = ShuffleSpoilerSource.WeaponOffset(input, role, donor);
            string weapon = input.Game == 2 && S2DonorWeapons.IsNatural(donor) ? "Natural weapon"
                : BindingDocument.KeepsCanonical(input.Profile, role) ? $"Own weapon, {HeroWeaponLevel(input, role, donor).ToLowerInvariant()}"
                : offset.HasValue
                ? JoiningLevel(offset.Value)
                : input.Rules.Options.ShuffleRecruitWeaponLevels ? "See starting rolls" : ShuffleLabels.Weapon(input.WeaponPolicy);
            if (input.CastleFounder(role)) weapon = role == 38 ? "Castle start · level 3" : "Castle start · level 5";
            section.Row(role != donor, Fighter(input, role), Fighter(input, donor), role.ToString(), donor.ToString(), weapon);
        }
        return section;
    }

    private static ShuffleSection StartingRolls(ShuffleSpoilerInput input, ShuffleNativeData? data)
    {
        string seed = input.Profile.Seed;
        var rules = input.Rules.Options;
        bool match = input.EquipmentPolicy != "Donor";
        var ids = input.Game == 1 ? CombatCatalog.NormalCombatIds : Gsd2CharacterCatalog.NormalCombatIds;
        var growth = rules.ShuffleRecruitGrowth ? RecruitVariation.Growth(seed, input.Game, ids) : null;
        var columns = rules.ShuffleRecruitStats && rules.IndependentRecruitStats && (input.Game == 1 || data is not null)
            ? RecruitVariation.Independent(seed, input.Game, ids, data is null ? null : data.Level) : null;
        string[] headers = ["Fighter", "Weapon level", "Stats from", "Rune", "Equipment", "Supplies"];
        var section = new ShuffleSection("kits", "Starting rolls",
            "Here’s what each fighter starts with when they join. Story events can change their level or restrict their equipment and runes. Stats are shown before level gains." +
            (input.Rules.ShuffleHeroStats ? " Protagonist rolls include both sides of a swap and take priority over replacement bases." :
                HeroChanged(input) ? " The hero and the replacement use their own growth rates. Each role keeps its level, XP, runes and inventory." : "") +
            (input.Game == 1 ? " The shuffle skips locked slots. The “Unlock character equipment and runes” option can allow compatible menu swaps." : "") +
            (growth is null ? "" : " Growth shows whose natural level-up rates the fighter uses.") +
            (match && rules.ShuffleRecruitItems ? " With matched gear, pocket space and the number of items rolled depend on the role at first join." : ""),
            growth is null ? headers : [.. headers, "Growth from"]);
        void Add(bool changed, int source, params string[] cells) =>
            section.Row(changed, growth is null ? cells : [.. cells, Fighter(input, source)]);
        var stats = input.Game == 1 ? OpenWorldRecruitStats.Assign(seed, rules.ShuffleRecruitStats)
            : data is not null && rules.ShuffleRecruitStats ? Gsd2RecruitRoll.StartingStats(seed, data.Level) : null;
        var fighters = Fighters.ToDictionary(f => f.Id);
        foreach (var (role, donor) in RebuildRecruitRolls.StatAssignments(input).OrderBy(pair => pair.Value))
        {
            string name = Fighter(input, donor);
            // Both sides of the exchange use the fighter's combat profile.
            // A binding alone cannot reconstruct a saved fighter's earned stats.
            var hero = HeroStatPlan.Create(input.Rules, seed, input.Game, role, donor, ids);
            if (hero != null || BindingDocument.KeepsCanonical(input.Profile, role))
            {
                string original = Fighter(input, role);
                string starts = hero == null ? input.IsPreview ? name : "Saved stats kept" :
                    hero.Independent ? OpenWorldSpoiler.AttributeSources(input.Game, hero.Starts.ToArray(), id => Fighter(input, id)) :
                    Fighter(input, hero.Starts[0]);
                Add(role != donor || hero != null, hero?.Growth ?? donor, name, HeroWeaponLevel(input, role, donor),
                    starts, original, original, original);
                continue;
            }
            int rates = growth?[donor] ?? donor;
            string stat = columns is not null ? OpenWorldSpoiler.AttributeSources(input.Game, columns[donor], id => Fighter(input, id))
                : !rules.ShuffleRecruitStats ? name : stats is null ? "Original levels unavailable" :
                stats.TryGetValue(donor, out int from) ? Fighter(input, from) : "Protected";
            string weapon = rules.ShuffleRecruitWeaponLevels ? "Protected" : ShuffleLabels.Weapon(input.WeaponPolicy);
            string rune = rules.ShuffleRecruitRunes ? "Rolled at join" : "Original";
            string equipment = rules.ShuffleRecruitEquipment ? "Rolled at join" : ShuffleLabels.Equipment(input.EquipmentPolicy);
            string supplies = rules.ShuffleRecruitItems ? "Rolled at join" : ShuffleLabels.Equipment(input.EquipmentPolicy);
            if (input.Game == 1 && fighters.TryGetValue(donor, out var f))
            {
                if (rules.ShuffleRecruitWeaponLevels) weapon = ToranRecruitRolls.WeaponLevel(seed, donor).ToString();
                byte id = rules.ShuffleRecruitRunes && !f.FixedRune
                    ? ToranRecruitRolls.Rune(seed, donor, f.Rune, n => n != 13 || f.CanClone) : f.Rune;
                rune = Runes[id] + (f.FixedRune ? " (locked)" : "");
                if (!match)
                {
                    var original = StartingBag(f);
                    var kit = original.Clone();
                    if (rules.ShuffleRecruitEquipment) ToranRecruitRolls.Equipment(seed, donor, kit, f.EquipmentMask, f.Sex, Armor, Retail);
                    if (rules.ShuffleRecruitItems) ToranRecruitRolls.Supplies(seed, donor, kit, i => Items[i].Uses, expanded: rules.ExpandedRecruitItems);
                    equipment = OpenWorldSpoiler.PocketChanges(original, kit, true);
                    supplies = OpenWorldSpoiler.PocketChanges(original, kit, false);
                }
                else if (rules.ShuffleRecruitItems)
                {
                    ushort first = ToranRecruitRolls.FirstSupply(seed, donor, rules.ExpandedRecruitItems);
                    supplies = "First eligible pocket · " + Items[first].Name + (Items[first].Uses > 0 ? $" ×{Items[first].Uses}" : "");
                }
            }
            else if (input.Game == 2 && S2DonorWeapons.IsNatural(donor))
            {
                weapon = "Natural weapon";
                supplies = "No item roll";
            }
            else if (input.Game == 2)
            {
                if (rules.ShuffleRecruitWeaponLevels)
                    weapon = data is null ? "Original levels unavailable" : data.WeaponLevel(donor) is { } level
                        ? $"{level} → {Gsd2RecruitRoll.WeaponLevel(seed, donor)}" : "Protected";
                if (rules.ShuffleRecruitItems)
                    supplies = data is null ? "Original inventory unavailable" : SecondSupplies(data, seed, donor, match, rules.ExpandedRecruitItems);
            }
            if (input.CastleFounder(role))
            {
                weapon = role == 38 ? "3" : "5";
                equipment = "Castle gear matched to fighter";
                supplies = "Medicine ×6";
                stat += role == 38 ? " · LV 8" : " · LV 18";
            }
            Add(input.CastleFounder(role) || rules.ShuffleRecruitWeaponLevels || rates != donor || stat != name || rules.ShuffleRecruitRunes ||
                rules.ShuffleRecruitEquipment || rules.ShuffleRecruitItems, rates, name, weapon, stat, rune, equipment, supplies);
        }
        return section;
    }

    private static string SecondSupplies(ShuffleNativeData data, string seed, int donor, bool match, bool expanded)
    {
        string Describe(byte id) => (data.ItemName(0, id) ?? $"Item #{id}") + $" ×{data.SupplyUses(id)}";
        if (match) return "First eligible pocket · " + Describe(Gsd2RecruitRoll.Supply(seed, donor, 0, expanded));
        var (items, uses, fixedCount) = data.StartingPockets(donor);
        var plan = Gsd2RecruitRoll.SupplyPlan(seed, donor, items, uses, expanded, fixedCount);
        var changes = new List<string>();
        for (int i = 0; i < plan.Length; i++)
            if (plan[i] != 0) changes.Add($"Pocket {i + 1} · {Describe(plan[i])}");
        return changes.Count == 0 ? "No eligible pocket" : string.Join("\n", changes);
    }

    private static ShuffleSection FirstChests(ShuffleSpoilerInput input)
    {
        var section = new ShuffleSection("treasure", "Treasure chests",
            "Alternate rooms with the same collection flag share a reward. Scripted gifts are excluded.",
            "Area", "Room", "Flag", "Original", "Assigned", "Active reward");
        static string Item(int id) => (uint)id < (uint)Items.Length ? $"{Items[id].Name} [#{id}]" : $"Item #{id}";
        foreach (var chest in S1TreasureCatalog.Chests)
        {
            int stock = chest.OriginalItemId;
            int? reward = input.ShuffleChests == false || !chest.IsShuffleEligible ? stock :
                input.S1Treasure is { } saved && saved.TryGetValue(chest.LocationId, out int item) ? item : null;
            string result = reward.HasValue ? Item(reward.Value) : "Unresolved";
            section.Row(reward.HasValue && reward != stock, chest.AreaName, OpenWorldSpoiler.ChestRoom(chest.FlagIndex, chest.FlagMask),
                $"{chest.FlagIndex} / 0x{chest.FlagMask:X2}", Item(stock), result, input.S1TreasurePaused ? Item(stock) + " (paused)" : result);
        }
        return section;
    }

    private static ShuffleSection SecondChests(ShuffleSpoilerInput input, ShuffleNativeData? data)
    {
        var section = new ShuffleSection("treasure", "Treasure chests",
            "Assignments use the original area, map and slot numbers, starting at zero. Alternate story states can share a chest. A planned reward does not confirm collection.",
            "Location", "Original", "Assigned", "Source slot");
        if (data is null)
        {
            section.Row(false, "Unavailable", "Supported Suikoden II game files required", "Unverified", "—");
            return section;
        }
        var plan = input.ShuffleChests == true ? Gsd2ChestPlan.BuildDelivery(input.Profile.Seed, data.Rows, data.Places) : null;
        string Name(int row, int index)
        {
            int key = data.Rows[row][index];
            return $"{data.NameAt(row, index) ?? "Unknown item"} [{key >> 8}/{key & 255}]";
        }
        for (int r = 0; r < data.Rows.Count; r++)
        {
            var (a, m) = data.Places[r];
            for (int i = 0; i < data.Rows[r].Length; i++)
            {
                int key = data.Rows[r][i];
                if (key == 0xffff) break;
                if (!Gsd2ChestPlan.IsOrdinary(key)) continue;
                var (row, index) = plan is not null && plan.TryGetValue((r, i), out var d) ? d : (r, i);
                var donor = data.Places[row];
                string location = $"Area {a} / Map {m} / Slot {i}";
                if (a == 1 && m is 7 or 16)
                    location = "North Swallow Pass" + (i == 0 ? " · Healing pond" : "") + "\n" + location;
                if (a == 1 && m == 20) location += "\nAlternate layout • access unverified";
                if (a == 11 && m == 8 || a == 6 && m == 1 && i >= 3) location += "\nAlternate table • event unverified";
                section.Row(data.Rows[row][index] != key, location, Name(r, i), Name(row, index), $"{donor.Area}/{donor.Map}/{index}");
            }
        }
        return section;
    }

    private static string ChestSetting(ShuffleSpoilerInput input) => input.ShuffleChests switch
    {
        null => "Unresolved • no saved chest policy",
        false => "Original",
        true when input.S1TreasurePaused => "Saved shuffle paused",
        _ => "Shuffled"
    };

    public static string DescribeRebuild(ShuffleSpoilerInput input)
    {
        var rules = input.Rules.Options;
        var table = Settings(input, rebuild: true);
        string Roll(bool enabled) => enabled ? "Shuffled" : "Original";
        var parts = new List<string>
        {
            $"{rules.Difficulty} difficulty   ·   {rules.ExperienceMultiplier}× XP   ·   {rules.PotchMultiplier}× potch",
            $"Enemies   {Roll(rules.ShuffleEnemies)}      Bosses   {Roll(rules.ShuffleBosses)}      Chests   {ChestSetting(input)}",
            $"{(input.Game == 1 ? "Tir" : "Riou")} in shuffle   {(input.Profile.IncludesProtagonist ? "Yes" : "No")}      Permanent Death   {(input.Rules.PermanentLosses ? "On" : "Off")}",
            "",
            "Campaign settings"
        };
        foreach (var (_, cells) in table.Rows.OrderByDescending(row => row.Changed))
            parts.Add(cells[0] + "    " + cells[1].ReplaceLineEndings(Environment.NewLine));
        return string.Join(Environment.NewLine, parts);
    }

    public static string ShuffleEnemySummary(SevenSealsDifficulty profile, bool wider)
    {
        var (physical, magic, other) = EncounterDifficulty.ShuffleEnemyBonuses(profile);
        if (other == 0) return "";
        var range = EncounterDifficulty.ProfilePercent(profile, false, wider);
        return $"Physical power +{physical.Minimum}–{physical.Maximum}%. Magic power +{magic.Minimum}–{magic.Maximum}%. " +
            $"Early attacks have limits. HP and other stats roll {range.Minimum}–{range.Maximum}% of base, then gain another {other}%.";
    }

    private static ShuffleSection Settings(ShuffleSpoilerInput input, bool rebuild)
    {
        var r = input.Rules.Options;
        var table = new ShuffleSection("rules", "Settings",
            "The enemies you face, the drops you get and the gear you wear can change as you play.",
            "Setting", "Value");
        static string Limits(bool enabled, EncounterDifficulty? d)
        {
            if (!enabled) return "Inactive";
            if (d is null) return "Legacy rolls";
            string adaptive = d.Adaptive ? $"Adaptive · level offset {d.AdaptiveLevel.Minimum} to {d.AdaptiveLevel.Maximum} · stat offset {d.AdaptiveStat.Minimum} to {d.AdaptiveStat.Maximum} percentage points" : "Fixed ranges";
            return $"{adaptive}\nLevels {d.Level.Minimum}–{d.Level.Maximum} · stats {d.Stat.Minimum}–{d.Stat.Maximum}%";
        }
        if (!rebuild)
        {
            table.Row(input.ShuffleChests == true, "Treasure chests", ChestSetting(input));
            table.Row(input.Profile.IncludesProtagonist, ShuffleLabels.Setting(input.Game == 1 ? "IncludeTir" : "IncludeProtagonist"),
                input.Profile.IncludesProtagonist ? "On" : "Off");
        }
        table.Row(input.Rules.UseHeroBaseStats || input.Rules.ShuffleHeroStats, "Protagonist stats",
            input.Rules.ShuffleHeroStats ? "Seeded rolls, including both sides of a swap" :
            input.Rules.UseHeroBaseStats && HeroChanged(input) ? "Use each replacement’s own stats on rebuild" :
            "Keep saved stats on rebuild");
        if (!rebuild || input.Rules.PermanentLosses)
            table.Row(input.Rules.PermanentLosses, "Permanent Death", !input.Rules.PermanentLosses ? "Off" :
                input.Game == 1 ? "On · Permanent losses count from Toran Castle. Fallen fighters can appear in required scenes. Losses can affect the ending."
                    : "On · Fallen fighters can appear in required scenes. F6 lists them separately from active fighters and Convoy.");
        table.Row(input.EquipmentPolicy != "MatchRole", "Joining inventory & equipment", ShuffleLabels.Equipment(input.EquipmentPolicy));
        string defaultWeapon = input.Game == 1 ? "TirVariance" : "RiouVariance";
        table.Row(r.ShuffleRecruitWeaponLevels || input.WeaponPolicy != defaultWeapon, "Joining weapon level",
            r.ShuffleRecruitWeaponLevels ? "Randomized" : ShuffleLabels.Weapon(input.WeaponPolicy));
        if (r.UsesProfileStats)
        {
            string regular = ToranEncounterPlan.RegionalShuffle(r)
                ? ShuffleEnemySummary(r.Difficulty, r.WiderStats) : "";
            table.Row(r.Difficulty != SevenSealsDifficulty.Original, "Encounter curve", r.Difficulty + " · HD difficulty is separate." +
                (regular.Length == 0 ? " Shuffled opponents keep their own physical and magical attacks." : ""));
            foreach (bool boss in new[] { false, true })
            {
                if (!boss && regular.Length > 0)
                {
                    table.Row(true, "Enemy scaling", regular + " Levels match the original encounter.");
                    continue;
                }
                var percent = EncounterDifficulty.ProfilePercent(r.Difficulty, boss, r.WiderStats);
                string late = boss && r.ScalesEndgameBosses ? $" Once the median level of your living party exceeds 60, affected bosses can have up to {ToranEncounterPlan.HpLimit(r, true, 99, input.Game == 2):N0} base HP each." : " Levels match the original encounter.";
                string stats = percent.Minimum == percent.Maximum
                    ? $"{percent.Minimum}% of base stats."
                    : $"{percent.Minimum}–{percent.Maximum}% of base stats.";
                table.Row(percent.Minimum != 100 || percent.Maximum != 100 || (boss && r.ScalesEndgameBosses),
                    boss ? "Boss scaling" : "Enemy scaling", stats + late);
            }
        }
        else
        {
            table.Row(r.ShuffleEnemyStats, "Enemy scaling", Limits(r.ShuffleEnemyStats, r.EnemyDifficulty));
            table.Row(r.ShuffleBossStats, "Boss scaling", Limits(r.ShuffleBossStats, r.BossDifficulty));
        }
        if (r.StoryProfiles)
            table.Row(r.ScalesEndgameBosses, "Endgame boss scaling", r.ScalesEndgameBosses
                ? "Bosses can scale up to level 99 once the median level of your living party exceeds 60." : "Off");
        if (r.StoryProfiles)
            table.Row(r.GraduatedExperience, "Graduated XP ceiling", r.GraduatedExperience
                ? "Limits XP from stronger enemies until the median level of your living party reaches 30. Fortune, variant bonuses and the XP multiplier apply afterward."
                : "Off. The game calculates the usual XP, then applies any variant bonus and the XP multiplier.");
        foreach (var (active, setting, details) in VariantSettings(r)) table.Row(active, setting, details);
        foreach (var (key, feature) in StoryRandomizerRules.FeatureKeys)
        {
            if (rebuild && feature is OpenWorldFeatures.Enemies or OpenWorldFeatures.Bosses) continue;
            if (r.UsesProfileStats && feature is OpenWorldFeatures.EnemyStats or OpenWorldFeatures.BossStats) continue;
            bool active = (r.Features & feature) != 0;
            string label = ShuffleLabels.Setting(key);
            table.Row(active, label, active ? "On" : "Off");
        }
        return table;
    }
}
