using System;
using System.IO;
using System.Security.Cryptography;

namespace StarsOfDestiny.Music.Core;

public static class MusicPaths
{
    public static string Resolve(string libraryRoot, string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath) || relativePath.Contains('\\') || relativePath.Contains(':') ||
            Path.IsPathRooted(relativePath)) throw new InvalidDataException("Invalid music path.");
        string root = Path.GetFullPath(libraryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string path = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Music paths must remain inside the library.");
        AssertPlain(path);
        return path;
    }

    public static void AssertPlain(string path)
    {
        string? current = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(current))
        {
            FileAttributes? attributes = null;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            if (attributes is FileAttributes value)
            {
                if ((value & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("A music path is a link or reparse point: " + current);
                if (!string.Equals(current, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) && (value & FileAttributes.Directory) == 0)
                    throw new IOException("A file occupies a required music folder: " + current);
            }
            current = Path.GetDirectoryName(current);
        }
    }

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }
}
