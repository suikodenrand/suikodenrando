using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using StarsOfDestiny.Launcher.Core;

namespace StarsOfDestiny.Launcher;

internal sealed partial class MainForm
{
    private enum ToolPage { Music, Bindings }
    private Form? _editor;
    internal bool Previewing;
    private LauncherColors Palette => LauncherColors.For((LauncherTheme)Math.Max(0, _theme.SelectedIndex));
    private string ThemeFile => Path.Combine(_profilePreferenceDirectory, "appearance.txt");

    private LauncherTheme ReadTheme()
    {
        try
        {
            if (File.Exists(ThemeFile) && Enum.TryParse<LauncherTheme>(File.ReadAllText(ThemeFile), out var value) && Enum.IsDefined(value))
                return value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return LauncherTheme.Stars;
    }

    private void SaveTheme()
    {
        if (Previewing) return;
        try
        {
            Directory.CreateDirectory(_profilePreferenceDirectory);
            File.WriteAllText(ThemeFile, ((LauncherTheme)_theme.SelectedIndex).ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _status.Text = "Theme changed for this session. " + e.Message; }
    }

    private void ApplyTheme()
    {
        var colors = Palette;
        SuspendLayout();
        try
        {
            colors.Style(this);
            colors.Style(_header, true);
            RefreshUpdateButton();
            _launch.BackColor = colors.Emphasis;
            _launch.ForeColor = colors.OnAccent;
            _launch.FlatAppearance.BorderColor = colors.Emphasis;
            _launch.FlatAppearance.MouseOverBackColor = ControlPaint.Light(colors.Emphasis);
            _installation.ForeColor = _status.ForeColor = colors.Muted;
            _tabs.Invalidate();
            RefreshStatus();
        }
        finally { ResumeLayout(true); }
    }

    private void OpenTool(ToolPage page)
    {
        if (_editor != null || _workspace == null || Profile == null) return;
        try
        {
            var profile = Profile;
            Form editor = page switch
            {
                ToolPage.Music => new Music.Manager.MainForm(profile.GameFolder, rememberPreferences: !Previewing, game: profile.Game),
                ToolPage.Bindings => new SaveBindingEditor.App.MainForm(profile.Root, _workspace, _plugins),
                _ => throw new ArgumentOutOfRangeException(nameof(page))
            };
            var shell = Grid(1, 2);
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var bar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 7, 10, 7) };
            var back = Button("‹  Launcher");
            back.Dock = DockStyle.Left;
            back.AutoSize = false;
            back.Width = 118;
            var title = TextLabel(page switch
            {
                ToolPage.Music => "Music Manager 0.1.8   /   Shared music library",
                ToolPage.Bindings => "Save Binding Editor   /   " + profile.GameName + "   /   " + profile.Label,
                _ => throw new ArgumentOutOfRangeException(nameof(page))
            });
            title.Padding = new Padding(16, 0, 0, 0);
            title.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
            bar.Controls.Add(title);
            bar.Controls.Add(back);
            var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            shell.Controls.Add(bar, 0, 0);
            shell.Controls.Add(viewport, 0, 1);
            editor.TopLevel = false;
            editor.FormBorderStyle = FormBorderStyle.None;
            editor.StartPosition = FormStartPosition.Manual;
            editor.Location = Point.Empty;
            var minimum = editor.MinimumSize;
            editor.MinimumSize = Size.Empty;
            void Fit()
            {
                if (editor.IsDisposed) return;
                int width = viewport.ClientSize.Width;
                int height = viewport.ClientSize.Height;
                if (height < minimum.Height) width -= SystemInformation.VerticalScrollBarWidth;
                editor.Size = new Size(Math.Max(minimum.Width, width), Math.Max(minimum.Height, height));
            }
            viewport.Resize += (_, _) => Fit();
            viewport.Controls.Add(editor);
            back.Click += (_, _) => editor.Close();
            _editor = editor;
            var home = Controls[0];
            editor.FormClosed += (_, _) =>
            {
                _editor = null;
                home.Visible = true;
                home.BringToFront();
                Controls.Remove(shell);
                shell.Dispose();
                if (editor is SaveBindingEditor.App.MainForm { PresetStaged: true })
                {
                    RebuildPages();
                    _status.Text = "Preset loaded for review. Choose Apply settings to save the launcher changes.";
                }
                else RefreshStatus();
            };
            Controls.Add(shell);
            shell.BringToFront();
            home.Visible = false;
            Fit();
            Palette.Style(shell);
            Palette.Style(bar, true);
            editor.Show();
            Fit();
        }
        catch (Exception e)
        {
            _editor?.Close();
            ShowError(e);
        }
    }
}
