using System;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private const string EndgameBossHpTip = "HD difficulty applies after the profile's HP cap. " +
        "Set Suikoden Fix Enemy HP to 1× to keep the full value. Other multipliers can cap HP at 32,767.";

    private readonly ToolTip _settingTips = new()
    {
        InitialDelay = 400,
        ReshowDelay = 150,
        AutoPopDelay = 12000,
        ShowAlways = true
    };

    private static T Tip<T>(T control, string description) where T : Control
    {
        control.AccessibleDescription = description;
        return control;
    }

    private void RegisterSettingTips(Control root)
    {
        foreach (Control control in root.Controls)
        {
            if (!string.IsNullOrWhiteSpace(control.AccessibleDescription))
            {
                _settingTips.SetToolTip(control, control.AccessibleDescription);
                // NumericUpDown is a composite control: its text and arrows receive the mouse.
                if (control is NumericUpDown)
                    foreach (Control part in control.Controls)
                        _settingTips.SetToolTip(part, control.AccessibleDescription);
            }
            RegisterSettingTips(control);
        }
    }

    private static string SettingTip(string id) => SettingHelp(id)
        ?? throw new InvalidOperationException("Missing launcher help for " + id + ".");

    private static string? SettingHelp(string id)
    {
        string key = id.StartsWith("world.", StringComparison.Ordinal) ? id[6..]
            : id.StartsWith("s1.story.", StringComparison.Ordinal) || id.StartsWith("s2.story.", StringComparison.Ordinal)
                ? id[9..] : id;
        return key switch
        {
            "ShuffleRecruitGrowth" => "Each fighter inherits another fighter's growth pattern. Starting stats stay separate.",
            "IndependentRecruitStats" => "Roll HP and each stat separately. Turn on Starting stats or Shuffle protagonist stats first.",
            "ExpandedRecruitItems" => "Add more items to eligible starting pockets. Requires Starting items. Protected equipment stays in place.",
            "MixedFormations" when id == "s2.story.MixedFormations" => "Allow different groupings with the same headcount. Original, Hard and Expert keep the number of enemies at each level.",
            "MixedFormations" => "Allow different enemy groupings with the same total headcount. Requires Shuffle regular enemies.",
            "MoreBosses" => "Add compatible opponents to boss shuffling. Multi-phase fights and story checks stay protected.",
            "WiderStats" => "Widen the base HP and non-attack stat range by 15 points at each end. Original becomes 85–115%. Attack bonuses and Custom sliders stay the same.",
            "EnemyVariants" => "Each eligible species and formation has about a 22% chance of a veteran and 8% of an elite. Their defensive and speed stats rise 10% or 20%. Bonuses apply within the game's limits.",
            "VariantAbilities" => "Give each Veteran and Elite one seeded ability. The original encounter level limits offensive bonuses to 0% through level 10, 5% through 20 and 10% through 35. Bosses use a separate set. Turn off for stats and rewards only.",
            "BossVariants" => "About 22% veteran and 8% elite for supported bosses. Better XP, potch and rare drop odds apply within the game's limits. Bosses keep their own actions, with no extra healing.",
            "shared.enabled" => "Leave this on to play your campaign. Choose Plugins Only or Vanilla to use your regular Steam saves.",
            "s1.seed" or "s2.seed" => "Use the same seed, game, mode and settings to reproduce a new campaign. Changing it does not reseed an existing save.",
            "s1.includeHero" => "Tir and his replacement each use their own weapon and growth rates. Story runes, gear and sharpening stay with each role. Unavailable with Permanent Death.",
            "s2.includeHero" => "Riou and his replacement each use their own weapon, range and growth rates. Story runes, gear and sharpening stay with each role. Unavailable with Permanent Death.\nFor eight directions, leave Disable diagonal movement unchecked. Without custom animations, replacements face sideways on diagonals and take faster steps when running.",
            "s1.start" => "Start with the original opening or skip ahead to the Viktor checkpoint. Only affects new games.",
            "s2.start" => "Start with the original opening or begin in Viktor's camp before Pohl's chores. Only affects new games.",
            "s1.joiningWeaponLevel" or "s2.joiningWeaponLevel" =>
                "Turn off Starting weapon levels under Randomization to use this choice. Otherwise the seed picks a level from 1 to 16.\n" +
                "Eligible recruits can start within 3 levels of the hero’s weapon, match the original character or start at level 1. Story-protected weapons keep their level." +
                (key == "s2.joiningWeaponLevel" ? "\nNatural weapons stay at level 0. If the lead uses one, Riou ±3 uses his saved sharpening level, starting at 1." : ""),
            "s1.joiningEquipment" or "s2.joiningEquipment" => "On first join, use the original role's inventory and compatible gear, or keep the replacement fighter's own starting inventory.",
            "s1.chests" or "s2.chests" => "Shuffle chest rewards in a new campaign. Existing saves keep the same rewards.",
            "s1.unites" or "s2.unites" => "Make Unite attacks use the fighters actually in your party instead of the original characters they replaced.",
            "s1.WarehouseMenu" => "Open Roc's Warehouse from Items after recruiting him, without traveling back to headquarters.",
            "s1.SharedBattleItems" => "Use consumables held by other living members of the active party during battle.",
            "s1.OptimizeEquipment" => "Add Optimize to the Equipment menu so you can equip compatible gear with one command.",
            "s1.OptimizeSources" => "Choose which inventories Optimize can pull equipment from.",
            "s1.MatchViktorStarterLevels" => "When skipping to Viktor, raise the starting companions to Tir's level.",
            "s1.treasureEnabled" => "Legacy treasure switch. The launcher manages it to preserve saved chest policies.",
            "s1.talismanPreview" => "Enable the legacy shuffled Talisman battle preview. Use standard turn-based combat.",
            "shared.dialogue" => "Show the names of your shuffled characters in supported English dialogue. Some lines keep the original names.",
            "shared.view" => "Choose the status panel shown at launch. F6 cycles Full, Compact and Hidden during play.",
            EquipmentLockOptions.SettingId => "Remove character-specific equipment and rune locks without bypassing gear compatibility, rune slots or story locks.",
            EquipmentLockOptions.UnrestrictedId => "Unlock fixed starting gear and runes for every hero. Ignore class, level and affinity requirements for ordinary rune slots and matching gear. Story runes stay protected.",
            S1ShopEquipmentOptions.SettingId => "In Suikoden I, equip eligible purchases immediately or bag them. Replaced gear goes to the selected character's inventory.",
            "ProgressiveTravel" => "New Seven Seals games begin on foot. Turn this off to start with access to the boat and airship.",
            "AirshipMap" => "Continuous world streams sharper terrain in HD and lets you fly across the ocean to the opposite coast. Original overworld uses the game's regional maps.",
            "RecruitmentMode" => "Choose how the party roster works. Permanent losses remove fallen fighters from the roster for the rest of the run.",
            "PermanentRosterLosses" when id.StartsWith("s1.", StringComparison.Ordinal) =>
                "New games begin at Toran Castle after naming it, with a prepared party. Fallen recruits are lost permanently but can appear in story scenes. F6 lists the Fallen. Turn this off to open your previous Shuffle saves.",
            "PermanentRosterLosses" => "Fallen fighters are lost permanently and leave combat slots after battle. They can appear in story scenes. The full F6 panel lists them under Fallen. Page Up and Page Down turn the pages.",
            "ShuffleRecruits" => "Move recruitable fighter identities between eligible recruitment sites. Turn off to keep the usual identities.",
            "MatchRecruitLevelsToTir" => "Match Tir's current level on first join. Turn off to recruit at level 1.",
            "ShuffleRecruitRunes" => "Give eligible recruits a seeded starting rune loadout instead of their usual runes.",
            "ShuffleRecruitEquipment" => "Give eligible recruits seeded starting gear they can equip.",
            "ShuffleRecruitItems" => "Shuffle eligible recruits' initial carried items. This does not reroll items you acquire later.",
            "UseHeroBaseStats" => "Rebuild both sides of a protagonist swap from each fighter’s own HP, stats and growth at the saved level. New games already use replacement bases.",
            "ShuffleHeroStats" => "Roll starting HP and stats from the seed, even if the protagonist stays in place. Covers both sides of a swap and overrides replacement bases. Roll each starting stat and growth options also apply.",
            "ShuffleRecruitStats" => "Vary recruits' starting stats instead of always using their usual starting values.",
            "ShuffleRecruitWeaponLevels" => id == "world.ShuffleRecruitWeaponLevels"
                ? "The seed picks a level from 1 to 16 for eligible weapons. With this off, they start at level 1. Challenge keeps this off. You can still sharpen weapons at a blacksmith."
                : "The seed picks a level from 1 to 16 for eligible weapons. This overrides Joining weapon level under Characters. Turn this off to use that choice.\n" +
                    (id == "s2.story.ShuffleRecruitWeaponLevels" ? "Natural weapons stay at level 0. " : "") +
                    "Story-protected weapons keep their level. You can still sharpen weapons at a blacksmith.",
            "ShuffleEnemies" => "Swap eligible regular encounter formations. This is separate from changing enemy levels and stats.",
            "ShuffleBosses" => "Swap eligible boss encounters. Scripted fights can keep their original boss.",
            "EndgameBossScaling" => "When enabled, supported bosses scale above a living party median of 60, up to level 99. Custom keeps its own ranges.",
            "Difficulty" when id is "s1.story.Difficulty" or "s2.story.Difficulty" => "Hard and Expert increase regular enemies’ HP and other stats. With Permanent Death off, they also boost physical and magic power. Early attacks have limits. Boss scaling and variants are separate.",
            "Difficulty" when id != "world.Difficulty" => "Original keeps the usual stats. You can still shuffle enemies, add variants, widen stat ranges or scale endgame bosses.",
            "Difficulty" => $"Original, Hard and Expert keep ordinary enemy levels and scale guardians. Above party level {OpenWorldOptions.EndgameLevel}, bosses also scale up to level 99. Choose Custom for sliders and regional presets.",
            "GraduatedExperience" => "The highest defeated enemy above the party median sets a per-fighter XP ceiling. Gaps of 1, 2, 3 and 4+ levels allow 1,250, 1,500, 1,750 and 2,000 base XP. Add 1,000 for each level a fighter trails the median and 500 per party level above 20. The ceiling ends at 30.",
            "ShuffleEnemyStats" => id == "world.ShuffleEnemyStats"
                ? "Vary regular enemy levels and stats independently of shuffling. New Seven Seals games also apply these settings to palace guards. STR and MAG stay with the enemy you face."
                : "Vary regular enemies' levels and stats independently of whether their formations are shuffled.",
            "ShuffleBossStats" => id == "world.ShuffleBossStats"
                ? "In Seven Seals, guardians always use boss settings, even with this switch off. New campaigns keep each boss’s original STR and MAG."
                : "Vary bosses' levels and stats independently of whether boss identities are shuffled.",
            "ShuffleEnemyDrops" => "Change which items eligible enemies can drop after battle.",
            "ShuffleDropRarity" => "Vary how likely eligible enemy drops are, separately from changing the items themselves.",
            "ExpandedBossPool" => "New Seven Seals runs use seven distinct guardians. Shell Venus and Sonya can also appear as shuffled bosses. Turn this off for the original five guardian forms.",
            "ShuffleItemShops" => "Shuffle eligible item shop stock without changing equipment shop stock.",
            "ShuffleEquipmentShops" => "Shuffle eligible equipment shop stock without changing ordinary item shop stock.",
            "ShufflePrices" => "Vary the purchase prices of eligible shop goods.",
            "GasparInKaku" => "Make Gaspar's Chinchirorin game available in Kaku in Seven Seals.",
            "ExperienceMultiplier" => id == "world.ExperienceMultiplier"
                ? "Multiply each fighter’s battle XP by 1× to 4×. In Seven Seals the graduated ceiling, if enabled, applies before Fortune and the multiplier."
                : "Multiply battle XP by 1× to 4×. Above 1×, this setting takes priority over Experience in Suikoden Fix.",
            "PotchMultiplier" => id == "world.PotchMultiplier"
                ? "Multiply the potch you earn in battle by 1× to 4×."
                : "Multiply battle potch by 1× to 4×. Above 1×, this setting takes priority over Potch in Suikoden Fix.",
            "tracker.enabled" => "Send Seven Seals progress to PopTracker in real time. You can still use the pack manually when this is off.",
            "tracker.autoOpen" => "Open the Seven Seals PopTracker pack when you launch the game. Requires live tracking.",
            "tracker.mode" => "Standard shows accessible checks, Blind hides undiscovered locations, and Developer can reveal rewards before you find them.",
            "fix.RememberBattleSpeed" => "Keep your selected battle speed for the next fight instead of resetting it.",
            "fix.RecoverHpAfterBattle" => "Restore party HP automatically when a battle ends.",
            "fix.RecoverMpAfterBattle" => "Restore party rune spell charges automatically when a battle ends.",
            "fix.EncounterRateMultiplier" => "Scale the frequency of random encounters. 1.0 is unchanged and lower values mean fewer fights.",
            "fix.ToggleDash" => "Press the dash button once to start running and again to stop instead of holding it.",
            "fix.DisableDiagonalMovements" => "Limit movement to up, down, left and right.",
            "fix.StallionBoons" => "Run on the world map and unlock 4x battle speed without Stallion.",
            "fix.InstantMessage" => "Reveal dialogue text immediately rather than one character at a time.",
            "fix.InstantShop" => "Skip waiting animations for shop actions such as sharpening weapons and appraising items.",
            "fix.SkipSplashscreens" => "Skip the startup logos when the game opens.",
            "fix.SkipMovies" => "Skip the opening movies when starting the game.",
            "fix.SaveAnywhere" => "Set the slot used by F1 or controller Select: -1 disables the shortcut, 0 uses the last slot, and 1–99 selects a slot.",
            "fix.SaveSlots" => "Choose Game default to keep the usual number of manual save slots, or choose a count from 16 to 99.",
            "fix.ExitApplication" => "Exit from the title selection screen with Esc or controller Start.",
            "fix.ResetGame" => "Return to the title screen with Esc + R, or controller Start + both shoulder buttons.",
            "fix.PauseGame" => "Pause the game and its timers with Tab or controller Start.",
            "fix.UncapMoney" => "Allow the party to hold more potch than the usual wallet cap.",
            "fix.RareFindsAlwaysInStock" => "In Suikoden II, keep rare finds in shop stock. One-time items still cannot be bought twice.",
            "fix.EasyMinigames" => "Make supported minigames count as wins and make fishing catches immediate.",
            "fix.BetterSanchez" => "In Suikoden I, make Ted and Odessa available in Sanchez's party menu.",
            "fix.BetterLeona" => "In Suikoden II, expand Leona's party menu: recruited McDohl, and both Kasumi and Valeria after recruiting either one.",
            "fix.MoreTeleportLocations" => "In Suikoden II, add Gregminster and Radat's secret room to teleport destinations after visiting them.",
            "fix.InstantRichmondInvestigation" => "In Suikoden II, get Richmond's investigation results without the usual wait.",
            "fix.PlayerDamageMultiplier" => "Scale damage dealt by the player party. 1.0 leaves damage unchanged.",
            "fix.MonsterDamageMultiplier" => "Scale damage dealt by enemies. 1.0 leaves damage unchanged.",
            "fix.MonsterHealthMultiplier" => "Scale enemy maximum HP. 1.0 leaves HP unchanged.",
            "fix.ExperienceMultiplier" => "If Experience under Randomization is above 1×, Shuffle uses that multiplier for XP. In Seven Seals, set XP under Randomization.",
            "fix.MoneyMultiplier" => "If Potch under Randomization is above 1×, Shuffle uses that multiplier. In Seven Seals, set Potch under Randomization.",
            "fix.LootMultiplier" => "Scale the chance of enemy item drops. 1.0 leaves the normal drop chance unchanged.",
            "fix.FPS" => "Use -1 for the game setting or 0 for no limit. A positive number sets the maximum frames per second.",
            "fix.Vsync" => "Synchronize frames with the display: -1 uses the game setting, 0 turns it off, and 1 turns it on.",
            "fix.Width" => "Set the display width in pixels. Use -1 to leave it to the game.",
            "fix.Height" => "Set the display height in pixels. Use -1 to leave it to the game.",
            "fix.Fullscreen" => "Choose Game default to follow the game’s display setting, or select Windowed or Fullscreen. Existing (2) and Existing (3) stay in effect until you choose another mode.",
            "fix.NoFrameSkip" => "Prevent the game from skipping frames. Use only at a steady 60 FPS to avoid changing game speed.",
            "fix.DisableVignette" => "Remove the general darkening around the edges of the screen.",
            "fix.DisableMaskedVignette" => "Remove the separate vignette used with scene masks.",
            "fix.DisableDepthOfField" => "Disable the distance-based blur effect.",
            "fix.SmoothSprites" => "Use a smoother sprite filter. Pixel edges will look softer.",
            "fix.BloomMultiplier" => "Scale the glow around bright objects. 0 disables bloom and 1.0 leaves it unchanged.",
            "fix.SpedUpMusic" => "Music during fast-forward: -1 game default, 0 unchanged, 1 higher pitch, 2 faster at certain speeds, 3 follows game speed.",
            "fix.SpedUpSoundEffect" => "Sound effects during fast-forward: -1 game default, 0 unchanged, 1 higher pitch.",
            "fix.DisableMessageWindowSound" => "Mute the sound played by dialogue windows.",
            "fix.DisableStartledSound" => "Mute the startled-character sound effect.",
            "fix.SpeedHackFactor" => "Set the fast-forward speed used by T or controller R2. 1 means normal speed.",
            "fix.DisableAutoSaveNotification" => "Hide the autosave notice without disabling autosaves.",
            "fix.EditSave" => "Allow JSON save editing through Suikoden Fix. Back up your saves before enabling this.",
            "fix.BackupSave" => "Keep this many recent Suikoden Fix save backups. 0 disables the backups.",
            "s1.mode" or "s2.mode" => "Legacy configuration for how character roles are assigned. Use the launcher mode picker for new games.",
            "s1.companions" or "s2.companions" => "Legacy fixed-roster fighter IDs. Only read by fixed-roster campaigns.",
            "LiberationStart" => "Legacy Liberation setting for where a new campaign begins.",
            "LiberationFlight" => "Legacy Liberation setting for earning the airship or having it from the start.",
            "PannuYakuta" => "Enable the alternate Pannu Yakuta battle in legacy Liberation campaigns.",
            "atb.Enabled" => "Enable the legacy Suikoden I battle preview with SPD gauges.",
            "atb.OneShotAttack" => "Make the first manually queued attack wait for its SPD gauge in round one.",
            "atb.ActiveAtb" => "Schedule heroes and enemies by SPD charge in ordinary manual Attack and Defend rounds.",
            "atb.RepeatTurns" => "Let eligible fighters act again after completing an action and refilling their SPD gauge.",
            "atb.ReadyCommands" => "Choose a command for each hero individually when their SPD gauge fills.",
            "atb.NativeReadyMenus" => "Use the game's own command and target menus for each ready hero.",
            "atb.NativeSpdMeters" => "Show SPD charge beside combatants on the Suikoden I battle screen.",
            "atb.ActiveInput" => "Allow ready heroes to queue commands while battle actions are playing.",
            "atb.EnemyDexCharge" => "Let enemy DEX boost SPD gauge charge, up to a capped bonus.",
            "atb.OpeningCharge" => "Start combatants with some gauge charge based on SPD, with random variation and a possible DEX bonus.",
            "ctb.Enabled" => "Use the legacy timeline-based Suikoden I battle preview instead of ATB scheduling.",
            "ctb.Break" => "Let damage fill enemy Break gauges. Breaking an enemy delays its next turn.",
            "ctb.ReserveSupport" => "Let eligible reserve fighters advance an ally after every four completed hero actions.",
            "ctb.ReserveRoleIds" => "Enter up to two reserve fighter IDs separated by a comma, for example 12,24. Leave this blank to pick reserves automatically.",
            _ => DifficultyHelp(key, id.StartsWith("world.", StringComparison.Ordinal))
        };
    }

    private static string? DifficultyHelp(string key, bool world)
    {
        bool boss = key.StartsWith("Boss", StringComparison.Ordinal);
        string prefix = boss ? "Boss" : "Enemy";
        if (!key.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string target = boss ? "bosses" : "regular enemies";
        string basis = world
            ? "In Custom, 100% uses stats normalized for the rolled level. HD difficulty and Suikoden Fix's Enemy HP setting can further change HP."
            : "100% is unchanged.";
        return key[prefix.Length..] switch
        {
            "Adaptive" => $"Center the level range for {target} on the median level of living active fighters. The absolute limits still apply.",
            "LevelMin" => $"Lowest permitted level for {target}, even with Adaptive on.",
            "LevelMax" => $"Highest permitted level for {target}, even with Adaptive on.",
            "StatMin" => $"Smallest permitted stat multiplier for {target}. {basis}",
            "StatMax" => $"Largest permitted stat multiplier for {target}. {basis}",
            "AdaptiveLevelMin" => $"With Adaptive on, set the lower level offset for {target} relative to the party's median level.",
            "AdaptiveLevelMax" => $"With Adaptive on, set the upper level offset for {target} relative to the party's median level.",
            "AdaptiveStatMin" => $"Lowest adaptive stats for {target} before the overall limits apply. The slider shows 95% for a saved offset of -5 points.",
            "AdaptiveStatMax" => $"Highest adaptive stats for {target} before the overall limits apply. The slider shows 105% for a saved offset of +5 points.",
            _ => null
        };
    }

    private static string AdvancedTip(string key, SettingDefinition? definition, string? nativeHelp)
    {
        string? help = definition is null ? nativeHelp : SettingHelp(definition.Id) ?? nativeHelp;
        if (definition is null)
            return help ?? $"Check the plugin's guide for the values you can use for {key}.";
        string valid = definition.Kind switch
        {
            SettingKind.Boolean => "Values: true or false.",
            SettingKind.Choice => "Values: " + string.Join(", ", definition.Choices!) + ".",
            SettingKind.Number or SettingKind.Integer => FormattableString.Invariant($"Range: {definition.Minimum:G} to {definition.Maximum:G}."),
            SettingKind.Seed => "Enter up to 128 characters.",
            SettingKind.Companions => "Enter five comma-separated fighter IDs.",
            SettingKind.ReserveRoles => "Enter up to two comma-separated fighter IDs.",
            _ => ""
        };
        return $"{help} {valid} Default: {(definition.DefaultValue.Length == 0 ? "blank" : definition.DefaultValue)}.".TrimStart();
    }
}
