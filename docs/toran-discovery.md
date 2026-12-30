# Suikoden I Open World

Open **StarsOfDestiny.Launcher.exe** in the game folder. Choose **Suikoden I → Open World · Seven Seals**, set the seed and rules, launch the game and select **New Game** in Suikoden I.

Tir and two companions chosen by your seed start together at level 1 in front of the Gregminster fountain, with 5,000 potch. The seed picks the opening pair even if you keep the usual identities at recruitment sites. By default, later fighters join at Tir's current level, even if the party is full. They use their own stat growth and start with zero progress toward the next level. To recruit at level 1 instead, clear **Join at Tir's level** under **Randomization → Recruit randomization**. The choice is saved with the run. When loading an older Seven Seals save, the launcher choice applies to future recruits and is recorded on the next new save. Fighters already on the roster keep their earned levels and equipment. Press **F8** for travel gear or check **Items > Party Items** for individual keys.

## Getting around in Seven Seals

**Flying to Magician's Island?** Keep a save from before the trip. If you land there and walk into the clearing, take the south exit to get back to your airship. If you ride back with Futch instead, look for a message that your airship is waiting outside Gregminster's south gate. Press **F8** to check where it's parked before you save again.

New games start on foot by default. Explore on foot, find a way to sail, and eventually take to the air. A blocked route tells you which item you need. Each seed chooses three locals to give hints. Listen for papers when looking for the Boat License and wind when looking for the Wind Rune Core. The clues change when you find the item.

Travel notices use the game's own dialogue window. On foot or by boat, **F8** shows travel gear you already own and where you parked your airship. A sound signals a failed landing. The game no longer displays automatic travel tips or an upper-right text panel.

You can finish without the airship if your seed puts all seven seals within reach. The man at the fountain checks the seals alone. For immediate access to both vehicles, clear **Start on foot and unlock vehicles with key items** before starting a new game. In that setting the airship waits outside Gregminster. Existing Seven Seals saves retain their travel and reward rules.

To reach **Magician's Island**, cross the north bridge in Gregminster and head east in the castle courtyard. Talk to **Futch beside Black** and accept the flight. You land four steps south of Futch on the clearing path. Speak to him again to fly back. If you came with Futch, the south exit also returns you to the courtyard. Older saves with no record of how you arrived use the courtyard exit too. Flights remain available even after recruiting or losing Futch. Futch offers travel regardless of where the seed places his recruitment. On a new game, the Clay Doll encounter is available on the island trail. Older saves retain their existing boss flags.

In Open World, the flight skips the original prologue staging scripts when the clearing or courtyard loads. If a script still moves Tir outside the map on arrival, the fallback moves his existing character and camera back to the landing path, preserving his sprite and facing direction. The round-trip check covers both landings, the south exit and ordinary return visits. Both flights still need an in-game check.

The native Suiko Map is available from your first trip onto the overworld, including on existing Open World saves. It works on foot and during flight without using a Party Items slot. Approaching the western entrance of the Great Forest from either overlapping region now loads the same village and music.

**Open World → Airship map** defaults to **Continuous world** for new profiles and profiles with no map choice. Both older Continuous options now stream the sharper terrain at 32 pixels per tile in HD. A lower-detail view fills in while terrain loads. If you chose **Original overworld**, you keep the regional maps. A save made in continuous flight keeps its position until you land, then your chosen map applies on the next takeoff.

Walk up to the airship and tap **X** on an Xbox controller, **Square** on a PlayStation controller, or **V** on the default keyboard layout. You can tap as you finish the step beside it and keep holding your direction. Steer in any of the eight directions. You can fly straight over water, mountains, towns and checkpoints.

With Continuous flight and HD graphics, takeoff opens a continuous overhead view. Fly east across the ocean to come back from the west, or south to return from the north. Both routes work in reverse, including diagonal crossings. The flight minimap shows the whole world. The airship stays over the same spot while hovering, even where regional maps overlap.

The game assembles ten regional textures and their landmarks from your installation. A shaded terrain map appears while the artwork loads and stays available if your graphics driver cannot read it. The outer coasts are illustrative. You may see differences where the original landscapes meet. Landing restores the local walking view, entrances and encounters. Classic graphics keep regional flight and the minimap border markings.

You can continue an older Open World save. If you save in the air, the game records your position on the world map, even over the ocean. **Land and save before going back to an older version.** Some older versions can't read that position.

Use the shadow to line up over open ground. Water, forest, mountains, rocks, buildings and town entrances block landing. The turquoise minimap pins mark landmarks. You can land far from any pin.

Tap the boarding button once to land. If you're moving, the ship finishes its current step, then descends over its shadow. A tap during a regional crossing checks the ground on the arriving map. The party steps off at touchdown. Press the same control again during the approach to pull up. The airship stays where you landed. Walk back beside it to board again.

If you parked on the Pirates' Fortress island, take the fortress's usual boat exit. When you regain control on the water, tap **X / Square / V** to return to the airship. You can also sail back and tap as the fishing boat reaches the island's shore. Takeoff starts from the tile where you left the airship. The same transfer works at the boat docks at Shasarazade and Liukan's Hermitage if you parked there.

Inside **Pirates' Fortress**, speak to each of the three fighters to recruit them. Their appearances follow your recruit shuffle. Walk north into the alcove to challenge the seeded guardian. The fight has no round limit and the recruits are available before or after it. If you lose, return to the alcove to try again.

In **Kouan**, use the front doors of **Lepant's Mansion** and the **Commander's House**. You can explore both buildings and open their chests without starting the rescue sequence.

In **Seek Valley**, walk south across the bottom of the first clearing to return to the field. This works before and after collecting a seal and does not require the dragon story. The east path still leads deeper into the valley.

If you have the reusable **Escape Talisman**, visiting Lepant's roulette room or the side room in Seek Valley keeps your original return point. Return to the main dungeon before using it. Saving and reloading in a side room keeps the same destination.

## Seed spoilers

Choose **Generate spoiler** on the Open World tab to open a searchable HTML report for the seed and settings currently shown. You can preview changes without applying them or starting the game. When you start or load an Open World campaign, the game also writes a report using the rules stored with that run. **Spoiler folder** opens the reports for the selected Open World profile.

Reports live in `BepInEx/config/SuikodenRandomizer/Spoilers` inside the Open World profile. The installed profile normally lives in `StarsOfDestiny/OpenWorld` under the game folder. The filename includes a safe version of the seed and a short identifier. Changing the rules gives the same seed a separate file.

The report lists the starting party, travel keys, seal locations, guardian colors, levels and HP, keeper requirements, progression rewards, recruitment sites, level-one stats and starting kits. It also shows chest contents, shop stock and prices, battle formations, boss replacements, enemy stats, drop items and rates. Search for a town, fighter, item or battle bank, or select **Changes only**. An enemy slot number such as **M040** connects a formation to the stats and loot it inherits. Arrows read from the original value to the seed result. The tables describe the starting rules for the supported HD game data. Actual drop awards, later growth, purchases and party losses depend on play.

## Choosing the rules

Choose **Items → Warehouse** to open storage directly. The cursor stays out of Party Items while storage is open. This shortcut skips the shopkeeper’s greeting and farewell. Deposit and withdrawal confirmations stay in place. If you enable Gaspar in Kaku, visit the tavern basement for a repeatable game of Chinchirorin. His wagers use your party's Potch. Non-combat support characters start recruited.

The two enemy drop switches control the item and its chance separately. Battle Potch and experience each have their own multiplier. These choices are saved with the run.

| Launcher setting | Effect |
| --- | --- |
| Shuffle treasure chests | Shuffle item rewards and roll the eight payout chests. Six award 1 to 99,999 Potch and two give 1 to 5,000 XP to each living fighter in the active party. With shuffle off, all eight keep their original Potch amounts. Battle multipliers apply only in combat. |
| Shuffle fighter identities at recruitment sites | Switch which fighter fills each role. Story recruitment locations and the starting pair are seeded even with this switch off. |
| Recruit randomization | Choose starting runes, equipped gear, carried items, starting stats and weapon levels independently. The settings apply to Tir's two companions and later recruits. |
| Keep a roster and change your party | Collect recruits and select your active party from the game menu on the overworld or in save-point areas. |
| Keep a roster with permanent losses | A fighter who falls in battle is lost for this run. Tir is exempt. Surviving reserves and new recruits can fill openings. |
| Shops | Item stock, equipment stock and prices have independent switches. Towns can offer extra orbs and mixed equipment. Prices range from 51% to 220% of base value. Gregminster always stocks Medicine at or below its usual price. |
| Battle rewards | Choose 1×, 2×, 3× or 4× separately for XP and Potch. |
| Battles | Enemy and boss shuffles independently change who appears. Difficulty controls their stats. |

Fresh Seven Seals profiles start with **Keep a roster and change your party**, **Original** difficulty, **Graduated XP ceiling** on and 1× XP. Fighters, both shop inventories, prices, regular enemies and supported bosses are shuffled. The five recruit options start off. Old Field Exchange settings select the roster for a new campaign. An existing Field Exchange save keeps its previous recruitment rules.

### Difficulty and battle XP

Choose a difficulty before starting a campaign. Switching between **Original**, **Hard** and **Expert** leaves enemy shuffling, boss shuffling, Permanent Death, the XP ceiling and reward multipliers as you set them. A save keeps its campaign rules.

| Difficulty | Ordinary enemies and palace guards | Bosses and seal guardians |
| --- | ---: | ---: |
| Original (default) | 100% | 100% |
| Hard | 105–115% | 108–118% |
| Expert | 115–125% | 120–130% |

Ordinary enemies and palace guards keep their local encounter level throughout the game. HP, DEX, PROT, SPD and LCK use the percentages above, rolled separately after level scaling. Every enemy brings its own **STR and MAG**, even if shuffled into Gregminster. To keep original lineups too, turn off both shuffle switches. The spoiler shows base HP before HD difficulty and Suikoden Fix.

**Bosses above party level 60.** The game takes the median level of your living active fighters at battle entry, rounding down. Supported bosses keep their local level through a median of 60. From 61 onward, weaker bosses match your party. Bosses that started above 60 keep their lead over 60 until they reach 99. Guardians continue to roll from the median through four levels higher, with a minimum level of 7 and a maximum of 99. The number of seals you hold still affects guardian stats.

| Party median | Ain Gide's level | Hydra's level | Guardian level |
| ---: | ---: | ---: | ---: |
| 60 | 60 | 75 | 60–64 |
| 61 | 61 | 76 | 61–65 |
| 80 | 80 | 95 | 80–84 |
| 84 | 84 | 99 | 84–88 |
| 99 | 99 | 99 | 99 |

These examples use the original boss locations. With boss shuffling on, the location sets the starting level. Existing v10 saves keep the original boss levels and the earlier level 75 guardian cap. Custom follows its own settings.

**Endgame boss HP.** In new campaigns above party median 60, the difficulty bonus applies to the full boss or guardian baseline of up to 30,000 HP. The resulting maximum per enemy is **30,000 on Original, 35,400 on Hard and 39,000 on Expert**. For example, a guardian with 30,000 HP on Original can roll 32,400–35,400 on Hard and 36,000–39,000 on Expert. Earlier saves keep their existing limits.

These numbers are before the game's HD difficulty multiplier. Leave **Suikoden Fix → Enemy HP** at **1×** to keep the full difference between profiles. Suikoden Fix 1.5.2 applies a separate limit of 32,767 at its multiplier step when that setting differs from 1×.

**Graduated XP ceiling** limits the total base award per fighter in one battle against higher-level enemies. Compare the highest defeated enemy level with the living party median at battle entry, rounded down. Through median level 20 the ceiling is 1,250 XP for a gap of +1, 1,500 for +2, 1,750 for +3 and 2,000 for +4 or more. Equal or lower enemies keep the game's award.

Add 1,000 to a fighter's ceiling for every level below the median. At median levels 21–29, add another 500 for each level above 20. The ceiling ends at 30. It can only reduce the normal award. Fallen fighters still earn zero. Fortune and your selected multiplier apply afterward. Switch off the ceiling for unrestricted native awards. Chest XP and **Join at Tir's level** are separate.

**Custom** retains the earlier regional presets, variation switches and advanced sliders. An older exported preset with difficulty ranges loads as Custom. Saved v9 campaigns keep native XP without a ceiling. Saved v7 and v8 campaigns retain the six-way split.

## The Seven Seals

Bosses and seal guardians resist Soul Eater’s instant kills, **Finger of Death** and **Hell**. Use **Black Shadow** or **Final Judgment** to deal damage. A regular Clay Doll can still fall to an instant kill.

Three seals lie in chests in three different areas. New runs draw from 88 chests across 19 destinations. Keepers and the Pirates' Fortress can hold the other four seals. The seed places the keepers across towns, trails and dungeons. They leave local NPCs in place and never share a room with a new recruit.

In new runs, you have to defeat a guardian for each of the seven seals. Of the four seals outside chests, two require no favor. One of those two can turn up at Pirates' Fortress instead of with a keeper. Check the spoiler to see whether the fortress holds a seal. In Progressive travel, the Kwaba Pass and Boat License open the lake route there. Existing saves keep their original seal placements. Two keepers ask for a favor before you can fight their guardians. One asks you to defeat the boss beneath Toran Lake Castle. The courier's keeper names an area with a seal chest. Claim that seal and return to challenge the keeper's guardian. If you already opened the right chest, the keeper recognizes it on your first visit.

Check **Items > Party Items** for the stones you have gathered. Once you have all seven, speak to the old man at the Gregminster fountain to open both palace entrances. The courtyard and Futch remain accessible throughout. If an older save starts you inside the palace, you can still leave. Take the palace stairs to the Floating Garden and confront Emperor Barbarossa with the party you chose.

The closing Stars of Destiny scroll pairs each original character’s localized name and biography with that character’s portrait.

If your save uses the original seal chest pool, it keeps its chest assignments, including chests you already opened. The new keeper placements and matching clues still apply. Load the save to generate its **original-chests** spoiler. A fresh preview in the launcher uses the new chest pool.

In Seven Seals campaigns with guardians, ordinary enemies can appear in ten additional colors when **Enemy variants** is off. A species keeps the same color each time you encounter it in a seed. Some keep their original appearance. The color has no effect on difficulty, stats or loot.

**Expanded boss pool** gives all seven guardians distinct forms, including Sonya and Shell Venus. Clear it to use the original five forms. To start a guardian battle, open the chest, talk to the keeper after any favor or walk north into the fortress alcove. Win to claim the seal. If the fight ends early, you can try again.

Party Items do not require inventory space. When both share a saved collection flag, the chest names them together. Displaced inventory rewards move to spare Medicine chests. Old opened chests stay open and already collected Party Items stay yours. Generate a fresh spoiler for the revised contents.

The 145 chest entries in the spoiler include the Dwarves' Vault story chest, the Blinking Mirror and Sound and Window Sets. Open World replaces 22 obsolete rewards with supplies, gear, orbs or rune pieces. Those replacements are fixed when chest shuffle is off. The seed determines the amounts and locations of shuffled payouts, so reloading a save gives the same results.

## Finding and managing fighters

Look for fighters in towns, on trails and inside dungeons beyond Gregminster. The seed chooses each meeting point and the direction the fighter faces. Talk to the fighter and choose whether to recruit them. Accepting plays the recruitment sound and displays a join message. You can decline and come back later. Your two starting companions already count as recruited.

Each room has at most one seeded field invitation. Villages have up to two, or one if they already have a native recruitment event. Large areas have up to three. The limits include alternate field invitations. Pirates' Fortress is home to three fixed roles. Previously started Seven Seals campaigns retain their seeded meetings for those roles alongside the fortress invitations. A role joins once.

Local encounters retain their individual quests. Fighters blocked by story requirements also have field invitations. After collecting all seven seals, look for alternate meeting spots for any remaining local fighters. If a shuffled quest requires the fighter you are trying to recruit or depends on a recruitment cycle, the spoiler directs you to the alternate invitation. A lost fighter stays lost in permanent-loss mode.

Open **Party** to use Mathiu's native selection screens. In a saved Field Exchange campaign, additions still depend on the original recruitment site. A surviving reserve with no known recruitment room can still be recalled while walking on the overworld. In either roster mode, open **Party** on the overworld or in a room containing a save point. Remove a fighter to make space when all six slots are full. The save and load lists show each slot's shuffled formation and keep your chosen hero name.

After a party wipe with permanent losses enabled, the Continue screen appears only if Tir fell and every other recruited fighter is lost. Otherwise Tir returns alone with 1 HP to the spot where the fight began. Fallen recruits stay lost. You can add surviving reserves to the party on the overworld or in a save-point room.

The rune shuffle rolls compatible portable runes for 63 fighters. The other 12 keep their permanently attached runes. Equipment rolls respect the armor slot and wearer. Supplies include Medicine, Antitoxin, Needle and Mega Medicine, with the usual number of uses per stack. In campaigns with a reusable Escape Talisman, Mega Medicine replaces consumable talismans in recruit inventories.

The starting-stat shuffle assigns each recruit a native level-1 HP and attribute set from the fighter pool. The fighter keeps their own growth rates as they level. With weapon shuffling off, sharpenable weapons start at level 1. With it on, the seed picks a weapon level from 1 to 16. Tir keeps his Soul Eater and his own starting attributes.

The shop switches cover 19 item counters and 13 equipment counters, including alternate story layouts. Alternate counters shuffle separately and are marked in the spoiler. New Seven Seals campaigns keep all 42 kinds of equipment originally sold on regular maps available somewhere on those maps. You may still need to travel to another town. Orb quantities can vary. Shuffled purchase prices range from 51% to 220% of base value in guarded Seven Seals campaigns. Legacy campaigns without guardians use 65% to 145%. Gregminster always sells Medicine at or below its usual price. Resale values stay the same. Existing campaigns keep their stock rolls.

The enemy shuffle preserves the number of fighters and the original reward slots. In new Seven Seals campaigns, it also selects Gregminster Palace guard formations by seed and checkpoint. These four- and five-enemy fights follow the ordinary enemy level and stat settings. The boss shuffle exchanges Clay Doll, Zombie Dragon, Gigantes, Pannu Dragon and Ain Gide, plus Sonya and Shell Venus when **Expanded boss pool** is enabled.

Field Exchange recognizes the room where you met a fighter through any entrance. For example, a meeting at Rikon Inn still counts when you return by boat. Existing roster records work without conversion.

## Personalizing the dialogue

Field invitations on Mt. Tigerwolf and other maps that share story lines now use the displayed fighter's dialogue for the offer, choices and join message. Existing saves keep their recruit locations and roster. To replay an invitation you've already accepted, load a save from before the meeting.

With the game closed, open **StarsOfDestiny.DialogueEditor.exe** in the **StarsOfDestiny Launcher** folder. Select the fighter you see in the game, even if the shuffle put them in another fighter's role. You can change their invitation and join message, the shared choices, the seal dialogue and hints, and the 10 arrows text. Keep any required placeholders so the game can insert the correct names and counts.

Write or paste a whole speech for recruits, keepers, the fountain or chest pickups. Words wrap automatically. Press **Enter** to start a line. A blank line, **Ctrl+Enter** or **Insert page break** puts the next words on a fresh page. This lets you hold a punchline until the player presses confirm. Several blank lines together count as one break.

Use **Previous** and **Next** or **Alt+Left** and **Alt+Right** to check the pages. Keepers and item pickups use the game font and window size, so their automatic line breaks may vary from the preview. The actual seal name, count or location can also change the wrapping. Keep the editor and installed game plugin on the same version when using long dialogue.

The player advances with confirm. Recruitment choices appear after the last page. Choice labels and join messages still fit one line of up to 22 characters, and Party Items descriptions use one line of up to 76. There is no fixed page count for speeches. The complete dialogue file can hold up to 512 KiB.

Save your changes before starting the game. The editor follows the launcher's saved Open World profile for that installation. Check the path at the bottom of the editor before saving. Reopen the editor after switching profiles. **Dialogue.json** sits beside the selected **BepInEx** directory, by default in **StarsOfDestiny/Suikoden I/Open World** under the game folder. Changes apply across seeds in that profile. Reset an entry to use its built-in wording again.

The game treats ☆, ♂ and Λ as commands in scripted lines. Use plain alternatives in recruitment, choice, join and fountain text. Custom invitations, fountain conversations and the outbound island travel prompt skip the game's dialogue history because it would display the original story line. Keeper and pickup messages keep their page when you pause or switch windows in the same room.

In **Seals**, edit the courier hint and keep **{location}** in the sentence. The game fills it with the area of the assigned seal chest. The editor shows an example area. An older custom courier clue without the placeholder falls back to the dynamic default. The editor preserves the old wording under **legacy.seal.courier** when you next save.

## Saves and seeds

Use the same Open World launcher profile to continue a run. Each save remembers its seed, rules, recruits and parked airship. Change the launcher settings and select **New Game** to try another combination.

Shuffle and Open World use separate save slots. Back up each save with its matching profile and settings.

The save binding editor can inspect Open World bindings and restore backups. Rebuilding a checkpoint is restricted to compatible Shuffle saves because it cannot transfer an Open World campaign's progress. For additional manual slots, install and enable Suikoden Fix in the selected profile. Switching it off leaves existing saves intact. If another launcher window changes your plugin selection, use **Reload** before launching.
