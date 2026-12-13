# Redistribution review for the 1.0.1 source supplement

This is a technical inventory. Review the rights to derived data and media before approving redistribution. A digest identifies bytes. It grants no rights.

| Material | Handling |
| --- | --- |
| Project C#, Python, PowerShell, Lua, NSIS, documentation, fixtures and defaults | [MIT](LICENSE) for project contributions. Retain the distinct [save editor notice](src/StarsOfDestiny.Launcher.Core/SaveBindings/LICENSE.txt). |
| DialogueData/gsd1.en.json and gsd2.en.json | 690 and 933 substitution plans. Identifiers, source hashes, lengths, name spans and replacement rules. No full dialogue banks. Review names and any authored adaptations with the game references. |
| Generated C# | API signatures, numerical compatibility tables, identifiers, event offsets, hashes, gameplay rules and authored lines. Flight symbols store sampling addresses, heights store derived surface depths and landing masks store navigation flags. No native executables, meshes, texture pixels or game sprite sheets. See tools/s1_open_world verifiers for local measurement against the owner's game. |
| JSON test fixtures | Reduced test values, flags, hashes, sprite bank metadata without pixels, Unite and iterator expectations. The first-camp example contains selected numeric world state and hashes, without a save or campaign binding. |
| Tracker | Original icon drawing code, marker coordinates, layout generation and Lua integration are included. Regeneration needs Pillow, NumPy, local font support and the included survey tables. No fonts, client executable or generated images are supplied. The 1.4.1 pack is regenerated in an empty directory and checked against production. |
| Local resources | The [input manifest](eng/inputs.json) identifies each output. Keep the four donor data tables, three Music Manager metadata files, emblem, shaded relief, pickup PNG and WAV and compiled tracker ZIP local. Independent source redistribution rights were not established. No music recordings are included. |
| Save conversion | The original codec source is supplied as a template with its format constant omitted. Restore the local copy before building. The supported game metadata supplies the omitted field locally. The completed file is ignored and hash checked. |
| Game and loader | Supply your supported Windows copy and locally generated BepInEx interop. No game or interop files, personal configurations, saves, extracted game databases or loader binaries belong in this source archive. |

The [build instructions](BUILDING.md#prepare-the-local-inputs) distinguish four separately held files from nine locally generated outputs. The independent bootstrap reads bank metadata and bounded headers to generate MusicCatalog.json. It never exports audio. The [individual decisions](RESOURCE-REVIEW.md) distinguish local generation from redistribution permission. The game alone cannot supply the project icon, curated soundtrack annotations or pickup media. Review provenance and distribution permissions or supply verified local generators before offering a self-contained build.

## Binary distributions

See [third-party notices](THIRD_PARTY_NOTICES.md), [pinned inputs](packaging/release/dependencies.json), [manual inventory](packaging/release/licenses/manual/source-manifest.json) and [setup inventory](packaging/release/licenses/setup/source-manifest.json).

Both packages retain the original Suikoden Fix 1.5.2b MIT notice, project license and Microsoft Core and Windows Desktop 10.0.14 notices. The manual build requires an external BepInEx 6 IL2CPP Windows x64 build 697. Setup alone redistributes that loader, its .NET 6.0.7 runtime, Doorstop and supporting libraries. Preserve the complete setup license folder including Harmony, HarmonyX, MonoMod, Dobby, the runtime notices and NSIS copying terms.

Keep the corresponding sources with the loader. The setup packager checks each archive and its extracted files against the recorded manifests. BepInEx 5362580 (159 files), Il2CppInterop 56bf1da (264 files) and Unity Doorstop v4.3.0 (55 files) remain separate upstream projects. Preserve the original LGPL and accompanying license texts. Do not substitute newer binaries or source trees without reviewing the new obligations.

The source supplement does not authorize republication of game content or of the reconstructed local resources. Review any new binary distribution separately.
