# Stars of Destiny HD Remaster 1.0.4

## Suikoden II Shuffle

- Fixed a freeze when opening shuffled chests, including the pond chest in North Swallow Pass. The game now looks up the original item before the randomizer supplies the reward for both the pickup window and your inventory.
- Changed how character and equipment data are restored to address an intermittent crash while loading a save. The affected Ryube Village save loaded seven times in playtesting, including three fresh launches. The exact cause of the original crash remains unconfirmed.

Continue with your existing seed and save. Unopened chests use the corrected handling. Previously opened chests stay open and previously received items are unchanged. If the game froze, load your last save from before the pickup.

## Updating on Windows

Back up your saves and matching profiles before updating. Close the game first.

- **Setup users** can choose **Updates** in the launcher or download **Stars-of-Destiny-1.0.4-Setup.exe**. For a manual Setup run, close the launcher and editor, select your existing game folder and choose **Repair**.
- **Manual users** need BepInEx 6 Unity IL2CPP Windows x64 build 697. Update the plugins using the mod-only ZIP. If you use the separate launcher, update it afterwards using the launcher ZIP. The launcher alone does not contain the gameplay fixes.

## Known travel issue in Suikoden I

Flying to Magician’s Island and taking Futch back to Gregminster can strand your airship. Keep a save from before the trip. Leave by the south exit and fly back yourself.
