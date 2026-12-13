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
    }
}
