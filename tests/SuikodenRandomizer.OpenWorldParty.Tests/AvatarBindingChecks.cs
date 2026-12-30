using System;
using System.IO;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Serialization;

internal static class AvatarBindingChecks
{
    internal static void Run()
    {
        string identity = new('e', 64);
        string root = AvatarRuntime.Folder;
        string blocked = Path.Combine(root, "avatar-shuffle");
        File.WriteAllText(blocked, "blocked");
        try
        {
            ToranCampaign.BindingDirectory = blocked;
            Reject<InvalidDataException>();
            try
            {
                BindingDirectory.Exists(Path.Combine(blocked, "fixed-roster-save-bindings"));
                throw new InvalidOperationException("A blocked fixed roster path was treated as missing.");
            }
            catch (InvalidDataException) { }
            if (File.ReadAllText(blocked) != "blocked" || Directory.GetFileSystemEntries(root).Length != 1)
                throw new InvalidOperationException("A rejected read changed the campaign folder.");
        }
        finally
        {
            ToranCampaign.BindingDirectory = root;
            File.Delete(blocked);
        }
        string folder = Path.Combine(AvatarRuntime.Folder, "save-bindings");
        string path = Path.Combine(folder, identity + ".json");

        void Reject<T>() where T : Exception
        {
            try { AvatarBindingStore.Read(identity); }
            catch (T) { return; }
            throw new InvalidOperationException($"Expected {typeof(T).Name} for an unusable shuffle binding.");
        }

        if (AvatarBindingStore.Read(identity) is not null || BindingDirectory.Exists(folder)
            || BindingDirectory.Exists(Path.Combine(folder, "missing")))
            throw new InvalidOperationException("Reading a missing binding created a folder or campaign.");

        AvatarBindingStore.CheckWritable();
        if (!BindingDirectory.Exists(folder) || Directory.GetFileSystemEntries(folder).Length != 0
            || AvatarBindingStore.Read(identity) is not null)
            throw new InvalidOperationException("The write probe left files or a missing binding produced a campaign.");

        // File.Exists reports false when a directory occupies the exact binding path.
        Directory.CreateDirectory(path);
        Reject<UnauthorizedAccessException>();
        Directory.Delete(path);
        Directory.Delete(folder);
        File.WriteAllText(folder, "blocked");
        Reject<InvalidDataException>();
        try
        {
            AvatarBindingStore.CheckWritable();
            throw new InvalidOperationException("A blocked binding folder passed the write probe.");
        }
        catch (IOException) { }
        if (File.ReadAllText(folder) != "blocked")
            throw new InvalidOperationException("The failed write probe changed an existing file.");
        File.Delete(folder);

        Directory.CreateDirectory(folder);
        using (var locked = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            Reject<IOException>();
        File.WriteAllText(path, "{");
        Reject<JsonException>();
        File.WriteAllText(path, new string(' ', AvatarShuffleBindingJson.MaximumPayloadBytes + 1));
        Reject<InvalidDataException>();
        File.Delete(path);
        Console.WriteLine("Shuffle binding checks passed for missing, blocked, locked, malformed and oversized paths.");
    }
}
