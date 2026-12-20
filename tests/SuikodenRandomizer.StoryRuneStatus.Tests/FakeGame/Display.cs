using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnityEngine
{
    public readonly record struct Vector2(float x, float y)
    {
        public static Vector2 zero => new(0, 0);
        public static Vector2 one => new(1, 1);
    }

    public readonly record struct Vector4(float x, float y, float z, float w)
    {
        public static Vector4 zero => default;
    }

    public class Object
    {
        private static int _next;
        public IntPtr Pointer { get; set; } = new(++_next);
        public static void Destroy(GameObject obj) => obj.transform.parent?.Children.Remove(obj.transform);
    }

    public class Component : Object
    {
        public GameObject gameObject = null!;
        public RectTransform transform => gameObject.transform;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
    }

    public sealed class GameObject : Object
    {
        private readonly List<Component> _components = [];
        public int layer;
        public readonly string name;
        public readonly RectTransform transform;
        public bool activeSelf = true;

        public GameObject(string name, params Type[] components)
        {
            this.name = name;
            transform = AddComponent<RectTransform>();
        }

        public void SetActive(bool active) => activeSelf = active;

        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            _components.Add(component);
            return component;
        }

        public T GetComponent<T>() where T : Component => _components.OfType<T>().SingleOrDefault()!;
    }

    public class Transform : Component
    {
        public readonly List<Transform> Children = [];
        public Transform parent = null!;
        public Transform Find(string name) => Children.FirstOrDefault(c => c.gameObject.name == name)!;
        public void SetParent(Transform next, bool keepPosition)
        {
            parent?.Children.Remove(this);
            parent = next;
            next.Children.Add(this);
        }
    }

    public sealed class RectTransform : Transform
    {
        public Vector2 anchorMin, anchorMax, offsetMin, offsetMax;
    }
}

namespace UnityEngine.UI
{
    public sealed class LayoutElement : Component
    {
        public float minHeight, preferredHeight, flexibleHeight;
    }

    public sealed class VerticalLayoutGroup : Component
    {
        public float spacing;
    }
}

namespace TMPro
{
    public enum TextAlignmentOptions { MidlineLeft, MidlineRight, Left, Right }
    public enum TextOverflowModes { Overflow, Ellipsis, Truncate }
    public sealed class TextMeshProUGUI : Component
    {
        public string text = "";
        public RectTransform rectTransform => transform;
        public object font = new(), fontSharedMaterial = new(), color = new();
        public float fontSize = 36, fontSizeMin = 22, fontSizeMax = 36;
        public bool enableAutoSizing, enableWordWrapping = true, richText = true, raycastTarget = true;
        public TextOverflowModes overflowMode;
        public TextAlignmentOptions alignment;
        public Vector4 margin;
    }
}

namespace ShareUI.Component
{
    public sealed class CharacterDetailSetter : UnityEngine.Object
    {
        public List<TextMeshProUGUI> emblemWindowInfoNameTexts = [];
        public List<TextMeshProUGUI> emblemWindowInfoValueTexts = [];
        public readonly GameObject Panel = new("Rune panel");
        public readonly List<LayoutElement> Rows = [];

        public CharacterDetailSetter()
        {
            Panel.AddComponent<VerticalLayoutGroup>().spacing = 4;
            for (int i = 0; i < 3; i++)
            {
                var row = new GameObject("slot" + i);
                row.transform.SetParent(Panel.transform, false);
                var size = row.AddComponent<LayoutElement>();
                size.minHeight = size.preferredHeight = 43.51f;
                Rows.Add(size);
                var key = new GameObject("name").AddComponent<TextMeshProUGUI>();
                var value = new GameObject("value").AddComponent<TextMeshProUGUI>();
                key.rectTransform.SetParent(row.transform, false);
                value.rectTransform.SetParent(row.transform, false);
                key.alignment = TextAlignmentOptions.MidlineLeft;
                value.alignment = TextAlignmentOptions.MidlineRight;
                emblemWindowInfoNameTexts.Add(key);
                emblemWindowInfoValueTexts.Add(value);
            }
        }

        // Native I hides only the first label and both remaining rows.
        public void UpdateEmblemInfoNameTexts(bool head, bool right, bool left, bool hidden, Il2CppStringArray? labels)
        {
            emblemWindowInfoNameTexts[0].gameObject.SetActive(!hidden);
            Rows[1].gameObject.SetActive(!hidden);
            Rows[2].gameObject.SetActive(!hidden);
            if (!hidden && labels != null)
                for (int i = 0; i < 3; i++) emblemWindowInfoNameTexts[i].text = labels[i];
        }

        public void SetCharacterEmblemData(string first, string second, string third)
        {
            emblemWindowInfoValueTexts[0].text = first;
            emblemWindowInfoValueTexts[1].text = second;
            emblemWindowInfoValueTexts[2].text = third;
        }
    }
}
