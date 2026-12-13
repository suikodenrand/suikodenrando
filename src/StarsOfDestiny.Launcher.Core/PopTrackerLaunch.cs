using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace StarsOfDestiny.Launcher.Core;

public static class PopTrackerLaunch
{
    public const string PackName = "StarsOfDestiny-PopTracker.zip";
    private const string ProgramName = "poptracker.exe";
    // An executable is a user preference, never a path supplied by a seed or a preset.
    private static string Preference(string directory) => Path.Combine(directory, "PopTracker.path");

    public static string? Detect(string launcherDirectory, string preferenceDirectory)
    {
        try
        {
            string path = Preference(preferenceDirectory);
            if (File.Exists(path))
            {
                // Do not silently substitute another executable if the selected one moved.
                string chosen = File.ReadAllText(path).Trim();
                return Valid(chosen) ? chosen : null;
            }
            var root = new DirectoryInfo(launcherDirectory);
            string adjacent = Path.Combine(root.FullName, "poptracker", ProgramName);
            if (Valid(adjacent)) return adjacent;
            string support = Path.Combine(OpenWorldSelection.SupportDirectory(launcherDirectory), "poptracker", ProgramName);
            if (Valid(support)) return support;
            // Only the development shortcut has a known sibling PopTracker installation.
            if (root.Name == "OpenWorldLauncher" && root.Parent?.Name == "artifacts" &&
                root.Parent.Parent?.Name == "open-world-s1" && root.Parent.Parent.Parent is { } project)
            {
                string projectTool = Path.Combine(project.FullName, "poptracker", ProgramName);
                if (Valid(projectTool)) return projectTool;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }

    private static bool Valid(string path) => Path.IsPathFullyQualified(path) &&
        Path.GetFileName(path).Equals(ProgramName, StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    public static void Remember(string file, string preferenceDirectory)
    {
        if (!Valid(file)) throw new ArgumentException("Choose an existing poptracker.exe file.");
        Directory.CreateDirectory(preferenceDirectory);
        string path = Preference(preferenceDirectory);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, Path.GetFullPath(file));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static bool ShouldAutoOpen(SettingsWorkspace settings) => settings.OpenWorld is { IsLiberation: false } &&
        settings.GetBoolean("tracker.enabled") && settings.GetBoolean("tracker.autoOpen");

    public static ProcessStartInfo OpenInfo(PlayMode mode, string launcherDirectory, string preferenceDirectory, Stream? embeddedPack)
    {
        if (mode != PlayMode.OpenWorld) throw new InvalidOperationException("Choose Seven Seals to use PopTracker.");
        string file = Detect(launcherDirectory, preferenceDirectory)
            ?? throw new FileNotFoundException("Choose poptracker.exe on the Tracker tab.");
        string pack = embeddedPack is null ? Path.Combine(launcherDirectory, PackName) : Cache(embeddedPack, preferenceDirectory);
        if (embeddedPack is null && !File.Exists(pack))
            pack = Path.Combine(OpenWorldSelection.SupportDirectory(launcherDirectory), PackName);
        if (!File.Exists(pack)) throw new FileNotFoundException("The Stars of Destiny tracker pack is missing. Update the launcher or place " + PackName + " beside it.");
        var info = new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file)! };
        info.ArgumentList.Add("--pack-variant");
        info.ArgumentList.Add("seals");
        info.ArgumentList.Add(Path.GetFullPath(pack));
        return info;
    }

    // Launch directly from a content-addressed cache. Never replace a user's edited pack.
    private static string Cache(Stream embeddedPack, string directory)
    {
        using var bytes = new MemoryStream();
        embeddedPack.CopyTo(bytes);
        byte[] payload = bytes.ToArray();
        byte[] hash = SHA256.HashData(payload);
        string cache = Path.Combine(directory, "TrackerPacks", Convert.ToHexString(hash));
        Directory.CreateDirectory(cache);
        string path = Path.Combine(cache, PackName);
        if (!File.Exists(path))
        {
            string temporary = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temporary, payload);
                try { File.Move(temporary, path); }
                catch (IOException) when (File.Exists(path)) { }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        using var existing = File.OpenRead(path);
        if (!CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(existing)))
            throw new InvalidDataException("The cached tracker pack was modified. Move it aside and open the tracker again. " + path);
        return path;
    }
}
