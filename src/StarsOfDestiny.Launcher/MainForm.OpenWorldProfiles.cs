using StarsOfDestiny.Launcher.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private readonly Button _profileButton = Button("Open World profile");
    private readonly Dictionary<string, SettingsWorkspace> _openProfiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _profilePreferenceDirectory;

    private void ConfigureProfileButton()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Choose existing Open World profile…", null, (_, _) =>
        {
            using var picker = new FolderBrowserDialog
            {
                Description = "Choose the existing Open World BepInEx folder",
                UseDescriptionForTitle = true,
                InitialDirectory = Directory.Exists(_workspace?.OpenWorld?.Root) ? _workspace!.OpenWorld!.Root : _folder.Text,
                ShowNewFolderButton = false
            };
            if (picker.ShowDialog(this) == DialogResult.OK) ChangeProfile(picker.SelectedPath);
        });
        menu.Items.Add("Use default Open World profile", null, (_, _) => ChangeProfile(null));
        _profileButton.Visible = false;
        _profileButton.AccessibleDescription = "Choose which Open World saves and settings to use for this installation.";
        _profileButton.ContextMenuStrip = menu;
        _profileButton.Click += (_, _) => menu.Show(_profileButton, 0, _profileButton.Height);
        _profileButton.Disposed += (_, _) => menu.Dispose();

        void ChangeProfile(string? path)
        {
            try { SelectOpenWorldProfile(path); }
            catch (Exception error) { ShowError(error); }
        }
    }

    private SettingsWorkspace OpenProfile(string game, string? choice)
    {
        var campaign = new CampaignProfile(game, 1, PlayMode.OpenWorld, choice);
        var profile = campaign.World!;
        if (!_openProfiles.TryGetValue(profile.Root, out var workspace))
            _openProfiles[profile.Root] = workspace = SettingsWorkspace.LoadProfile(campaign);
        return workspace;
    }

    private string? ReadProfileChoice(string game) =>
        OpenWorldSelection.Read(game, () => _openWorldProfile, _profilePreferenceDirectory);

    private void SelectOpenWorldProfile(string? chosen)
    {
        if (Mode != PlayMode.OpenWorld || _gameFolder is null) return;
        string game = _gameFolder;
        if (chosen is not null)
        {
            chosen = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen));
            string child = Path.Combine(chosen, "BepInEx");
            if (File.Exists(Path.Combine(child, OpenWorldProfile.Marker))) chosen = child;
            if (chosen.Equals(new OpenWorldProfile(game).Root, StringComparison.OrdinalIgnoreCase)) chosen = null;
        }
        // Read the candidate before changing the selection. An invalid profile leaves the current edits intact.
        var workspace = OpenProfile(game, chosen);
        OpenWorldSelection.Save(game, chosen, _profilePreferenceDirectory);
        _worldWorkspace = workspace;
        SelectCampaign();
        _status.Text = "Using Open World profile " + workspace.OpenWorld!.Root;
    }
}
