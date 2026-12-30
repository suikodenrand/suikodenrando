using System;
using System.IO;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? folder = null;
        string? previewFolder = null;
        string? openWorldProfile = null;
        for (int index = 0; index + 1 < args.Length; index++)
        {
            if (args[index] == "--game-path") folder = args[index + 1];
            if (args[index] == "--render-previews") previewFolder = args[index + 1];
            if (args[index] == "--open-world-profile") openWorldProfile = args[index + 1];
        }
        bool startOpenWorld = openWorldProfile is not null || Array.IndexOf(args, "--open-world") >= 0;
        string profileHint = OpenWorldSelection.PortableHintPath(AppContext.BaseDirectory);
        if (openWorldProfile is null && File.Exists(profileHint))
        {
            string configured = File.ReadAllText(profileHint).Trim();
            if (configured.Length != 0)
            {
                string candidate = Path.GetFullPath(configured, Path.GetDirectoryName(profileHint)!);
                if (File.Exists(Path.Combine(candidate, OpenWorldProfile.Marker))) openWorldProfile = candidate;
            }
        }
        if (Array.IndexOf(args, "--play-liberation") >= 0 || Array.IndexOf(args, "--liberation") >= 0)
        {
            Environment.ExitCode = 1;
            MessageBox.Show("This version can’t load Liberation saves. Open them with the version you used to start that campaign.", "Stars of Destiny");
            return;
        }
        if (Array.IndexOf(args, "--play-open-world") >= 0)
        {
            try
            {
                folder ??= OpenWorldSelection.PreferredGame(AppContext.BaseDirectory) ?? GameInstallation.DetectGameFolder()
                    ?? throw new DirectoryNotFoundException("Could not find the Suikoden installation. Open the launcher and select the game folder.");
                var choice = Array.IndexOf(args, "--open-world-profile") >= 0 ? openWorldProfile :
                    OpenWorldSelection.Read(folder, () => openWorldProfile);
                var profile = new CampaignProfile(folder, 1, PlayMode.OpenWorld, choice);
                if (MainForm.PreserveRun(profile))
                {
                    // A direct shortcut must give the player the same recovery
                    // offer before another process can replace the log.
                    Application.Run(new MainForm(folder, choice, true));
                    return;
                }
                var settings = SettingsWorkspace.LoadProfile(profile);
                settings.PrepareTreasureSettingsForApply();
                settings.SaveChanges();
                profile.Launch(new ProfilePlugins(profile));
                if (TrackerApp.TryAutoOpen(settings, OpenWorldSelection.PreferenceDirectory,
                    info => System.Diagnostics.Process.Start(info)?.Dispose()) is { } warning)
                    MessageBox.Show(warning, "Stars of Destiny", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception error)
            {
                Environment.ExitCode = 1;
                MessageBox.Show(error.Message, "Stars of Destiny", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }
        var form = new MainForm(folder, openWorldProfile, startOpenWorld);
        if (previewFolder is not null)
        {
            form.Previewing = true;
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Shown += (_, _) => form.BeginInvoke(() => form.RenderPreviews(previewFolder));
        }
        Application.Run(form);
        form.StartConfirmedUpdate();
    }
}
