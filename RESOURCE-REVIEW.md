# Production resource review · candidate four

This is a technical release decision for source distribution. No blanket right to redistribute extracted data has been established. The [project license](LICENSE) covers our code and the four [project assets](assets/project/README.md). The [MIT terms](https://opensource.org/license/mit) require preserving the notice. For the game material, [Konami's Suikoden guidelines](https://www.konami.com/games/suikoden/rem/1_2/asia/en-sg/ugc_guideline) describe conditional noncommercial fan uses and restrictions on extracting and reproducing original material. They do not supply a general MIT grant for the game's content or for third-party media. Review applicable local terms before distribution. Game material ©Konami Digital Entertainment. This project is independent.

## Decisions for the ten previously external inputs

Each row describes one exact 1.0.1 output. The project owner confirmed ownership and authorized MIT licensing of the four project contributions. Game data stays local. All output digests remain in [eng/inputs.json](eng/inputs.json). Keep generated outputs ignored.

| Resource | Evidence and regeneration | Source decision |
| --- | --- | --- |
| `s1-donor-stats.json` | The supported game's initial HP pairs and character identifiers join the metadata stat, growth and magic tables for 78 characters. | Generate locally. Publish the reader and field positions only. |
| `s1-donor-weapons.json` | The same revision supplies 78 original assignments and 79 range classifications. | Generate locally. No grant assumed for the extracted table. |
| `S2DonorStats.json` | The supported GSD2 game data bundle supplies 85 character records. The game's metadata provides three families of growth and threshold data. | Generate locally. Exclude the master export and bundle. |
| `S2DonorWeapons.json` | Read 84 template records, class flags and numeric name references from the same bundle. Preserve the 1.0.1 export digest as provenance. | Generate locally. The intermediate research export is unnecessary. |
| `MusicDescriptions.json` | The game's English Sound Gallery supplies 163 labels. Seven additional bank associations use the project's prior matching work. No audio is copied. | Generate locally. Leave game strings and localization files out of the source archive. |
| `ToranFlightRelief.dat` | The historical renderer combines project survey tables with procedural shading and a generated coastline. No texture input is required. | Publish the rendering code. Regenerate the indexed relief locally. No separate file grant is needed for the proposed source tree. |
| `MusicSoundtrack.json` | The included MIT annotations provide soundtrack ordering, matching evidence and review fields for 256 banks. The reader fills the original gallery fields from the locally generated descriptions. | Include project annotations. Regenerate the complete file locally. |
| `stars-emblem.ico` | Original launcher artwork, checked against its production digest. | Include under the project MIT license. |
| `10arrows.png` | Original 14 × 16 pickup pixel art, checked against its production digest. | Include under the project MIT license. |
| `item_fanfare.wav` | Original 48 kHz stereo pickup recording, checked against its production digest. | Include under the project MIT license. |

## How the readers are constrained

The project uses specific offsets for a single supported game revision. [Field positions](eng/field_positions.json) contains locations and literal indices, without the corresponding table values or text. Character tuples locate the identifier, packed HP and equipment in the game binary, then the stat and growth arrays in metadata. A null identifier denotes the zero-initialized protagonist. The ranges list contains file positions. Gallery pairs contain a metadata string index and a binary text identifier position.

[Input preparation](eng/restore_inputs.py) validates the game binary and metadata before reading fields. The two [Unity inputs](eng/game_resources.py) must match their exact SHA-256 digests before parsing. The tool reads only the required objects in memory and writes no game files. It never loads a game DLL as executable code. The flight renderer is the numerical and drawing portion of `tools/s1_open_world/preview_wrapped_flight.py` from packaging commit `22772cb577a2a181b6f3308350fa23dd971c0c22`. The private HTML preview and its export path are omitted. The renderer returns bytes for verification before any resource is written.

No separately supplied project resources remain. The supported game, locally generated interop, third-party dependencies and documented build tools are still required. The build does not require a previous mod download, installed mod, save file or private Git history.
