using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace SuikodenRandomizer.Unified;

internal static class OpenWorldFixBackups
{
    internal const string FixGuid = "d3xMachina.suikoden_fix";

    internal static void Install(ManualLogSource log)
    {
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(FixGuid, out var fix) || fix.Instance is null) return;
        try
        {
            var steamSave = AccessTools.Method(typeof(global::SteamService), "Save");
            var backup = Harmony.GetPatchInfo(steamSave)?.Postfixes.Select(p => p.PatchMethod)
                .FirstOrDefault(method => method.DeclaringType?.Assembly == fix.Instance.GetType().Assembly
                    && method.DeclaringType.FullName == "Suikoden_Fix.Patches.BackupSavesPatch");
            if (backup is null) return;
            var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".privateFixBackups");
            try
            {
                var pathMethod = AccessTools.DeclaredMethod(backup.DeclaringType, "GetBackupPath", new[] { typeof(string) });
                if (pathMethod?.ReturnType != typeof(string)) throw new MissingMethodException("Suikoden Fix backup path");
                harmony.Patch(pathMethod, postfix: new HarmonyMethod(typeof(OpenWorldFixBackups), nameof(PrivateBackup)));
            }
            catch (Exception error)
            {
                // Fix trims every file in its backup directory. Leave native saves available
                // if this version cannot keep its optional backup quota separate.
                harmony.Unpatch(steamSave, backup);
                log.LogWarning("Disabled optional Suikoden Fix backups in Open World: " + error.Message);
            }
        }
        catch (Exception error) { log.LogWarning("Could not configure Suikoden Fix backups: " + error.Message); }
    }

    private static void PrivateBackup(string __0, ref string __result)
    {
        if (string.IsNullOrEmpty(__result)) return;
        // The native private-slot prefix runs before Fix checks for its temporary-save exclusion.
        if (Path.GetFileName(__0).StartsWith(SuikodenRandomizer.AvatarPlugin.ToranPrivateSlots.FileKey("_sharetmpsave"), StringComparison.Ordinal))
        {
            __result = "";
            return;
        }
        __result = Path.Combine(Paths.BepInExRootPath, "SuikodenFix", "Backup",
            Path.GetFileName(Path.GetDirectoryName(__result)) ?? "", Path.GetFileName(__result));
    }
}
