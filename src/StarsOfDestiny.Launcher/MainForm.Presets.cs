using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private void RefreshAdvancedValues()
    {
        if (_advanced is null || _workspace is null) return;
        foreach (DataGridViewRow row in _advanced.Rows)
        {
            var field = ((string File, string Section, string Key))row.Tag!;
            var definition = SettingsCatalog.Find(field.File, field.Section, field.Key);
            row.Cells[3].Value = definition is null ? _workspace.Documents[field.File].Get(field.Section, field.Key) : _workspace.Get(definition.Id);
            if (definition?.Id == "world.ShuffleRecruitWeaponLevels") row.Cells[3].ReadOnly = _workspace.ChallengeWeaponLock;
        }
    }

    private Control BuildAdvanced()
    {
        var page = Grid(1, 2);
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bool openWorld = _workspace!.OpenWorld is not null;
        bool OnDifficultyTab(string section, string key)
        {
            if (!openWorld || _workspace.OpenWorld!.IsLiberation || !section.Equals("OpenWorld", StringComparison.OrdinalIgnoreCase))
                return false;
            if (key.Equals("RecruitmentMode", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("NearVanilla", StringComparison.OrdinalIgnoreCase)) return true;
            return !_workspace.CustomDifficulty && (key.StartsWith("Enemy", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("Boss", StringComparison.OrdinalIgnoreCase) || key.Equals("ShuffleEnemyStats", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("ShuffleBossStats", StringComparison.OrdinalIgnoreCase));
        }
        page.Controls.Add(Note(openWorld ? "Edit Open World and Suikoden Fix settings here. Apply settings to save your changes."
            : "Edit config values below; changes are applied only when you save. Comments are preserved. The legacy chest master switch is managed automatically so saved chest policies remain active."), 0, 0);
        _advanced = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false,
            ShowCellToolTips = true,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            BackgroundColor = System.Drawing.Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        _advanced.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Config", ReadOnly = true, FillWeight = 30 });
        _advanced.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Section", ReadOnly = true, FillWeight = 18 });
        _advanced.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Setting", ReadOnly = true, FillWeight = 30 });
        _advanced.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", FillWeight = 22 });
        foreach (var document in _workspace.Documents)
        {
            if (_workspace.Campaign is { } campaign && document.Key == (campaign.Game == 1 ? SettingsCatalog.S2File : SettingsCatalog.S1File)) continue;
            bool Visible(string section, string key) => !SettingsCatalog.IsRetiredSetting(document.Key, section, key) && !string.IsNullOrWhiteSpace(section) && !string.IsNullOrWhiteSpace(key) &&
                (Mode == PlayMode.Shuffle || !key.Equals(EquipmentLockOptions.UnrestrictedKey, StringComparison.OrdinalIgnoreCase)) &&
                section.IndexOfAny(['[', ']', '=']) < 0 && key.IndexOfAny(['[', ']', '=']) < 0 && !((section.Equals("Shuffle", StringComparison.OrdinalIgnoreCase)
                    && (key.Equals("Mode", StringComparison.OrdinalIgnoreCase) || key.Equals("Companions", StringComparison.OrdinalIgnoreCase))) ||
                (section == "StoryRandomizer" && key == "PermanentRosterLosses") ||
                OnDifficultyTab(section, key)) && (openWorld
                ? SettingsCatalog.IsOpenWorldSetting(document.Key, section, key, _workspace.OpenWorld!.IsLiberation)
                : document.Key != SettingsCatalog.S1File || (section is not ("OpenWorld" or "Tracker")
                    && !(section.Equals("Treasure", StringComparison.OrdinalIgnoreCase) && key.Equals("Enabled", StringComparison.OrdinalIgnoreCase))));
            var descriptions = document.Value.Descriptions();
            var values = document.Value.Entries().Where(entry => Visible(entry.Section, entry.Key))
                .ToDictionary(entry => (entry.Section, entry.Key), entry => entry.Value);
            foreach (var definition in SettingsCatalog.All.Where(definition => definition.FileName == document.Key && Visible(definition.Section, definition.Key)))
                values[(definition.Section, definition.Key)] = _workspace.Get(definition.Id);
            foreach (var entry in values.OrderBy(pair => pair.Key.Section, StringComparer.Ordinal).ThenBy(pair => pair.Key.Key, StringComparer.Ordinal))
            {
                int index = _advanced.Rows.Add(document.Key.Replace("agilen.", "", StringComparison.Ordinal).Replace(".cfg", "", StringComparison.Ordinal),
                    entry.Key.Section, entry.Key.Key, entry.Value);
                var row = _advanced.Rows[index];
                row.Tag = (document.Key, entry.Key.Section, entry.Key.Key);
                descriptions.TryGetValue(entry.Key, out string? nativeHelp);
                string help = AdvancedTip(entry.Key.Key,
                    SettingsCatalog.Find(document.Key, entry.Key.Section, entry.Key.Key, StringComparison.OrdinalIgnoreCase), nativeHelp);
                foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = help;
            }
        }
        _advanced.CellEndEdit += (_, e) =>
        {
            if (e.RowIndex < 0 || _loading) return;
            var row = _advanced.Rows[e.RowIndex];
            var field = ((string File, string Section, string Key))row.Tag!;
            var definition = SettingsCatalog.Find(field.File, field.Section, field.Key);
            string value = row.Cells[3].Value?.ToString() ?? "";
            if (definition is null) _workspace.Documents[field.File].Set(field.Section, field.Key, value);
            else _workspace.StageValue(definition, value);
            if (openWorld && field.Section == "OpenWorld") RefreshAdvancedValues();
            _status.Text = "Advanced settings changed. Apply settings to save them.";
            RefreshStatus();
        };
        page.Controls.Add(_advanced, 0, 1);
        return page;
    }

    internal static (string Json, string FileName)? ChoosePresetExport(SettingsWorkspace workspace,
        Func<TaskDialogPage, TaskDialogButton> choose)
    {
        var share = new TaskDialogCommandLinkButton("Share without seed", "Each player keeps their own seed.");
        var seeded = new TaskDialogCommandLinkButton("Share with seed", "Anyone with the file can see and use your seed.");
        var copy = new TaskDialogCommandLinkButton("Private settings copy",
            "Keep this file private. It may contain seeds, comments and extra settings.");
        var choice = choose(new TaskDialogPage
        {
            Caption = "Save settings",
            Heading = "What would you like to save?",
            Text = "Shared presets include only settings the launcher recognizes for this game and mode. Saved games stay separate.",
            Buttons = { share, seeded, copy, TaskDialogButton.Cancel },
            DefaultButton = share,
            AllowCancel = true
        });
        if (choice == share) return (workspace.ExportPreset(), "StarsOfDestiny-settings.json");
        if (choice == seeded) return (workspace.ExportPreset(includeSeed: true), "StarsOfDestiny-settings-with-seed.json");
        if (choice == copy) return (workspace.ExportConfiguration(), "StarsOfDestiny-private-settings.json");
        return null;
    }

    internal static bool TryStagePreset(SettingsWorkspace workspace, string json, Func<TaskDialogPage, TaskDialogButton> choose)
    {
        bool useSeed = false;
        if (workspace.PresetContainsSeed(json))
        {
            var keep = new TaskDialogCommandLinkButton("Keep current seed", "Load the other settings only.");
            var use = new TaskDialogCommandLinkButton("Use file seed", "Replace your current seed for the next new game.");
            var choice = choose(new TaskDialogPage
            {
                Caption = "Load settings",
                Heading = "This file includes a seed for this game.",
                Text = "You can review the settings before applying them. Existing saves stay unchanged.",
                Buttons = { keep, use, TaskDialogButton.Cancel },
                DefaultButton = keep,
                AllowCancel = true
            });
            if (choice != keep && choice != use) return false;
            useSeed = choice == use;
        }
        workspace.StagePreset(json, useSeed);
        return true;
    }

    private void ExportPreset()
    {
        if (_workspace is null) return;
        try
        {
            _advanced?.EndEdit();
            var errors = _workspace.Validate();
            if (errors.Count != 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
            if (ChoosePresetExport(_workspace, page => TaskDialog.ShowDialog(this, page)) is not { } export) return;
            using var dialog = new SaveFileDialog { Filter = "Stars of Destiny settings (*.json)|*.json", FileName = export.FileName };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            File.WriteAllText(dialog.FileName, export.Json);
            _status.Text = "Settings saved to " + dialog.FileName;
        }
        catch (Exception error) { ShowError(error); }
    }

    private void ImportPreset()
    {
        if (_workspace is null) return;
        using var dialog = new OpenFileDialog { Filter = "Stars of Destiny settings (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 1024 * 1024) throw new InvalidDataException("The settings preset is too large.");
            string json = File.ReadAllText(dialog.FileName);
            if (!TryStagePreset(_workspace, json, page => TaskDialog.ShowDialog(this, page))) return;
            RebuildPages();
            _status.Text = "Review your changes, then choose Apply settings. Existing saves stay unchanged.";
        }
        catch (Exception error) { ShowError(error); }
    }
}
