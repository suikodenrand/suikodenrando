using System;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private Control BuildVariety(string prefix)
    {
        var page = SettingsGrid(2, 3);
        var intro = SettingsNote("New games only. Enable any required shuffles on Randomization. Hover for details.", 840);
        page.Controls.Add(intro, 0, 0);
        page.SetColumnSpan(intro, 2);
        Group("Recruits", 0, 1,
            ("ShuffleRecruitGrowth", "Shuffle growth rates", null),
            ("IndependentRecruitStats", "Roll each starting stat", "ShuffleRecruitStats"),
            ("ExpandedRecruitItems", "Wider starting item pool", "ShuffleRecruitItems"));
        Group("Encounters", 1, 1,
            ("MixedFormations", "Mix formation types", "ShuffleEnemies"),
            ("MoreBosses", "More boss opponents", "ShuffleBosses"),
            ("WiderStats", "Wider difficulty ranges", "Difficulty"));
        Group("Stronger variants", 0, 2,
            ("EnemyVariants", "Enemy variants", null),
            ("BossVariants", "Boss variants", null),
            ("VariantAbilities", "Variant Abilities", "Variants"));
        var guide = SettingsGroup("Spotting tougher opponents");
        var notes = SettingsGrid(1, 3);
        notes.Controls.Add(SettingsNote("Amber veteran · +25% HP and XP, +50% potch.", 390));
        notes.Controls.Add(SettingsNote("Violet elite · +50% HP and XP, double potch.", 390));
        notes.Controls.Add(SettingsNote("Both improve rare drops. Names show abilities and colors show rank.", 390));
        guide.Controls.Add(notes);
        page.Controls.Add(guide, 1, 2);
        return page;

        void Group(string name, int column, int row, params (string Key, string Label, string? Needs)[] options)
        {
            var section = SettingsGroup(name);
            var fields = SettingsGrid(1, row == 2 ? 4 : options.Length * 2);
            int i = 0;
            CheckBox? enemies = null, bosses = null;
            foreach (var (key, text, needs) in options)
            {
                if (prefix == "world." && key == "MoreBosses") continue; // Existing Expanded boss pool on Randomization.
                var box = CompactCheck(prefix + key, text);
                box.Name = key;
                if (key == "EnemyVariants") enemies = box;
                if (key == "BossVariants") bosses = box;
                if (needs == "Variants")
                {
                    enemies!.CheckedChanged += (_, _) => Refresh();
                    bosses!.CheckedChanged += (_, _) => Refresh();
                }
                void Refresh()
                {
                    box.Enabled = needs switch
                    {
                        null => true,
                        "Variants" => enemies!.Checked || bosses!.Checked,
                        "ShuffleRecruitStats" when prefix != "world." && bool.TryParse(Get(prefix + "ShuffleHeroStats"), out bool hero) && hero => true,
                        "Difficulty" => !Get(prefix + needs).Equals("Custom", StringComparison.OrdinalIgnoreCase),
                        _ => bool.TryParse(Get(prefix + needs), out bool on) && on
                    };
                    box.Text = box.Enabled ? text : text + " (inactive)";
                }
                Refresh();
                page.VisibleChanged += (_, _) => { if (page.Visible) Refresh(); };
                if (key == "WiderStats") box.CheckedChanged += (_, _) => { if (!_loading) RebuildPages(); };
                fields.Controls.Add(box, 0, i++);
                if (key is "EnemyVariants" or "BossVariants") continue;
                fields.Controls.Add(SettingsNote(key switch
                {
                    "ShuffleRecruitGrowth" => "Shuffle stat gains when leveling up.",
                    "IndependentRecruitStats" => prefix == "world." ? "Enable Starting stats to roll attributes separately." : "Use with Starting stats or Shuffle protagonist stats.",
                    "ExpandedRecruitItems" => "Enable Starting items to add more supplies.",
                    "MixedFormations" => "Shuffle regular enemies in groups of the same size.",
                    "MoreBosses" => GameId == "s2" ? "Golden Wolf swaps only with Harpy or Pest Rat." : "Add Shell Venus and Sonya to Shuffle bosses.",
                    "WiderStats" => "Original becomes 85–115%. Custom is unchanged.",
                    _ => "One ability per variant. Early areas limit damage."
                }, 370), 0, i++);
            }
            section.Controls.Add(fields);
            page.Controls.Add(section, column, row);
        }
    }
}
