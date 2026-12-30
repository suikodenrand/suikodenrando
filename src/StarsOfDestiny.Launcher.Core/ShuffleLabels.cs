using System;
using System.Linq;
using System.Text.RegularExpressions;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Launcher.Core;

public static class ShuffleLabels
{
    public static string Start(string? point) => point switch
    {
        "Opening" => "Beginning of the game",
        "BeforeViktor" => "Before meeting Viktor",
        "ViktorCamp" => "Viktor’s camp",
        null => "Story start unrecorded",
        _ => point
    };

    public static string Weapon(string policy) => policy switch
    {
        "TirVariance" => "Tir's current weapon level ±3",
        "RiouVariance" => "Riou's current weapon level ±3",
        "MatchRole" => "Match original character",
        "Level1" => "Level 1",
        "Donor" => "Replacement's starting weapon level",
        _ => policy
    };

    public static string Equipment(string policy) => policy switch
    {
        "MatchRole" => "Original role's starting inventory",
        "Donor" => "Replacement's starting inventory",
        _ => policy
    };

    internal static string Value(SettingDefinition setting, string text)
    {
        if (bool.TryParse(text, out bool enabled)) return enabled ? "On" : "Off";
        string value = setting.Choices?.FirstOrDefault(choice => choice.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)) ?? text;
        return setting.Key switch
        {
            "Point" => Start(value),
            "JoiningWeaponLevel" => Weapon(value),
            "JoiningEquipment" => Equipment(value),
            "OptimizeSources" => value switch
            {
                "Personal" => "Own pockets",
                "Warehouse" => "Own + Warehouse",
                "PartyAndWarehouse" => "Party + Warehouse",
                _ => value
            },
            _ => value
        };
    }

    internal static string Setting(string key) => key switch
    {
        "Point" => "New game starts",
        "JoiningWeaponLevel" => "Joining weapon level",
        "JoiningEquipment" => "Joining inventory & equipment",
        "IncludeTir" => "Include Tir in character shuffle",
        "IncludeProtagonist" => "Include Riou in character shuffle",
        "UseHeroBaseStats" => "Use replacement base stats on rebuild",
        "ShuffleHeroStats" => "Shuffle protagonist stats",
        StoryRandomizerRules.PermanentLossesKey => "Permanent Death",
        "ShuffledUnitesPreview" => "Enable shuffled-character Unite attacks",
        "ShuffledTalismanPreview" => "Shuffled Talisman battle preview",
        "ShuffleChests" => "Shuffle treasure chests",
        "ShuffleEnemies" => "Shuffle regular enemies",
        "ShuffleEnemyStats" => "Randomize enemy stats",
        "ShuffleBossStats" => "Randomize boss stats",
        "ShuffleItemShops" => "Shuffle item shop stock",
        "ShuffleEquipmentShops" => "Shuffle equipment shop stock",
        "ShufflePrices" => "Randomize shop prices",
        "ShuffleRecruitRunes" => "Shuffle starting runes",
        "ShuffleRecruitItems" => "Shuffle starting items",
        "ShuffleRecruitEquipment" => "Shuffle starting equipment",
        "ShuffleRecruitWeaponLevels" => "Shuffle starting weapon levels",
        "ShuffleRecruitStats" => "Shuffle starting stats",
        "ShuffleRecruitGrowth" => "Shuffle growth rates",
        "IndependentRecruitStats" => "Roll each starting stat",
        "ExpandedRecruitItems" => "Wider starting item pool",
        "MixedFormations" => "Mix formation types",
        "MoreBosses" => "More boss opponents",
        "WiderStats" => "Wider difficulty ranges",
        "GraduatedExperience" => "Graduated XP ceiling",
        "ExperienceMultiplier" => "XP multiplier",
        "EnemyAdaptive" => "Adaptive enemy difficulty",
        "BossAdaptive" => "Adaptive boss difficulty",
        "WarehouseMenu" => "Warehouse in Items after recruiting Roc",
        "SharedBattleItems" => "Share active party items in battle",
        "OptimizeEquipment" => "Show Optimize in the Equipment menu",
        "OptimizeSources" => "Inventories used by Optimize",
        "MatchViktorStarterLevels" => "Level companions to Tir on Viktor skip",
        "ReplaceCharacterMentions" => "Use shuffled character names in supported dialogue",
        "ViewMode" => "Initial F6 panel",
        EquipmentLockOptions.UnrestrictedKey => "Unlock all gear and rune slots",
        "RecoverHpAfterBattle" => "Restore HP after battles",
        "RecoverMpAfterBattle" => "Restore MP after battles",
        "RareFindsAlwaysInStock" => "Keep rare finds in stock",
        "BetterSanchez" => "Suikoden I · Ted and Odessa in Sanchez's menu",
        "BetterLeona" => "Suikoden II · Expanded Leona party choices",
        "MoreTeleportLocations" => "Suikoden II · Extra visited teleport locations",
        _ => Regex.Replace(key, "(?<=[a-z])[A-Z]", match => " " + match.Value.ToLowerInvariant())
    };
}
