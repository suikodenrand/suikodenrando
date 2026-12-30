using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private void ShowShufflePresets()
    {
        try
        {
            _advanced?.EndEdit();
            using var picker = CreateShufflePresets();
            switch (picker.ShowDialog(this))
            {
                case DialogResult.OK:
                    RebuildPages();
                    _status.Text = "Preset selected. Review your changes, then choose Apply settings.";
                    break;
                case DialogResult.Yes: ImportPreset(); break;
                case DialogResult.No: ExportPreset(); break;
            }
        }
        catch (Exception error) { ShowError(error); }
    }

    private Form CreateShufflePresets()
    {
        var library = new ShufflePresets(_workspace!);
        var dialog = new Form
        {
            Text = (GameId == "s1" ? "Suikoden I" : "Suikoden II") + "  ·  Shuffle presets",
            Font = Font,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MinimumSize = new Size(790, 510),
            ClientSize = new Size(880, 536),
            MaximizeBox = false,
            MinimizeBox = false,
            Padding = new Padding(16)
        };
        var layout = Grid(2, 4);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        dialog.Controls.Add(layout);
        var heading = TextLabel("Presets in this list keep your seed. Imported files may offer a seed. Existing saves stay unchanged.");
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);

        var list = new DataGridView
        {
            Name = "ShufflePresetList",
            AccessibleName = "Shuffle presets",
            Dock = DockStyle.Fill,
            ReadOnly = true,
            MultiSelect = false,
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AllowUserToResizeColumns = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowTemplate = { Height = 34 },
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ScrollBars = ScrollBars.Vertical,
            ColumnHeadersHeight = 32,
            Margin = new Padding(0, 0, 12, 0)
        };
        list.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Preset", FillWeight = 72, SortMode = DataGridViewColumnSortMode.NotSortable });
        list.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Source", FillWeight = 28, SortMode = DataGridViewColumnSortMode.NotSortable });
        layout.Controls.Add(list, 0, 1);
        var detail = Grid(1, 4);
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = TextLabel("");
        title.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
        title.AutoEllipsis = true;
        title.UseMnemonic = false;
        var description = TextLabel("");
        var summary = TextLabel("");
        var changes = new TextBox
        {
            Name = "PresetChanges",
            AccessibleName = "Changes from current settings",
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };
        detail.Controls.Add(title, 0, 0);
        detail.Controls.Add(description, 0, 1);
        detail.Controls.Add(summary, 0, 2);
        detail.Controls.Add(changes, 0, 3);
        layout.Controls.Add(detail, 1, 1);

        var name = new TextBox { Name = "PresetName", AccessibleName = "New preset name", PlaceholderText = "Name your current settings", MaxLength = 48, Dock = DockStyle.Fill };
        var save = Button("Save as new");
        var update = Button("Update selected");
        var delete = Button("Delete");
        var manage = Grid(1, 2);
        manage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        manage.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
        manage.Padding = new Padding(0, 10, 10, 0);
        manage.Controls.Add(name, 0, 0);
        manage.Controls.Add(Buttons(save, update, delete), 0, 1);
        layout.Controls.Add(manage, 0, 2);
        var status = TextLabel(library.Skipped > 0 ? $"Skipped {library.Skipped} unreadable presets." :
            "Select a preset to see what would change. Choose Use preset to try those settings.");
        status.UseMnemonic = false;
        layout.Controls.Add(status, 1, 2);

        var import = Button("Import file…");
        var export = Button("Export current…");
        import.DialogResult = DialogResult.Yes;
        export.DialogResult = DialogResult.No;
        var cancel = Button("Close");
        cancel.DialogResult = DialogResult.Cancel;
        var use = Button("Use preset");
        var actions = Buttons(cancel, use);
        actions.FlowDirection = FlowDirection.RightToLeft;
        layout.Controls.Add(Buttons(import, export), 0, 3);
        layout.Controls.Add(actions, 1, 3);
        dialog.CancelButton = cancel;
        Palette.Style(dialog);
        use.BackColor = Palette.Emphasis;
        use.ForeColor = Palette.OnAccent;
        title.ForeColor = Palette.Emphasis;

        ShufflePreset? Selected() => list.CurrentRow?.Tag as ShufflePreset;
        bool refreshing = false;
        void SelectPreset()
        {
            if (refreshing || Selected() is not { } item) return;
            title.Text = item.Name;
            description.Text = item.Description;
            summary.Text = library.Summary(item);
            var diff = library.Changes(item).ToArray();
            changes.Text = diff.Length == 0 ? "Matches current settings." :
                $"{diff.Length} settings would change\r\n\r\n" + string.Join("\r\n", diff);
            delete.Enabled = update.Enabled = !item.BuiltIn;
        }
        void RefreshList(ShufflePreset? pick = null)
        {
            refreshing = true;
            list.Rows.Clear();
            int selected = 0;
            foreach (var item in library.Entries)
            {
                int row = list.Rows.Add(item.Name, item.BuiltIn ? "Built-in" : "Mine");
                list.Rows[row].Tag = item;
                if (item == pick) selected = row;
            }
            list.CurrentCell = list.Rows[selected].Cells[0];
            refreshing = false;
            SelectPreset();
        }
        void Attempt(Action action)
        {
            try { action(); }
            catch (Exception e) { status.Text = e.Message; }
        }
        bool Confirm(string message) => MessageBox.Show(dialog, message, dialog.Text, MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        save.Click += (_, _) => Attempt(() =>
        {
            var created = library.Save(name.Text);
            RefreshList(created);
            name.Clear();
            status.Text = "Saved " + created.Name + " in this game's preset list.";
        });
        update.Click += (_, _) => Attempt(() =>
        {
            if (Selected() is { BuiltIn: false } item && Confirm($"Replace “{item.Name}” with the current launcher settings?"))
            {
                RefreshList(library.Save(item.Name, item));
                status.Text = "Updated " + item.Name + ".";
            }
        });
        delete.Click += (_, _) => Attempt(() =>
        {
            if (Selected() is { BuiltIn: false } item && Confirm($"Delete “{item.Name}” from your preset list?"))
            {
                library.Delete(item);
                RefreshList();
                status.Text = "Deleted " + item.Name + ".";
            }
        });
        use.Click += (_, _) => Attempt(() =>
        {
            if (Selected() is not { } item) return;
            library.Stage(item);
            dialog.DialogResult = DialogResult.OK;
        });
        list.CurrentCellChanged += (_, _) => SelectPreset();
        list.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) use.PerformClick(); };
        RefreshList();
        return dialog;
    }
}
