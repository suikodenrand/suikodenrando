using System;

namespace SuikodenRandomizer.Core.Discovery;

public static class OpenWorldSaveSlots
{
    public const string DiscoveryMarker = "ToranDiscovery.playtest";
    public const string LauncherMarker = "OpenWorld.launcher";

    public static string FileKey(string path, bool discovery, bool launcher, bool survey)
    {
        if ((!discovery && !survey) || string.IsNullOrEmpty(path)) return path;
        string prefix = discovery ? (launcher ? "OpenWorld_v1_" : "ToranDiscovery_v2_") : "ToranSurvey_v1_";
        int start = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1;
        return path.AsSpan(start).StartsWith(prefix, StringComparison.Ordinal) ? path : path.Insert(start, prefix);
    }
}
