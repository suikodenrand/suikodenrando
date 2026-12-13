# Stars of Destiny HD Remaster 1.0.2

## Getting the update

If you use 1.0.1 or earlier, close the game and launcher, back up your saves and matching profiles, then install this update manually. Use the same distribution as before.

- **Windows Setup** includes the loader. Select your existing game folder and **Repair** to keep your settings.
- **Mod-only ZIP** requires BepInEx 6.0.0-be.697+5362580, Unity IL2CPP Windows x64. Follow the manual upgrade instructions and keep your configuration.
- **Standalone launcher** contains the launcher and its notices. For a split installation, update the game plugins separately to the matching version first. Leave the standalone ZIP out of Setup and mod-only installations.

The new **Updates** button checks GitHub for stable releases. In an official build you can turn off daily checks, postpone reminders or skip a version. The launcher verifies signed update information and package hashes before offering a download for installation. Setup asks for confirmation. ZIP replacement remains manual. You can keep playing offline.

## Seven Seals

Start a new campaign to use the new difficulty rules. Saved campaigns keep the rules they started with.

- **Original** is the default. **Hard** and **Expert** raise enemy defenses and other stats. **Custom** keeps the earlier regional controls. The HD game's own difficulty setting stays separate.
- Even a shuffled enemy keeps its own physical and magical attack stats. A late-game enemy can hit hard near Gregminster. You can disable enemy shuffling independently.
- The game calculates XP for each fighter. Fresh profiles start at 1× with **Graduated XP ceiling** enabled. It limits unusually large rewards against higher-level enemies early on and ends at party level 30. Turn it off for unrestricted native battle awards. Fortune and your multiplier still apply.
- Guardians follow the party. Above living party median 60, supported bosses also scale and maximum base HP reaches 30,000 on Original, 35,400 on Hard and 39,000 on Expert. Leave Suikoden Fix Enemy HP at 1× for the full range.
- Both palace entrances open after you gather the seven seals and speak at the fountain. The courtyard, Futch and exits from inside remain accessible. Palace patrols use seeded formations.

## Other changes

- Removed leftover tower story actors and kept actual recruitment encounters. Spoilers show alternate recruitment routes when a local route depends on itself.
- Preserved Escape Talisman return points through the Lepant roulette and supported Seek Valley detours.
- Normal-shop equipment stays in the normal shop pool on new campaigns. Its location and price can still vary.
- Clarified the Boat License and Wind Rune Core clues. PopTracker distinguishes Wind Rune Core ownership from flight and corrects walking access to Kwaba Pass on supported layouts.
- The F6 overlay reads the installed version. The 10 Arrows pickup plays through a separate Windows audio output.

## Known travel issue

If you fly to Magician’s Island, taking Futch back to Gregminster can leave your airship stranded and block travel to a seal. Keep a save from before the trip. Leave the island by the south exit and fly the airship back yourself. If you are already stranded, reload the earlier save.
