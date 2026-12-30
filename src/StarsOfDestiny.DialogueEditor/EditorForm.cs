using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using StarsOfDestiny.Dialogue;
using StarsOfDestiny.Launcher;

namespace StarsOfDestiny.DialogueEditor;

internal sealed partial class EditorForm : Form
{
    private static readonly LauncherColors Colors = LauncherColors.For(LauncherTheme.Stars);
    private static readonly Color ErrorColor = Color.FromArgb(255, 158, 153);
    private readonly DialogueSession _session;
    private readonly TextBox _search = new() { Name = "Search", PlaceholderText = "Find a name or message", AccessibleName = "Find dialogue" };
    private string? _category;
    private readonly Panel _categories = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Colors.Header };
    private readonly CheckBox _custom = new() { Text = "Customized only", AutoSize = true, Name = "CustomOnly" };
    private readonly ListBox _list = new() { Name = "Entries", AccessibleName = "Dialogue entries", DisplayMember = nameof(DialogueEntry.Name) };
    private readonly RichTextBox _input = new()
    {
        Name = "Dialogue",
        AccessibleName = "Dialogue text",
        DetectUrls = false,
        Multiline = true,
        WordWrap = true,
        ScrollBars = RichTextBoxScrollBars.Vertical,
        BorderStyle = BorderStyle.None,
        MaxLength = int.MaxValue
    };
    private readonly Label _group = Caption("", Colors.Accent);
    private readonly Label _title = Caption("", Colors.Text, 20, true);
    private readonly Label _hint = Caption("", Colors.Muted, 10);
    private readonly Label _limit = Caption("", Colors.Muted);
    private readonly Label _previewLabel = Caption("PREVIEW", Colors.Accent, 9, true);
    private readonly Button _pageBreak = ActionButton("Insert page break");
    private readonly Button _previous = ActionButton("Previous");
    private readonly Button _next = ActionButton("Next");
    private readonly Label _pageNumber = Caption("", Colors.Text);
    private IReadOnlyList<string> _pages = [""];
    private int _page;
    private DialogueEntry? _shown;
    private readonly RichTextBox _preview = new()
    {
        Name = "Preview",
        AccessibleName = "Dialogue preview",
        Multiline = true,
        ReadOnly = true,
        BackColor = Colors.Header,
        ForeColor = Colors.Text,
        Font = new Font("Segoe UI", 12.5f),
        DetectUrls = false,
        ScrollBars = RichTextBoxScrollBars.Vertical,
        BorderStyle = BorderStyle.None,
        Dock = DockStyle.Fill,
        Margin = Padding.Empty
    };
    private readonly Label _status = Caption("", Colors.Muted);
    private readonly Button _save = ActionButton("Save changes", true);
    private readonly Button _reset = ActionButton("Restore default");
    private readonly ToolTip _tips = new() { AutoPopDelay = 12000 };
    private bool _loading;
    private DialogueEntry? Selected => _list.SelectedItem as DialogueEntry;

    internal EditorForm(DialogueSession session)
    {
        _session = session;
        Text = Program.Title;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ForeColor = Colors.Text;
        BackColor = Colors.Base;
        ClientSize = new Size(1030, 684);
        MinimumSize = new Size(860, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BuildLayout();

        _search.TextChanged += (_, _) => Rebuild();
        // Let the player finish editing even if a change removes the matching phrase.
        _search.Enter += (_, _) => { if (_search.TextLength > 0) Rebuild(); };
        _custom.CheckedChanged += (_, _) => Rebuild();
        _list.SelectedIndexChanged += (_, _) => ShowEntry();
        _list.DoubleClick += (_, _) => _input.Focus();
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down) { _list.Focus(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Enter) { _input.Focus(); e.SuppressKeyPress = true; }
        };
        _input.TextChanged += (_, _) =>
        {
            if (_loading || Selected is not { } entry) return;
            _session.Update(entry, _input.Text);
            RefreshDraft(followCaret: true);
        };
        _input.SelectionChanged += (_, _) =>
        {
            if (!_loading && _input.Focused && _pages.Count > 1 && Selected is { } entry)
                FollowCaret(entry, _session.TextFor(entry));
        };
        _pageBreak.Click += (_, _) => InsertPageBreak();
        _previous.Click += (_, _) => ShowPage(_page - 1);
        _next.Click += (_, _) => ShowPage(_page + 1);
        _reset.Click += (_, _) =>
        {
            if (Selected is not { } entry) return;
            _session.Reset(entry);
            Rebuild();
        };
        _save.Click += (_, _) => SaveChanges();
        SelectCategory(null);
    }

    private void SelectCategory(string? category)
    {
        _category = category;
        foreach (Button button in _categories.Controls[0].Controls)
        {
            bool active = _category == (string?)button.Tag;
            button.BackColor = active ? Colors.Panel : Colors.Header;
            button.ForeColor = active ? Colors.Accent : Colors.Muted;
        }
        Rebuild();
    }

    private void Rebuild(DialogueEntry? focus = null)
    {
        if (_loading) return;
        focus ??= Selected;
        _loading = true;
        _list.BeginUpdate();
        try
        {
            var items = _session.Filter(_search.Text, _category, _custom.Checked).ToArray();
            _list.Items.Clear();
            _list.Items.AddRange(items);
            if (items.Length > 0)
                _list.SelectedIndex = Math.Max(0, Array.IndexOf(items, focus));
        }
        finally { _list.EndUpdate(); _loading = false; }
        ShowEntry();
    }

    private void ShowEntry()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            var entry = Selected;
            _group.Text = entry?.Category.ToUpperInvariant() ?? "FILTERS";
            _title.Text = entry?.Name ?? "No matching dialogue";
            _hint.Text = entry?.Hint ?? "Try another name or phrase, choose All dialogue or clear Customized only.";
            _input.Enabled = entry != null;
            string text = entry == null ? "" : _session.TextFor(entry);
            if (_shown != entry || _input.Text != text)
            {
                _shown = entry;
                _page = 0;
                _input.Text = text;
                _input.Select(0, 0);
                _input.ClearUndo();
            }
            _tips.SetToolTip(_title, entry?.Key);
        }
        finally { _loading = false; }
        RefreshDraft();
    }

    private void RefreshDraft(bool followCaret = false)
    {
        _reset.Visible = Selected is { } active && _session.IsCustom(active);
        _list.Invalidate();
        int changed = _session.ChangedCount;
        _save.Enabled = changed != 0;
        Text = (changed == 0 ? "" : "* ") + Program.Title;
        _status.Text = $"{_session.CustomCount} customized   •   " + (changed == 0 ? "Up to date" : $"{changed} unsaved");
        _status.ForeColor = changed == 0 ? Colors.Muted : Colors.Accent;
        bool paged = Selected is { } current && OpenWorldDialogue.IsPaged(current.Key);
        _pageBreak.Visible = _previous.Visible = _next.Visible = _pageNumber.Visible = paged;
        if (Selected is not { } entry)
        {
            _previewLabel.Text = "PREVIEW";
            _pages = [""];
            _preview.Text = _limit.Text = "";
            return;
        }
        string draft = _session.TextFor(entry);
        string? error = _session.Error(entry);
        _limit.ForeColor = error == null ? Colors.Muted : ErrorColor;
        _limit.Text = error ?? (paged ? "Enter for a line   •   Ctrl+Enter for a new page" :
            $"{draft.Length} / {OpenWorldDialogue.MaxColumns(entry.Key)} characters   •   One line");
        _tips.SetToolTip(_limit, _limit.Text);
        _previewLabel.Text = entry.Key.StartsWith("recruit.", StringComparison.Ordinal) ? "PREVIEW    /    " + entry.Name : "PREVIEW";
        _pages = paged ? OpenWorldDialogue.PreviewPages(entry.Key, draft) :
            [entry.Key.StartsWith("joined.", StringComparison.Ordinal) ? entry.Name + " " + draft : draft];
        if (followCaret && _pages.Count > 1) FollowCaret(entry, draft);
        else ShowPage(_page);
    }

    private void FollowCaret(DialogueEntry entry, string draft)
    {
        // Include the complete word at the caret. A partial word can still fit
        // on the preceding page, and a partial placeholder has a different width.
        int end = Math.Min(_input.SelectionStart, draft.Length);
        while (end < draft.Length && !char.IsWhiteSpace(draft[end])) end++;
        ShowPage(end == draft.Length ? _pages.Count - 1 : OpenWorldDialogue.PreviewPages(entry.Key, draft[..end]).Count - 1);
    }

    private void ShowPage(int index)
    {
        _page = Math.Clamp(index, 0, _pages.Count - 1);
        _previous.Enabled = _page > 0;
        _next.Enabled = _page + 1 < _pages.Count;
        _pageNumber.Text = $"Page {_page + 1} of {_pages.Count}";
        if (_preview.Text != _pages[_page])
        {
            _preview.Text = _pages[_page];
            _preview.Select(0, 0);
            _preview.ScrollToCaret();
        }
    }

    private void InsertPageBreak()
    {
        if (Selected is not { } entry || !OpenWorldDialogue.IsPaged(entry.Key)) return;
        string draft = _input.Text;
        int position = _input.SelectionStart;
        int length = _input.SelectionLength;
        int left = position, right = position;
        while (left > 0 && draft[left - 1] == '\n') left--;
        while (right < draft.Length && draft[right] == '\n') right++;
        int needed = Math.Max(0, 2 - (right - left));
        // Add only missing separators. Never overwrite a selected punchline.
        _input.Focus();
        if (needed > 0)
        {
            _input.Select(position, 0);
            _input.SelectedText = new string('\n', needed);
        }
        _input.Select((length == 0 ? right : position) + needed, length);
        _input.ScrollToCaret();
    }

    private bool ValidateDraft()
    {
        if (_session.FirstInvalid is not { } invalid) return true;
        _loading = true;
        SelectCategory(null);
        _search.Clear();
        _custom.Checked = false;
        _loading = false;
        Rebuild(invalid);
        _input.Focus();
        MessageBox.Show(this, _session.Error(invalid), invalid.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private bool SaveChanges()
    {
        if (_session.ChangedCount == 0) return true;
        if (!ValidateDraft()) return false;
        try
        {
            _session.Save();
            Rebuild();
            _status.Text = "Saved   •   Relaunch the game to apply";
            _status.ForeColor = Colors.Success;
            return true;
        }
        catch (Exception error) { Error(error); return false; }
    }

    private void Import()
    {
        using var dialog = new OpenFileDialog { Filter = "Dialogue files (*.json)|*.json", Title = "Import dialogue" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (_session.CustomCount != 0 && MessageBox.Show(this,
                "Merge this file into your draft? Imported lines replace matching entries. Other lines stay as they are.",
                "Import dialogue", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        try
        {
            _session.Import(dialog.FileName);
            Rebuild();
            _status.Text = _session.ChangedCount == 0 ? "No new changes" : "Imported   •   Save changes to apply";
        }
        catch (Exception error) { Error(error); }
    }

    private void Export()
    {
        if (!ValidateDraft()) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "Dialogue files (*.json)|*.json",
            FileName = "My Open World dialogue.json",
            Title = "Export customized lines",
            DefaultExt = "json",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _session.Export(dialog.FileName);
            _status.Text = _session.ChangedCount == 0 ? "Exported" : "Exported   •   Profile still has unsaved edits";
        }
        catch (Exception error) { Error(error); }
    }

    private void Error(Exception error) =>
        MessageBox.Show(this, error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S)) { SaveChanges(); return true; }
        if (keyData == (Keys.Control | Keys.F)) { _search.Focus(); _search.SelectAll(); return true; }
        if (_pageBreak.Visible)
        {
            if (keyData == (Keys.Control | Keys.Enter) && _input.Focused) { InsertPageBreak(); return true; }
            if (keyData == (Keys.Alt | Keys.Left)) { ShowPage(_page - 1); return true; }
            if (keyData == (Keys.Alt | Keys.Right)) { ShowPage(_page + 1); return true; }
        }
        if (keyData == Keys.Escape && _search.Focused) { _search.Clear(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_session.ChangedCount > 0)
        {
            var choice = MessageBox.Show(this, "Save your dialogue changes before closing?", Program.Title,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            e.Cancel = choice == DialogResult.Cancel || (choice == DialogResult.Yes && !SaveChanges());
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }
}
