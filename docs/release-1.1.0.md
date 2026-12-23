# Stars of Destiny 1.1.0

## Before upgrading

Back up your saves, matching campaign files and settings together. Close the launcher and game before replacing files. Keep the launcher, editor and all four randomizer libraries at the same version. The manual package needs BepInEx 6.0.0-be.697+5362580 for Windows x64 IL2CPP. Setup includes the loader.

Your current save keeps its campaign choices. You can keep playing it as usual. To try a different shuffle, start a new game or create a separate copy with **Save bindings**. Older versions may reject an extra rune slot holding a passive or technique rune. Keep a backup from before the upgrade if you plan to return to an older version.

## Shuffle in both games

- **Shuffled-character Unite attacks** start enabled in both games and every built-in Shuffle preset. Unite attacks follow the fighters in your party. You can turn them off under **Battle** and save that choice in a personal preset.
- Open **Presets** to choose a built-in configuration or save your own. **Characters only** keeps native enemy stats and rewards with the optional combat modifiers off. Changing difficulty alone preserves other selected options. The game's own difficulty still applies.
- In **Save bindings → Import / rebuild save…**, select a preset and seed, preview the changes and choose a different manual slot. The copy keeps your story progress, levels, XP, items and equipment. Rebuilding stats can replace previous growth rolls and stat-stone bonuses. If the extra protagonist rune slot is occupied, remove that extra rune at a Rune Master and save again before importing.
- **Use replacement base stats** rebuilds both sides of a protagonist swap at their saved levels. **Shuffle protagonist stats** uses the seed even if the protagonist stays in place. Both options start off. When you select both, the seeded stats take priority.
- **Quality of Life → Equipment and runes → Unlock all gear and rune slots** relaxes class, level and affinity requirements and lets you remove fixed starting gear and ordinary runes. Enable it separately for each game. Soul Eater, Bright Shield and Black Sword stay protected. Turning the option off restores the normal restrictions on the next launch. It leaves saved equipment changes in place.
- Choose **Original**, **Hard**, **Expert** or **Custom**. Endgame boss scaling is a separate choice for Shuffle. Optional stronger variants have distinct colors and titles.
- In **Variety → Stronger variants**, **Variant Abilities** starts checked. Turn on Enemy variants or Boss variants to use it. Each eligible Veteran or Elite gets one ability from the seed. The name shows the ability, such as **Armored Killer Bee**. Amber marks Veterans and violet marks Elites. In formations that start at level 10 or below, abilities add no attack damage.
- The battle target list displays levels and current and maximum HP. Identical enemies have separate health values.
- Generate a spoiler report for a seed or a saved campaign. Use the saved campaign when comparing an existing playthrough with changed defaults.
- Windows Setup and the Mod-Only ZIP include **Shuffle Animations 0.4.2**. New Shuffle profiles use it automatically. Existing profiles keep your choice. Open **Plugins → Shuffle Animations** to change it for the selected game. It follows your campaign’s cast, including the tea scene, the tied bandits at Rockland and the get-up sequence after Continue in Suikoden I.

## Suikoden I

- Shuffled opponents use their own stats scaled for the encounter. Boss protection against instant death is preserved.
- A defeat recovery check addresses a battle that could stop after the party fell.
- The additional protagonist rune slot accepts spell, technique and passive orbs at the Rune Master. Use the field Rune menu for supported field spells.
- In Seven Seals, the airship remains accessible after Futch's return and at shared landing sites. The level-15 blacksmith service remains available after recruitment changes.

## Suikoden II

On Original, Hard and Expert, shuffled groups keep the original number of enemies at each level. Each replacement keeps its own strengths, with HP and defenses adjusted to the encounter level. Levels 1–13 retain more physical attack power, including physical special moves.

With Permanent Death off, regular enemies get stronger even if you keep the original enemy groups. Hard adds 20–30% physical power and 15–25% magic power, then increases rolled HP and other non-attack stats by 10%. Expert adds 30–40% physical power, 25–35% magic power and 20% to rolled HP and other non-attack stats. Early attacks have limits. These changes take effect in new battles on existing Shuffle saves. Bosses have separate settings.

In Shuffle, once Riou has Bright Shield, equip a spell rune at a Rune Master. Open **Runes** outside battle, highlight Riou or his right-hand row, and press **Left** or **Right** to switch between the two runes. Confirm the rune to choose a spell. Field spells such as Drops of Kindness use the usual charges.

With **Unlock all gear and rune slots** enabled, a hero with zero affinity for a battle spell gets the spell's full base power. This also applies to Shining Light. Other affinity grades, spell charges and the chance of a spell backfiring stay the same. Magic and enemy defenses still affect damage. Blacksmiths can also remove fixed ordinary weapon runes.

Equipment transferred to the bag during recruitment is now registered immediately. This addresses an error when previewing equipment or using **Optimize** before the next reload.

Loading a save after returning to the title screen now refreshes missing character graphics. This addresses a freeze when loading a second time. Movement changes address a loss of control after diagonal dashing with a shuffled protagonist. The North Swallow Pass chest fix and the save-loading safeguards from 1.0.4 remain in place.

## Comparing battles and getting help

In Suikoden I Shuffle, the local `s1-combat.log` records opening party stats, equipment and runes alongside enemy HP, hits and healing. Match fighters by name and role when the party order changes. The log rotates at the start of a battle after it exceeds 2 MiB.

Suikoden II Shuffle automatically records regular and boss battles in `BepInEx/config/SuikodenRandomizer/s2-combat.log` inside your Shuffle profile. It includes party stats and gear, enemy stats before and after scaling, damage calculations, HP changes, healing, knockouts, XP and potch. Each enemy has its own slot, even when several share a name. The log omits your campaign seed. Once it reaches 8 MiB, the next battle moves it to `s2-combat.log.previous` and starts a new file.

**Report a Bug** opens the GitHub form and selects a local ZIP marked **Sanitized** in File Explorer. The launcher filters copies of the logs and leaves the originals on your computer. Attachments and the campaign seed are optional. To include the seed, uncheck **Exclude campaign seed from ZIPs** before clicking **Report a Bug**.

GitHub issues and attachments are public. Read **Privacy.txt** and review the ZIP before sharing it. Automatic filtering can miss personal details. Keep older ZIPs and raw logs private. Use **Feature requests** for suggestions.

## Testing limits

In-game testing covered field healing in both games, the Suikoden I Continue sequence and repeated Suikoden II loads. Coverage is limited for newly transferred equipment, unusual rune and weapon combinations, and endgame scaling. Keep a separate backup before rebuilding a save or trying new equipment restrictions.
