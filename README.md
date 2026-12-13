# Stars of Destiny
Disclaimer: to those that it matters. This was vibecoded by me with AI. I came up with all the features and tested and iterated on them, but AI took care of the Technical groundwork and making it happen.

## HD Remaster 1.0.1 source supplement

[Windows downloads](https://github.com/suikodenrand/suikodenrando/releases/tag/v1.0.1) · [Build and restore inputs](BUILDING.md) · [Release notes](docs/release-1.0.1.md) · [Source provenance](releases/1.0.1/SOURCE.md) · [Licensing](REDISTRIBUTION.md)

Use this tree for the December 12 production implementation. The original v1.0.1 tag records the release against older source. Start with `python eng/check_release.py`. Builds use the supported game, local interop and the [included project assets](assets/project/README.md). No previous mod download or private input directory is needed. See the [input list](BUILDING.md#prepare-the-local-inputs).

The combined randomizer supports Shuffle and optional Permanent Death in both games, legacy Nuzlocke saves and Suikoden I’s Seven Seals Open World. The launcher includes Music Manager, save and settings tools, seed previews and [PopTracker integration](docs/poptracker.md). The standalone Dialogue Editor ships alongside it. Steam is the default. **Launch EXE…** selects the supported game executable and is also the fallback when Steam cannot be located.

Back up Save and BepInEx/config together before changing an installation. Windows Setup includes the loader, repair and uninstall. The mod-only ZIP requires the separate BepInEx 6 Unity IL2CPP Windows x64 build 697. See the [player guide](https://suikodenrand.github.io/wiki/wiki-home.html).

Historical battle components are retained for reference and separate testing. No CTB editor or preview DLL ships in either package. Project code and the four original project assets use the [MIT license](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md).
