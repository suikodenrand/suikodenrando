# Campaign variety and difficulty

Start a **new game** to change a campaign's rolls. Keep the save and its profile together. Older saves keep their recorded rules.

## Pick a starting point

Choose **Shuffle** in either game or **Seven Seals** in Suikoden I. For more variety with familiar combat, keep **Original**, enable Starting stats and Starting items, then try **Roll each starting stat**, **Shuffle growth rates** and **Wider starting item pool** on the Variety tab. Add **Mix formation types** with enemy shuffle for a different lineup. Try **Hard** before adding stronger variants if you want to judge those changes separately.

The game's own HD difficulty and the optional Suikoden Fix multipliers still apply. Leave the Fix multipliers at 1× for a direct comparison. Zero damage on either side can prevent a battle from ending.

## Difficulty

| Profile | Regular HP and non-attack stats before Shuffle bonuses | Supported boss HP and non-attack stats |
| --- | --- | --- |
| Original, the default | 100% | 100% |
| Hard | 105–115% | 108–118% |
| Expert | 115–125% | 120–130% |
| Custom | Your enemy settings | Your boss settings |

Choose **Characters only** in Presets to keep native encounters and rewards. Difficulty alone preserves optional shuffles and multipliers. In Suikoden I Shuffle, replacements use the new opponent’s own stats scaled to the encounter level. Turn off enemy shuffle to keep the original lineups. **Wider difficulty ranges** extends both ends by 15 percentage points. On Original that gives 85–115%. Custom retains your manual switches, ranges and adaptive settings.

In Suikoden II Shuffle, Original, Hard and Expert keep the original number of enemies at each level on each visit. **Mix formation types** can change which species share those levels. The game may pick a different group for an existing seed if a replacement would lose or duplicate a stronger enemy. Shuffled enemies use their own stats, with extreme HP and defense values moderated for the encounter level. The party's current level and equipment do not drive this adjustment.

In **Shuffle** in both games with Permanent Death off, Hard and Expert strengthen regular enemies even if you keep the original groups. Each species gets seeded physical and magic power bonuses. The extra increase to HP and other stats applies after the roll in the first table and before any Veteran or Elite bonus. This affects HP, DEX, PROT, SPD and LCK in Suikoden I and HP, DEF, MDEF, AGI, SPD and LCK in Suikoden II.

| Profile | Physical power | Magic power | Extra HP and other stats | Total HP and other stats with standard ranges |
| --- | --- | --- | --- | --- |
| Original | No bonus | No bonus | No bonus | 100% |
| Hard | +20–30% | +15–25% | +10% | 115.5–126.5% |
| Expert | +30–40% | +25–35% | +20% | 138–150% |

For example, an Expert enemy that rolls 120 HP gains another 24 HP, for 144 HP before variants. **Wider difficulty ranges** changes the initial roll only. Whole-number rounding and stat limits still apply.

Power applies before defense and resistance. Early limits can reduce the bonus. Stronger base attacks keep their power. A well-armored fighter can still take very little damage.

- In **Suikoden I**, the bonuses increase STR and MAG at the encounter level. The physical bonus can bring STR up to 33 at level 3, 51 at level 5 and 87 at level 9.
- In **Suikoden II**, magic uses both spell power and the enemy’s MAG. Physical bonuses can bring a level 3 move up to 29 power, level 4 up to 35 and level 5 up to 41. Physical special moves have a smaller early bonus.

In Shuffle, enable **Endgame boss scaling** to let supported bosses on built-in profiles grow above a living party median of 60. A level 75 boss becomes 76 at median 61. Levels stop at 99. Late boss base HP limits are 30,000, 35,400 and 39,000 on Original, Hard and Expert respectively, subject to Suikoden II's 32,767 combat limit. Seven Seals has its own guardian rules.

In Suikoden I Shuffle, Neclord, Crystal Core and Golden Hydra use profile stats on their original forms. Their story scripts and lineups stay in place. Suikoden II's final battle keeps its original behavior.

**Graduated XP ceiling** is independent of the preset. It starts off in Shuffle. With it off, the game calculates XP per fighter. With it on, an early win against a higher-level enemy can award up to 1,250–2,000 base XP at party levels 1–20. Lower-level fighters have more room. The ceiling rises from 21 and ends at 30. Fortune, configured reward multipliers and eligible variant bonuses still apply.

## What changes between seeds

- **Starting attributes** can come from different fighters. Each column keeps its original distribution. In II, ordinary starting HP stays apart from large allies and the two exceptional 200/240 HP starts.
- **Growth rates** shuffle the native growth patterns independently. They change future level-ups. Earned stats stay with the save.
- **Wider starting item pool** adds five elemental Rune Pieces in I and more ordinary scrolls and consumables in II. Protected equipment, fixed pockets and full bags can prevent a change.
- **Mix formation types** keeps the enemy count and allows a different combination of species on compatible rows. Boss selection stays separate.
- **More boss opponents** adds Sonya and Shell Venus in I. Seven Seals uses its existing expanded boss setting. In II, Golden Wolf can exchange places with Harpy or Pest Rat. Adding Wolf broadens the cast but reduces the possible matchups at some individual slots. Double Head keeps its phase logic.

## Stronger variants

Enemy and boss variants are separate options. Form depends on the seed, encounter and species. An enemy can be ordinary in one formation and elite in another. A retry of the same row keeps its form.

| Form | Approximate share of eligible rolls | HP | Other non-attack stats | XP contribution | Potch |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ordinary | 70% | unchanged | unchanged | unchanged | unchanged |
| Veteran, amber | 22% | +25% | +10% | +25% | +50% |
| Elite, violet | 8% | +50% | +20% | +50% | +100% |

### Variant Abilities

In **Variety → Stronger variants**, turn on **Enemy variants**, **Boss variants** or both. **Variant Abilities** starts checked and only takes effect with one of those options. The seed assigns one ability per eligible variant. The enemy list shows its name, such as **Armored Killer Ivy** or **Adaptive Ain Gide**. Amber and violet still identify the rank. Identical enemies in the same group share an ability and track their own charges.

The lowest level in the original formation sets the limits, even if you shuffle in a late-game species or change difficulty. Offensive bonuses apply to ordinary physical attacks. Spells, fixed damage, percentage attacks and instant death gain no damage bonus. No ability gives an extra turn.

| Original level | Available abilities | Maximum offensive bonus |
| --- | --- | ---: |
| 1–10 | Defense, evasion and limited recovery | 0% |
| 11–20 | Adds ally support, Aggressive, Vengeful and Enraged | 5% |
| 21–35 | Adds Thorns and Vampiric | 10% |
| 36 and up | Adds Charged Strike | 30% on the charged hit |

| Veteran ability | Effect |
| --- | --- |
| Armored | Takes 15% less physical damage. |
| Spell Resistant | Takes 20% less spell damage. |
| Quick Reflexes | Evades 10% of ordinary attacks that would hit. |
| Stubborn | Has a 50% chance to resist common status ailments. |
| Regenerating | Recovers 3% of maximum HP after each of the first three rounds. |
| Protective | Takes 25% of a hit for an ally once per battle. |
| Vengeful | Deals up to 10% more physical damage after an ally falls. Further losses do not increase the bonus. |
| Aggressive | Deals up to 10% more physical damage and takes 15% more damage. |

| Elite ability | Effect |
| --- | --- |
| Second Wind | At half HP or less, recovers 10% of maximum HP once between rounds. |
| Adaptive | Takes 25% less damage from repeated hits of the same type in a round. Alternate physical attacks and spells to get around it. |
| Unyielding | Survives one otherwise lethal hit with 1 HP. In Suikoden II, rounding on a hit against a weakness can leave 2 HP. |
| Commander | Allies gain an extra 10% of their defense against physical hits while the Commander lives. Multiple Commanders give the same bonus. |
| Guardian | Takes half a hit for an ally once per round. |
| Martyr | When defeated, restores 10% of each surviving ally’s maximum HP between rounds. |
| Enraged | Below 30% HP, deals up to 15% more physical damage and takes 20% more damage. |
| Thorns | Reflects 10% of physical HP lost. Each attacker can lose at most 5% of their maximum HP per round across all Thorns enemies. Reflection cannot kill. |
| Vampiric | Recovers 20% of physical damage dealt between rounds, up to 5% of maximum HP per round. |
| Charged Strike | Gives up an ordinary hit to charge once per battle. Watch for **Charged Strike (ready)** in the target list. The next successful normal strike in a later round deals 30% extra damage. |

Solo enemies skip ally abilities. In Suikoden II, species without a normal physical attack skip abilities that require one. Protective and Guardian leave the protector at 1 HP or more. Recovery cannot revive a defeated enemy. Rounding and native damage limits apply.

Supported bosses use a separate pool. Veterans can be Armored or Spell Resistant. Elites can be Adaptive or, when eligible, Enraged. Bosses keep their own turns and phases. Seven Seals guardians and palace patrols keep their special rules.

Turn **Variant Abilities** off to keep rank bonuses and the Veteran and Elite titles without special abilities. Existing bound saves retain their original rules, including the previous Elite recovery where applicable. Start a new run or apply a preset to a copy of a Shuffle save in **Save bindings** to use the new rules.

### Rewards

Only credited enemies contribute to the XP bonus. Mixed groups give a proportional bonus. HP caps, rounding, party bonuses and the game's reward limits can affect the result. In I, a veteran's potch rounds up to an even value. A zero award stays zero.

Rare slots rated 1–5 after any rarity shuffle gain 50% for veterans or 100% for elites, rounded up. In I the game chooses one of three slots before testing the rate. In II rates are weights. Eligible solo boss variants without a rare drop can gain a rare orb chance of about 2% for a veteran or 4% for an elite. Guaranteed and scripted rewards stay in place.

## Saves, movement and reports

When **Include Riou** is active in II Shuffle, leave **Disable diagonal movement** unchecked for eight-way movement. Without custom animations, replacements use side-facing frames for diagonal steps and faster steps for running. If the replacement's movement animations cannot be verified, the game falls back to four directions. Travel speed and your saved settings stay unchanged.

**Shuffle Animations 0.4.2** comes with Windows Setup and the Mod-Only ZIP. It supplies diagonal steps, running and story actions for the character assigned to Tir or Riou in the loaded campaign. It keeps each replacement’s original four-way walk and battle art. To switch it off, select the game and **Shuffle**, open **Plugins**, then clear **Shuffle Animations** and save your settings. The launcher keeps this choice for each profile. If you have the older FlikRunPreview plugin, Shuffle Animations takes priority when both are selected.

With **Permanent Death**, keep the protagonist in the original role. Fallen fighters leave combat slots after battle. Press **F6** until the full panel appears to see the read-only **Fallen** list. Use **Page Up** and **Page Down** for longer lists. A fallen character can appear in a scripted scene without rejoining the party. In II the two Convoy slots remain available to real escorts. Mandatory scenes still need in-game playtesting.

Check **Permanent Death** in Shuffle to use that game's separate **Permanent Death** folder. Each game keeps its own manual saves, autosaves and campaign records. Uncheck it to see your earlier Shuffle saves, including older runs that already have permanent losses. Loading a save keeps its recorded rules and Fallen. No saves are moved or converted.

**Suikoden I** starts after the Zombie Dragon, with headquarters named Toran and nobody Fallen. Tir and the five expedition fighters begin at level 18 with level 5 weapons, compatible armor, Medicine and 5,000 potch for the party. Tir has his first Soul Eater spell. Yam Koo's role starts at level 8 in reserve. The founding scene and subsequent party changes follow the story. The ordinary starting point and later joining settings are preserved. Older saves before castle naming count no new permanent losses until HQ is named. Suikoden II keeps its selected start. Seven Seals is unchanged.

Choose **Generate spoiler** to preview a new seed or select a saved Shuffle binding. A saved report uses that binding's decisions. In II, matching local game files provide the detailed tables. Missing data, unconfirmed shops and possible rare finds are labeled. In a shared shop list, story events can select different prices. A saved binding with campaign rules supports read-only cast searches. Rebuilding its checkpoint with a different cast could discard campaign history and is blocked.

## Reporting a bug

You can report a problem without sharing your campaign seed or attaching files. **Exclude campaign seed from ZIPs** is checked by default. To include the seed, uncheck it before clicking **Report a Bug**.

**Report a Bug** opens the GitHub form and selects a local ZIP marked **Sanitized** in the **Bug Reports** folder. Your original logs stay on your computer. The launcher uploads nothing automatically.

Describe what happened and how to reproduce it. If you want to attach a ZIP, check the session date and time, read **Privacy.txt** inside and review the filtered logs and **Report.txt**. GitHub issues and attachments are public. Automatic filtering can miss personal details. Keep older ZIPs and raw logs private.

Choose **Feature requests** to suggest an idea on GitHub.
