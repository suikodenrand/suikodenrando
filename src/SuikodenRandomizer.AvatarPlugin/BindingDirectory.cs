using SuikodenRandomizer.Core.Discovery;
using System;
using System.IO;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class BindingDirectory
{
    internal static bool Exists(string folder) => CampaignBindingFiles.DirectoryExists(folder);

    internal static void CheckWritable(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".probe");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 1, FileOptions.DeleteOnClose);
        file.WriteByte(0);
        file.Flush(true);
    }
}
