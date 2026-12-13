# Seven Seals encounter balance

## New campaigns

The Seven Seals launcher has a **Difficulty** tab. Ordinary enemies and bosses have separate level and stat sliders and can enable adaptive scaling independently. Boss settings also cover the seven seal guardians and the final boss. The campaign saves its difficulty settings when it starts. Existing r45 campaigns and their later snapshots keep the r45 rolls.

| Preset | Ordinary level / stat limits | Boss level / stat limits | Ordinary adaptive offsets | Boss adaptive offsets |
| --- | --- | --- | --- | --- |
| Relaxed | 1–45 / 65–110% | 8–60 / 65–125% | −10…+3 levels, −30…+10 pp | −6…+6 levels, −25…+20 pp |
| Standard (Default) | 1–60 / 65–135% | 12–75 / 75–150% | −8…+6 levels, −20…+25 pp | −3…+10 levels, −10…+35 pp |
| Challenge | 1–99 / 75–180% | 16–99 / 85–200% | −3…+15 levels, −10…+55 pp | 0…+18 levels, 0…+65 pp |

All three presets enable both adaptive switches. Standard uses the native catalog's level-60 ordinary enemy ceiling and level-75 final boss as reference points. Its boss floor matches the original level-12 Clay Doll. It keeps the randomizer's regional roll weights and adaptive party reference. Choose a preset, then adjust either class with the sliders. These settings apply to new campaigns when that class has level and stat variation enabled. Existing saved rules and explicitly configured difficulty values in launcher profiles are retained.

In a matched 1,000-seed sweep at party level 20, the Great Forest trail's 90th-percentile enemy level fell from 72 under the original r48 default to 22 under Standard. At party level 60, the final boss's 90th-percentile level fell from 92 to 69. These are generator results. Fight outcomes depend on the party and equipment.

Any absolute level bound can be set from 1 to 99. A stat multiplier applies after the game data's original traits have been normalized to the rolled level. About 90% of each stat's rolls stay in the lower half of its allowed range. Level rolls weight the low bands near Gregminster and in the starter mountains. Most ordinary enemies elsewhere, native bosses and guardians favor the lower part of their own ranges. The final boss favors the upper part of the boss range.

Adaptive scaling uses the median level of living active fighters, rounded down for an even-sized party. Tir's level is the fallback if no active fighter is standing. Stat offsets are relative to the 100% baseline at the rolled level. When an adaptive interval falls entirely outside the absolute range, its nearest allowed endpoint applies. The game captures party strength once per battle. The spoiler shows the possible adaptive outcomes for that seed as the party reference goes from level 1 to 99.

Gregminster's native solo Furball formation keeps its original AI and rolls level 2–4 at 65–100% when enemy stat variation is enabled. With variation off it keeps its native stats. It stays in the native encounter pool. Its training limits supersede the difficulty sliders.

## Historical r48 simulation against r45

The tables below use r48's original settings. Its static defaults used levels 1–99 for ordinary enemies and 16–99 for bosses, with 65–255% stats for both. The adaptive comparison kept those absolute ranges. It used level offsets of −8…+8 for ordinary enemies and −3…+12 for bosses, and stat offsets of −20…+35 pp and −10…+50 pp respectively.

The comparison ran seeds `0`–`999` using the archived r45 level and stat rules and extracted S1 battle records. Every occupied starting slot in each applicable formation contributes one actor sample. The simulation gives formations equal weight, uses the original formation's reward and stat slots, and samples each of the seven actual seeded guardian donors. Extra actors from scripted phases and transformations are outside these counts. The detailed output also breaks down results by native bank.

| Encounter | Actors per ruleset | r45 level P10/50/90 | Balanced level P10/50/90 | Adaptive level P10/50/90 | Balanced Lv. 80+ / 99 | Mean HP, r45 / balanced / adaptive |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Solo Furball | 1,000 | 2 / 5 / 8 | 2 / 3 / 4 | 2 / 3 / 4 | 0 / 0% | 29 / 12 / 12 |
| Gregminster field, other rows | 22,000 | 2 / 5 / 8 | 2 / 8 / 27 | 1 / 1 / 4 | 0.84 / 0.04% | 30 / 143 / 9 |
| Mt. Seifu and Mt. Tigerwolf | 30,000 | 8 / 12 / 16 | 7 / 15 / 46 | 3 / 4 / 9 | 2.21 / 0.10% | 109 / 384 / 35 |
| Other ordinary encounters | 1,059,000 | 12 / 31 / 50 | 8 / 36 / 73 | 18 / 23 / 29 | 7.52 / 0.28% | 433 / 789 / 225 |
| Native bosses | 9,000 | 22 / 40 / 58 | 22 / 48 / 80 | 33 / 38 / 44 | 10.31 / 0.48% | 4,825 / 8,429 / 4,291 |
| Seal guardians | 7,000 | 19 / 35 / 51 | 21 / 46 / 82 | 40 / 44 / 51 | 11.63 / 0.47% | 3,917 / 8,353 / 5,744 |
| Final boss | 3,000 | 55 / 63 / 71 | 57 / 71 / 92 | 69 / 72 / 76 | 24.90 / 1.00% | 9,098 / 13,738 / 11,963 |

The HP cap was 30,000 and the other stat caps were 999. The r45 and sampled adaptive runs hit neither cap. In the balanced run, HP capped for 1.57% of native boss actors, 2.13% of guardians and 1.40% of final boss actors. STR capped for 0.20% of Gregminster field actors, 0.81% in the mountains, 1.70% of other ordinary actors, 2.54% of native bosses, 2.13% of guardians and 8.10% of final boss actors. MAG caps occurred at 0.06%, 0.09%, 0.29%, 0.20% and 1.20% respectively from the mountains through the final boss. DEX, PROT, SPD and LCK never capped in this sample.

The first candidate put 2.44% of Gregminster field actors and 2.91% of mountain actors at level 80 or higher. The final weights move more opening rolls into the low bands and retain rare level 99 rolls. The pre-boat playtest should use the narrower opening weights and record escape and loss rates before considering any increase.

### XP and rewards

The native XP routine in the pinned remaster build clamps enemy minus fighter level to −14 through +15, looks up each defeated enemy's contribution, divides by the active battle party size and applies a five-XP minimum before Fortune and the campaign multiplier. The simulation used the native lookup table, three living fighters at the listed reference level, no Fortune and 2× campaign XP. It assumes victory over every starting actor and reports awards before any level-up handling.

| Encounter | Fighter level | r45 XP | Balanced XP | Adaptive XP | Mean stored Potch field, all rules |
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

- The solo training formation qualified at level 4 or below in 1,000 of 1,000 seeds, compared with 422 r45 seeds for that same slot. All 1,000 seeds placed the Kwaba Pass in one of the two starter mountains, the Boat License in the Great Forest and the Wind Rune Core at Toran Lake Castle, with all seven distinct seal assignments intact.
- In the Great Forest trail bank (`vb6_map_01_battle_00`), the median and 90th-percentile levels were 30 / 50 in r45, 36 / 72 with balanced rules and 23 / 29 with adaptive enemies at the level-25 reference. The static route can roll significantly stronger encounters before the Boat License.
- Mean starting HP summed across the seven wardens went from 27,420 in r45 to 58,470 with balanced static rules and 40,208 with adaptive bosses at a reference level of 42. The highest single guardian reached 30,000 HP in the balanced sample.
- In the Nuzlocke model, a party at levels 10, 21 and 34 that lost its strongest fighter moved from a reference level of 21 to 15. The first guardian averaged level 23.8 before the loss and 20.2 after it with adaptive bosses. Balanced static rolls averaged 48.5 in both cases.

The comparison runs through the shipped roll code:

```powershell
dotnet run --project tests/SuikodenRandomizer.OpenWorldBattles.Tests -c Release -- --compare-balance artifacts/DiscoveryBattles/native-records.json artifacts/Task6-xp/xp-table.txt
```

The XP input is an optional comma-separated table of 30 integers in order from −14 to +15. The table for this run came from the local `GameAssembly.dll` pinned in BUILDING.md. The static initializer stores the table at `0x180fec005` and the native `BattleBase.calc_exp` function reads it at `0x181003570`.

## Gameplay verification

Managed battle replays exercise the training formation, the party snapshot, boss and guardian classification, a guarded loss and retry, all seven seal awards and reward-slot preservation. The combat checks model battle setup and rewards. Live encounter frequency, pre-boat battles, actual leveling, guardian and final-boss clear rates, and Nuzlocke losses still need playtesting with the new build.
