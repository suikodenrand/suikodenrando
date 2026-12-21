using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.Unified;

internal static class CharacterEquipmentLocks
{
    internal static bool Active { get; private set; }

    internal static bool InstallIfEnabled(ManualLogSource log)
    {
        string path = Path.Combine(Paths.ConfigPath, EquipmentLockOptions.FileName);
        int unrestricted = 0;
        if (File.Exists(path))
        {
            var settings = new ConfigFile(path, false) { SaveOnConfigSet = false };
            int shuffleGame = ProfileSaveDirectory.ShuffleGame;
            if (shuffleGame is 1 or 2 && settings.Bind(EquipmentLockOptions.Section,
                EquipmentLockOptions.UnrestrictedKey, EquipmentLockOptions.UnrestrictedDefault).Value)
                unrestricted = shuffleGame;
            if (unrestricted == 0 &&
                !settings.Bind(EquipmentLockOptions.Section, EquipmentLockOptions.Key, EquipmentLockOptions.DefaultEnabled).Value) return false;
        }

        global::SuikodenRandomizer.Plugin.BuildCompatibility.Verify();
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".equipmentLocks");
        try
        {
            UnifiedPlugin.ApplyPatches(harmony, new[]
            {
                typeof(S1EquipmentMenuLocks), typeof(S1RuneMenuLocks), typeof(S1RuneRemovalLock), typeof(S2EquipmentMenuLocks)
            });
            if (unrestricted != 0) UnrestrictedEquipment.Install(harmony, unrestricted);
            Active = true;
            log.LogInfo(unrestricted == 0 ? "Character equipment and rune locks relaxed for this profile."
                : $"S{unrestricted} Unlock all gear and rune slots enabled. Story runes remain protected.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            log.LogError("Could not unlock character equipment and runes. Original locks are active. " + error);
        }
        return true; // The game build was already verified.
    }
}
