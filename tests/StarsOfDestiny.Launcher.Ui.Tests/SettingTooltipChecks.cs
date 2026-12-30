using System;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

internal static partial class Program
{
    private static void CheckLauncherSettingTips(Form form)
    {
        var games = Field<ComboBox>(form, "_game");
        var modes = Field<ComboBox>(form, "_mode");
        var tabs = Field<TabControl>(form, "_tabs");
        var tips = Field<ToolTip>(form, "_settingTips");
        int checkedModes = 0;
        int seenSettings = 0;
        for (int game = 0; game < games.Items.Count; game++)
        {
            games.SelectedIndex = game;
            for (int mode = 0; mode < modes.Items.Count; mode++)
            {
                modes.SelectedIndex = mode;
                checkedModes++;
                string context = $"S{game + 1} {modes.Text}";
                Check(!Field<SettingsWorkspace>(form, "_workspace").IsDirty, context + ": building tips staged settings.");
                foreach (var control in Descendants<Control>(form).Where(control =>
                    control.Parent is not NumericUpDown && control is (CheckBox or RadioButton or ComboBox or NumericUpDown or TrackBar or TextBox)))
                {
                    seenSettings++;
                    string label = control.AccessibleName ?? control.Text;
                    string? tip = tips.GetToolTip(control);
                    Check(!string.IsNullOrWhiteSpace(tip) && tip == control.AccessibleDescription && tip != label,
                        $"{context}: missing useful hover help for {label} ({control.GetType().Name}).");
                    if (control is NumericUpDown number)
                        foreach (Control part in number.Controls)
                            Check(tips.GetToolTip(part) == tip, context + ": spin box subcontrol has no tooltip.");
                }
                if (modes.Text is "Shuffle" or "Open World · Seven Seals")
                {
                    var starting = Descendants<CheckBox>(tabs).Single(box => box.Text == "Starting weapon levels");
                    string startTip = tips.GetToolTip(starting) ?? "";
                    if (modes.Text == "Shuffle")
                    {
                        string joinTip = tips.GetToolTip(WeaponChoice(tabs)) ?? "";
                        Check(joinTip.Contains("Turn off Starting weapon levels", StringComparison.Ordinal) &&
                            startTip.Contains("overrides Joining weapon level", StringComparison.Ordinal),
                            context + ": explain which weapon setting wins from either control.");
                        foreach (string help in new[] { joinTip, startTip })
                            Check(help.Contains("Natural weapons", StringComparison.Ordinal) == (game == 1) &&
                                help.Contains("Story-protected", StringComparison.Ordinal) && help.Contains("1 to 16", StringComparison.Ordinal),
                                context + ": weapon help lost the roll range or a game-specific exception.");
                    }
                    else
                        Check(startTip.Contains("Challenge keeps this off", StringComparison.Ordinal) &&
                            !startTip.Contains("Joining weapon level", StringComparison.Ordinal),
                            context + ": Seven Seals must explain Challenge without referring to a Shuffle control.");
                }
                foreach (var grid in Descendants<DataGridView>(tabs))
                {
                    Check(grid.ShowCellToolTips && grid.Rows.Count > 0, context + ": advanced setting tips are unavailable.");
                    foreach (DataGridViewRow row in grid.Rows)
                        foreach (DataGridViewCell cell in row.Cells)
                            Check(!string.IsNullOrWhiteSpace(cell.ToolTipText), context + ": missing advanced setting tooltip.");
                }
            }
        }
        Check(checkedModes == 7 && seenSettings >= 200, "The tooltip check did not visit the entire launcher.");
        games.SelectedIndex = 0;
        modes.SelectedIndex = modes.FindStringExact("Shuffle");
        var advanced = tabs.TabPages.Cast<TabPage>().Single(page => page.Text == "Advanced");
        tabs.SelectedTab = advanced;
        var custom = Descendants<DataGridView>(advanced).Single().Rows.Cast<DataGridViewRow>()
            .Single(row => (string?)row.Cells[2].Value == "Unrelated");
        Check(custom.Cells[3].ToolTipText == "Keep this fixture value unchanged.", "The Advanced tab lost plugin help from the config.");
        tabs.SelectedIndex = 0;
        var newCheck = Descendants<CheckBox>(tabs).Single(box => box.Text == "Permanent Death");
        Check(tips.GetToolTip(newCheck)?.Contains("lost permanently", StringComparison.Ordinal) == true,
            "Rebuilding the settings pages did not restore the tooltips.");
        CheckSaveAndDisplayChoices(form, tabs);
    }

    private static void CheckSaveAndDisplayChoices(Form form, TabControl tabs)
    {
        var workspace = Field<SettingsWorkspace>(form, "_workspace");
        ComboBox Choice(string name) => Descendants<ComboBox>(tabs).Single(combo => combo.AccessibleName == name);
        string oldSlots = workspace.Get("fix.SaveSlots");
        string oldMode = workspace.Get("fix.Fullscreen");
        workspace.StageValue(SettingsCatalog.Find("fix.SaveSlots"), "016");
        workspace.StageValue(SettingsCatalog.Find("fix.Fullscreen"), "+02");
        Call(form, "RebuildPages");
        var slots = Choice("Save slots");
        foreach (var choice in new[] { slots, Choice("Fullscreen mode") })
            Check(choice.AccessibleDescription?.Contains("Game default", StringComparison.Ordinal) == true &&
                !choice.AccessibleDescription.Contains("-1", StringComparison.Ordinal),
                choice.AccessibleName + " should describe the visible default choice.");
        Check(slots.Text == "16" && Choice("Fullscreen mode").Text == "Existing (2)" &&
            workspace.Get("fix.SaveSlots") == "016" && workspace.Get("fix.Fullscreen") == "+02",
            "Opening the controls should display equivalent numbers without changing the INI.");
        Check(slots.DropDownStyle == ComboBoxStyle.DropDownList && slots.Items.Count == 85 &&
            (string?)slots.Items[0] == "Game default", "Keep the default and only 16 through 99 manual slots.");
        slots.SelectedIndex = 0;
        Check(workspace.Get("fix.SaveSlots") == "-1", "The default must replace the hand-edited slot count.");
        for (int i = 1; i < slots.Items.Count; i++)
        {
            slots.SelectedIndex = i;
            string expected = (i + 15).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Check(slots.Text == expected && workspace.Get("fix.SaveSlots") == expected, "Save slot selection and config disagree.");
        }
        slots.SelectedIndex = 0;
        Check(workspace.Get("fix.SaveSlots") == "-1", "The default slot count must restore the game setting.");
        workspace.Set("fix.SaveSlots", oldSlots);
        foreach (string saved in new[] { "2", "3" })
        {
            workspace.Set("fix.Fullscreen", saved);
            Call(form, "RebuildPages");
            var modes = Choice("Fullscreen mode");
            Check(modes.Text == $"Existing ({saved})" && workspace.Get("fix.Fullscreen") == saved,
                "Opening Display changed the existing fullscreen mode.");
            modes.SelectedIndex = 2;
            Check(workspace.Get("fix.Fullscreen") == "1", "Fullscreen was not saved as 1.");
            Call(form, "RebuildPages");
            modes = Choice("Fullscreen mode");
            Check(modes.Items.Cast<string>().SequenceEqual(new[] { "Game default", "Windowed", "Fullscreen" }),
                "Only documented display modes should be offered on a fresh profile.");
            modes.SelectedIndex = 1;
            Check(workspace.Get("fix.Fullscreen") == "0", "Windowed mode was not saved as 0.");
            modes.SelectedIndex = 0;
            Check(workspace.Get("fix.Fullscreen") == "-1", "Default mode should restore the game setting.");
        }
        workspace.Set("fix.Fullscreen", oldMode);
        Call(form, "RebuildPages");
    }
}
