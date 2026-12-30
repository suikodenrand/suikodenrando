using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;

namespace SaveBindingEditor.App;

internal sealed partial class ConvertedSaveForm
{
    private readonly CheckBox _heroBase = new() { Name = "UseHeroBaseStats", AutoSize = true, Text = "Use replacement base stats" };
    private readonly CheckBox _heroShuffle = new() { Name = "ShuffleHeroStats", AutoSize = true, Text = "Shuffle protagonist stats (takes priority)" };
    private readonly ComboBox _presets = new()
    {
        Name = "ShufflePreset",
        AccessibleName = "Shuffle preset",
        Dock = DockStyle.Fill,
        DropDownStyle = ComboBoxStyle.DropDownList,
        MaxDropDownItems = 12,
        IntegralHeight = false,
        DropDownHeight = 255
    };
    private readonly CheckBox _stagePreset = new()
    {
        Name = "ReviewPreset",
        Text = "Also load preset in launcher for review",
        AutoSize = true,
        Margin = new Padding(12, 6, 3, 3)
    };
    private readonly TextBox _settings = new()
    {
        Name = "ShuffleReview",
        AccessibleName = "Shuffle settings",
        ReadOnly = true,
        Multiline = true,
        BackColor = Color.White,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill
    };
    private readonly CampaignProfile? _profile;
    private readonly ShufflePresets? _library;
    private readonly bool? _requiredPool;
    private RebuildPreset? _preset;
    private string? _presetError;
    private bool _treasurePaused;
    internal bool PresetStaged { get; private set; }

    private void PopulatePresets()
    {
        _presets.Items.Add("Current Shuffle settings");
        foreach (var entry in _library!.Entries) _presets.Items.Add(entry);
        _presets.SelectedIndexChanged += (_, _) => SelectPreset();
        _stagePreset.CheckedChanged += (_, _) => { ReadSlotLayout(); InvalidatePlan(); };
        void ChangeStats(object? sender, EventArgs args)
        {
            _preset = _preset?.WithHeroStats(_heroBase.Checked, _heroShuffle.Checked);
            InvalidatePlan();
        }
        _heroBase.CheckedChanged += ChangeStats;
        _heroShuffle.CheckedChanged += ChangeStats;
        _presets.SelectedIndex = 0;
    }

    private void SelectPreset()
    {
        var item = _presets.SelectedItem as ShufflePreset;
        _stagePreset.Checked = false;
        _stagePreset.Enabled = item != null;
        _preset = null;
        _presetError = null;
        try { _preset = _library!.ForRebuild(item); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or InvalidOperationException)
        { _presetError = ex.Message; }

        var selected = _preset;
        _heroBase.Checked = selected?.UseHeroBaseStats == true;
        _heroShuffle.Checked = selected?.ShuffleHeroStats == true;
        _heroBase.Enabled = _heroShuffle.Enabled = selected != null;
        var ordinary = _profile!;
        string isolated = ordinary.PermanentDeathProfile().Root;
        if (_preset?.PermanentDeath == true)
            _destination.Text = isolated;
        else if (string.Equals(_destination.Text, isolated, StringComparison.OrdinalIgnoreCase))
            _destination.Text = ordinary.Root;
        _previewTabs.SelectedIndex = 2;
        ReadSlotLayout();
        InvalidatePlan();
    }

    private void DescribeSelection()
    {
        if (_library == null) return;
        var entry = _presets.SelectedItem as ShufflePreset;
        _settings.Text = _presetError ?? (entry == null
            ? "Uses the settings currently shown in the launcher, including changes awaiting Apply settings."
            : entry.Description + Environment.NewLine + _library.Summary(entry));
        _settings.AppendText(Environment.NewLine + "Preview the rebuild to see the effective settings for this save.");
        if (_library.Skipped > 0)
            _settings.AppendText(Environment.NewLine + $"Skipped {_library.Skipped} unreadable presets.");
        if (_previewTabs.SelectedIndex == 2) ShowScope();
    }

    private void ShowSettings(ShuffleSpoilerInput input, string configRoot)
    {
        _treasurePaused = input.Game == 1 && input.ShuffleChests == true &&
            ShuffleSpoilerSource.TreasurePaused(Path.GetDirectoryName(configRoot)!);
        string changes = "";
        if (_presets.SelectedItem is ShufflePreset entry)
        {
            var values = _library!.Changes(entry, _preset).ToArray();
            if (values.Length > 0)
            {
                changes = Environment.NewLine + Environment.NewLine +
                    (_stagePreset.Checked ? "Launcher changes for review" : "Launcher differences left unchanged") +
                    Environment.NewLine + string.Join(Environment.NewLine, values);
            }
        }
        _settings.Text = $"{_presets.Text}   ·   Seed {input.Profile.Seed}" + Environment.NewLine +
            (_treasurePaused ? "Chest rewards are paused in this profile. Apply settings in the launcher to resume them." + Environment.NewLine : "") +
            ShuffleSpoiler.DescribeRebuild(input) + changes;
        _settings.Select(0, 0);
        _settings.ScrollToCaret();
    }

    private void ShowScope()
    {
        _detail.Text = (_preset?.PermanentDeath == true
            ? "Use the separate Permanent Death profile. Loss tracking starts from this copy with no previous losses."
            : "Your story position and opened chests stay as saved. New starting locations only affect new games.") +
            Environment.NewLine + (_stagePreset.Checked
                ? "Review the preset in the launcher after export. Apply settings affects other saves in this profile."
                : "Profile-wide options stay as set in the launcher. They apply to every save in this profile.");
    }

    private void StageSelectedPreset()
    {
        if (!_stagePreset.Checked || _presets.SelectedItem is not ShufflePreset selected) return;
        try
        {
            _library!.Stage(selected, _preset!);
            PresetStaged = true;
        }
        catch (Exception error)
        {
            // Creation already succeeded. Keep its receipt and backup available.
            MessageBox.Show(this, "The save was created. The launcher could not load the preset for review." +
                Environment.NewLine + error.Message, "Launcher settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
