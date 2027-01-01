# Shuffle Animations 0.4.2

Windows Setup and the Mod-Only ZIP for Stars of Destiny 1.1.1 include this component. The matching launcher enables it by default for new Shuffle profiles. Use **Plugins → Shuffle Animations** to change the setting for the selected game. It uses Hero Atlas for protagonists and story performances in Shuffle.

Release builds embed only the reviewed resources in the DLL. Follow [BUILDING.md](../../BUILDING.md#bundled-shuffle-animations) for the 1.1.1 packages. Keep source artwork, game exports, generated sheets and test archives outside the distribution. The [preview instructions](TESTING.txt) cover development builds.

## Which animation plays

The game supplies the current campaign. [ShuffleAnimationContext](../../src/SuikodenRandomizer.Unified/ShuffleAnimationContext.cs) reads its active display assignment for Tir (I, role 8) or Riou (II, role 1). Actor numbers are separate per game. Actor 0 is Eileen in I. Lead movement needs a shuffled protagonist and a valid proxy. Story casting is independent of that option. Unbound sessions, fixed rosters, Seven Seals and the private Survey and Discovery profiles bypass the story library. An existing campaign keeps its own choices. Entering a new seed has no effect on that save.

The launcher stages this optional DLL only for Shuffle. When both top-level previews are selected, it preserves the older FlikRunPreview selection and excludes the forced Flik DLL from the active copy. The BepInEx incompatibility check remains in place for other loading paths. Disable both previews for a baseline. The add-on checks the supported game build and host API, validates the resource index, registers its renderer and only then opts into the two movement adapters.

| Scope | I | II |
| --- | ---: | ---: |
| Eligible replacements | 75 | 74 |
| Action groups per replacement | 16 | 85 |
| Atlas positions per replacement | 216 | 1,881 |
| Packed drawing rules | 16,200 | 144,604 |

The 160,804 rules cover 155,394 atlas positions, 5,402 scripted holds using the replacement's field art and eight extra route entries for Shiro and Gadget's four-step cycles. The catalogue stores 85,958 unique images across the character resources. It contains the replacement animation pixels and layout instructions. Reference sheets and comparison guides stay in the atlas workspace.

### Character naming and loading

These screens draw before a player sprite is guaranteed to exist. [Name entry](NamingScreen.cs) and [loading](LoadingScreen.cs) identify the game's original animation, frame and performer. The renderer reads the current Shuffle assignment on each draw, with the same layout validation and rollback used for field artwork. It can display a character before the map loads. A new campaign gets its assignment at difficulty selection. Loading an existing save uses that campaign's assignment once available. Before then the native animation remains visible. Returning to the title retires the preview.

The loading animation keeps the game's random choice. In I, Tir and Gremio follow their respective roles. Ted stays himself. The separate opening also supports Mina and Sarah. In II, Riou and Nanami follow their roles and Jowy stays himself. The game's timer, text, shadows and other layers are preserved. The changed character is never shuffled a second time.

[Screen checks](Checks/ScreenChecks.cs) exercise these draws with neither field player ready, including repeated loading frames across saves and unrelated patterns behind a loading screen. [Assignment checks](Checks/ScreenAssignmentChecks.cs) use the production planners with controlled campaign state. These tests do not launch the game.

### Movement

* **I** uses three player layers each for walking and running. The private host passes detached banks only to those calls during InitPlayerSprite. Its first four rows preserve the donor's normal steps. P13–24 provide the four new diagonal directions. Runs use the 48 native timed dash slots. The NPC factory and shared player assets retain their own data. DeletePlayerSprite releases the private views.
* **II** uses separate verified walk and dash views for the player. Ordinary walks keep their native sequence, including four-step donors. The walk bank adds four scripted patterns and four diagonal groups. Both banks have 19 rows. Illustrated diagonals run at eight ticks per step and runs use six five-tick steps per direction. This changes art timing only. Without the add-on, a shuffled protagonist reuses walking poses when running. Leave **Disable diagonal movement** unchecked for eight-way input.

### Lead registration

[Preparation](prepare.cjs) reads each actor's Takes.json and whole-pixel cells, validates the supported game hash and animation checks, then registers the art at the original renderer's centre. It makes no resize or smoothing pass. Assignment uses a game-specific roster plus bank path, ID, row and pattern counts, motion ownership, pattern number, pivot and the complete ordered piece layout. Different classic and HD bath layouts can share the same ID.

[Rendering](Plugin.cs) restores the last owned frame in the prefix of OPDSprite._ChangePattern. The postfix validates all required layers before applying the new state. Each rule replaces one anchor, skips or blanks other pieces as specified, and moves selected partners or props while keeping their original sprites and depth. Parent mirroring applies to contact shifts. Live layers are restored on a failed write or a lead change. [The library](PoseLibrary.cs) holds only the active lead's decoded resource and caches point-filtered textures as needed. Mismatched or unsupported layouts stay native. No changes are made to combat, portrait selection, input, collision, rewards or the save format.

### Story roles

[Story preparation](prepare-story.cjs) uses the private atlas's scene registry. It reads the original animation object order, part ownership, gestures, prop masks and available replacement art. Matching event art and steps take priority. The remaining poses use character-specific body parts, separate moving hands, scripted equipment and native pivots. Each program keeps its original timer entries. No live generation or sidecar asset folder is needed.

| Story coverage | I | II |
| --- | ---: | ---: |
| New non-lead roles | 26 | 78 |
| Indexed groups | 38 | 162 |
| Group and pattern addresses | 380 | 3,568 |
| Actor placements | 446 | 3,779 |
| Packaged drawings across assignments | 33,450 | 268,495 |

In 26 of those poses the last actor layer also sits in front of a retained object. The 1,924 small foreground details use the replacement's colors only where the original foreground actually covered the object. These preserve the rifle, pan, bottle, an embrace and the roll through dust. They use the original final slot, pivot and flags. The packed data checks compare each painted pixel with both the donor and the original layer order.

The II counts include 67 placements for Riou in shared poses. Thirteen addresses repeat a matching layout in the two bath aliases. The counts describe drawing addresses, including holds and alternate registrations. A sequence can visit the same address many times. Some roles have no unique scene in the identified export. They are still eligible replacements. Jowy and Odessa are guests and keep their original parts.

[StoryLibrary](StoryLibrary.cs) reads a build-bound index. It lazily verifies and decompresses only the active role and actor combinations. The renderer takes one saved display assignment per story role. A self-roll leaves the role as drawn. A change of game or profile releases the old art. An unknown layout stays native. The special carry overlay is limited to the 67 identified patterns in 1561, 1562 and 1647. When Nanami changes, it composes both roles atomically even if Riou keeps his original look. With Nanami unchanged the existing lead animation owns the drawing. Other mixed scenes keep the lead and partners separate.

Human and animal substitutions can differ in reach, scale, silhouette and expression. Complex contacts still need in-game review. Map backgrounds, scripted camera actions, fades, lighting and script-owned pauses are outside the local preview. The export only covers the scenes it contains.

The [preparation script](prepare-story.cjs) and [renderer checks](Checks/Program.cs) are in this repository. The scene exports, alias comparisons and notes on poses that still need review are in the private Hero Atlas workspace under `Hero-Atlas/Story`. They aren't included in a source checkout or a player download.

## Rebuild for a private test

Follow [BUILDING.md](../../BUILDING.md) for the project SDK, generated inputs, private game references and tracker. Use PowerShell 7, Node with the same local modules as the Hero Atlas rebuild, Python and the pinned .NET SDK. The commands below require a completed private Hero Atlas workspace with its source exports and verification reports. For the extra layers, HERO_PYTHON must point to the local Python interpreter with the atlas reader dependencies. The approved pickup media folder contains 10arrows.png and item_fanfare.wav.

From the source checkout, set $game to the game directory used for build references, $media to the pickup media folder and $destination to a new folder outside the installation and atlas.

~~~powershell
$atlas = (Resolve-Path '../../Hero-Atlas').Path
$env:STARS_TEST_CECIL = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
pwsh -NoProfile -File eng/Check-Quality.ps1
pwsh -NoProfile -File tools/ShuffleAnimations/Build-Preview.ps1 -GamePath $game -Atlas $atlas -ArrowMedia $media -OutputDirectory $destination
~~~

[Build-Preview.ps1](Build-Preview.ps1) runs the private preparation, raster comparison, host and launcher builds, linked movement checks, staged profile tests, seed guide, archive allowlist, extraction and host metadata checks. It requires a new output directory, reads the reference installation and writes no files there. Check the return code and the final checks in the output folder before sharing a build for testing. The Shuffle Animations assembly and its BepInEx log entry both show version 0.4.2.

To regenerate only the local comparison, run the following from the checkout after a successful private build. It reads the finished payload and writes the local data folder next to the viewer. Keep the viewer, source atlas, tests and notes out of the overlay ZIP.

~~~powershell
node tools/ShuffleAnimations/Checks/preview-story.cjs $atlas "$destination/payload"
pwsh -NoProfile -File tools/ShuffleAnimations/Checks/Export-SceneSeeds.ps1 -Atlas $atlas -Preview "$destination/verified"
node "$atlas/src/story/viewer-check.cjs"
~~~

Open Story/index.html in the atlas folder. Choose actors manually or select one of the fixed test seeds. The presets use the packaged planners for a new Shuffle campaign with Permanent Death off. Changing the story role also selects the other characters in that scene. An existing campaign follows its own assignments. The offline viewer does not open a save. Timing uses the native sequence order with an estimated 60 ticks per second.

## What the checks establish

* [Story checks](Checks/StoryChecks.cs) exercise the linked rendering path and saved planner choices, including proxy-free scenes, independent assignments, self-rolls, paired poses, failures and restoration. [Archive verification](Checks/verify-story.cjs) checks every packed story assignment against an independent reconstruction in native coordinates. It checks repeated pixel grids and chart bounds. Connected components are review leads because many detached layers depict real items or effects.

* [Independent pixel comparison](Checks/verify-packed.cjs) decodes the compressed data and compares the complete compositions and mirrored placements to the offline viewer.
* [Renderer and profile tests](Checks/Program.cs) compare the embedded bytes with the built inputs and exercise the same C# renderer against simulated Unity objects, forced errors and restoration. The two real shuffle planners supply the eligible IDs and examples. The launcher core stages actual private files into disposable profiles.
* [I movement](../../tests/SuikodenRandomizer.Gsd1ShuffleMovement.Tests/Program.cs) and [II timing](Checks/Verify-S2Movement.ps1) compare the private adapter output to exported records and native sequences using controlled doubles.
* The executable preview and manual game checks are separate. To render forms, point the packaged launcher at a disposable game fixture with --game-path and --render-previews. Use [the test card](TESTING.txt) for native verification. Check diagonal stops, changes of map and save, hands, masks and props, overlapping actors, lighting and event completion. A successful logged pattern proves submission only.
