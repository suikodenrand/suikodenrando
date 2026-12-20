using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal enum LauncherTheme { Stars, Classic, Dark }

internal sealed record LauncherColors(Color Base, Color Panel, Color Field, Color Header, Color Text, Color Muted,
    Color Accent, Color Emphasis, Color OnAccent, Color Border, Color Success)
{
    private static Color Rgb(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    internal static LauncherColors For(LauncherTheme theme) => theme switch
    {
        LauncherTheme.Classic => new(Rgb(0xf4f5f7), Rgb(0xf4f5f7), Color.White, Rgb(0x0e2b45), Rgb(0x182633), Rgb(0x545e69),
            Color.White, Rgb(0x0e2b45), Color.White, Rgb(0xb8c4ce), Rgb(0x1e6744)),
        LauncherTheme.Dark => new(Rgb(0x191a1d), Rgb(0x24262a), Rgb(0x31343a), Rgb(0x202226), Rgb(0xf4f5f6), Rgb(0xb9bec7),
            Rgb(0xc5dbff), Rgb(0xb5d1ff), Rgb(0x142033), Rgb(0x44484f), Rgb(0x9cddb8)),
        _ => new(Rgb(0x031338), Rgb(0x0b2148), Rgb(0x152f59), Rgb(0x021031), Rgb(0xf4f7ff), Rgb(0xb8cbe5),
            Rgb(0xffdc34), Rgb(0xffd42b), Rgb(0x021031), Rgb(0x304b75), Rgb(0x89dfc8))
    };

    internal void Style(Control control, bool header = false)
    {
        if (control is DataGridView grid)
        {
            grid.EnableHeadersVisualStyles = false;
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Panel;
            grid.GridColor = Border;
            grid.DefaultCellStyle.BackColor = Field;
            grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = Emphasis;
            grid.DefaultCellStyle.SelectionForeColor = OnAccent;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Panel;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Header;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Accent;
            grid.RowHeadersDefaultCellStyle = grid.ColumnHeadersDefaultCellStyle;
            return;
        }
        if (control is LauncherTabs tabs) { tabs.Palette = this; tabs.Invalidate(); }
        if (control is LauncherCheck check) check.DisabledText = Muted;
        var back = header ? Header : control is Form or TabControl ? Base : Panel;
        bool hint = control is Label && (control.ForeColor == Color.FromArgb(84, 94, 105) || control.Tag as string == "hint");
        if (hint && control.Tag == null) control.Tag = "hint";
        if (control is TextBoxBase or ListBox or ComboBox or NumericUpDown or ListView or TreeView or CheckedListBox)
            back = Field;
        control.BackColor = back;
        control.ForeColor = header ? Accent : hint ? Muted : control is GroupBox ? Emphasis : Text;
        if (control is LinkLabel link)
        {
            link.LinkColor = header ? Color.White : Emphasis;
            link.ActiveLinkColor = Accent;
            link.VisitedLinkColor = link.LinkColor;
        }
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderColor = Border;
            button.BackColor = header ? Header : Field;
            button.ForeColor = header ? Color.White : Text;
            button.FlatAppearance.MouseOverBackColor = header ? Color.FromArgb(42, 68, 103) : Border;
            if (button.Tag as string == "selected-difficulty")
            {
                button.BackColor = button.FlatAppearance.MouseOverBackColor = Emphasis;
                button.ForeColor = OnAccent;
                button.FlatAppearance.BorderColor = Emphasis;
            }
        }
        if (control is ComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.ForeColor = Text;
            combo.BackColor = Field;
        }
        if (control is TextBox text) text.BorderStyle = BorderStyle.FixedSingle;
        if (control is NumericUpDown number) number.BorderStyle = BorderStyle.FixedSingle;
        if (control is TabPage page) page.UseVisualStyleBackColor = false;
        if (control is ListView list) list.BorderStyle = BorderStyle.FixedSingle;
        if (control is GroupBox group) group.FlatStyle = FlatStyle.Flat;
        if (control is LauncherGroup card) card.Edge = Border;
        if (control is NumericUpDown or ComboBox or ListView or TextBoxBase) return;
        foreach (Control child in control.Controls) Style(child, header);
    }

    // Six stars and two crossing paths from the randomizer emblem, drawn at UI scale.
    internal static void DrawMark(Graphics g, Rectangle bounds, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.Left, bounds.Top);
        g.ScaleTransform(bounds.Width / 40f, bounds.Height / 40f);
        using var pen = new Pen(color, 1.5f);
        using var brush = new SolidBrush(color);
        g.DrawEllipse(pen, 1, 1, 38, 38);
        foreach (float x in new[] { 12f, 20f, 28f })
            foreach (float y in new[] { 11.5f, 28.5f })
                g.FillPolygon(brush, new[] { new PointF(x, y - 3), new PointF(x + .9f, y - .9f), new PointF(x + 2.9f, y),
                    new PointF(x + .9f, y + .9f), new PointF(x, y + 3), new PointF(x - .9f, y + .9f), new PointF(x - 2.9f, y), new PointF(x - .9f, y - .9f) });
        foreach (int sign in new[] { -1, 1 })
        {
            int y = 20 + 3 * sign;
            g.DrawBezier(pen, 6, 40 - y, 17, 40 - y - 3 * sign, 23, y + 3 * sign, 33, y);
            g.FillPolygon(brush, new[] { new Point(35, y), new Point(31, y - 2), new Point(31, y + 2) });
        }
        g.Restore(state);
    }
}

// Disabled WinForms labels use etched dark text, unreadable on a dark panel.
// Keep the native disabled glyph, enabled/focus behavior and high contrast mode.
internal sealed class LauncherCheck : CheckBox
{
    internal Color DisabledText = SystemColors.GrayText;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Enabled || SystemInformation.HighContrast || RightToLeft == RightToLeft.Yes ||
            CheckAlign != ContentAlignment.MiddleLeft || Appearance != Appearance.Normal)
        {
            base.OnPaint(e);
            return;
        }
        // ButtonBase can paint opaquely. Erase the previous contents of the
        // invalidated region before drawing our own disabled glyph and text.
        using var background = new SolidBrush(BackColor);
        e.Graphics.FillRectangle(background, e.ClipRectangle);
        var state = Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled :
            System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled;
        var size = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
        CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(0, (Height - size.Height) / 2), state);
        int start = size.Width + 1;
        TextRenderer.DrawText(e.Graphics, Text, Font, Rectangle.FromLTRB(start, 0, Width, Height), DisabledText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }
}

internal sealed class LauncherGroup : GroupBox
{
    internal Color Edge = Color.SlateGray;
    protected override void OnPaint(PaintEventArgs e)
    {
        using var line = new Pen(Edge);
        int y = Font.Height / 2;
        e.Graphics.DrawRectangle(line, 0, y, Width - 1, Height - y - 1);
        var title = Text.Replace("&&", "&", StringComparison.Ordinal);
        var size = TextRenderer.MeasureText(title, Font, Size.Empty, TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, title, Font, new Rectangle(10, 0, size.Width + 8, size.Height), ForeColor,
            BackColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
    }
}

internal sealed class LauncherTabs : TabControl
{
    internal LauncherColors Palette = LauncherColors.For(LauncherTheme.Stars);
    internal LauncherTabs()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Palette.Base);
        using var selected = new SolidBrush(Palette.Panel);
        using var underline = new SolidBrush(Palette.Emphasis);
        for (int i = 0; i < TabCount; i++)
        {
            var bounds = GetTabRect(i);
            bool active = SelectedIndex == i;
            if (active)
            {
                e.Graphics.FillRectangle(selected, bounds);
                e.Graphics.FillRectangle(underline, bounds.Left + 5, bounds.Bottom - 3, bounds.Width - 10, 3);
            }
            TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Font, bounds, active ? Palette.Emphasis : Palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
