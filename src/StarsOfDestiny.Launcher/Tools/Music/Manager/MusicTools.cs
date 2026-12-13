using System;
using System.IO;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.Music.Import;

namespace StarsOfDestiny.Music.Manager;

// The full music package installs its licensed decoders next to the old
// manager. Resolve tools per game folder so the editor also works when
// launched from a project checkout or a portable launcher.
internal static class MusicTools
{
    internal static string Resolve(string? gameFolder, string relative)
    {
        var local = Path.Combine(OpenWorldSelection.SupportDirectory(AppContext.BaseDirectory), "tools", relative);
        if (File.Exists(local) || Directory.Exists(local)) return local;
        var adjacent = Path.Combine(AppContext.BaseDirectory, "tools", relative);
        if (File.Exists(adjacent) || Directory.Exists(adjacent) || string.IsNullOrWhiteSpace(gameFolder)) return adjacent;
        return Path.Combine(gameFolder, "StarsOfDestiny Music Manager", "tools", relative);
    }

    internal static string? FindFfmpeg(string? gameFolder)
    {
        string bundled = Resolve(gameFolder, "ffmpeg.exe");
        if (File.Exists(bundled)) return bundled;
        string previous = Path.Combine(OpenWorldSelection.SupportDirectory(AppContext.BaseDirectory), "ffmpeg.exe");
        return File.Exists(previous) ? previous : FfmpegNormalizer.FindExecutable();
    }
}
