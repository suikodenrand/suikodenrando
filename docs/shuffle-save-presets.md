# Play an existing save with a Shuffle preset

Back up your save and its campaign files together. If the protagonist has a rune in the extra slot, remove it at a Rune Master and save again before importing. Leave the story rune in place.

Select the game and **Shuffle** in the launcher. Open **Save bindings** and choose **Import / rebuild save…**.

1. Choose the source save. You can use an ordinary game save or a compatible Shuffle save from the same game.
2. Pick **Current Shuffle settings**, a built-in preset or one you saved for that game. Check the seed separately. A preset can be reused with different seeds.
3. Use **Find unsaved slot** to find a free manual slot for the copy. If you want to replace another save, tick **Replace occupied destination (back up first)** before selecting it with **Choose slot…**. The editor protects the source slot and autosave.
4. Choose **Preview rebuild**. Review the Shuffle settings, stats and weapons. Changing the seed, preset or destination requires another preview.
5. Close the game and choose **Create rebuilt save**. If you chose an occupied slot and enabled replacement, the button reads **Back up and replace destination**. Launch the same game and profile, then load the new slot.

## What changes

The copy gets its own character assignments and campaign rules, including encounters, bosses, rewards, joining policies and unopened chests. It keeps your story position, opened chests, levels and XP. Rebuilding stats can change earlier random growth gains and bonuses from stat stones. The editor preserves saved equipment, items and attached runes. Starting weapon rolls apply to unused level-one recruits. A natural weapon in Suikoden II uses level zero.

A starting location takes effect on a new game. A preset cannot rerun earlier story events, hand out past rewards or recreate new-game inventory rolls.

## Protagonist stats

Choose these options in Shuffle or change them for a single copy after selecting a preset. Both start off. With both off, a rebuild keeps the saved stats on both sides of a protagonist swap. Fresh games already use each replacement’s starting values.

- **Use replacement base stats** rebuilds both sides of a swap from each fighter’s original HP, attributes and growth up to the saved level. This has no effect if Tir or Riou stays in place.
- **Shuffle protagonist stats** rolls starting HP and attributes from the seed in both new games and rebuilt copies. It works even if the protagonist stays in place and takes priority over replacement bases. **Roll each starting stat** selects separate sources. **Shuffle growth rates** also changes the growth pattern for these fighters.

Review the before and after values in the editor. Each story role keeps its level, XP, equipment, runes and sharpening. Rebuilding preserves the percentage of HP remaining and accounts for spent spell charges. Loading a save does not roll its stats again. Keep the matching launcher and game plugin together when using these settings.

## Share settings with another player

Open **Shuffle → Presets → Export current…**. Choose **Share without seed** to let the other player use their own seed. Choose **Share with seed** if you want them to get the same cast. Tell them which game and version you used.

Open **Import file…** to load a preset. If it contains a seed, **Keep current seed** is selected by default. Pick **Use file seed** to take the other player's seed instead. Check your choices before you apply them. Loading the file leaves your saves alone.

Both sharing options leave out comments, unknown settings and local tracker preferences. **Private settings copy** and older exports can contain seeds and extra configuration details. Keep those files private. They don’t back up your saves.

**Save as new** keeps a named Shuffle preset for the selected game. You can reuse it with different seeds.

## Launcher preferences

Some options, including battle and quality-of-life preferences, apply to the whole launcher profile. To review those changes too, select **Also load preset in launcher for review** before previewing. After creating the save, return to the launcher and choose **Apply settings** only if you want those changes for other saves in the profile.

## Special cases

- A preset with Permanent Death needs its separate initialized profile. Its copy starts with no prior losses. Saves that already track permanent losses and saves from other campaign modes cannot be converted this way.
- When rebuilding from a character search, keep the same protagonist pool to retain the requested pairs. To change the pool, use **Import / rebuild save…** directly.
- **Open backups** shows your backup folders. Before you undo a rebuild, back up the whole campaign folder outside the profile. Choose **Restore backup…** while the rebuilt save and its campaign files still match the backup. If another slot shares the same campaign files, the editor stops and tells you which copy it found. Keep the rebuild if you still play that copy.
