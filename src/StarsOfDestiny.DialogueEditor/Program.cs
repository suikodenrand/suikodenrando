using System;
using System.IO;
using System.Windows.Forms;
using StarsOfDestiny.Dialogue;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.DialogueEditor;

internal static class Program
{
    internal const string Title = "Stars of Destiny • Dialogue editor";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            string? path = ResolveFile(args);
            if (path is null) return;
            Application.Run(new EditorForm(new DialogueSession(path)));
        }
        catch (Exception error)
        {
            Environment.ExitCode = 1;
            MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static string? ResolveFile(string[] args)
    {
        if (args is ["--dialogue-file", var file]) return Path.GetFullPath(file);
        if (args is ["--game-path", var root]) return ProfileFile(root, AppContext.BaseDirectory);
        if (args.Length != 0) throw new ArgumentException("Use --game-path <game folder> or --dialogue-file <file>.");
        string? game = OpenWorldSelection.PreferredGame(AppContext.BaseDirectory) ?? GameInstallation.DetectGameFolder();
        if (game != null) return ProfileFile(game, AppContext.BaseDirectory);
        if (CustomProfileFile(AppContext.BaseDirectory) is { } custom) return custom;

        using var picker = new FolderBrowserDialog { Description = "Choose the Suikoden I & II HD Remaster game folder", UseDescriptionForTitle = true };
        if (picker.ShowDialog() != DialogResult.OK) return null;
        if (!File.Exists(Path.Combine(picker.SelectedPath, GameInstallation.GameExeName)))
            throw new FileNotFoundException("The selected folder does not contain " + GameInstallation.GameExeName);
        return ProfileFile(picker.SelectedPath, AppContext.BaseDirectory);
    }

    internal static string ProfileFile(string game, string folder, string? preferences = null)
    {
        var choice = OpenWorldSelection.Read(game, () => PortableLoader(folder), preferences);
        var profile = new OpenWorldProfile(game, choice);
        return Path.Combine(Path.GetDirectoryName(profile.Root)!, OpenWorldDialogue.FileName);
    }

    internal static string? CustomProfileFile(string folder)
        => PortableLoader(folder) is { } loader ? Path.Combine(Path.GetDirectoryName(loader)!, OpenWorldDialogue.FileName) : null;

    private static string? PortableLoader(string folder)
    {
        string marker = Path.Combine(folder, "OpenWorld.profile");
        if (!File.Exists(marker)) return null;
        string target = File.ReadAllText(marker).Trim();
        if (target.Length == 0) return null;
        var profile = new DirectoryInfo(Path.GetFullPath(target, folder));
        if (!profile.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) || profile.Parent is null ||
            !File.Exists(Path.Combine(profile.FullName, OpenWorldProfile.Marker)))
            throw new InvalidDataException("OpenWorld.profile must point to a dedicated BepInEx folder with its Toran Discovery marker.");
        return profile.FullName;
    }
}
