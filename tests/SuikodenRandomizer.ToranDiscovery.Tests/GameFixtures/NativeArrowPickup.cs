using System;
using System.Buffers.Binary;

public static class SoundManager
{
    public static bool SEMute;
    public static float SEVolume = 1;
}

namespace Il2CppInterop.Runtime
{
    public static class Il2CppType
    {
        public static Type Of<T>() => typeof(T);
    }
}

namespace UnityEngine
{
    public readonly record struct Vector4(float x, float y, float z, float w);
    public enum FindObjectsSortMode { None }

    public partial class Object
    {
        public static T[] FindObjectsByType<T>(FindObjectsSortMode sortMode) where T : Object =>
            AudioListener.Last is T existing && !existing.Destroyed ? [existing] : [];
    }

    public sealed class AudioListener : Object
    {
        public static AudioListener? Last;
        public AudioListener() => Last = this;
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled && !Destroyed;
    }

    public sealed class RectTransform
    {
        public Rect rect;
        public RectTransform? Parent;
        public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
        public Vector3 TransformPoint(Vector3 point) => point;
        public void SetParent(RectTransform parent, bool worldPositionStays) => Parent = parent;
    }

    public sealed partial class Texture2D
    {
        public int width, height;
    }

    public static class ImageConversion
    {
        public static bool LoadImage(Texture2D texture, byte[] bytes, bool markNonReadable)
        {
            if (bytes.Length < 24) return false;
            texture.width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
            texture.height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
            return true;
        }
    }

    public sealed partial class GameObject
    {
        public int layer;
        public GameObject(string name = "", params Type[] components) { }
        public void SetActive(bool active) => activeInHierarchy = active;
        public T AddComponent<T>() where T : Object, new()
        {
            var component = new T();
            if (component is UI.RawImage image) image.gameObject = this;
            return component;
        }
    }

    public sealed class AudioClip : Object
    {
        public float[] Samples = [];
        public int Frames, Channels, Rate;
        public bool Stream;
        public static AudioClip Create(string name, int frames, int channels, int rate, bool stream) =>
            new() { Frames = frames, Channels = channels, Rate = rate, Stream = stream };
        public bool SetData(float[] samples, int offset)
        {
            Samples = samples;
            return offset == 0;
        }
    }

    public sealed class AudioSource : Object
    {
        public static AudioSource? Last;
        public static int Plays;
        public AudioClip? clip;
        public bool playOnAwake, loop, Stopped;
        public float spatialBlend, volume;
        public void Play()
        {
            Last = this;
            Plays++;
        }
        public void Stop() => Stopped = true;
    }
}

namespace UnityEngine.UI
{
    public sealed class RawImage : Object
    {
        public static RawImage? Last;
        public RawImage() => Last = this;
        public bool raycastTarget = true;
        public Texture2D? texture;
        public GameObject? gameObject;
        public RectTransform rectTransform = new();
    }
}
