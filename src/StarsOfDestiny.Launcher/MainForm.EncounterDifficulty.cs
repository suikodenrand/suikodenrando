using SuikodenRandomizer.Core.Discovery;
using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private Control BuildEncounterDifficulty(string prefix = "world.")
    {
        bool story = prefix != "world.";
        var page = Grid(2, 3);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var note = Note(story
            ? "For new Shuffle games. Enable level and stat variation below. Levels stay near the original encounter level within your bounds. Adaptive bounds follow the median living active fighter."
            : "For new Seven Seals games. Enable level and stat variation below. Adaptive levels follow the median of living active fighters. The solo Furball stays at training strength.");
        note.Height = 36;
        page.Controls.Add(note, 0, 0);
        page.SetColumnSpan(note, 2);
        page.Controls.Add(BuildDifficultySliders(prefix, boss: false), 0, 1);
        page.Controls.Add(BuildDifficultySliders(prefix, boss: true), 1, 1);
        var actions = Buttons(
            Preset("Relaxed",
                story ? new(false, new(1, 75), new(65, 95), new(-9, 3), new(-35, -5)) : new(true, new(1, 45), new(65, 110), new(-10, 3), new(-30, 10)),
                story ? new(false, new(1, 85), new(70, 95), new(-6, 5), new(-30, -5)) : new(true, new(8, 60), new(65, 125), new(-6, 6), new(-25, 20))),
            Preset("Standard (Default)", EncounterDifficulty.Default(false, story), EncounterDifficulty.Default(true, story)),
            Preset("Challenge",
                story ? new(false, new(1, 99), new(105, 150), new(-2, 12), new(5, 50)) : new(true, new(1, 99), new(75, 180), new(-3, 15), new(-10, 55)),
                story ? new(false, new(1, 99), new(110, 165), new(0, 15), new(10, 65)) : new(true, new(16, 99), new(85, 200), new(0, 18), new(0, 65))));
        page.Controls.Add(actions, 0, 2);
        page.SetColumnSpan(actions, 2);
        return page;

        Button Preset(string name, EncounterDifficulty enemies, EncounterDifficulty bosses)
        {
            var button = Button(name);
            button.AccessibleName = "Apply " + name + " difficulty preset";
            button.Click += (_, _) =>
            {
                StageDifficulty(prefix, boss: false, enemies);
                StageDifficulty(prefix, boss: true, bosses);
                RebuildPages();
            };
            return Tip(button, name switch
            {
                "Relaxed" => "Stage gentler enemy and boss limits for a new campaign.",
                "Challenge" => "Stage wider, tougher enemy and boss limits for a new campaign.",
                _ => "Restore the standard enemy and boss limits for this mode."
            });
        }
    }

    private void StageDifficulty(string prefix, bool boss, EncounterDifficulty difficulty)
    {
        _workspace!.SetBoolean(prefix + EncounterDifficulty.AdaptiveKey(boss), difficulty.Adaptive);
        foreach (var (key, value, _, _) in EncounterDifficulty.Settings(boss, difficulty))
            _workspace.Set(prefix + key, value.ToString(CultureInfo.InvariantCulture));
    }

    private Control BuildDifficultySliders(string prefix, bool boss)
    {
        bool story = prefix != "world.";
        string groupName = boss ? (story ? "Bosses" : "Bosses, seal guardians and final boss") : "Ordinary enemies";
        var group = Group(groupName);
        group.Padding = new Padding(12, 20, 12, 5);
        var sliders = Grid(3, 9);
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));
        var adaptive = CompactCheck(prefix + EncounterDifficulty.AdaptiveKey(boss), boss ? "Adapt bosses" : "Adapt enemies");
        var vary = CompactCheck(prefix + (boss ? "ShuffleBossStats" : "ShuffleEnemyStats"),
            boss ? "Vary boss levels and stats" : "Vary enemy levels and stats");
        var switches = SettingsGrid(1, 2);
        switches.Controls.Add(vary);
        switches.Controls.Add(adaptive);
        sliders.Controls.Add(switches, 0, 0);
        sliders.SetColumnSpan(switches, 3);
        sliders.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        string[] names = ["Minimum level", "Maximum level", "Minimum stats", "Maximum stats",
            "Level lower offset", "Level upper offset", "Stat lower offset", "Stat upper offset"];
        var settings = EncounterDifficulty.Settings(boss, EncounterDifficulty.Default(boss, story)).ToArray();
        var tracks = new TrackBar[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            int row = index;
            int peer = row ^ 1;
            var setting = settings[row];
            string id = prefix + setting.Key;
            string ValueLabel(int value) => row switch
            {
                2 or 3 => value.ToString(CultureInfo.InvariantCulture) + "%",
                >= 4 => value.ToString("+0;-0;0", CultureInfo.InvariantCulture) + (row >= 6 ? " pp" : ""),
                _ => value.ToString(CultureInfo.InvariantCulture)
            };
            var track = tracks[row] = new TrackBar
            {
                Name = setting.Key,
                AccessibleName = groupName + " " + names[row],
                Minimum = setting.Minimum,
                Maximum = setting.Maximum,
                Value = int.TryParse(Get(id), NumberStyles.Integer, CultureInfo.InvariantCulture, out int initial)
                    ? Math.Clamp(initial, setting.Minimum, setting.Maximum) : setting.Value,
                TickStyle = TickStyle.None,
                Dock = DockStyle.Fill,
                AutoSize = false,
                Height = 22,
                Margin = new Padding(3, 1, 3, 1),
                Enabled = row < 4 || adaptive.Checked
            };
            string help = SettingTip(id);
            Tip(track, help);
            var label = Tip(new Label { Text = names[row], AutoSize = true, Anchor = AnchorStyles.Left }, help);
            var value = Tip(new Label { Text = ValueLabel(track.Value), AutoSize = true, Anchor = AnchorStyles.Left }, help);
            track.ValueChanged += (_, _) =>
            {
                if (row < peer ? tracks[peer].Value < track.Value : tracks[peer].Value > track.Value)
                    tracks[peer].Value = track.Value;
                value.Text = ValueLabel(track.Value);
                Set(id, track.Value.ToString(CultureInfo.InvariantCulture));
            };
            if (row >= 4) adaptive.CheckedChanged += (_, _) => track.Enabled = adaptive.Checked;
            sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            sliders.Controls.Add(label, 0, row + 1);
            sliders.Controls.Add(track, 1, row + 1);
            sliders.Controls.Add(value, 2, row + 1);
        }
        group.Controls.Add(sliders);
        return group;
    }
}
