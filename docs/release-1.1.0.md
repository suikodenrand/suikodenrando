# Stars of Destiny 1.1.0

## Before upgrading

Back up your saves, matching campaign files and settings together. Close the launcher and game before replacing files. Keep the launcher, editor and all four randomizer libraries at the same version. The manual package needs BepInEx 6.0.0-be.697+5362580 for Windows x64 IL2CPP. Setup includes the loader.

Your current save keeps its campaign choices. Choose a new game to try a different shuffle. Keep a backup from before the upgrade if you plan to return to an older version. Older versions may reject an extra rune slot holding a passive or technique rune.

## Shuffle in both games

- Open **Presets** to choose a built-in configuration or save your own. **Characters only** keeps native enemy stats and rewards with the optional combat modifiers off. Changing difficulty alone preserves other selected options. The game's own difficulty still applies.
- Choose **Original**, **Hard**, **Expert** or **Custom**. Endgame boss scaling is a separate choice for Shuffle. Optional stronger variants have distinct colors and titles.
- The battle target list displays levels and current and maximum HP. Identical enemies have separate health values.
- Generate a spoiler report for a seed or a saved campaign. Use the saved campaign when comparing an existing playthrough with changed defaults.
- Shuffle Animations 0.4.2 works with the matching launcher and runtime when installed. It follows the cast in the loaded campaign. In Suikoden I it addresses the tea scene, the tied bandits at Rockland and the get-up sequence after Continue. Keep the optional component disabled for original movement.

## Suikoden I

- Shuffled opponents use their own stats scaled for the encounter. Boss protection against instant death is preserved.
- A defeat recovery check addresses a battle that could stop after the party fell.
- The additional protagonist rune slot accepts spell, technique and passive orbs at the Rune Master. Use the field Rune menu for supported field spells.
- In Seven Seals, the airship remains accessible after Futch's return and at shared landing sites. The level-15 blacksmith service remains available after recruitment changes.

## Suikoden II

In Shuffle, once Riou has Bright Shield, equip a spell rune at a Rune Master. Open **Runes** outside battle, highlight Riou or his right-hand row, and press **Left** or **Right** to switch between the two runes. Confirm the rune to choose a spell. Field spells such as Drops of Kindness use the usual charges.

When a new recruit sends equipment to the shared inventory, you can preview it and use **Optimize** right away without saving and reloading.

Movement changes address a loss of control after diagonal dashing with a shuffled protagonist. The North Swallow Pass chest fix and the save-loading safeguards from 1.0.4 remain in place.

## Comparing battles and getting help

In Suikoden I Shuffle, the local `s1-combat.log` records opening party stats, equipment and runes alongside enemy HP, hits and healing. Match fighters by name and role when the party order changes. The log rotates at the start of a battle after it exceeds 2 MiB.

**Report a Bug** opens the GitHub form and selects a local ZIP marked **Sanitized** in File Explorer. The launcher filters copies of the logs and leaves the originals on your computer. Attachments and the campaign seed are optional. To include the seed, uncheck **Exclude campaign seed from ZIPs** before clicking **Report a Bug**.

GitHub issues and attachments are public. Read **Privacy.txt** and review the ZIP before sharing it. Automatic filtering can miss personal details. Keep older ZIPs and raw logs private. Use **Feature requests** for suggestions.

## Testing limits

The candidate still needs in-game verification of save reloads, rune removal, boss immunity, HP labels and the Suikoden II cold-load path. A successful reload does not rule out an intermittent crash. Keep a separate backup of any affected slot.
