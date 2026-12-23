using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private Label? _difficultyXp;
    private bool _showDifficultySliders;

    private Control BuildEncounterDifficulty(string prefix = "world.")
    {
        bool story = prefix != "world.";
        var page = Grid(1, 2);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var actions = Buttons();
        foreach (var profile in Enum.GetValues<SevenSealsDifficulty>())
        {
            var button = Button(profile == SevenSealsDifficulty.Original ? "Original (Default)" : profile.ToString());
            button.AccessibleName = "Select " + profile + " difficulty";
            if (profile.ToString().Equals(Get(prefix + "Difficulty"), StringComparison.OrdinalIgnoreCase))
            {
                button.Tag = "selected-difficulty";
                button.AccessibleDescription = "Selected for new games";
            }
            button.Click += (_, _) =>
            {
                Set(prefix + "Difficulty", profile.ToString());
                RebuildPages();
            };
            actions.Controls.Add(Tip(button, profile == SevenSealsDifficulty.Custom
                ? "Use your saved variation switches, preset ranges and sliders."
                : story ? "Set the base difficulty. Endgame scaling, shuffles and XP are separate options."
                : $"Supported bosses scale up above party level {OpenWorldOptions.EndgameLevel}. Shuffles and XP options stay unchanged."));
        }
        actions.Controls.Add(Check(prefix + "GraduatedExperience", "Graduated XP ceiling"));
        _difficultyXp = new Label { AutoSize = true, Margin = new Padding(12, 6, 0, 0), Text = ExperienceSummary(prefix) };
        actions.Controls.Add(Tip(_difficultyXp, "Change your XP multiplier under Randomization."));
        bool custom = Get(prefix + "Difficulty").Equals("Custom", StringComparison.OrdinalIgnoreCase);
        if (story && !custom)
        {
            var toggles = SettingsGrid(1, 2);
            var scaling = CompactCheck(prefix + "EndgameBossScaling", "Endgame boss scaling above party level 60");
            scaling.Name = "EndgameBossScaling";
            toggles.Controls.Add(actions, 0, 0);
            toggles.Controls.Add(scaling, 0, 1);
            page.Controls.Add(toggles, 0, 0);
        }
        else page.Controls.Add(actions, 0, 0);
        if (custom)
        {
            page.Controls.Add(BuildDifficultyRanges(prefix), 0, 1);
            return page;
        }

        var overview = SettingsGrid(2, 4);
        var summary = SettingsNote("", 925);
        summary.Name = "DifficultySummary";
        overview.Controls.Add(summary, 0, 0);
        overview.SetColumnSpan(summary, 2);
        if (!Enum.TryParse<SevenSealsDifficulty>(Get(prefix + "Difficulty"), true, out var current) ||
            current is not (SevenSealsDifficulty.Original or SevenSealsDifficulty.Hard or SevenSealsDifficulty.Expert))
            summary.Text = "Choose a difficulty for your next campaign.";
        else
        {
            summary.Text = (current == SevenSealsDifficulty.Original ? "Original (Default)" : current.ToString()) +
                " · New games only. Existing saves keep their rules. HD difficulty is separate. Set shuffling under Randomization.";
            overview.Controls.Add(Description(false), 0, 1);
            overview.Controls.Add(Description(true), 1, 1);
            ExplainRule(2, story ? "Optional endgame boss scaling" : $"Above party level {OpenWorldOptions.EndgameLevel}",
                (story ? "When enabled, supported bosses gain one level per level above a living party median of 60. " :
                    $"Party level is the median of your living active fighters. Supported bosses gain one level for each party level above {OpenWorldOptions.EndgameLevel}. ") +
                $"They start from {OpenWorldOptions.EndgameLevel} or their original level, whichever is higher. " +
                (story ? "At a median of 61, a level 75 boss rises to 76. Scripted exceptions keep their native rules. " :
                "At a median of 61, Hydra rises from 75 to 76. Guardians fight at the median or up to 4 levels higher. ") +
                (story ? "Foes cap at level 99. Physical and magical attack stay unchanged." :
                    "Both cap at level 99. HP, DEX, PROT, SPD and LCK grow with level. STR and MAG stay unchanged."));
        }
        ExplainRule(3, "How the graduated XP ceiling works",
            "Against higher-level enemies, each fighter can earn up to 1,250–2,000 base XP per battle through party level 20. " +
            "Lower-level fighters get extra room to catch up. The ceiling rises from level 21 and ends at 30. Fortune and the XP multiplier apply afterward.");
        page.Controls.Add(overview, 0, 1);
        return page;

        void ExplainRule(int row, string title, string text)
        {
            var group = SettingsGroup(title);
            var explanation = SettingsGrid(1, 1);
            explanation.Controls.Add(SettingsNote(text, 855));
            group.Controls.Add(explanation);
            overview.Controls.Add(group, 0, row);
            overview.SetColumnSpan(group, 2);
        }

        Control Description(bool boss)
        {
            bool wider = _workspace!.GetBoolean(prefix + "WiderStats");
            string regular = !boss && prefix == "s2.story."
                ? ShuffleSpoiler.SecondEnemySummary(current, wider) : "";
            var range = EncounterDifficulty.ProfilePercent(current, boss, wider);
            string percent = range.Minimum == range.Maximum ? $"{range.Minimum}%" : $"{range.Minimum}–{range.Maximum}%";
            var group = SettingsGroup(story ? boss ? "Supported bosses" : "Ordinary enemies" :
                boss ? "Bosses and guardians" : "Ordinary enemies and palace guards");
            var info = SettingsGrid(1, boss ? 3 : 2);
            info.Controls.Add(SettingsNote(boss
                ? story ? "Bosses keep their original levels unless you enable endgame scaling."
                    : $"Bosses keep their original levels through party level {OpenWorldOptions.EndgameLevel}. Guardians scale with your party and the seals collected."
                : regular.Length > 0 ? "Enemies keep the original encounter levels."
                : "Enemies keep the level of the original encounter. Each opponent brings its own STR and MAG, even when shuffled.", 410));
            string stats = $"{percent} of " + (boss ? "level-adjusted boss" : "original enemy") +
                (GameId == "s2" ? " HP and non-attack stats." : " HP, DEX, PROT, SPD and LCK.");
            var description = SettingsNote(stats, 410);
            if (regular.Length > 0)
            {
                // Permanent Death can change on Characters without rebuilding the tabs.
                void RefreshStats() => description.Text = _workspace.GetBoolean(prefix + StoryRandomizerRules.PermanentLossesKey)
                    ? stats : regular;
                RefreshStats();
                page.VisibleChanged += (_, _) => { if (page.Visible) RefreshStats(); };
            }
            info.Controls.Add(description);
            if (boss)
            {
                int maximum = EncounterDifficulty.EndgameBossHpLimit(current);
                string cap = (GameId == "s2" ? Math.Min(32767, maximum) : maximum).ToString("N0", CultureInfo.InvariantCulture);
                var limit = SettingsNote(story ? $"With endgame scaling, {current} allows up to {cap} HP." :
                    $"Above party level {OpenWorldOptions.EndgameLevel}, {current} allows up to {cap} HP.", 410);
                limit.Name = "EndgameBossHp";
                info.Controls.Add(Tip(limit, GameId == "s2"
                    ? "Suikoden II stores combat HP up to 32,767. Use 1× Enemy HP in Suikoden Fix. HD difficulty is separate."
                    : EndgameBossHpTip));
            }
            group.Controls.Add(info);
            return group;
        }
    }

    private Control BuildDifficultyRanges(string prefix)
    {
        bool story = prefix != "world.";
        var page = Grid(2, 4);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (int i = 0; i < 3; i++) page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        void Across(Control control, int row)
        {
            page.Controls.Add(control, 0, row);
            page.SetColumnSpan(control, 2);
        }

        (string Name, EncounterDifficulty Enemies, EncounterDifficulty Bosses, string Help)[] presets =
        [
            ("Relaxed",
                story ? new(false, new(1, 75), new(65, 95), new(-9, 3), new(-35, -5)) : EncounterDifficulty.RelaxedEnemies,
                story ? new(false, new(1, 85), new(70, 95), new(-6, 5), new(-30, -5)) : EncounterDifficulty.RelaxedBosses,
                "Gentler fights leave room for mistakes."),
            ("Standard", EncounterDifficulty.Default(false, story), EncounterDifficulty.Default(true, story),
                "Prepare your party and equipment before tougher fights."),
            ("Challenge",
                story ? new(false, new(1, 99), new(105, 150), new(-2, 12), new(5, 50)) : EncounterDifficulty.ChallengeEnemies,
                story ? new(false, new(1, 99), new(110, 165), new(0, 15), new(10, 65)) : EncounterDifficulty.ChallengeBosses,
                story ? "Tougher rolls for enemies and bosses." : "Tougher rolls. Starting weapon levels stay unshuffled.")
        ];
        const string nearHelp = "Uses regional story difficulty within your limits. Shuffles still apply. HD difficulty stays separate.";
        var actions = Buttons();
        foreach (var preset in presets)
            AddPreset(preset.Name, preset.Enemies, preset.Bosses, preset.Help);
        if (!story) AddPreset("Near Vanilla", EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, nearHelp, near: true);
        var advanced = Tip(new CheckBox
        {
            Name = "AdvancedDifficulty",
            Text = "Advanced tuning",
            AutoSize = true,
            Checked = _showDifficultySliders,
            Margin = new Padding(18, 5, 0, 0)
        }, "Show or hide the level and stat sliders. Switching views keeps every setting.");
        advanced.CheckedChanged += (_, _) => _showDifficultySliders = advanced.Checked;
        actions.Controls.Add(advanced);
        Across(actions, 0);

        var summary = SettingsNote("", 925);
        summary.Name = "DifficultySummary";
        Across(summary, 1);
        var explanation = SettingsNote("", 925);
        Across(explanation, 2);
        void Explain() => explanation.Text = advanced.Checked
            ? "At levels 8, 10 and 16 the living party median is 10. A +2 level offset gives 12. A +5 stat offset gives 105%. Overall limits still apply."
            : "Adaptive scaling follows the middle level of your living fighters. Presets keep the variation switches below. Use Advanced tuning to set your own limits.";
        advanced.CheckedChanged += (_, _) => Explain();
        Explain();
        page.Controls.Add(BuildDifficultySliders(prefix, false, advanced, ShowPreset), 0, 3);
        page.Controls.Add(BuildDifficultySliders(prefix, true, advanced, ShowPreset), 1, 3);
        ShowPreset();
        return page;

        void ShowPreset()
        {
            bool On(string key) => bool.TryParse(Get(prefix + key), out bool value) && value;
            bool near = !story && On("NearVanilla");
            var match = presets.FirstOrDefault(preset => EncounterDifficulty.Settings(false, preset.Enemies)
                .Concat(EncounterDifficulty.Settings(true, preset.Bosses))
                .All(setting => Get(prefix + setting.Key) == setting.Value.ToString(CultureInfo.InvariantCulture)));
            string name = near ? "Near Vanilla" : match.Name ?? "Custom";
            bool edited = near && match.Enemies != EncounterDifficulty.Enemies || match.Enemies is not null &&
                (On("EnemyAdaptive") != match.Enemies.Adaptive || On("BossAdaptive") != match.Bosses.Adaptive);
            string help = near ? nearHelp : match.Help ?? "Your own level and stat limits are in use.";
            summary.Text = (!story && name != "Custom" ? "Custom · " : "") + name + (edited ? " (modified)" : "") + " · " + help +
                (story ? " New games only. Presets leave variation switches unchanged." : " New games only.");
            if (!story) _refreshChallengeWeapon?.Invoke();
        }

        void AddPreset(string name, EncounterDifficulty enemies, EncounterDifficulty bosses, string help, bool near = false)
        {
            var button = Button(name);
            button.AccessibleName = "Apply " + name + " difficulty preset";
            button.Click += (_, _) =>
            {
                if (!story) _workspace!.SetBoolean("world.NearVanilla", near);
                StageDifficulty(prefix, boss: false, enemies);
                StageDifficulty(prefix, boss: true, bosses);
                RebuildPages();
            };
            actions.Controls.Add(Tip(button, help + " Sets level, stat and adaptive controls for a new campaign."));
        }
    }

    private string ExperienceSummary(string prefix) => "Presets keep " + Get(prefix + "ExperienceMultiplier") + "× XP";

    private void StageDifficulty(string prefix, bool boss, EncounterDifficulty difficulty)
    {
        _workspace!.SetBoolean(prefix + EncounterDifficulty.AdaptiveKey(boss), difficulty.Adaptive);
        foreach (var (key, value, _, _) in EncounterDifficulty.Settings(boss, difficulty))
            _workspace.Set(prefix + key, value.ToString(CultureInfo.InvariantCulture));
    }

    private Control BuildDifficultySliders(string prefix, bool boss, CheckBox advanced, Action showPreset)
    {
        bool story = prefix != "world.";
        string groupName = boss ? "Bosses" : "Ordinary enemies";
        var group = SettingsGroup(groupName);
        // The group already reserves space for its title. Leave all eight
        // rows their full height at the smallest supported window size.
        group.Padding = new Padding(8, 6, 8, 3);
        group.Margin = new Padding(0, 0, 8, 0);
        var pane = SettingsGrid(1, 4);
        var adaptive = CompactCheck(prefix + EncounterDifficulty.AdaptiveKey(boss), boss ? "Adapt bosses" : "Adapt enemies");
        var vary = CompactCheck(prefix + (boss ? "ShuffleBossStats" : "ShuffleEnemyStats"),
            boss ? "Vary boss levels and stats" : "Vary enemy levels and stats");
        var switches = Buttons();
        switches.Controls.Add(vary);
        switches.Controls.Add(adaptive);
        pane.Controls.Add(switches, 0, 0);
        var example = SettingsNote("", 417);
        example.Name = boss ? "BossExample" : "EnemyExample";
        example.Margin = new Padding(4, 2, 4, 2);
        pane.Controls.Add(example, 0, 1);
        var details = SettingsNote("", 417);
        pane.Controls.Add(details, 0, 2);
        var sliders = Grid(3, 8);
        sliders.AutoSize = true;
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));
        pane.Controls.Add(sliders, 0, 3);
        string note = story
            ? "Levels stay near the original encounter when possible. 100% keeps the original stats."
            : boss ? "Guardians always use boss limits and scale with seals collected. The final Hydra follows the variation switch."
            : "Palace guards use enemy limits. All foes keep their original STR and MAG.";
        group.Controls.Add(pane);

        string[] names = ["Lowest level", "Highest level", "Lowest stats", "Highest stats",
            "Level vs. median · min", "Level vs. median · max", "Adaptive stats · min", "Adaptive stats · max"];
        var settings = EncounterDifficulty.Settings(boss, EncounterDifficulty.Default(boss, story)).ToArray();
        var tracks = new TrackBar[names.Length];
        static string Offset(int n) => n.ToString("+0;-0;0", CultureInfo.InvariantCulture);
        for (int index = 0; index < names.Length; index++)
        {
            int row = index;
            int peer = row ^ 1;
            var setting = settings[row];
            string id = prefix + setting.Key;
            string ValueLabel(int value) => row switch
            {
                2 or 3 => value.ToString(CultureInfo.InvariantCulture) + "%",
                >= 6 => (100 + value).ToString(CultureInfo.InvariantCulture) + "%",
                >= 4 => Offset(value),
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
                Margin = new Padding(3, 1, 3, 1)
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
                RefreshGroup();
                showPreset();
            };
            sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            sliders.Controls.Add(label, 0, row);
            sliders.Controls.Add(track, 1, row);
            sliders.Controls.Add(value, 2, row);
        }
        advanced.CheckedChanged += (_, _) => RefreshGroup();
        vary.CheckedChanged += (_, _) => RefreshGroup();
        adaptive.CheckedChanged += (_, _) => { RefreshGroup(); showPreset(); };
        RefreshGroup();
        return group;

        void RefreshGroup()
        {
            bool guardians = !story && boss && !vary.Checked;
            bool active = vary.Checked || guardians;
            group.Text = groupName + (guardians ? " · guardians only" : active ? " · active" : " · inactive");
            // Keep labels readable in dark themes and let players stage their
            // preferred adaptive switch even while the entire group is inactive.
            for (int row = 0; row < tracks.Length; row++)
                tracks[row].Enabled = active && (row < 4 || adaptive.Checked);
            sliders.Visible = advanced.Checked;
            details.Visible = !advanced.Checked;

            EncounterRange Values(int row) => new(tracks[row].Value, tracks[row + 1].Value);
            if (Enumerable.Range(0, 4).Any(i => Values(i * 2).Minimum > Values(i * 2).Maximum))
            {
                example.Text = "Check your limits in Advanced tuning. Minimums cannot exceed maximums.";
                details.Text = "";
                return;
            }
            var rules = new EncounterDifficulty(adaptive.Checked, Values(0), Values(2), Values(4), Values(6));
            static string Range(EncounterRange range) => $"{range.Minimum}–{range.Maximum}";
            example.Text = !active ? "Variation is off. Turn it on to use this preset."
                : adaptive.Checked ? $"At median 10 · Levels {Range(rules.LevelsFor(10))} · Stats {Range(rules.StatsFor(10))}%"
                : story ? "Levels stay near the original fight, within your limits."
                : "Levels follow the region or seal progress, within your limits.";
            details.Text = note;
        }
    }
}
