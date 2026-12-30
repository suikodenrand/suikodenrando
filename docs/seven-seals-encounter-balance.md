# Seven Seals encounter balance

## New Seven Seals campaigns with v12 rules

The [campaign guide](toran-discovery.md#difficulty-and-battle-xp) describes the profile ranges. At a living party median above 60, v12 applies the existing Hard and Expert percentage once to the boss or guardian's level-adjusted HP, up to 30,000 before the bonus. Older saves, Custom, ordinary enemies and patrols keep their limits. STR, MAG and the XP rules are unchanged.

| Profile | Boss percentage | Maximum base HP | Maximum at the game's 1.2× rate |
| --- | ---: | ---: | ---: |
| Original | 100% | 30,000 | 36,000 |
| Hard | 108–118% | 35,400 | 42,480 |
| Expert | 120–130% | 39,000 | 46,800 |

The supported Suikoden I HD build uses unsigned 16-bit enemy HP. Its battle initialization multiplies by the HD rate and limits the result to 65,535. The signed pending damage field is separate. Suikoden Fix 1.5.2 skips its Enemy HP patch at 1×. At other values it applies its own 32,767 limit during that step. The randomizer leaves that setting alone.

At party median 99, 1,024 seeds with the expanded guardian pool and seals taken in order gave 7,168 matched guardian pairs. Hard and Expert shared the same HP in 6,585 pairs under v11 and zero under v12. Average v12 HP was 29,500 on Original, 32,706 on Hard and 36,246 on Expert. These are base HP calculations before external modifiers. Fight duration and win rates require playtesting.

### Live checks still required

1. Repeat the v11 checks below with new Hard and Expert campaigns. At party median 99, seed 0, expanded boss pool, one seal held, the second guardian (Dragon) should have 30,000 base HP on Original, 33,600 on Hard and 37,200 on Expert. Use normal HD difficulty and Suikoden Fix Enemy HP at 1×.
2. Check the first hit, healing, phase changes, defeat, retry and save/reload with HP over 32,767. Repeat at the HD 1.2× rate. Check the separate Suikoden Fix multiplier on a disposable profile.
3. Confirm that v11 still caps at 30,000. Compare ordinary fights, Custom and medians 60 and 61 against v11.

## Saved campaigns with v11 rules

The [campaign guide](toran-discovery.md#difficulty-and-battle-xp) lists the profile percentages, boss examples and XP ceiling. Original, Hard and Expert keep the v10 rules through a living active party median of 60. From 61 onward each supported boss uses `min(99, median + max(0, local level − 60))`. The local slot supplies the baseline even when the boss is shuffled. A level 12 boss left for later jumps to 61 at a party median of 61. Hydra starts at 75 and reaches 99 at a median of 84.

For ordinary bosses the game adds the difference between the existing boss stat curves at the new and original levels to the native slot's HP, DEX, PROT, SPD and LCK. Zero stats stay zero. Guardians use their v9 seeded roll and seal progress with the upper level limit extended to 99. The selected profile applies once after either calculation. STR and MAG still come from the actual enemy. Base HP remains capped at 30,000 per actor and the other scaled stats at 999. At those limits different profiles may show the same value.

The battle uses one entry snapshot even when a shuffled boss takes time to load. This works independently of the graduated XP switch. Custom keeps its configured level bounds. Existing campaigns retain their saved version.

### v11 playtest

1. Compare medians 60, 61, 80, 84 and 99 across all three named profiles. Check an early boss, Ain Gide and all Hydra phases with the seed report. At 1× HP on Original, a level 99 Hydra head has 18,356 base HP.
2. Fight all seven guardians with different numbers of seals held. Check the median-to-median-plus-four band, capped at 99. Repeat after losing, changing the party and reloading.
3. Repeat with shuffling and graduated XP off, then on. Check a mixed roster with a KO and a high-level reserve. Ordinary fights, palace guards, scripted losses, Custom settings and v10 saves should keep their prior behavior.

## Saved campaigns with v10 rules

See [Difficulty and battle XP](toran-discovery.md#difficulty-and-battle-xp) for the percentages and ceiling. The three built-in profiles use native local levels for regular fights and bosses, including the solo training row, patrols and Hydra. Guardians start from the v9 Standard roll, using the living party median through four levels above it within levels 7–75 and the number of seals already held. The selected profile then adjusts non-attack stats once. Custom uses the earlier regional controls. Enemy identity, boss identity and Permanent Death settings remain independent.

The new save binding stores the profile and ceiling. Existing bindings retain their version. A configuration with no profile marker starts on Original. Imported older difficulty ranges are available in Custom.

### v10 playtest

1. Start separate runs on Original, Hard and Expert with matching seeds. Toggle enemy and boss shuffling separately and compare the lineup, attack pair, local levels and base HP in the spoiler. Repeat with Permanent Death. Reload each save after changing the launcher settings.
2. Use a level-one trio against six local level-four Mosquito slots. With all three standing, the 1× award should be 1,750 each with the ceiling enabled and 3,200 without it. Check Fortune, mixed levels, one KO, retries, and the transition at median levels 20, 21, 29 and 30.
3. Challenge a late-game guardian first and a low-level guardian last. Check the fight after a loss and reload, seal awards, palace encounters and Hydra separately. Verify legacy v7–v9 saves and both games' Shuffle settings.

## Saved campaigns with v9 rules

The game calculates XP for each fighter. A fresh Seven Seals profile starts at 1×. At 1× the native awards pass through unchanged, including differences from level, party size, KO and Fortune. An existing multiplier or imported preset still applies. The enemy levels used by the game follow your encounter settings. XP chests and recruitment levels are separate.

Each enemy and boss brings its original STR and MAG, including when it moves to another area. Native damage calculations and the one-point minimum are unchanged. Encounter settings can still adjust level, HP, DEX, PROT, SPD and LCK. The local encounter keeps its Potch and drop slots. Turning off enemy shuffling restores the original ordinary lineup. The boss shuffle has its own switch.

### Playtest

1. Start a fresh Seven Seals campaign with seed `fe563cf1fd`, Roster, Challenge, adaptation off and 1× XP. Keep the game on Normal and Suikoden Fix multipliers at 1× for comparison. Check Gregminster field row 7 in the spoiler. With enemy shuffling on, the three Elite Soldiers should have 340 STR and 190 MAG and the Magus should have 270 STR and 290 MAG. A level-one party can be wiped out.
2. Start again with enemy shuffling off. The three Mosquitoes should have 30 STR and the Red Soldier Ant 48 STR. Both have 0 MAG. Repeat with stat variation off. Confirm the two attack stats stay with the enemy and that other stats respond to variation. Try a shuffled boss and a guardian separately.
3. Compare the awards on the results screen and after reload. Check one to six entrants, a level gap, a fallen fighter and Fortune. With 2× selected for a fresh run, check that awards are multiplied once. Reload copies of v7 and v8 campaigns with their matching bindings to verify their six-share awards and previous attacks.
4. The v8 simulations below predate the restored attacks and XP. Verify the palace with six prepared fighters and test Permanent Death separately.

## Saved campaigns with v8 rules

These saves use regional scaling and the six-way XP split.
Standard remains the default. Near Vanilla uses Standard's starting limits with stronger weighting of original encounter roles.
Challenge locks starting weapon randomization off for new Seven Seals campaigns. The two Shuffle games retain their own limits and rules.

## Saved campaigns with v7 rules

The battle XP pool is divided into six shares. Fallen fighters and empty slots forfeit their shares. Existing saves retain the combat and shop rules stored at creation. On an upgraded launcher, old slider values persist until you choose a preset or edit them.

| Preset | Ordinary level / stat limits | Boss level / stat limits | Ordinary adaptive offsets | Boss adaptive offsets |
| --- | --- | --- | --- | --- |
| Relaxed | 1–55 / 75–105% | 5–65 / 75–110% | −1…+1 levels, −15…0 pp | −2…+2 levels, −15…0 pp |
| Standard (Default) | 1–65 / 85–125% | 7–75 / 85–140% | 0…+2 levels, −5…+10 pp | 0…+4 levels, −5…+12 pp |
| Challenge | 1–85 / 95–135% | 9–90 / 95–145% | +1…+3 levels, +2…+15 pp | +1…+5 levels, +3…+15 pp |

Both adaptive switches turn on when you apply a preset. Stat offsets are percentage points (pp) from the normalized 100% baseline. The preset preserves the XP multiplier and variation switches. Guardians always use the boss limits. Palace patrols follow ordinary enemy settings. The Hydra follows boss settings.

## Previous presets through v1.0.1

These presets used separate level and stat sliders for ordinary enemies and bosses under **Difficulty**. You could turn on adaptive scaling for either group. Boss settings also applied to the seven seal guardians and the final boss. Campaigns started under the earlier rules keep their original rolls, even after you save again.

| Preset | Ordinary level / stat limits | Boss level / stat limits | Ordinary adaptive offsets | Boss adaptive offsets |
| --- | --- | --- | --- | --- |
| Relaxed | 1–45 / 65–110% | 8–60 / 65–125% | −10…+3 levels, −30…+10 pp | −6…+6 levels, −25…+20 pp |
| Standard (Default) | 1–60 / 65–135% | 12–75 / 75–150% | −8…+6 levels, −20…+25 pp | −3…+10 levels, −10…+35 pp |
| Challenge | 1–99 / 75–180% | 16–99 / 85–200% | −3…+15 levels, −10…+55 pp | 0…+18 levels, 0…+65 pp |

All three presets enable both adaptive switches. Standard uses the native catalog's level-60 ordinary enemy ceiling and level-75 final boss as reference points. Its boss floor matches the original level-12 Clay Doll. It keeps the randomizer's regional roll weights and adaptive party reference. Choose a preset, then adjust either class with the sliders. These settings apply to new campaigns when that class has level and stat variation enabled. Existing saved rules and explicitly configured difficulty values in launcher profiles are retained.

Across the same 1,000 seeds at party level 20, the Great Forest trail's 90th-percentile enemy level fell from 72 with the old static settings to 22 with the Standard preset above. At party level 60, the final boss's 90th-percentile level fell from 92 to 69. These are generator results. Fight outcomes depend on the party and equipment.

Any absolute level bound can be set from 1 to 99. A stat multiplier applies after the game data's original traits have been normalized to the rolled level. About 90% of each stat's rolls stay in the lower half of its allowed range. Level rolls weight the low bands near Gregminster and in the starter mountains. Most ordinary enemies elsewhere, native bosses and guardians favor the lower part of their own ranges. The final boss favors the upper part of the boss range.

Adaptive scaling uses the median level of living active fighters, rounded down for an even-sized party. Tir's level is the fallback if no active fighter is standing. Stat offsets are relative to the 100% baseline at the rolled level. When an adaptive interval falls entirely outside the absolute range, its nearest allowed endpoint applies. The game captures party strength once per battle. The spoiler shows the possible adaptive outcomes for that seed as the party reference goes from level 1 to 99.

Gregminster's native solo Furball formation keeps its original AI and rolls level 2–4 at 65–100% when enemy stat variation is enabled. With variation off it keeps its native stats. It stays in the native encounter pool. Its training limits supersede the difficulty sliders.

## Historical comparison of enemy levels, HP and XP

These tables compare three older sets of rules. For the current settings, see [Difficulty and battle XP](toran-discovery.md#difficulty-and-battle-xp).

- **Baseline** uses the original level and stat rolls.
- **Balanced** uses fixed ranges of levels 1–99 for ordinary enemies and 16–99 for bosses, with 65–255% stats for both.
- **Adaptive** uses the same limits. Ordinary enemies roll from 8 levels below the party reference to 8 above it. Bosses roll from 3 below to 12 above. Stat offsets are −20…+35 percentage points for ordinary enemies and −10…+50 for bosses.

The comparison used seeds `0`–`999` and battle data from Suikoden I. Every occupied starting slot in each applicable formation contributes one actor sample. The simulation gives formations equal weight, uses the original formation's reward and stat slots, and samples each of the seven actual seeded guardian donors. Extra actors from scripted phases and transformations are outside these counts. The detailed output also breaks down results by native bank.

| Encounter | Actors per ruleset | Baseline level P10/50/90 | Balanced level P10/50/90 | Adaptive level P10/50/90 | Balanced Lv. 80+ / 99 | Mean HP, baseline / balanced / adaptive |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Solo Furball | 1,000 | 2 / 5 / 8 | 2 / 3 / 4 | 2 / 3 / 4 | 0 / 0% | 29 / 12 / 12 |
| Gregminster field, other rows | 22,000 | 2 / 5 / 8 | 2 / 8 / 27 | 1 / 1 / 4 | 0.84 / 0.04% | 30 / 143 / 9 |
| Mt. Seifu and Mt. Tigerwolf | 30,000 | 8 / 12 / 16 | 7 / 15 / 46 | 3 / 4 / 9 | 2.21 / 0.10% | 109 / 384 / 35 |
| Other ordinary encounters | 1,059,000 | 12 / 31 / 50 | 8 / 36 / 73 | 18 / 23 / 29 | 7.52 / 0.28% | 433 / 789 / 225 |
| Native bosses | 9,000 | 22 / 40 / 58 | 22 / 48 / 80 | 33 / 38 / 44 | 10.31 / 0.48% | 4,825 / 8,429 / 4,291 |
| Seal guardians | 7,000 | 19 / 35 / 51 | 21 / 46 / 82 | 40 / 44 / 51 | 11.63 / 0.47% | 3,917 / 8,353 / 5,744 |
| Final boss | 3,000 | 55 / 63 / 71 | 57 / 71 / 92 | 69 / 72 / 76 | 24.90 / 1.00% | 9,098 / 13,738 / 11,963 |

The HP cap was 30,000 and the other stat caps were 999. The baseline and adaptive runs hit neither cap. In the balanced run, HP capped for 1.57% of native boss actors, 2.13% of guardians and 1.40% of final boss actors. STR capped for 0.20% of Gregminster field actors, 0.81% in the mountains, 1.70% of other ordinary actors, 2.54% of native bosses, 2.13% of guardians and 8.10% of final boss actors. MAG caps occurred at 0.06%, 0.09%, 0.29%, 0.20% and 1.20% respectively from the mountains through the final boss. DEX, PROT, SPD and LCK never capped in this sample.

The first candidate put 2.44% of Gregminster field actors and 2.91% of mountain actors at level 80 or higher. The final weights made lower levels more common near the start, though a level 99 enemy was still possible. The simulation did not measure how often players escaped or lost a battle before getting the boat.

### XP and rewards

The native XP routine in the pinned remaster build clamps enemy minus fighter level to −14 through +15, looks up each defeated enemy's contribution, divides by the active battle party size and applies a five-XP minimum before Fortune and the campaign multiplier. The simulation used the native lookup table, three living fighters at the listed reference level, no Fortune and 2× campaign XP. It assumes victory over every starting actor and reports awards before any level-up handling.

| Encounter | Fighter level | Baseline XP | Balanced XP | Adaptive XP | Mean stored Potch field, all rules |
| --- | ---: | ---: | ---: | ---: | ---: |
| Solo Furball | 1 | 1,956.5 | 642.6 | 642.6 | 70.0 |
| Gregminster field, other rows | 4 | 1,567.3 | 6,594.7 | 410.4 | 65.0 |
| Mt. Seifu and Mt. Tigerwolf | 10 | 3,799.3 | 9,120.6 | 456.9 | 105.3 |
| Other ordinary encounters | 25 | 9,368.0 | 10,843.1 | 1,358.1 | 1,543.7 |
| Native bosses | 35 | 3,120.0 | 4,021.8 | 1,758.4 | 4,500.2 |
| Seal guardians | 42 | 1,125.9 | 3,077.5 | 1,683.6 | 2,396.7 |
| Final boss | 65 | 2,240.5 | 9,589.5 | 11,855.8 | 3,392.0 |

XP values are mean awards per fighter per formation. A high static roll can accelerate leveling if the party wins. At the modeled starting-region levels, 15.24% of Gregminster field actors and 25.07% of mountain actors reached the top native XP band. The adaptive defaults kept every ordinary actor below that band at these reference levels. Raw Potch, drop-slot copying, the separate drop shuffle and the campaign reward multipliers use their existing paths.

### Progression and Nuzlocke

- The solo training formation qualified at level 4 or below in 1,000 of 1,000 seeds, compared with 422 of the same seeds under the baseline rules. All 1,000 seeds placed the Kwaba Pass in one of the two starter mountains, the Boat License in the Great Forest and the Wind Rune Core at Toran Lake Castle, with all seven distinct seal assignments intact.
- In the Great Forest trail bank (`vb6_map_01_battle_00`), the median and 90th-percentile levels were 30 / 50 under the baseline rules, 36 / 72 with balanced rules and 23 / 29 with adaptive enemies at the level-25 reference. The static route can roll significantly stronger encounters before the Boat License.
- Mean starting HP summed across the seven wardens went from 27,420 under the baseline rules to 58,470 with balanced static rules and 40,208 with adaptive bosses at a reference level of 42. The highest single guardian reached 30,000 HP in the balanced sample.
- In the Nuzlocke model, a party at levels 10, 21 and 34 that lost its strongest fighter moved from a reference level of 21 to 15. The first guardian averaged level 23.8 before the loss and 20.2 after it with adaptive bosses. Balanced static rolls averaged 48.5 in both cases.

### Reproducing the comparison

The [comparison tool](../tests/SuikodenRandomizer.OpenWorldBattles.Tests/BalanceComparison.cs) prints the baseline as `r45`. Its `balanced` and `adaptive` results use the two historical `r48` configurations. Run it with your local battle records and XP table.

```powershell
dotnet run --project tests/SuikodenRandomizer.OpenWorldBattles.Tests -c Release -- --compare-balance artifacts/DiscoveryBattles/native-records.json artifacts/Task6-xp/xp-table.txt
```

The XP input is an optional comma-separated table of 30 integers in order from −14 to +15. The table for this run came from the local `GameAssembly.dll` pinned in BUILDING.md. The static initializer stores the table at `0x180fec005` and the native `BattleBase.calc_exp` function reads it at `0x181003570`.

## Gameplay verification

Managed battle replays exercise the training formation, the party snapshot, boss and guardian classification, a guarded loss and retry, all seven seal awards and reward-slot preservation. The combat checks model battle setup and rewards. Live encounter frequency, pre-boat battles, actual leveling, guardian and final-boss clear rates, and Nuzlocke losses still need playtesting with the new build.
