using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;

internal static partial class Program
{
    // Existing, already initialized profiles. Neither first-run importing nor
    // a game process is needed to exercise the two Apply paths.
    private static void CheckUnlockProfiles(Type type, string game)
    {
        var profiles = new List<CampaignProfile>();
        foreach (int id in new[] { 1, 2 })
        {
            var profile = new CampaignProfile(game, id, PlayMode.Shuffle);
            profiles.Add(profile);
            foreach (var target in new[] { profile, profile.PermanentDeathProfile() })
            {
                Directory.CreateDirectory(target.Config);
                Directory.CreateDirectory(target.Saves);
                File.WriteAllText(Path.Combine(target.Loader, CampaignProfile.Marker), target.Id);
                File.WriteAllText(Path.Combine(target.Root, "plugins.json"), "[]");
                File.WriteAllText(Path.Combine(target.Config, EquipmentLockOptions.FileName),
                    "[Equipment]\r\nUnlockCharacterEquipmentAndRunes = false\r\n");
                File.WriteAllText(Path.Combine(target.Saves, "Data6"), target.Id);
            }
        }

        using var settings = (Form)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, args: new object?[] { game, (Action<ProcessStartInfo>)(_ => throw new Exception("Unexpected launch.")),
                null, false, Path.Combine(game, "theme") }, culture: null)!;
        type.GetField("Previewing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, true);
        Call(settings, "LoadInstallation", game);
        settings.Show();
        Application.DoEvents();
        var cache = Field<Dictionary<string, SettingsWorkspace>>(settings, "_openProfiles");
        foreach (var profile in profiles)
            cache[profile.Root] = SettingsWorkspace.LoadProfile(profile, () => false);
        Call(settings, "SelectCampaign");
        Application.DoEvents();
        var games = Field<ComboBox>(settings, "_game");
        var tabs = Field<TabControl>(settings, "_tabs");
        CheckBox Full() => Descendants<CheckBox>(settings).Single(c => c.Text == "Unlock all gear and rune slots");
        foreach (var profile in profiles)
        {
            games.SelectedIndex = profile.Game - 1;
            var current = Field<SettingsWorkspace>(settings, "_workspace");
            Check(current.Campaign?.Root == profile.Root && !Full().Checked && Full().Enabled &&
                !current.GetBoolean(EquipmentLockOptions.SettingId), "An old opt-out was changed.");
            Check((Full().AccessibleDescription?.Contains("zero affinity gives 100% spell power", StringComparison.Ordinal) == true)
                == (profile.Game == 2), "The unlock should describe the affinity change only in Suikoden II.");
            Full().Checked = true;
            string key = $"s{profile.Game}.story.PermanentRosterLosses";
            // The temporary installation deliberately has no weapon plug-in.
            if (profile.Game == 2) current.Set("s2.joiningWeaponLevel", "MatchRole");
            current.SetBoolean(key, true);
            var presets = new ShufflePresets(current);
            var mine = presets.Save("Open slots");
            Full().Checked = false;
            presets.Stage(mine);
            Check(current.GetBoolean(EquipmentLockOptions.UnrestrictedId), "A personal preset lost the unlock.");
            Call(settings, "RebuildPages");
            Check(Full().Checked, "Applying the preset did not update the checkbox.");
            CheckSettingsLayout(settings, tabs, $"S{profile.Game} Shuffle");
            foreach (bool enabled in new[] { true, false })
            {
                Full().Checked = enabled;
                var apply = Field<Button>(settings, "_apply");
                Check(apply.Enabled, "Apply settings did not become available for this offline fixture.");
                apply.PerformClick();
                Application.DoEvents();
                foreach (var target in new[] { profile, profile.PermanentDeathProfile() })
                {
                    var loaded = SettingsWorkspace.LoadProfile(target, () => false);
                    Check(loaded.GetBoolean(EquipmentLockOptions.UnrestrictedId) == enabled &&
                        !loaded.GetBoolean(EquipmentLockOptions.SettingId) &&
                        File.ReadAllText(Path.Combine(target.Saves, "Data6")) == target.Id,
                        $"Apply failed to preserve the two independent options or save in {target.Id}.");
                }
            }
        }
    }
}
