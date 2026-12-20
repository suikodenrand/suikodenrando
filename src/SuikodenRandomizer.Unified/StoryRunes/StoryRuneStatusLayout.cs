using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ShareUI.Component;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuikodenRandomizer.Unified;

// Keep the native head, right and left rows. The fourth line belongs to the
// panel's vertical layout, never to the game's list of selectable cells.
internal sealed class StoryRuneStatusLayout
{
    private const string RowName = "StarsOfDestiny.StoryRune";
    // The three HD prefabs reserve 3 * 43.51 + 2 * 4 units for the rows.
    private const float RowHeight = 34.625f, FontSize = 28f;
    private static readonly Dictionary<IntPtr, StoryRuneStatusLayout> Active = new();
    private readonly VerticalLayoutGroup _list;
    private readonly float _spacing;
    private readonly Row[] _rows;
    private readonly string _shield;
    private readonly GameObject _extra;

    private sealed class Row
    {
        internal readonly TextMeshProUGUI Label, Value;
        private readonly LayoutElement _layout;
        private readonly float _minimum, _preferred, _leftSize, _rightSize;

        internal Row(TextMeshProUGUI label, TextMeshProUGUI value, LayoutElement layout)
        {
            Label = label;
            Value = value;
            _layout = layout;
            _minimum = layout.minHeight;
            _preferred = layout.preferredHeight;
            _leftSize = label.fontSize;
            _rightSize = value.fontSize;
        }

        internal void Compact()
        {
            _layout.minHeight = _layout.preferredHeight = RowHeight;
            Label.fontSize = Math.Min(FontSize, _leftSize);
            Value.fontSize = Math.Min(FontSize, _rightSize);
        }

        internal void Restore()
        {
            if (_layout != null)
            {
                _layout.minHeight = _minimum;
                _layout.preferredHeight = _preferred;
            }
            if (Label != null) Label.fontSize = _leftSize;
            if (Value != null) Value.fontSize = _rightSize;
        }
    }

    private StoryRuneStatusLayout(VerticalLayoutGroup list, Row[] rows, string shield, GameObject extra)
    {
        _list = list;
        _spacing = list.spacing;
        _rows = rows;
        _shield = shield;
        _extra = extra;
    }

    internal static void Show(CharacterDetailSetter ui, string ordinary)
    {
        if (ui.emblemWindowInfoNameTexts is not { Count: 3 } names ||
            ui.emblemWindowInfoValueTexts is not { Count: 3 } values) return;
        var rows = new Row[3];
        Transform? contents = null;
        for (int i = 0; i < 3; i++)
        {
            var name = names[i];
            var value = values[i];
            if (name == null || value == null) return;
            var cell = name.rectTransform.parent;
            if (cell == null || cell != value.rectTransform.parent || cell.parent == null ||
                (i != 0 && cell.parent != contents)) return;
            contents = cell.parent;
            var layout = cell.GetComponent<LayoutElement>();
            if (layout == null) return;
            rows[i] = new Row(name, value, layout);
        }
        var list = contents!.GetComponent<VerticalLayoutGroup>();
        string shield = rows[1].Value.text;
        if (list == null || string.IsNullOrWhiteSpace(shield)) return;

        // The game reuses the same panel across characters and visits.
        var found = contents.Find(RowName);
        var extra = found == null ? CreateRow(contents) : found.gameObject;
        var panel = new StoryRuneStatusLayout(list, rows, shield, extra);
        Active.Add(ui.Pointer, panel);
        SetText(extra, "Slot", rows[1].Label, StoryLabel(rows[1].Label.text));
        SetText(extra, "Rune", rows[1].Value, shield);
        list.spacing = 0;
        foreach (var row in rows) row.Compact();
        rows[1].Value.text = ordinary;
        extra.SetActive(true);
    }

    private static string StoryLabel(string native)
    {
        const string title = "Story Rune Slot";
        // Preserve the game's label tint without copying a body-part name.
        int end = native.IndexOf('>');
        return end > 0 && native.StartsWith("<color=", StringComparison.OrdinalIgnoreCase)
            && native.EndsWith("</color>", StringComparison.OrdinalIgnoreCase)
            ? native.Substring(0, end + 1) + title + "</color>" : title;
    }

    private static GameObject CreateRow(Transform parent)
    {
        var root = new GameObject(RowName, Il2CppType.Of<RectTransform>());
        try
        {
            root.SetActive(false);
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            var layout = root.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = RowHeight;
            AddLabel(root, "Slot", 0f, .43f, TextAlignmentOptions.MidlineLeft);
            AddLabel(root, "Rune", .45f, 1f, TextAlignmentOptions.MidlineRight);
            return root;
        }
        catch
        {
            UnityEngine.Object.Destroy(root);
            throw;
        }
    }

    private static void AddLabel(GameObject parent, string name, float left, float right, TextAlignmentOptions alignment)
    {
        var obj = new GameObject(name, Il2CppType.Of<RectTransform>());
        obj.layer = parent.layer;
        obj.transform.SetParent(parent.transform, false);
        var label = obj.AddComponent<TextMeshProUGUI>();
        label.rectTransform.anchorMin = new Vector2(left, 0);
        label.rectTransform.anchorMax = new Vector2(right, 1);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.raycastTarget = false;
        label.enableWordWrapping = false;
        label.fontSize = label.fontSizeMax = FontSize;
        label.fontSizeMin = 18;
        label.enableAutoSizing = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.alignment = alignment;
    }

    private static void SetText(GameObject extra, string child, TextMeshProUGUI style, string text)
    {
        var label = extra.transform.Find(child).GetComponent<TextMeshProUGUI>();
        label.font = style.font;
        label.fontSharedMaterial = style.fontSharedMaterial;
        label.color = style.color;
        label.richText = style.richText;
        label.text = text;
    }

    private void Undo()
    {
        if (_extra != null) _extra.SetActive(false);
        if (_list != null) _list.spacing = _spacing;
        foreach (var row in _rows) row.Restore();
        if (_rows[1].Value != null) _rows[1].Value.text = _shield;
    }

    internal static void Restore(CharacterDetailSetter ui)
    {
        try
        {
            if (ui != null && Active.Remove(ui.Pointer, out var panel)) panel.Undo();
        }
        catch (Exception error) { StoryRuneStatus.Warn(error); }
    }

    internal static void Reset()
    {
        foreach (var panel in Active.Values)
        {
            try { panel.Undo(); }
            catch (Exception error) { StoryRuneStatus.Warn(error); }
        }
        Active.Clear();
    }
}
