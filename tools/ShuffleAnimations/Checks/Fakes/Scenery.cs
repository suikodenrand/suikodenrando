using UnityEngine;
namespace UnityEngine
{
    public static class Time { public static int frameCount; }
    public enum SpritePackingRotation { None, Other }
    public enum RenderTextureFormat { ARGB32 }
    public class RenderTexture
    {
        public static RenderTexture active;
        public Color32[] data;
        public static RenderTexture GetTemporary(int w, int h, int d, RenderTextureFormat f) => new();
        public static void ReleaseTemporary(RenderTexture rt) { }
    }
    public static class Graphics
    {
        public static void Blit(Texture2D t, RenderTexture rt, Vector2 size, Vector2 offset)
        {
            if (t.W != 76 || t.H != 168 || Math.Round(size.y * t.H) != 36 || Math.Round(offset.y * t.H) != 72) throw new Exception("bad crop");
            rt.data = t.pixels.Skip(72 * 76).Take(36 * 76).ToArray();
        }
    }
    public partial class Texture2D
    {
        public int width => W;
        public int height => H;
        public void ReadPixels(Rect r, int x, int y, bool mips) => pixels = RenderTexture.active.data;
        public Color32[] GetPixels32() => pixels;
    }
    public partial class Sprite
    {
        public Texture2D texture => tex;
        public Rect rect, textureRect;
        public Vector2 pivot;
        public float pixelsPerUnit = 1;
        public SpritePackingRotation packingRotation;
    }
    public class GameObject : Object { public bool activeInHierarchy = true; }
    public class Transform : Object
    {
        public Transform child;
        public SpriteRenderer target;
        public Transform Find(string n) => child?.name == n ? child : null;
        public T GetComponent<T>() where T : class => target as T;
    }
    public class SpriteRenderer : Object
    {
        public bool enabled = true, isVisible, flipX, flipY;
        public GameObject gameObject = new();
        public Sprite sprite;
    }
}
public partial class GRSpriteRenderer { public SpriteRenderer _meshRenderer = new(); }
public partial class OPDSprite { public int currentPatternNumber; }
public class MapEventObjectHD : UnityEngine.Object
{
    public bool addObj, visibleSync = true, animationSync;
    public int objID;
    public GameObject gameObject = new();
    public Transform transform = new();
}
public class AnimeSPRITE : UnityEngine.Object
{
    public int anime_no, pattern_no, timer;
    public OPDSprite opd_sprite;
    public OPD_DATA opd_data;
}
public class MAP : UnityEngine.Object { public int tatemono_kazu; public OPD_DATA[] opd_table; }
public class MapBGManager : UnityEngine.Object { }
public class TATEMONO : UnityEngine.Object { public int id; public AnimeSPRITE anime_sprite; }
public class Village_c : UnityEngine.Object
{
    public MAP mapVillage = new();
    public MapBGManager bg_manager = new();
    public List<TATEMONO> map_tatemono = new();
    public int map_tatemono_kazu => map_tatemono.Count;
}
public static class OldSrcBase { public static GlobalWork global_work; }
public class GlobalWork { public Village_c village_c = new(); }
public static class SaveDataManager { }
public class Go_ws_main
{
    public int go_main_coin_step, main_coin_next_step;
    public bool gameover_akirame_flg;
    public AnimeSPRITE anime_shu;
}
public class ANIME
{
    public int anime_no, pattern_no, timer_no, timer;
    public OPDSprite opdSprite;
    public OPD_DATA data;
}
public class over_main { public GMOV_WORK go = new(); }
public class GMOV_WORK { public int step; public ANIME anime; }
