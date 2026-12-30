using System.IO;

namespace SuikodenRandomizer.Core.Discovery;

public static class CampaignBindingFiles
{
    // Only a genuinely missing record permits legacy or unbound behavior.
    // Once a record is visible, any failure opening or reading it must propagate.
    public static FileStream? OpenReadIfPresent(string path, FileShare share = FileShare.Read) =>
        AttributesIfPresent(path) is null ? null : new FileStream(path, FileMode.Open, FileAccess.Read, share);

    public static bool DirectoryExists(string folder)
    {
        if (AttributesIfPresent(folder) is not { } attributes) return false;
        if ((attributes & FileAttributes.Directory) == 0)
            throw new InvalidDataException("A file occupies the expected save binding folder.");
        return true;
    }

    private static FileAttributes? AttributesIfPresent(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException)
        {
            // Windows also reports path-not-found when a file obstructs any
            // ancestor. Verify the missing directory before accepting absence.
            string? parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent) || DirectoryExists(parent)) throw;
            return null;
        }
    }
}
