using BepInEx;
using HarmonyLib;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace SuikodenRandomizer.AvatarPlugin;

// Keep the original encoder, account selection and callbacks. Legacy playtests
// without a launcher profile still need their old filename prefixes.
[HarmonyPatch]
internal static class ToranPrivateSlots
{
    internal static readonly bool PrivatePlayer = File.Exists(Path.Combine(Paths.BepInExRootPath, "ToranSurvey.playtest"));
    internal static readonly bool DiscoveryPlayer = File.Exists(Path.Combine(Paths.BepInExRootPath, OpenWorldSaveSlots.DiscoveryMarker));
    private static readonly bool LauncherProfile = File.Exists(Path.Combine(Paths.BepInExRootPath, OpenWorldSaveSlots.LauncherMarker));

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets()
    {
        foreach (var (type, name) in new[]
        {
            (typeof(global::SystemSave), "Save"), (typeof(global::SystemSave), "Load"),
            (typeof(global::SystemSave), "IsExist"), (typeof(global::SystemSave), "Delete"),
            (typeof(global::SteamService), "Save"), (typeof(global::SteamService), "Load"),
            (typeof(global::SteamService), "isExist"), (typeof(global::SteamService), "Delete")
        })
        {
            var method = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);
            if (method.GetParameters()[0].ParameterType != typeof(string)) throw new MissingMethodException(type.Name, name);
            yield return method;
        }
    }

    internal static string FileKey(string path) => ProfileSaveDirectory.Active ? path :
        OpenWorldSaveSlots.FileKey(path, DiscoveryPlayer, LauncherProfile, PrivatePlayer);

    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(ref string __0, out int __state)
    {
        __state = ProfileSaveDirectory.Depth;
        if (ProfileSaveDirectory.Active) ProfileSaveDirectory.Depth++;
        else if ((DiscoveryPlayer || PrivatePlayer) && !string.IsNullOrEmpty(__0)) __0 = FileKey(__0);
    }

    [HarmonyFinalizer]
    private static void Finalizer(int __state) => ProfileSaveDirectory.Depth = __state;
}

// SystemSave also performs inlined file operations in Load, IsExist and Delete.
// Only change the install directory while either layer is doing save I/O. Other
// consumers (including the music library) must keep seeing the real game folder.
internal static class ProfileSaveDirectory
{
    internal static readonly string? Profile;
    internal static readonly bool PluginsOnly;
    internal static readonly bool Active;
    internal static readonly bool ToranStart;

    // Run at first access inside the startup save guard, never before its try block.
    static ProfileSaveDirectory()
    {
        Profile = CampaignProfileMarker.Read(Paths.BepInExRootPath);
        PluginsOnly = Profile is "s1/PluginsOnly" or "s2/PluginsOnly";
        Active = Profile != null && !PluginsOnly;
        ToranStart = Profile == "s1/PermanentDeath";
    }

    internal static int ShuffleGame => Profile switch
    {
        "s1/Shuffle" or "s1/PermanentDeath" => 1,
        "s2/Shuffle" or "s2/PermanentDeath" => 2,
        _ => 0
    };

    [ThreadStatic] internal static int Depth;
    private static string _root = "";

    internal static void Install(Harmony harmony)
    {
        _root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Paths.BepInExRootPath)) ??
            throw new InvalidDataException("Missing launcher save profile.");
        if (Path.TrimEndingDirectorySeparator(Paths.GameRootPath).Equals(_root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A profile cannot use the normal Steam save directory.");
        Directory.CreateDirectory(Path.Combine(_root, "Save"));
        var method = AccessTools.Method(typeof(global::SteamService), nameof(global::SteamService.GetAppInstallDir))
            ?? throw new MissingMethodException("SteamService.GetAppInstallDir");
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(ProfileSaveDirectory), nameof(Resolve)));
    }

    private static void Resolve(ref string __result)
    {
        if (Depth == 0) return;
        __result = Path.EndsInDirectorySeparator(__result) ? _root + Path.DirectorySeparatorChar : _root;
    }
}
