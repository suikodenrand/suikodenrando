using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    // Render the app's own forms for layout verification without desktop capture or config writes.
    internal void RenderPreviews(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            Size original = Size;
            foreach (string folder in new[] { "", "Minimum" })
            {
                Directory.CreateDirectory(Path.Combine(directory, folder));
                Size = folder.Length == 0 ? original : MinimumSize;
                for (int index = 0; index < _tabs.TabPages.Count; index++)
                {
                    _tabs.SelectedIndex = index;
                    string name = string.Join("-", _tabs.TabPages[index].Text.Split(Path.GetInvalidFileNameChars().Concat(new[] { ' ', '&' }).ToArray(), StringSplitOptions.RemoveEmptyEntries));
                    Capture(Path.Combine(folder, index + "-" + name));
                    if (_tabs.TabPages[index].Controls.Find("AdvancedDifficulty", true).SingleOrDefault() is CheckBox tuning)
                    {
                        tuning.Checked = true;
                        Capture(Path.Combine(folder, index + "-" + name + "-Advanced"));
                        tuning.Checked = false;
                    }
                }
            }
            Size = original;
            _tabs.SelectedIndex = 0;
            foreach (var theme in Enum.GetValues<LauncherTheme>())
            {
                _theme.SelectedIndex = (int)theme;
                Capture("Theme-" + theme);
            }
            _theme.SelectedIndex = (int)LauncherTheme.Stars;
            foreach (var page in Enum.GetValues<ToolPage>())
            {
                if (page == ToolPage.Bindings && !_bindingButton.Enabled) continue;
                OpenTool(page);
                Application.DoEvents();
                if (_editor == null || !_editor.Visible) throw new InvalidOperationException(page + " did not open.");
                Capture("Editor-" + page);
                _editor.Close();
                if (_editor != null) throw new InvalidOperationException(page + " did not close.");
            }

            void Capture(string name)
            {
                PerformLayout();
                Refresh();
                using var image = new Bitmap(Width, Height);
                DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
                // WM_PRINT can omit standard combo text. Owner-drawn controls already paint their selection.
                using (var graphics = Graphics.FromImage(image)) DrawComboText(graphics, this);
                image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
            }
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(directory, "render-error.txt"), error.ToString()); }
        finally { Close(); }
    }

    private void DrawComboText(Graphics graphics, Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible) continue;
            if (child is ComboBox { DrawMode: DrawMode.Normal, SelectedItem: not null } combo)
            {
                Point origin = combo.PointToScreen(Point.Empty);
                var clip = graphics.Save();
                for (Control? ancestor = combo.Parent; ancestor != null; ancestor = ancestor.Parent)
                {
                    var rect = ancestor.RectangleToScreen(ancestor.ClientRectangle);
                    rect.Offset(-Left, -Top);
                    graphics.IntersectClip(rect);
                }
                using var background = new SolidBrush(combo.Enabled ? combo.BackColor : SystemColors.Control);
                graphics.FillRectangle(background, origin.X - Left + 1, origin.Y - Top + 1,
                    combo.Width - SystemInformation.VerticalScrollBarWidth - 2, combo.Height - 2);
                var bounds = new Rectangle(origin.X - Left + 3, origin.Y - Top + 2,
                    combo.Width - SystemInformation.VerticalScrollBarWidth - 6, combo.Height - 4);
                TextRenderer.DrawText(graphics, combo.GetItemText(combo.SelectedItem), combo.Font, bounds,
                    combo.Enabled ? combo.ForeColor : SystemColors.GrayText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                graphics.Restore(clip);
            }
            DrawComboText(graphics, child);
        }
    }
}
