using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.Unified;

internal static class CharacterEquipmentLocks
{
    internal static bool Active { get; private set; }

    internal static bool InstallIfEnabled(ManualLogSource log)
    {
        string path = Path.Combine(Paths.ConfigPath, EquipmentLockOptions.FileName);
        if (File.Exists(path))
        {
            var settings = new ConfigFile(path, false) { SaveOnConfigSet = false };
            if (!settings.Bind(EquipmentLockOptions.Section, EquipmentLockOptions.Key, EquipmentLockOptions.DefaultEnabled).Value) return false;
        }

        global::SuikodenRandomizer.Plugin.BuildCompatibility.Verify();
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".equipmentLocks");
        try
        {
            UnifiedPlugin.ApplyPatches(harmony, new[]
            {
                typeof(S1EquipmentMenuLocks), typeof(S1RuneMenuLocks), typeof(S1RuneRemovalLock), typeof(S2EquipmentMenuLocks)
            });
            Active = true;
            log.LogInfo("Character equipment and rune locks relaxed for this profile.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            log.LogError("Could not unlock character equipment and runes. Original locks are active. " + error);
        }
        return true; // The game build was already verified.
    }
}
