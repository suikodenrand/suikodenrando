using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StarsOfDestiny.Launcher.Core;

// The launcher and standalone tools must agree even when the portable hint is
// still present after the user explicitly switches back to the default profile.
public static class OpenWorldSelection
{
    private const string SupportFolder = "StarsOfDestiny Launcher";

    public static string PreferenceDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarsOfDestiny", "Launcher", "OpenWorldProfiles");

    public static string SupportDirectory(string appDirectory) =>
        File.Exists(Path.Combine(appDirectory, GameInstallation.GameExeName))
            ? Path.Combine(appDirectory, SupportFolder)
            : appDirectory;

    public static string PreferencesPath(string appDirectory) =>
        Path.Combine(SupportDirectory(appDirectory), "launcher-preferences.json");

    public static string PortableHintPath(string appDirectory)
    {
        string adjacent = Path.Combine(appDirectory, "OpenWorld.profile");
        return File.Exists(adjacent) ? adjacent : Path.Combine(SupportDirectory(appDirectory), "OpenWorld.profile");
    }

    public static string? PreferredGame(string folder)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(PreferencesPath(folder)));
            string? game = json.RootElement.GetProperty("gameFolder").GetString();
            return game != null && File.Exists(Path.Combine(game, GameInstallation.GameExeName)) ? game : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        { return null; }
    }

    private static string ChoicePath(string game, string directory)
    {
        string key = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game)).ToUpperInvariant();
        return Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".txt");
    }

    public static string? Read(string game, Func<string?> fallback, string? directory = null)
    {
        string choice;
        try { choice = File.ReadAllText(ChoicePath(game, directory ?? PreferenceDirectory)).Trim(); }
        catch (FileNotFoundException) { return fallback(); }
        catch (DirectoryNotFoundException) { return fallback(); }
        return choice.Length == 0 ? null : choice;
    }

    public static void Save(string game, string? chosen, string directory)
    {
        string path = ChoicePath(game, directory);
        Directory.CreateDirectory(directory);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, chosen ?? string.Empty);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
