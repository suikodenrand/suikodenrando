using UnityEngine;
namespace BepInEx
{
    public class BepInIncompatibility : Attribute { public BepInIncompatibility(string id) { } }
    public class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string v) { } }
    public class BepInDependency : Attribute { public enum DependencyFlags { HardDependency } public BepInDependency(string s, DependencyFlags d) { } }
}
namespace BepInEx.Logging
{
    public class ManualLogSource
    {
        public List<string> lines = new();
        public void LogInfo(string s) => lines.Add(s);
        public void LogWarning(string s) => lines.Add(s);
        public void LogError(string s) => throw new Exception(s);
    }
}
namespace BepInEx.Unity.IL2CPP
{
    public abstract class BasePlugin
    {
        public BepInEx.Logging.ManualLogSource Log = new(); public abstract void Load();
    }
}
namespace SuikodenRandomizer.Plugin
{
    public static class BuildCompatibility
    {
        public const string GameAssemblySha256 = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a";
        public static void Verify() { }
    }
}
namespace SuikodenRandomizer.Suikoden2Plugin { public class Gsd2ShuffleDash { } }
namespace HarmonyLib
{
    public class HarmonyPatch : Attribute { public HarmonyPatch(Type t, string m) { } }
    public class HarmonyFinalizer : Attribute { }
    public class HarmonyPrefix : Attribute { }
    public class HarmonyPostfix : Attribute { }
    public class HarmonyAfter : Attribute { public HarmonyAfter(string t) { } }
    public class Harmony
    {
        public Harmony(string id) { }
        public static Dictionary<string, System.Reflection.MethodInfo> hooks = new();
        public Harmony CreateClassProcessor(Type t) { hooks[t.Name] = t.GetMethod("Postfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) ?? t.GetMethod("Prefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic); return this; }
        public void Patch() { }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public string name = ""; public int GetInstanceID() => (int)Pointer;
        private static long last;
        public IntPtr Pointer = (IntPtr)(++last);
        public HideFlags hideFlags;
        public bool Destroyed;
        public static void Destroy(Object o) => o.Destroyed = true;
        public static implicit operator bool(Object o) => o is not null && !o.Destroyed;
    }
    public enum HideFlags { HideAndDontSave }
    public enum TextureFormat { RGBA32 }
    public enum FilterMode { Point }
    public enum TextureWrapMode { Clamp }
    public enum SpriteMeshType { FullRect }
    public record Vector2(float x, float y); public record Rect(int x, int y, int width, int height);
    public readonly record struct Vector3(float x, float y, float z);
    public record struct Color32(byte r, byte g, byte b, byte a);
    public partial class Texture2D : Object
    {
        public Color32[] pixels; public FilterMode filterMode; public TextureWrapMode wrapMode;
        public int W, H; public Texture2D(int w, int h, TextureFormat format, bool mip, bool linear) { W = w; H = h; }
        public void SetPixels32(Color32[] p) => pixels = p; public void Apply(bool a, bool b) { }
    }
    public partial class Sprite : Object
    {
        public Texture2D tex;
        public static Sprite Create(Texture2D t, Rect r, Vector2 p, float scale, int extrude, SpriteMeshType mode) =>
            t.W == r.width && t.H == r.height && p == new Vector2(.5f, .5f) && scale == 1 && extrude == 0
            ? new() { tex = t } : throw new Exception("rectangle");
    }
}
public class MACHICON { public OPD_DATA[] syuopd; public void EPartyFieldOPDS() { } }
public class OPD_DATA : UnityEngine.Object
{
    public string id, path;
    public int pattern_kazu, anime_kazu;
    public List<PatternTable> pattern_table = new();
    public class PatternTable
    {
        public int center_x, center_y;
        public List<Part> obj_table = new();
    }
}
public class Part { public int offset_x, offset_y, size_x, size_y; public string sprite_name; public uint flag; }
public partial class GRSpriteRenderer : UnityEngine.Object
{
    public Sprite normal; private Sprite _sprite; public bool ThrowSprite;
    public Sprite sprite
    {
        get => _sprite;
        set
        {
            _sprite = value;
            if (value?.tex is { } texture) { _halfX = texture.W / 2f; _halfY = texture.H / 2f; }
            if (ThrowSprite) { ThrowSprite = false; throw new Exception("write"); }
        }
    }
    public float _halfX = 12, _halfY = 24; public bool Fail;
    public GRSpriteRenderer transform => this;
    private Vector3 _position;
    public bool ThrowTransform;
    public Vector3 localPosition
    {
        get => _position;
        set
        {
            _position = value;
            if (ThrowTransform) { ThrowTransform = false; throw new Exception("move"); }
        }
    }
    public void SetSize(int w, int h) { if (Fail) { Fail = false; throw new Exception("controlled failure"); } _halfX = w / 2f; _halfY = h / 2f; }
}
public partial class OPDSprite : UnityEngine.Object { public bool xFlip, yFlip; public OPD_DATA data; public List<GRSpriteRenderer> objList = new(); public void _ChangePattern(int n) { } }
