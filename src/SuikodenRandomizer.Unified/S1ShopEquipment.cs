using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.Unified;

internal static class S1ShopEquipment
{
    private static ManualLogSource? _log;

    internal static bool InstallIfEnabled(ManualLogSource log, bool buildVerified)
    {
        string path = Path.Combine(Paths.ConfigPath, EquipmentLockOptions.FileName);
        if (File.Exists(path))
        {
            var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
            if (!config.Bind(EquipmentLockOptions.Section, S1ShopEquipmentOptions.Key,
                    S1ShopEquipmentOptions.DefaultEnabled).Value) return false;
        }

        if (!buildVerified) global::SuikodenRandomizer.Plugin.BuildCompatibility.Verify();
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".s1ShopEquipment");
        _log = log;
        try
        {
            UnifiedPlugin.ApplyPatches(harmony, new[] { typeof(S1ShopEquipmentPicker), typeof(S1ShopEquipmentReset) });
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            log.LogError("Could not enable Buy and Equip in Suikoden I shops. " + error);
        }
        return true;
    }

    internal static void Report(Exception error) => _log?.LogError("Suikoden I shop purchase: " + error);

    internal static void TraceInventoryOnly(string detail)
    {
        string message = "Suikoden I shop inventory only. " + detail;
        if (AvatarRuntime.Current is { } runtime) runtime.Trace(message);
        else _log?.LogInfo(message);
    }
}
