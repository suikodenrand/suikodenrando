# Recruitment inventory and equipment

The 0.14.4 release adds `Shuffle/JoiningEquipment` to both games. `MatchRole`
is the default for a new campaign in Shuffle, Fixed Roster and Random Roster.
`Donor` retains the replacement fighter's own initial inventory.

`MatchRole` copies the original story role's complete carried inventory on a
fighter's first active party assignment. It preserves raw consumable counts and
item flags, then substitutes incompatible armor with compatible equipment of the
same category. The ranking prefers ordinary equipment within the original
defense and price tier, then the closest native stat profile, price and item ID.
If that bounded pool is empty, the closest legal ordinary item is used and the
fallback is logged. Items without a shop price are ranked by their native stats.

Weapon identity, the separately configured joining weapon level, runes, level
and other progression are outside this inventory policy. Subsequent recruitment,
role changes, saves and reloads must preserve earned equipment.

## Campaign state

The campaign stores the selected policy and its completed first assignments.
Shuffle also stores the original role inventories captured after native New Game
initialization and before eager character projection. Fixed/Random Roster capture
the live original role inventory immediately before its first fighter projection.
Inventory initialization is verified before its history is committed. Partial
writes are rolled back; missing catalog data is an error rather than permission
to force illegal equipment.

Existing saves without the added campaign state retain `Donor`. Changing the
launcher setting does not reset an existing campaign's inventory.

In S1, an item with no legal equivalent remains carried and unequipped. S2 has
separate head/body/shield slots, so such an item must move to the shared bag.
The S2 transaction requires enough bag space and retries pending initialization
when space becomes available; it must never discard the item or overwrite an
occupied bag cell. If the fighter's inventory changes while that transaction is
waiting, initialization is skipped with a diagnostic so later earned items or
player equipment changes cannot be overwritten.

## Native compatibility reference

The supported Windows GameAssembly.dll SHA-256 is
`e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a`.
Static analysis establishes the following S2 rules for that exact binary:

| Method | Native address | Relevant observation |
| --- | --- | --- |
| `G2_bogu_seigen` | `0x181a28f90` | Returns 0 for a legal selection and -1 for an illegal selection. |
| `G2_CharaEquip_seigen` | `0x181a27b40` | Decodes head/body/shield capability from `soubi_kanou`. |
| `CIT_KIND` | `0x181a275f0` | Carried item kind is `(use_cnt >> 4) & 7`. |
| `G2_kind_no_get` | `0x181a32ff0` | Shared bag records use the same item-number/kind encoding. |
| `G2_data_get` | `0x181a2d190` | Kind 1 selects the armor catalog. |
| `G2_def_val` | `0x181a2d5c0` | Armor defense is a signed byte. |

For head, body and shield, armor `info[1]` must contain slot bit 1, 2 or 4.
The fighter's capability class is respectively `mask & 3`, `(mask >> 2) & 7`,
or `(mask >> 5) & 1`; zero disallows the slot. Armor `info[0]` must contain
`1 << (class - 1)`.

Accessories require `info[1] & 8`. The fighter's native class nibble maps
0/1/2/3/4/5/7 to masks 64/16/4/32/8/2/1. Other values disallow accessories.
The native checks also limit boots (`info[1] & 16`) and gloves (`info[1] & 32`)
to two of each. Armor carried in the shared bag has kind 1, encoded as `0x10`
in `use_cnt`; unrelated carried items retain their original raw byte.

S1 uses the native armor equipment mask and item sex restrictions. Its inventory
stores item ID, equipped/locked flags and per-item data separately. Its category
masks are head 3, body 60, shield 64 and accessory 128.

## Native validation recorded for release

A new S1 campaign verified Meg joining in Viktor's role with Fur Robe, Boots
and weapon level 1. Inspection of the resulting slot 18 save confirmed that
loadout, `MatchRole` and one completed initialization for role 35. Reloading
that save was not observed; this is not a native reload/rejoin pass.

The static findings and managed regressions do not replace wider in-game tests
of recruitment, incompatible gear, full inventory, save/reload and later story
scripts in both games. See [BUILDING.md](../BUILDING.md) for the remaining
playtest checklist. No proprietary game binary, extracted master table or
decompiled game body is distributed here.

## Character equipment and rune locks at runtime

In **Quality of Life → Equipment and runes**, **Unlock character equipment and runes** lets you remove fixed starting items and ordinary runes. The usual restrictions on who can use them still apply.

For Shuffle in either game, **Unlock all gear and rune slots** also removes class, level and affinity requirements. It starts off and includes the first option even if that box is clear. Enable it for the game you want and choose **Apply settings**. It works with existing saves and personal presets, including Permanent Death. It does not change your seed or reroll heroes you have already recruited.

- Heroes can equip armor in matching slots, including shields. Suikoden II keeps its limits on boots and gloves. Your recruit can keep matching gear that their shuffled class would normally reject.
- Ordinary rune slots can accept runes regardless of a hero's level or elemental affinity. Spell charges, shop prices and inventory space follow the usual rules.
- In Suikoden II battles, a hero with zero affinity for a spell uses 100% of its base power. This also applies to story spells such as Shining Light. Existing strengths, weaknesses and chances of a spell backfiring stay the same. The game still applies the caster's stats and the target's defenses.
- In Suikoden II the blacksmith can remove a fixed ordinary weapon rune or attach a compatible replacement. Weapon-only runes still belong on weapons.
- Soul Eater, Bright Shield and Black Sword remain protected. Riou's extra slot alongside Bright Shield still supports spell runes. His ordinary head and left-hand slots are available for other body runes.
- Switching the option off restores the usual eligibility checks and affinities the next time you launch the game. It does not undo equipment changes you have saved.

### How the standard lock option works

- Suikoden I stores the equipment lock in bit `0x80` of `PLAYER_ITEM.soubi`. The field Equipment menu reads this bit during draw, validation and commit. `command_soubi03` checks the signed byte at `0x181211447` before clearing an unequipped item. The adapter masks only that bit on equipped armor during the field menu routines and restores it on items still in their original state. Native category and character checks in `soubi_change_check` and `soubi_kanou_check` still run. The optional Optimize planner keeps its existing rules.
- The Suikoden I rune shop checks whether an attached rune has a matching orb and whether `PLAYER_MONSYO.monsyo_level` permits removal in `make_monsyo_window` at `0x18123e300`. `monsyo_hazusu01` checks the destination inventory against the nine-pocket limit. The adapter keeps the native orb table, protects Soul Eater, and lets the native confirmation return the orb. It clears the fixed flag only when the attached rune was removed.
- Suikoden II `G2_eqp_chk` at `0x181a2ec00` checks the fixed armor bits, the count of fixed accessories, and the fixed body rune bits in `C_KOTEI_DAT.soubi_henkou`. The adapter masks the relevant field for that call and leaves native eligibility, `G2_bogu_seigen`, `G2_embl_seigen`, and the item movement checks in place. The right-hand path for Riou and Jowy checks story flag `0xab:0x04`. Their fixed right-hand slots and the separate weapon-rune checks are preserved.

These paths were inspected in the installed HD build identified by `BuildCompatibility.GameAssemblySha256`. Managed tests exercise the adapters and settings. Native playtesting is still needed for the menu and inventory flows.

## Buy and equip in Suikoden I shops

**Quality of Life → Equipment and runes → Buy and equip gear directly in shops** is enabled by default for mod-enabled Suikoden I profiles. Plugins Only uses the option when the installed combined runtime supports it.

Choose merchandise and a party member in the usual shop windows. Use Up or Down in the recipient's inventory panel to leave the purchase unequipped or choose an eligible slot. The panel shows the item that will be replaced. Replaced gear stays unequipped in the recipient's inventory. Every purchase needs a free pocket because worn gear uses the same nine pockets. Cancel returns to the merchandise list. Locked slots are unavailable by default. **Unlock character equipment and runes** allows eligible armor slots to be replaced. Rune removal follows the separate rune-shop rules.

In the supported HD binary, Suikoden II's `dougu.SDUriOk` checks the quoted price and potch and calls `G2_place_get` to find bag space. `SDSoubouOk` checks character and armor compatibility. `SDSoudaredouOk` calls `G2_eqp_chk` and `G2_item_mvck` for the selected equipment destination. `uri_end_sub` moves items and debits the accepted quote. The Suikoden I implementation adds the destination choice to `h_omise_c.omise_kau04` before its native grant and payment. It uses the existing shop inventory window, item records, result dialogue and purchase sound.

Suikoden I's `G_cmd_c.add_soubi` matches category bits `ITEM_BASE.type & 0xE0` to the field equipment table. The remaster's category values are `0x80` for headgear, `0xA0` for body armor, `0xC0` for shields and `0xE0` for either accessory slot. The separate armor and character `soubi_type` masks determine wearability. When no slot is eligible, the shop shows the reason and logs the item type, wearability masks, character ID and unlock state once when the picker opens.

The shop fixtures exercise the native category values and worn flags, randomized stock and quotes, inventory and equip choices, cancellation, held confirm, full inventory, insufficient potch, lock handling and an interrupted native commit. Live rendering, controller navigation and save/reload still require in-game verification.
