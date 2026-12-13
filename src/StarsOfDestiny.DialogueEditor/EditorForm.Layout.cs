using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Dialogue;
using StarsOfDestiny.Launcher;

namespace StarsOfDestiny.DialogueEditor;

internal sealed partial class EditorForm
{
    private static Label Caption(string text, Color color, float size = 9.5f, bool bold = false) => new()
    {
        Text = text,
        ForeColor = color,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        UseMnemonic = false,
        Dock = DockStyle.Fill,
        Margin = Padding.Empty
    };

    private static Button ActionButton(string title, bool primary = false)
    {
        var button = new Button
        {
            Text = title,
            AutoSize = false,
            UseVisualStyleBackColor = false,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            BackColor = primary ? Colors.Accent : Colors.Field,
            ForeColor = primary ? Colors.OnAccent : Colors.Text,
            Cursor = Cursors.Hand,
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0)
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 232, 120) : Colors.Border;
        return button;
    }

    private static TableLayoutPanel Grid(Color back, int[] columns, int[] rows)
    {
        var grid = new TableLayoutPanel
        {
            ColumnCount = columns.Length,
            RowCount = rows.Length,
            Margin = Padding.Empty,
            Dock = DockStyle.Fill,
            BackColor = back,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        };
        foreach (int width in columns)
            grid.ColumnStyles.Add(width > 0 ? new ColumnStyle(SizeType.Absolute, width) : new ColumnStyle(SizeType.Percent, -width));
        foreach (int height in rows)
            grid.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.Percent, -height));
        return grid;
    }

    private void BuildLayout()
    {
        var surface = Grid(Colors.Base, [-100], [74, 40, -100, 42]);
        Controls.Add(surface);
        var header = Grid(Colors.Header, [64, -100, 88, 88, 142], [-100]);
        header.Padding = new Padding(20, 15, 20, 15);
        var emblem = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        emblem.Paint += (_, e) => LauncherColors.DrawMark(e.Graphics,
            new Rectangle(0, 0, emblem.Height, emblem.Height), Colors.Accent);
        header.Controls.Add(emblem, 0, 0);
        var title = Grid(Colors.Header, [-100], [17, -100]);
        title.Controls.Add(Caption("SUIKODEN I    /    OPEN WORLD", Colors.Accent, 8.5f, true), 0, 0);
        title.Controls.Add(Caption("Dialogue editor", Colors.Text, 16, true), 0, 1);
        header.Controls.Add(title, 1, 0);
        var import = ActionButton("Import");
        var export = ActionButton("Export");
        import.Click += (_, _) => Import();
        export.Click += (_, _) => Export();
        _save.Name = "Save";
        _reset.Name = "Reset";
        _tips.SetToolTip(import, "Merge customized lines from another JSON file into this draft.");
        _tips.SetToolTip(export, "Save a separate JSON copy of all customized lines, including unsaved edits.");
        _tips.SetToolTip(_save, "Save the Open World profile (Ctrl+S). Relaunch the game to apply changes.");
        _tips.SetToolTip(_reset, "Use the built-in dialogue for this entry.");
        header.Controls.Add(import, 2, 0);
        header.Controls.Add(export, 3, 0);
        header.Controls.Add(_save, 4, 0);
        surface.Controls.Add(header, 0, 0);

        string[] labels = OpenWorldDialogue.Entries.Select(e => e.Category).Distinct().Prepend("All dialogue").ToArray();
        var tabs = Grid(Colors.Header, Enumerable.Repeat(-1, labels.Length).ToArray(), [-100]);
        tabs.Padding = new Padding(16, 0, 16, 0);
        for (int i = 0; i < labels.Length; i++)
        {
            var tab = ActionButton(labels[i]);
            tab.Name = labels[i];
            tab.Tag = i == 0 ? null : labels[i];
            tab.Margin = Padding.Empty;
            tab.AutoEllipsis = true;
            tab.Click += (_, _) => SelectCategory((string?)tab.Tag);
            tabs.Controls.Add(tab, i, 0);
        }
        _categories.Controls.Add(tabs);
        surface.Controls.Add(_categories, 0, 1);
        var body = Grid(Colors.Base, [-29, -71], [-100]);
        body.Padding = new Padding(16, 16, 16, 0);
        body.Controls.Add(Navigation(), 0, 0);
        body.Controls.Add(Workspace(), 1, 0);
        surface.Controls.Add(body, 0, 2);

        var footer = Grid(Colors.Base, [-100, 320], [-100]);
        footer.Padding = new Padding(20, 0, 20, 0);
        var path = Caption(_session.FileName, Colors.Muted, 9);
        _tips.SetToolTip(path, _session.FileName);
        footer.Controls.Add(path, 0, 0);
        _status.TextAlign = ContentAlignment.MiddleRight;
        footer.Controls.Add(_status, 1, 0);
        surface.Controls.Add(footer, 0, 3);
    }

    private TableLayoutPanel Navigation()
    {
        var panel = Grid(Colors.Panel, [-100], [38, 34, -100]);
        panel.Padding = new Padding(14);
        panel.Margin = new Padding(0, 0, 8, 0);
        var search = Grid(Colors.Field, [46, -100], [-100]);
        search.Margin = new Padding(0, 0, 0, 6);
        search.Padding = new Padding(8, 0, 8, 0);
        search.Controls.Add(Caption("Find", Colors.Muted, 9, true), 0, 0);
        _search.Dock = DockStyle.Fill;
        _search.BackColor = Colors.Field;
        _search.ForeColor = Colors.Text;
        _search.Margin = new Padding(0, 6, 0, 0);
        _search.BorderStyle = BorderStyle.None;
        _tips.SetToolTip(_search, "Find an entry (Ctrl+F). Press Enter to edit the first match.");
        search.Controls.Add(_search, 1, 0);
        panel.Controls.Add(search, 0, 0);
        _custom.ForeColor = Colors.Muted;
        _custom.Margin = new Padding(1, 2, 0, 4);
        panel.Controls.Add(_custom, 0, 1);
        _list.IntegralHeight = false;
        _list.BackColor = Colors.Panel;
        _list.ForeColor = Colors.Text;
        _list.BorderStyle = BorderStyle.None;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = 48;
        _list.DpiChangedAfterParent += (_, _) => _list.ItemHeight = _list.LogicalToDeviceUnits(48);
        _list.Margin = Padding.Empty;
        _list.Dock = DockStyle.Fill;
        _list.DrawItem += DrawEntry;
        panel.Controls.Add(_list, 0, 2);
        return panel;
    }

    private void DrawEntry(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count || _list.Items[e.Index] is not DialogueEntry entry) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color color = selected ? Colors.Accent : Colors.Text;
        using var back = new SolidBrush(selected ? Colors.Field : Colors.Panel);
        var rect = e.Bounds;
        e.Graphics.FillRectangle(back, rect);
        int indent = LogicalToDeviceUnits(10);
        if (selected)
        {
            using var bar = new SolidBrush(Colors.Accent);
            e.Graphics.FillRectangle(bar, rect.Left, rect.Top, LogicalToDeviceUnits(3), rect.Height);
        }
        if (_session.IsCustom(entry))
        {
            using var dot = new SolidBrush(_session.Error(entry) == null ? Colors.Success : ErrorColor);
            int size = LogicalToDeviceUnits(8);
            e.Graphics.FillEllipse(dot, rect.Right - size - indent, rect.Top + (rect.Height - size) / 2, size, size);
        }
        rect.X += indent;
        rect.Width -= 4 * indent;
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        rect.Height /= 2;
        rect.Y += LogicalToDeviceUnits(2);
        TextRenderer.DrawText(e.Graphics, entry.Name, e.Font, rect, color, flags);
        rect.Y += rect.Height - LogicalToDeviceUnits(4);
        TextRenderer.DrawText(e.Graphics, entry.Category, _group.Font, rect, Colors.Muted, flags);
        e.DrawFocusRectangle();
    }

    private TableLayoutPanel Workspace()
    {
        var work = Grid(Colors.Panel, [-100], [55, 45, -100, 46, 46, 86, 36]);
        work.Padding = new Padding(24, 17, 24, 8);
        work.Margin = new Padding(8, 0, 0, 0);
        var heading = Grid(Colors.Panel, [-100, 155], [21, -100]);
        heading.Controls.Add(_group, 0, 0);
        heading.Controls.Add(_title, 0, 1);
        _reset.Margin = new Padding(4, 10, 0, 10);
        heading.Controls.Add(_reset, 1, 0);
        heading.SetRowSpan(_reset, 2);
        work.Controls.Add(heading, 0, 0);
        work.Controls.Add(_hint, 0, 1);
        var pad = Grid(Colors.Field, [-100], [-100]);
        pad.Padding = new Padding(13, 12, 8, 6);
        _input.Font = new Font("Segoe UI", 12);
        _input.Margin = Padding.Empty;
        _input.BackColor = Colors.Field;
        _input.ForeColor = Colors.Text;
        _input.Dock = DockStyle.Fill;
        pad.Controls.Add(_input, 0, 0);
        work.Controls.Add(pad, 0, 2);
        var tools = Grid(Colors.Panel, [-100, 152], [-100]);
        _limit.Name = "Guidance";
        _pageBreak.Name = "PageBreak";
        _pageBreak.Margin = new Padding(4, 7, 0, 7);
        _tips.SetToolTip(_pageBreak, "Insert a blank line at the cursor to start the next page (Ctrl+Enter).");
        tools.Controls.Add(_limit, 0, 0);
        tools.Controls.Add(_pageBreak, 1, 0);
        work.Controls.Add(tools, 0, 3);
        var pager = Grid(Colors.Panel, [-100, 89, 126, 68], [-100]);
        _previous.Name = "PreviousPage";
        _previous.AccessibleName = "Previous page";
        _next.Name = "NextPage";
        _next.AccessibleName = "Next page";
        _pageNumber.Name = "PageNumber";
        _pageNumber.TextAlign = ContentAlignment.MiddleCenter;
        _previous.Margin = _next.Margin = new Padding(0, 6, 0, 8);
        _previous.Paint += DrawUnavailablePage;
        _next.Paint += DrawUnavailablePage;
        _tips.SetToolTip(_previous, "Preview the previous page (Alt+Left).");
        _tips.SetToolTip(_next, "Preview the next page (Alt+Right).");
        pager.Controls.Add(_previewLabel, 0, 0);
        pager.Controls.Add(_previous, 1, 0);
        pager.Controls.Add(_pageNumber, 2, 0);
        pager.Controls.Add(_next, 3, 0);
        work.Controls.Add(pager, 0, 4);
        var box = Grid(Colors.Header, [-100], [-100]);
        box.Padding = new Padding(17, 10, 17, 10);
        box.Paint += (_, e) =>
        {
            using var edge = new Pen(Colors.Border, 2);
            e.Graphics.DrawRectangle(edge, 1, 1, box.Width - 2, box.Height - 2);
        };
        box.Controls.Add(_preview, 0, 0);
        work.Controls.Add(box, 0, 5);
        var help = new LinkLabel
        {
            Text = "How dialogue works",
            LinkColor = Colors.Muted,
            ActiveLinkColor = Colors.Accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };
        help.LinkClicked += (_, _) => MessageBox.Show(this,
            "Choose the character you see after shuffling. The game adds the speaker’s name. " +
            "Each invitation follows that character across seeds and locations.\n\n" +
            "Dialogue wraps automatically. Press Enter for a new line. Use Ctrl+Enter or leave a blank line to start a fresh page. " +
            "Select Previous or Next, or press Alt+Left or Alt+Right to preview pages. Recruitment choices appear after the last page.\n\n" +
            "Keep any required words in braces. The preview uses sample values. Some messages may wrap differently with the in-game font. " +
            "A green dot marks a custom line. A red dot marks a line that needs attention.\n\n" +
            "Ctrl+F finds an entry. Ctrl+S saves all changes. Relaunch the game to load them. " +
            "Export makes a separate copy of your custom lines. Import merges them into your draft.",
            "Open World dialogue", MessageBoxButtons.OK, MessageBoxIcon.Information);
        work.Controls.Add(help, 0, 6);
        return work;
    }

    // WinForms draws disabled text in black on this dark theme.
    private static void DrawUnavailablePage(object? sender, PaintEventArgs e)
    {
        if (sender is not Button { Enabled: false } button) return;
        e.Graphics.Clear(Colors.Panel);
        TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle,
            Color.FromArgb(143, 162, 191), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
