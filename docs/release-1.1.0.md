# Stars of Destiny 1.1.0

Build your own Shuffle preset, try it on a copy of a favorite save and see how your new party handles Veterans and Elites. Both games now show each enemy’s level and remaining HP in the battle target list.

## Before upgrading

Back up your saves, matching campaign files and settings together. Close the game, launcher and editors before replacing files. Keep the launcher, editor and randomizer libraries together from the same release.

- **Windows Setup** includes the loader and plugins. To update an existing Setup installation, choose the same game folder and select **Repair**.
- **Mod-Only ZIP** requires BepInEx 6.0.0-be.697+5362580 for Windows x64 IL2CPP. Follow the manual upgrade instructions in the archive.
- **Standalone launcher** requires matching 1.1.0 plugins. Choose one of the full downloads to upgrade from an earlier release.

Your current save keeps its campaign choices. You can keep playing it as usual. To try a different shuffle, start a new game or create a separate copy with **Save bindings**. Older versions may reject an extra rune slot holding a passive or technique rune. Keep a backup from before the upgrade if you plan to return to an older version.

## Shuffle in both games

- **Shuffled-character Unite attacks** start enabled in both games and every built-in Shuffle preset. Unite attacks follow the fighters in your party. You can turn them off under **Battle** and save that choice in a personal preset.
- Open **Presets** to choose a built-in configuration or save your own. **Characters only** keeps the original enemy stats and rewards with the optional combat modifiers off. Changing difficulty alone preserves other selected options. The game's own difficulty still applies.
- You can [try a preset on a copy of your save](shuffle-save-presets.md). If there's a rune in the protagonist's extra slot, remove it at a Rune Master and save again first. In **Shuffle**, open **Save bindings → Import / rebuild save…**. Choose your source save, preset and seed, then pick an empty manual slot for the copy. Select **Preview rebuild** and check the changes. Close the game, then select **Create rebuilt save**. The copy keeps your story progress, levels, XP, items and equipment. Rebuilding stats can replace previous growth rolls and stat-stone bonuses.
- **Use replacement base stats** rebuilds both sides of a protagonist swap at their saved levels. **Shuffle protagonist stats** uses the seed even if the protagonist stays in place. Both options start off. When you select both, the seeded stats take priority.
- **Quality of Life → Equipment and runes → Unlock all gear and rune slots** relaxes class, level and affinity requirements and lets you remove fixed starting gear and ordinary runes. Enable it separately for each game. Soul Eater, Bright Shield and Black Sword stay protected. Turning the option off restores the normal restrictions on the next launch. It leaves saved equipment changes in place.
- Choose **Original**, **Hard**, **Expert** or **Custom**. Endgame boss scaling is a separate choice for Shuffle. Optional stronger variants have distinct colors and titles.
- In **Variety → Stronger variants**, turn on **Enemy variants**, **Boss variants** or both. **Variant Abilities** starts checked. The seed gives each eligible Veteran or Elite one ability from a pool of 18. Bosses use a smaller selection. Names such as **Armored Killer Ivy** reveal the ability. Amber marks Veterans and violet marks Elites. Abilities add no attack damage when the lowest original enemy level in the group is 10 or below.
- Older campaigns keep their existing variant rules. To try the new options, start a new campaign or rebuild a copy of a compatible Shuffle save. Saves that already track permanent losses can't be rebuilt.
- The battle target list displays levels and current and maximum HP. Identical enemies have separate health values.
- Generate a spoiler report for a seed or a saved campaign. Use the saved campaign when comparing an existing playthrough with changed defaults.
- Windows Setup and the Mod-Only ZIP include **Shuffle Animations 0.4.2**. See your shuffled cast in movement and story scenes. New Shuffle profiles use it automatically. Existing profiles keep your choice. Open **Plugins → Shuffle Animations** to change it for the selected game.

With Permanent Death off, regular enemies get stronger even if you keep the original enemy groups. Hard adds 20–30% physical power and 15–25% magic power, then increases rolled HP and other non-attack stats by 10%. Expert adds 30–40% physical power, 25–35% magic power and 20% to rolled HP and other non-attack stats. Early attacks have limits. These changes take effect in new battles on existing Shuffle saves. Bosses have separate settings.

## Suikoden I

- Shuffled opponents use their own stats scaled for the encounter. Boss protection against instant death is preserved.
- The additional protagonist rune slot accepts spell, technique and passive orbs at the Rune Master. Equip a Water Rune alongside Soul Eater and use the field Rune menu to heal between battles.

## Suikoden II

On Original, Hard and Expert, shuffled groups keep the original number of enemies at each level. Each replacement keeps its own strengths, with HP and defenses adjusted to the encounter level. Levels 1–13 retain more physical attack power, including physical special moves.

In Shuffle, once Riou has Bright Shield, equip a spell rune at a Rune Master. Open **Runes** outside battle, highlight Riou or his right-hand row, and press **Left** or **Right** to switch between the two runes. Confirm the rune to choose a spell. Field spells such as Drops of Kindness use the usual charges.

With **Unlock all gear and rune slots** enabled, a hero with zero affinity for a battle spell gets the spell's full base power. This also applies to Shining Light. Other affinity grades, spell charges and the chance of a spell backfiring stay the same. Magic and enemy defenses still affect damage. Blacksmiths can also remove fixed ordinary weapon runes.

## Comparing battles and getting help

In Suikoden I Shuffle, the local `s1-combat.log` records opening party stats, equipment and runes alongside enemy HP, hits and healing. Match fighters by name and role when the party order changes. The log rotates at the start of a battle after it exceeds 2 MiB.

Suikoden II Shuffle automatically records regular and boss battles in `BepInEx/config/SuikodenRandomizer/s2-combat.log` inside your Shuffle profile. It includes party stats and gear, enemy stats before and after scaling, damage calculations, HP changes, healing, knockouts, XP and potch. Each enemy has its own slot, even when several share a name. The log omits your campaign seed. Once it reaches 8 MiB, the next battle moves it to `s2-combat.log.previous` and starts a new file.

**Report a Bug** opens the GitHub form and selects a local ZIP marked **Sanitized** in File Explorer. The launcher filters copies of the logs and leaves the originals on your computer. Attachments and the campaign seed are optional. To include the seed, uncheck **Exclude campaign seed from ZIPs** before clicking **Report a Bug**.

GitHub issues and attachments are public. Read **Privacy.txt** and review the ZIP before sharing it. Automatic filtering can miss personal details. Keep older ZIPs and raw logs private. Use **Feature requests** for suggestions.

## Compatibility notes

Field healing has been tested in both games. In-game coverage is limited for unusual rune and weapon combinations, gear transfers and endgame scaling. Keep a separate backup before rebuilding a save or changing equipment restrictions.
