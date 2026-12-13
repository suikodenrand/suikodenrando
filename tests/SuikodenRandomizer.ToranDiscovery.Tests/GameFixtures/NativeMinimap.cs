using System;
using System.Collections.Generic;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace UnityEngine
{
    // Unloading a texture destroys its native resource. The managed wrapper
    // still exists and is only null according to Unity's equality operator.
    public partial class Object : NativeObject
    {
        public bool Destroyed { get; private set; }
        public static void Destroy(Object target) => target.Destroyed = true;
        public static bool operator ==(Object? a, Object? b) =>
            a is null ? b is null || b.Destroyed : b is null ? a.Destroyed : ReferenceEquals(a, b);
        public static bool operator !=(Object? a, Object? b) => !(a == b);
        public override bool Equals(object? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => base.GetHashCode();
    }

    public sealed partial class Texture2D : Object
    {
        public static int Created;
        public static readonly Texture2D whiteTexture = new(1, 1, TextureFormat.RGBA32, false);
        public string name = "";
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public Texture2D(int width, int height, TextureFormat format, bool mipChain) => Created++;
        public void SetPixel(int x, int y, Color color) { }
        public void SetPixels32(List<Color32> pixels) { }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { }
    }

    public static class GUI
    {
        public static readonly List<Texture2D> Drawn = new();
        public static Color color;
        public static Matrix4x4 matrix;
        public static void DrawTexture(Rect bounds, Texture2D texture)
        {
            if (texture == null) throw new InvalidOperationException("null texture passed to GUI.DrawTexture");
            Drawn.Add(texture);
        }
        public static void Label(Rect bounds, GUIContent label, GUIStyle style) { }
        public static void Label(Rect bounds, string label, GUIStyle style) { }
    }

    public enum TextureFormat { RGBA32 }
    public enum FilterMode { Point }
    public enum TextureWrapMode { Clamp }
    public enum RenderMode { ScreenSpaceOverlay }
    public enum TextAnchor { MiddleCenter }
    public readonly record struct Color32(byte r, byte g, byte b, byte a);
    public readonly record struct Color(float r, float g, float b, float a = 1)
    {
        public static Color white => new(1, 1, 1);
        public static Color black => new(0, 0, 0);
        public static Color yellow => new(1, 1, 0);
        public static Color clear => default;
    }
    public readonly record struct Rect(float x, float y, float width, float height);
    public readonly struct Matrix4x4 { public static Matrix4x4 identity => default; }
    public readonly record struct Vector2(float x, float y);
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 zero => default;
        public static Vector3 operator *(float scale, Vector3 v) => new(scale * v.x, scale * v.y, scale * v.z);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    }
    public sealed class Transform
    {
        public static implicit operator bool(Transform? transform) => transform is not null;
        public Transform Find(string name) => this;
        public Transform parent => this;
        public Vector3 localPosition;
        public Vector3 TransformPoint(Vector3 p) => p;
    }
    public static class RectTransformUtility
    {
        public static Vector2 WorldToScreenPoint(object? camera, Vector3 p) => new(p.x, p.y);
    }
    public static class Screen { public static int height = 1080, width = 1920; }
    public sealed class GUIStyle
    {
        public TextAnchor alignment;
        public bool wordWrap;
        public int fontSize;
        public GUIStyle normal => this;
        public Color textColor;
        public Vector2 CalcSize(GUIContent label) => new(100, 20);
    }
    public sealed class GUIContent { public static GUIContent Temp(string text) => new(); }
    public sealed class Canvas { public RenderMode renderMode; public object? worldCamera; }
    public sealed partial class GameObject : Object { public bool activeInHierarchy = true; }
    public sealed class Sprite : Object { public string name = "origin"; }
}

namespace UnityEngine.UI
{
    public sealed class Image
    {
        public Sprite? sprite, overrideSprite;
        public Sprite? m_OverrideSprite => overrideSprite;
        public bool enabled = true;
        public GameObject gameObject = new();
        public Canvas canvas = new();
        public Transform rectTransform = new();
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
    }
}

namespace Il2CppSystem
{
    public sealed class String { public static explicit operator String(string text) => new(); }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus { Succeeded }
    public sealed class AsyncOperationHandle<T> where T : new()
    {
        public T Result = new();
        public AsyncOperationStatus Status => AsyncOperationStatus.Succeeded;
        public bool IsDone => true;
        public bool IsValid() => !Released;
        public bool Released;
    }
}

namespace UnityEngine.AddressableAssets
{
    public static partial class Addressables
    {
        public static AsyncOperationHandle<T> LoadAssetAsync<T>(Il2CppSystem.String key) where T : new() => new();
        public static void Release<T>(AsyncOperationHandle<T> handle) where T : new() => handle.Released = true;
    }
}
