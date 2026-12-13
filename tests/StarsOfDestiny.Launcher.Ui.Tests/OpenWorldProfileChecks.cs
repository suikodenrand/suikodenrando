using StarsOfDestiny.Launcher.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal static partial class Program
{
    private static void CheckOpenWorldProfiles(Type type, string game, string oldRoot)
    {
        string preferences = Path.Combine(game, "isolated-test-preferences");
        Form Open(string installation, string? hint = null)
        {
            var instance = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: new object?[] { installation, (Action<ProcessStartInfo>)(_ => { }), hint, true, preferences }, culture: null)!;
            Call(instance, "LoadInstallation", installation);
            return instance;
        }
        string defaultRoot = new OpenWorldProfile(game).Root;
        using var form = Open(game);
        var button = Descendants<Button>(form).Single(control => control.Text == "Open World profile");
        Check(button.ContextMenuStrip?.Items.Count == 2, "The profile chooser or reset action is missing.");
        var defaults = Field<SettingsWorkspace>(form, "_workspace");
        Check(defaults.OpenWorld?.Root == defaultRoot && Directory.Exists(defaultRoot) && !File.Exists(Path.Combine(defaultRoot, "core", "BepInEx.Unity.IL2CPP.dll")), "Viewing a profile should provision its folders without installing a loader.");
        defaults.Set("s1.seed", "unsaved-default-seed");
        Call(form, "SelectOpenWorldProfile", Path.GetDirectoryName(oldRoot)!);
        var selected = Field<SettingsWorkspace>(form, "_workspace");
        Check(selected.OpenWorld?.Root == oldRoot && !selected.IsDirty, "Choosing a project profile opened the wrong workspace.");
        selected.Set("s1.seed", "unsaved-custom-seed");
        string unmarked = Path.Combine(game, "unmarked", "BepInEx");
        Directory.CreateDirectory(unmarked);
        try
        {
            Call(form, "SelectOpenWorldProfile", unmarked);
            throw new InvalidOperationException("A profile with no Open World marker was accepted.");
        }
        catch (FileNotFoundException) { }
        Check(ReferenceEquals(selected, Field<SettingsWorkspace>(form, "_workspace")), "An invalid selection lost the active profile.");
        using (var restarted = Open(game))
            Check(Field<SettingsWorkspace>(restarted, "_workspace").OpenWorld?.Root == oldRoot, "A new launcher lost the saved selection.");
        string second = Path.Combine(game, "another game");
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(second, GameInstallation.GameExeName), "fixture");
        using (var independent = Open(second))
            Check(Field<SettingsWorkspace>(independent, "_workspace").OpenWorld?.Root == new OpenWorldProfile(second).Root,
                "The first install's saved selection leaked into another game installation.");
        button.ContextMenuStrip!.Items[1].PerformClick();
        Check(ReferenceEquals(defaults, Field<SettingsWorkspace>(form, "_workspace")) && defaults.Get("s1.seed") == "unsaved-default-seed",
            "Returning to the default profile discarded pending edits.");
        using (var restarted = Open(game, oldRoot))
            Check(Field<SettingsWorkspace>(restarted, "_workspace").OpenWorld?.Root == defaultRoot, "Reset did not survive a restart with a portable profile hint.");
        Call(form, "SelectOpenWorldProfile", oldRoot);
        Check(ReferenceEquals(selected, Field<SettingsWorkspace>(form, "_workspace")) && selected.Get("s1.seed") == "unsaved-custom-seed" &&
            !File.Exists(Path.Combine(defaults.ConfigDirectory, SettingsCatalog.S1File)) &&
            !File.Exists(Path.Combine(selected.ConfigDirectory, SettingsCatalog.S1File)), "Profile selection committed pending edits.");
    }
}
