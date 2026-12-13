using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private System.Action? _refreshChallengeWeapon;

    private Control BuildOpenWorld()
    {
        var page = SettingsGrid(1, 2);
        var intro = Grid(4, 1);
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var travel = Check("world.ProgressiveTravel", "Start on foot and unlock vehicles with key items");
        travel.Anchor = AnchorStyles.Left;
        intro.Controls.Add(travel, 0, 0);
        string mapHelp = SettingTip("world.AirshipMap");
        intro.Controls.Add(Tip(new Label { Text = "Airship map", AutoSize = true, Anchor = AnchorStyles.Left }, mapHelp), 1, 0);
        var map = new AppComboBox
        {
            AccessibleName = "Airship map",
            Width = 170,
            Anchor = AnchorStyles.Left,
            AccessibleDescription = mapHelp
        };
        map.Items.AddRange(new[] { "Original overworld", "Continuous world", "Continuous (sharper)" });
        bool continuous = string.Equals(Get("world.AirshipMap"), nameof(AirshipMap.Continuous), System.StringComparison.OrdinalIgnoreCase);
        bool sharper = bool.TryParse(Get("world.SharpContinuousMap"), out bool value) && value;
        map.SelectedIndex = continuous ? (sharper ? 2 : 1) : 0;
        map.SelectedIndexChanged += (_, _) =>
        {
            Set("world.AirshipMap", map.SelectedIndex > 0 ? nameof(AirshipMap.Continuous) : nameof(AirshipMap.Original));
            if (map.SelectedIndex > 0) Set("world.SharpContinuousMap", map.SelectedIndex == 2 ? "true" : "false");
        };
        intro.Controls.Add(map, 2, 0);
        var preview = Button("Generate spoiler");
        preview.AccessibleDescription = "Save and open a spoiler for the seed and options shown here.";
        preview.Click += (_, _) =>
        {
            if (_workspace?.OpenWorld is null) return;
            try
            {
                _advanced?.EndEdit();
                string report = _workspace.GenerateOpenWorldSpoiler();
                _status.Text = "Seed spoiler saved to " + report;
                OpenPath(report);
            }
            catch (System.Exception error) { ShowError(error); }
        };
        var folder = Tip(Button("Spoiler folder"), "Open the folder containing saved spoiler reports for this profile.");
        folder.Click += (_, _) =>
        {
            if (_workspace?.OpenWorld is not { } profile) return;
            if (System.IO.Directory.Exists(profile.SpoilerDirectory)) OpenPath(profile.SpoilerDirectory);
            else _status.Text = "Generate a spoiler or start an Open World game to create your first report.";
        };
        intro.Controls.Add(Buttons(preview, folder), 3, 0);
        page.Controls.Add(intro, 0, 0);

        var party = SettingsGroup("Recruitment and party");
        var recruits = SettingsGrid(1, 5);
        var shuffled = Check("world.ShuffleRecruits", "Shuffle fighter identities at recruitment sites");
        shuffled.Margin = new Padding(3, 1, 3, 1);
        recruits.Controls.Add(shuffled);
        static string PartyHelp(string mode) => mode switch
        {

            "Nuzlocke" => "After a wipe, Tir returns alone with 1 HP. Continue appears if Tir fell and no recruits survive.",
            _ => "Use Mathiu's Party menu on the overworld or in save-point areas."
        };
        var partyHelp = SettingsNote(PartyHelp(Get("world.RecruitmentMode")), 620);
        foreach (var (mode, label) in new[] { ("Roster", "Keep a roster and change your party"), ("Nuzlocke", "Keep a roster with permanent losses") })
        {
            var radio = new RadioButton { Text = label, AutoSize = true, Checked = Get("world.RecruitmentMode") == mode, Margin = new Padding(3, 1, 3, 1) };
            radio.CheckedChanged += (_, _) =>
            {
                if (!radio.Checked) return;
                partyHelp.Text = PartyHelp(mode);
                Set("world.RecruitmentMode", mode);
            };
            Tip(radio, mode == "Nuzlocke"
                ? "Manage a reserve roster, but fallen recruits are lost permanently. " + PartyHelp(mode)
                : "Keep recruited fighters in reserve and swap the active party. " + PartyHelp(mode));
            recruits.Controls.Add(radio);
        }
        recruits.Controls.Add(partyHelp);
        party.Controls.Add(recruits);
        page.Controls.Add(party, 0, 1);

        return page;
    }

    private Control BuildRandomization(bool openWorld)
    {
        string prefix = openWorld ? "world." : GameId + ".story.";
        var page = SettingsGrid(2, 1);
        var left = SettingsGrid(1, 2);
        var right = SettingsGrid(1, 2);
        left.Controls.Add(BuildEncounterOptions(prefix), 0, 0);
        left.Controls.Add(BuildShopOptions(prefix, openWorld), 0, 1);
        right.Controls.Add(BuildRecruitOptions(prefix), 0, 0);
        right.Controls.Add(BuildRewards(prefix), 0, 1);
        page.Controls.Add(left, 0, 0);
        page.Controls.Add(right, 1, 0);
        return page;
    }

    private Control BuildRecruitOptions(string prefix)
    {
        var loadout = SettingsGroup("Recruit randomization");
        bool sevenSeals = prefix == "world." && _workspace?.OpenWorld is { IsLiberation: false };
        var recruitChoices = SettingsGrid(2, sevenSeals ? 4 : 3);
        recruitChoices.Controls.Add(Check(prefix + "ShuffleRecruitRunes", "Starting runes"), 0, 0);
        recruitChoices.Controls.Add(Check(prefix + "ShuffleRecruitEquipment", "Starting equipment"), 1, 0);
        recruitChoices.Controls.Add(Check(prefix + "ShuffleRecruitItems", "Starting items"), 0, 1);
        recruitChoices.Controls.Add(Check(prefix + "ShuffleRecruitStats", "Starting stats"), 1, 1);
        string weaponKey = prefix + "ShuffleRecruitWeaponLevels";
        var weapons = Check(weaponKey, "Starting weapon levels");
        recruitChoices.Controls.Add(weapons, 0, 2);
        if (sevenSeals)
        {
            var notice = SettingsNote("Challenge keeps starting weapon levels off. Blacksmith upgrades still work.", 410);
            recruitChoices.Controls.Add(notice, 0, 3);
            recruitChoices.SetColumnSpan(notice, 2);
            _refreshChallengeWeapon = () =>
            {
                bool locked = _workspace!.ChallengeWeaponLock;
                notice.Visible = locked;
                weapons.Enabled = !locked;
                weapons.FlatStyle = locked ? FlatStyle.System : FlatStyle.Standard;
                // A view refresh must not overwrite the previous non-Challenge preference.
                bool loading = _loading;
                _loading = true;
                try { weapons.Checked = bool.TryParse(Get(weaponKey), out bool value) && value; }
                finally { _loading = loading; }
            };
            _refreshChallengeWeapon();
        }
        if (prefix == "world.")
        {
            var levels = Check("world.MatchRecruitLevelsToTir", "Join at Tir's level");
            recruitChoices.Controls.Add(levels, 1, 2);
        }
        loadout.Controls.Add(recruitChoices);
        return loadout;
    }

    private Control BuildEncounterOptions(string prefix)
    {
        var battles = SettingsGroup("Battles");
        bool difficultyOnOwnPage = Mode is PlayMode.Shuffle or PlayMode.OpenWorld;
        bool variety = prefix == "world." && _workspace?.OpenWorld?.IsLiberation == false;
        var combat = SettingsGrid(2, (difficultyOnOwnPage ? 2 : 3) + (variety ? 1 : 0));
        combat.Controls.Add(Check(prefix + "ShuffleEnemies", "Shuffle regular enemies"), 0, 0);
        combat.Controls.Add(Check(prefix + "ShuffleBosses", "Shuffle bosses"), 1, 0);
        if (!difficultyOnOwnPage)
        {
            combat.Controls.Add(Check(prefix + "ShuffleEnemyStats", prefix == "world." ? "Vary enemy levels and stats" : "Randomize enemy stats"), 0, 1);
            combat.Controls.Add(Check(prefix + "ShuffleBossStats", prefix == "world." ? "Vary boss levels and stats" : "Randomize boss stats"), 1, 1);
        }
        int dropsRow = difficultyOnOwnPage ? 1 : 2;
        combat.Controls.Add(Check(prefix + "ShuffleEnemyDrops", "Shuffle enemy drops"), 0, dropsRow);
        combat.Controls.Add(Check(prefix + "ShuffleDropRarity", "Shuffle drop rarity"), 1, dropsRow);
        if (variety)
        {
            var expanded = Check("world.ExpandedBossPool", "Expanded boss pool");
            combat.Controls.Add(expanded, 0, dropsRow + 1);
        }
        battles.Controls.Add(combat);
        return battles;
    }

    private Control BuildShopOptions(string prefix, bool openWorld)
    {
        var shops = SettingsGroup("Shops and treasure");
        var stock = SettingsGrid(1, openWorld ? 6 : 5);
        foreach (var (key, label) in new[] { (prefix + "ShuffleItemShops", "Shuffle item shop stock"),
            (prefix + "ShuffleEquipmentShops", "Shuffle equipment shop stock"), (prefix + "ShufflePrices", "Randomize shop prices") })
            AddOption(key, label);
        AddOption(GameId + ".chests", "Shuffle treasure chests");
        if (openWorld) AddOption("world.GasparInKaku", "Play Chinchirorin with Gaspar in Kaku");
        stock.Controls.Add(SettingsNote("Chest shuffle applies to new campaigns. Existing saves keep their chest policy.", 385));
        shops.Controls.Add(stock);
        return shops;

        void AddOption(string key, string label)
        {
            var box = Check(key, label);
            box.Margin = new Padding(3, 1, 3, 1);
            stock.Controls.Add(box);
        }
    }

    private Control BuildRewards(string prefix)
    {
        var leveling = SettingsGroup("Battle rewards");
        var rewards = SettingsGrid(2, 3, equalColumns: false);
        rewards.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rewards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var choices = Enumerable.Range(1, 4).Select(n => new KeyValuePair<string, string>(n.ToString(CultureInfo.InvariantCulture), n + "×")).ToArray();
        foreach (var (key, label) in new[] { (prefix + "ExperienceMultiplier", "Experience"), (prefix + "PotchMultiplier", "Potch") })
        {
            string help = SettingTip(key) + (prefix == "world." ? "" : " At 1x, Suikoden Fix can supply the multiplier.");
            rewards.Controls.Add(Tip(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, help));
            var multiplier = new AppComboBox { Dock = DockStyle.Top, DisplayMember = "Value", AccessibleName = "Battle " + label.ToLowerInvariant() + " multiplier" };
            multiplier.Items.AddRange(choices.Cast<object>().ToArray());
            multiplier.SelectedItem = choices.FirstOrDefault(c => c.Key == Get(key));
            multiplier.SelectedIndexChanged += (_, _) =>
            {
                if (multiplier.SelectedItem is not KeyValuePair<string, string> value) return;
                Set(key, value.Key);
                if (key == "world.ExperienceMultiplier" && _difficultyXp is { IsDisposed: false })
                    _difficultyXp.Text = ExperienceSummary();
            };
            rewards.Controls.Add(Tip(multiplier, help));
        }
        if (_workspace!.OpenWorld?.IsLiberation == false)
        {
            var note = SettingsNote("The Difficulty tab controls the early XP ceiling. Fortune and the multiplier apply afterward.", 385);
            rewards.Controls.Add(note, 0, 2);
            rewards.SetColumnSpan(note, 2);
        }
        else if (_workspace.OpenWorld is null)
        {
            var note = SettingsNote("At 1×, Suikoden Fix can set the multiplier. Choose 2×, 3× or 4× for a campaign multiplier.", 385);
            rewards.Controls.Add(note, 0, 2);
            rewards.SetColumnSpan(note, 2);
        }
        leveling.Controls.Add(rewards);
        return leveling;
    }
}
