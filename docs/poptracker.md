# Stars of Destiny for PopTracker

PopTracker pack **1.4.2** tracks walking routes and the Wind Rune Core with the updated Seven Seals runtime. Open PopTracker from the matching launcher’s **Tracker** tab to load the bundled pack. PopTracker 0.36.0 on Windows is the tested client. [Official PopTracker downloads](https://github.com/black-sliver/PopTracker/releases)

## Play

1. Select your campaign in the Stars of Destiny launcher and open **Tracker**. Browse to `poptracker.exe` if the path is empty.
2. Leave **Send live progress to PopTracker** enabled. Choose **Open PopTracker when I launch this mode** or open the tracker directly. The launcher supplies the matching pack. You can also open the standalone ZIP in PopTracker. Seven Seals is the only campaign in the pack.
3. Start or load the game. The tracker connects locally once the campaign is ready. Check that **UAT** is enabled in PopTracker. Green indicates a live connection. The game is the source of truth when connected. An older save can remove checkmarks. Manual changes in the tracker never change game data.
4. Use **World** for map checks, seals and travel, **Finale** for Soul Eater, guardian victories and final encounters, or **Recruits** to see your roster. F2 opens a compact broadcast view with the recruited total and how many are alive or fallen if you play with permanent losses.

## Recruits and permanent losses

The Recruits tab lists all 75 eligible fighters by their displayed names. The two starting companions are included in **Recruited** and marked with a gold **S**. Tir is the leader and is excluded. **Found** counts the other 73. The tracker follows the saved roster, including reserves and fighters exchanged in the field.

A circle means you have yet to recruit that fighter. A green check means they joined. If you turn on permanent losses, a red X marks a fallen fighter. The fighter stays collected and their map check stays cleared. **Alive** and **Fallen** update from recorded losses. A temporary KO has no effect. Loading an earlier save restores the roster and losses from that save.

Pirates’ Fortress shows the three independent recruit offers in guarded Seven Seals campaigns, using the identities assigned to Anji, Leonardo and Kanak. A fighter who started in the party is excluded from open checks. On earlier guarded saves, the map lists these offers at the fortress and counts each fighter once. Their original seeded meeting points are still available in the game. Developer view lists the fortress interior as their meeting location.

While offline you can click a fighter to mark them recruited. Click **Permadeath off** to switch it to **Permadeath on**. Clicking a fighter now cycles through recruited, fallen and uncollected. Turning it off returns fallen fighters to recruited. A manual roster shows the remaining total because the tracker does not know which two companions started a new seed. Live tracking takes over once the game connects.

## Soul Eater

Tir starts with Finger of Death. Each pair of seals unlocks one more spell. The order of the seals and your travel options have no effect. The **Soul Eater** counter shows the current level in World and F2. The **Finale** tab lists the spells. Offline, check or uncheck seals to update the display.

| Seals held | New spell |
| --- | --- |
| 0 | Finger of Death |
| 2 | Black Shadow |
| 4 | Hell |
| 6 | Final Judgment |

The game grants at least one cast of each newly learned spell, even at low magic. Rest at an inn to restore charges. Loading your existing campaign catches Tir up to the spells he earned. Reloading the same save preserves spent charges. You can use Soul Eater with tracking switched off.

## Travel and guardians

In Progressive travel, **Finale** shows the Kwaba Pass, Boat License and Wind Rune Core. The Core lights up as soon as you collect it, even if you still need the license. **World** shows when you can actually fly. Free travel requires no travel items.

On saves that allow the longer walking routes, the Kwaba Pass opens checks at Dwarf Trail, Village of the Elves and Northern Checkpoint. Blind view still requires a visit to reveal the checks. The far side of Dwarf Trail, Dwarves’ Vault and Teien still require the boat.

Older plugins and manual mode use **Airship access** in place of the Core and require the boat for those walking routes. The tracker clears live travel controls on disconnect. Load a save or reconnect to refresh them.

Each seal guardian checks off when its seal is awarded. Pirates’ Fortress requires the Kwaba Pass and Boat License in Progressive travel. Its separate guardian check clears on victory, including seeds where the guardian awards standard battle rewards. The Battles counter credits that victory once. Developer view shows the fortress as a seal location when the seed assigned one there. Legacy saves without guardians retain their original boss count.

## Visibility

**Standard** shows known check locations and logical access. A green marker means the listed conditions are met. A mixed marker means that only some checks are available. Red indicates a missing condition and grey indicates completion. Local rumors and the placement of their speakers stay hidden. Route logic cannot guarantee that every native room is physically reachable. Recruit markers count opportunities in the area, with additional offers grouped together.

**Blind** keeps the geography and hides check markers until you enter an area during this load. Visited markers start over on load. Your seals, travel items, spells, chests and roster resynchronize from the loaded game. The town names and general campaign checklist are still visible.

**Developer** adds actual treasure, key, recruitment and seal placements on the Developer tab. Use this mode for testing. It can spoil the seed and PopTracker can store displayed information in its local autosave. Switch modes in the launcher before starting a new session. Avoid capturing the full window when using spoilers.

## Troubleshooting

**UAT stays red.** Load your Seven Seals campaign and check **Send live progress to PopTracker** in the launcher's **Tracker** tab. Make sure the game is running the tracker-enabled plugin. Close any other UAT server using port 65399 on your computer.

**The mode shows up as unknown.** Use the launcher, game plugin and Seven Seals pack from the same Stars of Destiny release.

UAT uses a read-only WebSocket on your computer. Other programs on the same computer can read your progress. The game accepts no tracker commands. You don't need an Archipelago server, account or remote service.

## Build and test

Use Python 3.13 with Pillow. From the repository root run `python -B tools/poptracker/build.py`, then `python -B tools/poptracker/test_pack.py`. The pack is written to `artifacts/PopTracker-1.4.2/StarsOfDestiny-PopTracker.zip`. Supply the full path as the MSBuild property `PopTrackerPackPath` when publishing the launcher. The launcher embeds the ZIP and checks its contents when extracting the local copy. The map is rendered from the project’s terrain data. Tracker art is generated by the pack tools.

For a local PopTracker integration test, append the contents of `tools/poptracker/test_live.lua` to `scripts/init.lua` in a disposable copy of the ZIP with a unique package UID. Open that copy in a separate portable instance with logging enabled. Look for `SOD_TRACKER_TEST_PASS` in the log. The test sends simulated snapshots directly to the pack’s Lua handler and checks the actual item stages, location sections and labels. It is excluded from the distributed pack.

The game thread collects committed progress twice a second. Only primitive values cross to the [UAT](https://github.com/black-sliver/UAT) server. The game never sends the spoiler document, seed or native save contents. The protocol tests cover rollback, disconnects and packet validation. Full in-game traversal and native callback timing still require playtesting.
