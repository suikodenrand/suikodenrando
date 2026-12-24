# Stars of Destiny
Disclaimer: to those that it matters. This was vibecoded by me with AI. I came up with all the features and tested and iterated on them, but AI took care of the Technical groundwork and making it happen.

Stars of Destiny randomizes the Windows Steam edition of **Suikoden I & II HD Remaster**. Shuffle character roles in either game, build a fixed roster or explore Suikoden I in **Seven Seals**. Each campaign keeps its seed, settings and save bindings.

[Windows downloads](https://github.com/suikodenrand/suikodenrando/releases/latest) · [1.1.0 changes and known issues](docs/release-1.1.0.md) · [Player wiki](https://suikodenrand.github.io/wiki/wiki-home.html) · [Changelog](CHANGELOG.md)

## Choose one installation path

| Download | When to use it |
| --- | --- |
| Windows Setup | The easiest way to install the randomizer, launcher, BepInEx and Suikoden Fix. Use Repair in the existing folder to upgrade. |
| Mod-only ZIP | For an existing BepInEx 6.0.0-be.697+5362580 installation, Unity IL2CPP Windows x64. Includes the launcher and plugins. Follow the manual instructions in the archive. |
| Standalone launcher | For a separate matching plugins installation. Supplies the launcher without the game plugins or loader. |

Windows Setup and the Mod-only ZIP both include **Shuffle Animations 0.4.2**. Select your game and **Shuffle**, then open **Plugins** to switch it on or off. The animations are enabled by default for new Shuffle profiles.

Back up your saves and campaign profiles together. Close the game and launcher before updating. If you are coming from 1.0.1 or earlier, install the new version through your usual channel first. See [launcher updates](docs/launcher-updates.md) for future releases.

## Play

Explore [campaign variety, Shuffle difficulty and spoiler reports](docs/campaign-variety.md).

Open **StarsOfDestiny.Launcher.exe** next to the game executable. Choose a game, campaign and seed. Steam is the default. **Launch EXE…** lets you select the supported game executable directly.

- **Shuffle** keeps the story roles while changing who fills them. Adjust companions, recruitment, equipment and optional quality-of-life settings separately in each game.
- **Seven Seals** starts in Gregminster and lets you explore in your own order. [Read the campaign guide](docs/toran-discovery.md) for travel, progression, difficulty, XP and save behavior. The airship remains accessible after the return with Futch.
- **PopTracker** is optional. See [tracker setup](docs/poptracker.md) for supported layouts and privacy options.

## Source and support

[Build from source](BUILDING.md) · [Contribute](CONTRIBUTING.md) · [Project license](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md)

You need your own supported copy of the game to build the native-facing components. The source excludes game binaries, local resource inputs, saves and generated interop assemblies. The launcher includes a community Discord link.

Choose **Report a Bug** in the launcher and describe what happened. Include the version, game, mode, settings and steps to reproduce the problem. **Your campaign seed and diagnostic ZIP are optional.** GitHub issues and attachments are public. Review the ZIP before sharing it and keep personal saves and local paths private.
