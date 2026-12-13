# Seven Seals: Escape Talisman

New Seven Seals runs (Progressive and Free) place exactly one permanent Escape Talisman in one independently collectible, reviewed pre-finale chest anywhere along the accessible journey (not necessarily an early mountain trail). Its saved collection bit provides the Party Items entry; it does not occupy or use a native inventory slot. Placement uses a separate seed stream and excludes the seal, travel key and keepsake chests. Earlier campaigns with the original talisman placement retain that same mountain chest; campaigns without a talisman binding retain their former reward and shop behavior.

The talisman is selected with Confirm in Party Items. The description either reports refusal or asks the player to close the menu. After the menu closes and normal map-event polling resumes, a dedicated temporary room event invokes the original map-transfer interpreter. The actual entry location is captured at native player initialization and stored with the discovery save. Moving between floors in the same area, revisiting the menu, or reloading the saved location must not replace that entrance. If a trustworthy entrance is unavailable, or the location is a town, world map, unsupported map or occupied by another native interaction, the request is refused or deferred. No existing event or global travel/story gate is disabled.

Ordinary consumable ID 73 is replaced with Mega Medicine or another available useful shop supply in new runs, leaving the original item catalog, ordinary treasure mapping, unaffected reward rolls and older saves unchanged. Shops, enemy reward pairs and starting kits also exclude the consumable. The spoiler preview records the same rules and unique location.

## Entrance coverage

The allowlist uses the original S1 MAPINFO area/village relationships and event-table map counts (previously extracted from the validated local game). It includes Magician's Island, Mt. Seifu, Mt. Tigerwolf, Great Forest trail, Toran ruins, Dwarf Trail, Dwarves' Vault, Pannu Yakuta, Soniere, Scarleticia, Qlon cave, Neclord's Castle, Dragons' Den, Seek Valley, Kalekka, Moravia, Shasarazade, the Lepant maze, Pirates' Fortress and Secret Factory. It distinguishes native multi-entrance aliases for Tigerwolf, Great Forest, Dwarf Trail and Dragons' Den. Town and inn rooms in mixed assets are excluded. Unidentified rooms and the final scripted Gregminster sequence are not generalized into eligible destinations.

## Verification

Managed fixtures cover deterministic unique placement, shuffled and original chest pools, shops and drops, the exact stock chest claim, native menu selection and repeated confirmation, event-marker ownership, town rejection, saved entry restoration and unchanged legacy bindings. Region and transfer-byte fixtures cover the listed route families and cross-village aliases; they do not establish actual map collision or in-game event scheduling.

Before integration or release, playtest a disposable new run at both entrance sides of the multi-entrance routes, then inside multiple floors of each listed dungeon. Check Party Items before and after discovery, closed-menu transition, actual spawn tiles, repeated use, save/load from an interior floor, refusal in towns, stock exits and the ordinary story/boss consequences. When coming from the island shuttle or an extracted/overlapping map, verify its recorded spawn is usable. If a native arrival is invalid, the adapter refuses to fabricate a location from a later floor. No live-game installation or playtesting is part of this isolated branch.

### Isolated branch checks (2026-12-10)

- .NET SDK 10.0.403, real locally generated game references: unified Release build succeeded with zero warnings/errors; the original GameAssembly SHA-256 matched BUILDING.md.
- Compiled host metadata: 89/89 checks passed without executing the game.
- Standard quality script: exit 0, all 50 managed test projects and the Python packaging suite (38 cases, one environment-dependent skip). The skipped Mono.Cecil fixture subsequently passed using the existing local game reference.
- Treasure: 1,000 seeds in both new travel modes, with and without chest shuffling; unique key placement and no consumable in effective ordinary rewards, shop shelves or tested drops.
- Open World Party: actual linked custom menu/event adapter and native chest-claim fixtures, including two consecutive uses, retained ownership, town refusal, unchanged stock exits and unable-to-infer-entry restore.
- Toran Discovery: saved entrance rules and all 20 supported region families, alias/invalid-map checks; existing 513-seed region/route suite passed.
- AvatarRuntime: 144/144 managed adapter cases, including native-level donor-copy preservation. Open World Loadout: all 75 fighters across 12 seeds with non-talisman rolls unchanged, plus explicit non-shuffled supply substitution.
- Final whitespace check and git diff --check passed. Live Harmony execution, map collision, arrival presentation and actual gameplay remain unverified; no files installed or published.
