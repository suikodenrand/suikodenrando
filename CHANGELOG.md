# Changelog

## 1.1.1

- Fixed a freeze after the dialogue before a shuffled boss fight in Suikoden II, including at the Sindar Ruins.
- On Custom difficulty, shuffled bosses in Suikoden II now use attack power scaled to their level. Physical and magical attacks use separate scaling.
- [Upgrade instructions](docs/release-1.1.1.md) for existing campaigns.

## 1.1.0

- Choose a Shuffle preset or save your own. Apply a preset and seed to a separate copy of an existing save with **Save bindings**.
- Use a replacement hero’s base stats or shuffle protagonist stats. Shuffled-character Unite attacks are on by default in both games.
- See each enemy’s level and remaining HP in battle. Veterans and Elites can draw from [18 Variant Abilities](docs/campaign-variety.md#variant-abilities), with names that reveal their abilities.
- Tune regular enemies with Hard and Expert, choose endgame boss scaling separately and preview your campaign in a spoiler report.
- Unlock ordinary gear and rune slots for every hero. Use a second rune outside battle alongside Soul Eater or Bright Shield.
- Play with Shuffle Animations 0.4.2 in both games. Windows Setup and the Mod-Only ZIP include it.
- Review individual hits, party equipment and enemy stats in the combat logs. The launcher can prepare an optional diagnostic ZIP for bug reports.

See the [upgrade instructions and feature guide](docs/release-1.1.0.md) before updating an existing campaign.

## 1.0.4

- Fixed shuffled chest freezes in Suikoden II and addressed an intermittent save loading crash. See the [changes and upgrade instructions](docs/release-1.0.4.md).

## 1.0.3

- Fixed a Windows Setup failure when temporary copies of bundled source files exceeded the Windows path limit in a Steam library.
- Gameplay and campaign rules are unchanged from 1.0.2. See the [hotfix and upgrade instructions](docs/release-1.0.3.md).

## 1.0.2

- Added launcher update checks and signed package verification. Install this version conventionally when upgrading from 1.0.1.
- Updated Seven Seals difficulty, XP options, boss and guardian scaling, palace access and patrols.
- Fixed shop availability, tower actors, travel clues and returns, tracker access, version display and pickup audio.
- See the [release notes and airship workaround](docs/release-1.0.2.md).

## 1.0.1

- The launcher adds **Launch EXE…** for the supported Windows HD Remaster executable. Steam remains the default. If Steam cannot be located, the main launch button opens the executable picker.
- The selected campaign still controls loader settings. Existing saves and campaign rules continue to work with the same profile.

## 1.0.0

See [the first stable release](docs/release-1.0.0.md).

## [Windows package revision 0.14.6-r4](https://github.com/suikodenrand/suikodenrando/releases/tag/package-v0.14.6-r4) — 2026-11-24

- Fix a freeze in the Suikoden I ending after Cleo’s line in Gregminster. The cutscene uses Hix’s and Gen’s original sprites so their scripted animations can play.

## Windows setup revision 0.14.6-r3

- Run setup again to repair or uninstall Stars of Destiny. Repair restores missing or damaged package files. Uninstall lets you keep or delete mod settings and campaign bindings, and checks for other mods before removing BepInEx.

## Launcher 1.0.8 and Windows package revision 0.14.6-r2 — 2026-11-19

- Open the randomizer community invite from **Join our Discord** in the launcher header on every tab. The updated launcher is available on its own and in the Windows installer, manual mod package and CTB preview download. [Launcher notes](docs/launcher-1.0.8.md)

## [0.14.6](https://github.com/suikodenrand/suikodenrando/releases/tag/v0.14.6) — 2026-11-19

- Open Roc’s Warehouse from Items after recruitment, share living teammates’ battle items, and optimize each fighter’s equipment from configurable gear sources.
- Level both Viktor quick-start companions to Tir’s checkpoint level using their own stat growth.
- Launcher 1.0.7 adds independent switches for all four features and a one-click option to disable them together.
- Release optional S1 CTB preview 0.5.2 with a turn-order forecast, command queuing, Break, reserve Rally and a tuning editor. [Release notes](docs/release-0.14.6.md)

## [0.14.5](https://github.com/suikodenrand/suikodenrando/releases/tag/v0.14.5) — 2026-11-18

- Fix S1 save admission, editable save mirrors, fixed-roster battle entry and joining loadout updates.
- Process S2 recruitment equipment per recruit, refresh graphics after loading, and preserve an existing campaign binding when multiple saves have the same native contents.
- Include launcher 1.0.6 with fixes for preset import, seeds, concurrent edits, optional ATB activation and launch folder selection.
- Recover interrupted installations, verify launcher contents and check the packaged public ATB against the launcher's reviewed hash. [Release notes](docs/release-0.14.5.md)

## Launcher 1.0.5 — 2026-11-15

- Include launcher 1.0.5 in package revision **0.14.4-r2**, both full setup and manual mod ZIP. Gameplay DLLs, Fix, optional ATB and defaults retain their original 0.14.4 bytes. Nexus plugins-only distribution stays separate.
- Simplify S1 treasure settings to one new-campaign checkbox while retaining the separate saved-policy controls and backups.
- Retire the legacy global chest pause on explicit Apply, preserving each existing save's chest policy. Hide that managed switch in Advanced.
- Keep loading/no-op behavior free of config writes and preserve missing S1 configs on S2-only edits. See [launcher notes](docs/launcher-1.0.5.md).

Available as a separate optional download on the 0.14.4 release. The existing plugin ZIPs and installers retain their original bytes and bundled launcher 1.0.4.

## [0.14.4](https://github.com/suikodenrand/suikodenrando/releases/tag/v0.14.4) — 2026-11-15

- Balance replacements' first joining inventory and equipment in both Suikoden I and II. The default uses the original story role's starting inventory, including consumables such as Medicine, in Shuffle, chosen-companion and seeded random fixed-roster modes.
- Replace incompatible armor and accessories with comparable equipment the replacement can wear. Characters retain their own weapon identities and rune setup; joining weapon-level choices remain separate.
- Offer the previous replacement starting-inventory behavior as an option. Save the policy and first-join history with the campaign so later recruitment, save/load and rejoining preserve acquired items and player equipment changes. Pre-feature campaigns retain legacy behavior without an inventory retrofit.
- Add per-game inventory/equipment choices to launcher 1.0.4, including presets, the advanced editor and configuration backups. The new option requires runtime 0.14.4.

The release provides full setup and mod-only manual downloads with launcher 1.0.4. ATB remains an optional, separate S1 component; the manual package requires BepInEx separately. See [release notes](docs/release-0.14.4.md) for installation requirements, validation and known limits.

A native S1 run verified Meg joining for Viktor with Fur Robe, Boots and weapon level 1, and the resulting save stored that loadout and completed initialization. Reloading the new save was not observed. Wider native coverage remains pending; the managed/static checks are listed in [BUILDING.md](BUILDING.md).

## 0.14.3

Published source and downloads remain available at [v0.14.3](https://github.com/suikodenrand/suikodenrando/releases/tag/v0.14.3). That release added Riou-based first-join weapon levels to S2, matching S1's protagonist-based default, with a seeded -3 to +3 variance. It includes the combined S1/S2 host, Windows launcher, shuffled Unites and dialogue features, plus optional experimental S1 chest shuffle and ATB. See the version tag for its exact source and release contents.
