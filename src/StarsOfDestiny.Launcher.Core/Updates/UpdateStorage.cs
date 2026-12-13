using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace StarsOfDestiny.Launcher.Core.Updates;

public sealed record UpdatePreferences(bool Automatic, DateTimeOffset? LastCheck = null,
    Version? Latest = null, Version? Skipped = null, DateTimeOffset? RemindAfter = null)
{
    public bool Due(DateTimeOffset now) => Automatic &&
        (LastCheck == null || LastCheck > now || now - LastCheck >= TimeSpan.FromDays(1));

    public bool Notify(Version installed, DateTimeOffset now) =>
        Automatic && Latest > installed && Latest != Skipped && !(now < RemindAfter);

    public UpdatePreferences Checked(Version release, DateTimeOffset now) => this with
    {
        LastCheck = now,
        Latest = release,
        RemindAfter = Latest == release ? RemindAfter : null
    };

    public static UpdatePreferences Load(string path, bool official)
    {
        try
        {
            if (!File.Exists(path)) return new(official);
            UpdateStorage.RequirePlain(path);
            if (new FileInfo(path).Length <= 4096)
                return JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllBytes(path)) ?? new(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new(false);
    }

    public void Save(string path)
    {
        UpdateStorage.CreateFolder(Path.GetDirectoryName(path)!);
        UpdateStorage.RequirePlain(path);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public static class UpdateStorage
{
    internal static void RequirePlain(string path)
    {
        for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
        {
            try
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Updates cannot use linked files or folders. Check " + p);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal static void CreateFolder(string path)
    {
        RequirePlain(path);
        Directory.CreateDirectory(path);
        RequirePlain(path);
    }

    // Save and config must travel together. Capture both the original game and the
    // launcher's game-shaped profiles. External profiles are never traversed.
    public static async Task<string> BackupAsync(string game, string destination, CancellationToken cancel)
    {
        string root = Path.GetFullPath(game);
        string folder = Path.GetFullPath(destination);
        if (folder.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase))
            throw new IOException("Keep campaign backups outside the game folder.");
        CreateFolder(folder);
        string final = Path.Combine(folder, $"Campaigns-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
        string partial = final + ".partial";
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create))
            {
                await AddProfile(root);
                foreach (string gameName in new[] { "Suikoden I", "Suikoden II" })
                {
                    string profiles = Path.Combine(root, "StarsOfDestiny", gameName);
                    RequirePlain(profiles);
                    if (!Directory.Exists(profiles)) continue;
                    foreach (string profile in Directory.EnumerateDirectories(profiles))
                        await AddProfile(profile);
                }
                await AddProfile(Path.Combine(root, "StarsOfDestiny", "OpenWorld"));

                async Task AddProfile(string profile)
                {
                    await AddTree(Path.Combine(profile, "Save"));
                    await AddTree(Path.Combine(profile, "BepInEx", "config"));
                }

                async Task AddTree(string path)
                {
                    cancel.ThrowIfCancellationRequested();
                    RequirePlain(path);
                    if (!Directory.Exists(path)) return;
                    foreach (string child in Directory.EnumerateFileSystemEntries(path))
                    {
                        cancel.ThrowIfCancellationRequested();
                        RequirePlain(child);
                        if (Directory.Exists(child)) { await AddTree(child); continue; }
                        var entry = archive.CreateEntry(Path.GetRelativePath(root, child).Replace('\\', '/'), CompressionLevel.Fastest);
                        await using var source = File.Open(child, FileMode.Open, FileAccess.Read, FileShare.Read);
                        await using var target = entry.Open();
                        await source.CopyToAsync(target, cancel);
                    }
                }
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(partial, final);
            return final;
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
