using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private Control BuildBattle()
    {
        bool openWorld = _workspace!.OpenWorld is not null;
        var unites = CompactCheck(GameId + ".unites", "Enable shuffled-character Unite attacks");
        unites.Enabled = openWorld || SupportsHost(new Version(0, 14, 1));
        if (!unites.Enabled) Tip(unites, SettingTip(GameId + ".unites") + " Requires plug-in 0.14.1 or later.");
        var page = SettingsGrid(2, 1);
        page.Controls.Add(SettingsSection("Shuffled-character Unite attacks", unites, SettingsNote(unites.Enabled
            ? "Unites follow the actual fighters in your party."
            : "Shuffled Unites require plug-in 0.14.1 or later.", 385)), 0, 0);
        page.Controls.Add(SettingsSection("Battle conveniences · Suikoden Fix",
            CompactCheck("fix.RememberBattleSpeed", "Remember battle speed"),
            CompactCheck("fix.RecoverHpAfterBattle", "Restore HP after battles"),
            CompactCheck("fix.RecoverMpAfterBattle", "Restore MP after battles"),
            Number("fix.EncounterRateMultiplier", "Encounter rate multiplier", 0, 100, 1)), 1, 0);
        return page;
    }

    private Control BuildQualityOfLife()
    {
        if (Mode == PlayMode.PluginsOnly) return BuildEquipmentLocks();
        // Size each column independently so one tall group does not push down
        // the next group in a neighboring column.
        var page = SettingsGrid(3, 1);
        var left = SettingsGrid(1, GameId == "s1" ? 2 : 1);
        var middle = SettingsGrid(1, 2);
        var right = SettingsGrid(1, 2);
        page.Controls.Add(left, 0, 0);
        page.Controls.Add(middle, 1, 0);
        page.Controls.Add(right, 2, 0);
        var movement = SettingsGroup("Movement and menus");
        var a = SettingsGrid(1, 7);
        a.Controls.Add(CompactCheck("fix.ToggleDash", "Toggle dash"));
        a.Controls.Add(CompactCheck("fix.DisableDiagonalMovements", "Disable diagonal movement"));
        a.Controls.Add(CompactCheck("fix.StallionBoons", "Stallion's movement benefits"));
        a.Controls.Add(CompactCheck("fix.InstantMessage", "Instant dialogue text"));
        a.Controls.Add(CompactCheck("fix.InstantShop", "Instant shop menus"));
        a.Controls.Add(CompactCheck("fix.SkipSplashscreens", "Skip splash screens"));
        a.Controls.Add(CompactCheck("fix.SkipMovies", "Skip opening movies"));
        movement.Controls.Add(a);
        left.Controls.Add(movement, 0, 0);
        if (GameId == "s1") left.Controls.Add(BuildS1QualityOfLife(), 0, 1);

        var saves = SettingsGroup("Saving and controls");
        var b = SettingsGrid(1, 7);
        b.Controls.Add(Number("fix.SaveAnywhere", "Save Anywhere slot", -1, 99));
        b.Controls.Add(SettingsNote("F1 / Select · −1 off, 0 last, 1–99 fixed slot"));
        string[] counts = Enumerable.Range(16, 99 - 16 + 1)
            .Select(n => n.ToString(CultureInfo.InvariantCulture)).Prepend("-1").ToArray();
        b.Controls.Add(Choice("fix.SaveSlots", "Save slots", counts, value => value == "-1" ? "Game default" : value));
        b.Controls.Add(SettingsNote("16 manual slots by default. Up to 99."));
        b.Controls.Add(CompactCheck("fix.ExitApplication", "Enable exit shortcut"));
        b.Controls.Add(CompactCheck("fix.ResetGame", "Enable title-screen reset shortcut"));
        b.Controls.Add(CompactCheck("fix.PauseGame", "Enable pause shortcut"));
        saves.Controls.Add(b);
        middle.Controls.Add(saves, 0, 0);
        middle.Controls.Add(BuildEquipmentLocks(), 0, 1);

        bool openWorld = _workspace!.OpenWorld is not null;
        var services = SettingsGroup(openWorld ? "Shops and minigames" : "Shops and headquarters");
        var c = SettingsGrid(1, openWorld ? 3 : 7);
        c.Controls.Add(CompactCheck("fix.UncapMoney", "Uncap money"));
        c.Controls.Add(CompactCheck("fix.RareFindsAlwaysInStock", "Keep rare finds in stock"));
        c.Controls.Add(CompactCheck("fix.EasyMinigames", "Easy minigames"));
        if (!openWorld)
        {
            c.Controls.Add(CompactCheck("fix.BetterSanchez", "S1 • Ted and Odessa in Sanchez's menu"));
            c.Controls.Add(CompactCheck("fix.BetterLeona", "S2 • expanded Leona party choices"));
            c.Controls.Add(CompactCheck("fix.MoreTeleportLocations", "S2 • extra visited teleport locations"));
            c.Controls.Add(CompactCheck("fix.InstantRichmondInvestigation", "S2 • instant Richmond investigations"));
        }
        services.Controls.Add(c);
        right.Controls.Add(services, 0, 0);

        var multipliers = SettingsGroup("Battle and reward multipliers");
        var numbers = SettingsGrid(2, 4);
        var fields = new[] { ("PlayerDamageMultiplier", "Hero dmg."), ("MonsterDamageMultiplier", "Enemy dmg."), ("MonsterHealthMultiplier", "Enemy HP") }
            .Concat(openWorld ? new[] { ("LootMultiplier", "Loot") }
                : new[] { ("ExperienceMultiplier", "Experience"), ("MoneyMultiplier", "Potch"), ("LootMultiplier", "Loot") }).ToArray();
        for (int n = 0; n < fields.Length; n++) numbers.Controls.Add(Number("fix." + fields[n].Item1, fields[n].Item2, 0, 100, 1), n % 2, n / 2);
        if (openWorld)
        {
            var rewards = SettingsNote("See Randomization → Battle rewards for XP and Potch.");
            numbers.Controls.Add(rewards, 0, 2);
            numbers.SetColumnSpan(rewards, 2);
        }
        var heroDamage = numbers.GetControlFromPosition(0, 0)!.Controls.OfType<NumericUpDown>().Single();
        var damageWarning = SettingsNote("With Suikoden Fix active, 0× hero damage can make required fights unwinnable. Set Hero dmg. and Enemy dmg. to 1× to restore normal damage.", 385);
        damageWarning.Name = "ZeroDamageWarning";
        damageWarning.Visible = heroDamage.Value == 0;
        heroDamage.ValueChanged += (_, _) => damageWarning.Visible = heroDamage.Value == 0;
        numbers.Controls.Add(damageWarning, 0, 3);
        numbers.SetColumnSpan(damageWarning, 2);
        multipliers.Controls.Add(numbers);
        right.Controls.Add(multipliers, 0, 1);
        return page;
    }

    private Control BuildEquipmentLocks()
    {
        var group = SettingsGroup("Equipment and runes");
        bool shuffle = Mode == PlayMode.Shuffle;
        var settings = SettingsGrid(1, (GameId == "s1" ? 3 : 2) + (shuffle ? 1 : 0));
        settings.Controls.Add(CompactCheck(EquipmentLockOptions.SettingId, "Unlock character equipment and runes"));
        if (shuffle)
        {
            var unlock = CompactCheck(EquipmentLockOptions.UnrestrictedId, "Unlock all gear and rune slots");
            if (GameId == "s2")
                unlock.AccessibleDescription += " In battle, zero affinity gives 100% spell power. Other affinities keep their usual effects.";
            settings.Controls.Add(unlock);
        }
        if (GameId == "s1")
            settings.Controls.Add(CompactCheck(S1ShopEquipmentOptions.SettingId, "Buy and equip gear directly in shops"));
        settings.Controls.Add(SettingsNote(shuffle
            ? "Story runes stay protected."
            : "Equipment compatibility, rune slot rules and story locks still apply."));
        group.Controls.Add(settings);
        return group;
    }

    private static GroupBox SettingsGroup(string title)
    {
        var group = Group(title);
        group.Dock = DockStyle.Top;
        group.AutoSize = true;
        group.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        group.Padding = new Padding(8, 18, 8, 6);
        return group;
    }

    private static TableLayoutPanel SettingsGrid(int columns, int rows, bool equalColumns = true)
    {
        var grid = Grid(columns, rows);
        grid.AutoSize = true;
        grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        for (int column = 0; equalColumns && column < columns; column++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (int row = 0; row < rows; row++)
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return grid;
    }

    private CheckBox CompactCheck(string id, string label)
    {
        var check = Check(id, label);
        check.Margin = new Padding(4, 0, 4, 0);
        return check;
    }

    private static Label SettingsNote(string text, int width = 230) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Muted,
        MaximumSize = new Size(width, 0),
        Margin = new Padding(4, 0, 4, 4)
    };

    private Control BuildS1QualityOfLife()
    {
        if (_workspace!.OpenWorld is not null)
        {
            var inventory = SettingsGroup("Suikoden I inventory");
            var fields = SettingsGrid(1, 3);
            fields.Controls.Add(CompactCheck("s1.SharedBattleItems", "Share active party items in battle"), 0, 0);
            fields.Controls.Add(CompactCheck("s1.OptimizeEquipment", "Show Optimize in the Equipment menu"), 0, 1);
            fields.Controls.Add(SettingsNote("Roc's Warehouse is available from Items."), 0, 2);
            inventory.Controls.Add(fields);
            return inventory;
        }
        bool supported = SupportsHost(new Version(0, 14, 6));
        var group = SettingsGroup("Suikoden I inventory and quick start");
        var grid = SettingsGrid(1, 5);
        var features = new[]
        {
            CompactCheck("s1.WarehouseMenu", "Warehouse in Items after recruiting Roc"),
            CompactCheck("s1.SharedBattleItems", "Share active party items in battle"),
            CompactCheck("s1.OptimizeEquipment", "Show Optimize in the Equipment menu"),
            CompactCheck("s1.MatchViktorStarterLevels", "Level companions to Tir on Viktor skip")
        };
        var toggle = Tip(Button(""), "Turn all four Suikoden I inventory and quick-start conveniences on or off together.");
        void UpdateButton() => toggle.Text = features.Any(check => check.Checked) ? "Disable all four" : "Enable all four";
        for (int i = 0; i < features.Length; i++)
        {
            grid.Controls.Add(features[i], 0, i);
            features[i].CheckedChanged += (_, _) => UpdateButton();
        }
        UpdateButton();
        toggle.Click += (_, _) =>
        {
            bool enable = !features.Any(check => check.Checked);
            foreach (var check in features) check.Checked = enable;
        };
        var actions = SettingsGrid(supported ? 1 : 2, 1);
        actions.Controls.Add(toggle, 0, 0);
        if (!supported) actions.Controls.Add(SettingsNote("Requires plug-in 0.14.6."), 1, 0);
        grid.Controls.Add(actions, 0, 4);
        group.Controls.Add(grid);
        group.Enabled = supported;
        return group;
    }

    private static GroupBox SettingsSection(string title, params Control[] controls)
    {
        var group = SettingsGroup(title);
        var layout = SettingsGrid(1, controls.Length);
        layout.Controls.AddRange(controls);
        group.Controls.Add(layout);
        return group;
    }

    private Control BuildDisplay()
    {
        // Suikoden Fix documents only 0 and 1. Preserve an older value until the player changes it.
        string currentMode = ChoiceValue("fix.Fullscreen");
        string[] modes = currentMode is "2" or "3" ? ["-1", "0", "1", currentMode] : ["-1", "0", "1"];
        var page = SettingsGrid(3, 1);
        page.Controls.Add(SettingsSection("Display · Suikoden Fix",
            Number("fix.FPS", "FPS limit", -1, 360),
            Number("fix.Vsync", "VSync", -1, 1),
            Number("fix.Width", "Resolution width", -1, 16384),
            Number("fix.Height", "Resolution height", -1, 16384),
            Choice("fix.Fullscreen", "Fullscreen mode", modes, value => value switch
            {
                "-1" => "Game default",
                "0" => "Windowed",
                "1" => "Fullscreen",
                _ => $"Existing ({value})"
            }),
            CompactCheck("fix.NoFrameSkip", "Disable frame skipping"),
            SettingsNote("−1 keeps the game default. FPS 0 removes the limit. VSync 0 is off, 1 is on.")), 0, 0);
        page.Controls.Add(SettingsSection("Visual effects",
            CompactCheck("fix.DisableVignette", "Disable vignette"),
            CompactCheck("fix.DisableMaskedVignette", "Disable masked vignette"),
            CompactCheck("fix.DisableDepthOfField", "Disable depth of field"),
            CompactCheck("fix.SmoothSprites", "Smooth sprites"),
            Number("fix.BloomMultiplier", "Bloom multiplier", 0, 10, 1)), 1, 0);
        var audio = SettingsGrid(1, 2);
        audio.Controls.Add(SettingsSection("Sound",
            Number("fix.SpedUpMusic", "Music speed mode", -1, 3),
            Number("fix.SpedUpSoundEffect", "Sound effect speed mode", -1, 1),
            CompactCheck("fix.DisableMessageWindowSound", "Mute message window sound"),
            CompactCheck("fix.DisableStartledSound", "Mute startled sound")), 0, 0);
        audio.Controls.Add(SettingsSection("Game speed",
            Number("fix.SpeedHackFactor", "Speed multiplier", 1, 100)), 0, 1);
        page.Controls.Add(audio, 2, 0);
        return page;
    }

    private Control BuildInterface()
    {
        var page = SettingsGrid(2, 1);
        page.Controls.Add(SettingsSection("Shuffled character names",
            CompactCheck("shared.dialogue", "Use shuffled character names in supported dialogue"),
            SettingsNote("English dialogue replacement uses the active campaign's saved character mapping.", 385)), 0, 0);
        page.Controls.Add(SettingsSection("In-game panel and notifications",
            Choice("shared.view", "Initial F6 panel", new[] { "Full", "Compact", "Hidden" }),
            CompactCheck("fix.DisableAutoSaveNotification", "Hide autosave notification"),
            SettingsNote("F6 cycles Full, Compact and Hidden for this session. The initial view is used again next launch.", 385)), 1, 0);
        return page;
    }
}
