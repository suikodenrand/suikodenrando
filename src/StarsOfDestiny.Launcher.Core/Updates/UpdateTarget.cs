using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace StarsOfDestiny.Launcher.Core.Updates;

public sealed record UpdateTarget(UpdatePackage? Package, string Guidance)
{
    private const string Launcher = "StarsOfDestiny.Launcher.exe";
    private const string RuntimeFolder = "BepInEx/plugins/SuikodenRandomizer";
    private const string ReceiptName = "update-install.json";
    private sealed record Receipt(string Schema, string Package, string Version, Dictionary<string, string> Hashes);

    public static UpdateTarget Inspect(string? game, string? executable, Version launcher, Version latest,
        Func<string, Version> readPayload)
    {
        if (game == null || executable == null || !Path.GetFullPath(executable).Equals(
            Path.GetFullPath(Path.Combine(game, Launcher)), StringComparison.OrdinalIgnoreCase))
            return new(null, "Open the installed launcher in your game folder to identify the right download.");
        var setup = Path.Combine(game, "StarsOfDestiny Setup");
        var manual = Path.Combine(game, "StarsOfDestiny Manual");
        bool installer = File.Exists(Path.Combine(setup, "Install.ps1"));
        bool portable = File.Exists(Path.Combine(manual, "payload-manifest.json"));
        bool standalone = File.Exists(Path.Combine(game, "LAUNCHER-PROVENANCE.txt"));
        if (!installer && !portable && !standalone)
            return new(null, "Installation type unknown. Review the installation instructions on GitHub.");
        if ((installer && portable) || (standalone && (installer || portable)))
            return new(null, "Multiple installation types found. Review your installation before updating.");
        string folder = Path.Combine(game, RuntimeFolder);
        UpdateStorage.RequirePlain(folder);
        Version host = readPayload(folder);
        if (host.Build < 0 || host.Revision > 0 || host.Major < 1)
            return new(null, "Legacy runtime detected. Follow the full upgrade instructions on GitHub.");
        var runtime = new Version(host.Major, host.Minor, host.Build);
        if (standalone)
            return runtime == latest && launcher < latest
                ? new(UpdatePackage.Launcher, "Your plugins already match this release. Replace only the standalone launcher.")
                : new(null, $"Standalone launcher with plugins {runtime}. Update your plugins first. Keep your separate BepInEx installation.");
        if (runtime != launcher || runtime >= latest)
            return new(null, $"Runtime {runtime} and launcher {launcher}. Check for mixed versions before replacing files.");
        return installer
            ? new(UpdatePackage.Setup, "Windows Setup  ·  Choose Repair to update this installation and retain your settings.")
            : new(UpdatePackage.Manual, "Mod-only ZIP  ·  Keep your separate BepInEx installation. Follow MANUAL UPGRADE.txt.");
    }

    public static void RequireClosed()
    {
        foreach (string name in new[] { "Suikoden I and II HD Remaster", "StarsOfDestiny.DialogueEditor",
            "StarsOfDestiny.CtbEditor", "StarsOfDestiny.Launcher" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Any(p => p.Id != Environment.ProcessId))
                    throw new InvalidOperationException("Close the game, other launchers and editors before updating.");
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }

    public static void ValidateGame(string game)
    {
        string path = Path.Combine(game, "GameAssembly.dll");
        if (Hash(path) != StableRelease.SupportedGame)
            throw new InvalidDataException("This game build is unsupported. No update can be applied.");
        if (new DriveInfo(game).AvailableFreeSpace < 1024L * 1024 * 1024)
            throw new IOException("Make at least 1 GB available on the game drive before updating.");
    }

    public static void ValidateReceipt(string game, UpdatePackage package, Version installed)
    {
        if (package == UpdatePackage.Launcher) return;
        string path = Path.Combine(game, package == UpdatePackage.Setup ? "StarsOfDestiny Setup" :
            "StarsOfDestiny Manual", ReceiptName);
        UpdateStorage.RequirePlain(path);
        if (!File.Exists(path) || new FileInfo(path).Length > 8192)
            throw new InvalidDataException("The installation receipt is missing or invalid. Use the manual instructions on GitHub.");
        var receipt = JsonSerializer.Deserialize<Receipt>(File.ReadAllBytes(path),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false });
        if (receipt?.Schema != "stars-install-v1" || receipt.Package != package.ToString() ||
            receipt.Version != installed.ToString() || receipt.Hashes == null)
            throw new InvalidDataException("The installation receipt does not match this launcher.");
        // Receipt paths are untrusted. Only inspect the fixed inventory.
        string[] files = { Launcher, "StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe",
            RuntimeFolder + "/SuikodenRandomizer.dll", RuntimeFolder + "/SuikodenRandomizer.Core.dll",
            RuntimeFolder + "/SuikodenRandomizer.Shared.dll", RuntimeFolder + "/SuikodenRandomizer.Suikoden2.Core.dll" };
        // Older installations predate the bundled plugin. Verify the shared copy even if disabled in a profile.
        if (installed >= new Version(1, 1, 0)) files = [.. files, "BepInEx/plugins/ShuffleAnimations.dll"];
        foreach (string name in files)
            if (!receipt.Hashes.TryGetValue(name, out string? expected) || !File.Exists(Path.Combine(game, name)) ||
                Hash(Path.Combine(game, name)) != expected)
                throw new InvalidDataException("An installed component has changed. Review your files before updating. " + name);
    }

    private static string Hash(string path)
    {
        UpdateStorage.RequirePlain(path);
        using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(file));
    }
}
