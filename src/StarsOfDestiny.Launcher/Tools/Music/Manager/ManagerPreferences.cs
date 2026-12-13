using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace StarsOfDestiny.Music.Manager;

internal sealed class ManagerPreferences
{
    public string GameFolder { get; set; } = "";
    public string FfmpegPath { get; set; } = "";
    public bool NormalizeImports { get; set; } = true;

    private static string PreferencePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StarsOfDestiny Music", "manager-preferences.json");

    internal static ManagerPreferences Read()
    {
        try
        {
            var info = new FileInfo(PreferencePath);
            return info.Exists && info.Length <= 65536
                ? JsonSerializer.Deserialize<ManagerPreferences>(File.ReadAllText(info.FullName)) ?? new()
                : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal void Save()
    {
        string path = PreferencePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static string? DetectGameFolder()
    {
        var candidates = new List<string> { AppContext.BaseDirectory };
        string? parent = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        if (parent is not null) candidates.Add(parent);
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey? key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 1932640");
                if (key?.GetValue("InstallLocation") is string location) candidates.Add(location);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }
        foreach (string candidate in candidates)
            if (File.Exists(Path.Combine(candidate, "Suikoden I and II HD Remaster.exe")) &&
                File.Exists(Path.Combine(candidate, "GameAssembly.dll"))) return candidate;
        return null;
    }
}
