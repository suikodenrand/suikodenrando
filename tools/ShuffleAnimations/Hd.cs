using System;
using UnityEngine;

namespace StarsOfDestiny.ShuffleAnimations;

public sealed partial class Plugin
{
    // HD refresh returns a separate, pre-authored SpriteRenderer. Use only that
    // renderer and never instantiate, hide, resize or move a scene object.
    private sealed class Hd
    {
        private readonly MapEventObjectHD _object;
        private readonly SpriteRenderer _renderer;
        private readonly Sprite _original;
        private Image? _image;
        private bool _visible;

        private Hd(MapEventObjectHD scene, SpriteRenderer target)
        {
            _object = scene; _renderer = target; _original = target.sprite;
        }
        internal bool Same(MapEventObjectHD hd) => _object && hd.Pointer == _object.Pointer;
        internal static Hd? Find(Hold h, MapEventObjectHD scene)
        {
            var (name, width, height) = h.Slot switch
            {
                41 => ("t_gsd1_va2_00_obj_anim88", 76, 168),
                42 => ("t_gsd1_va2_00_obj_anim89", 76, 168),
                52 => ("t_gsd1_va8_10_obj_chara_01", 160, 128),
                53 => ("t_gsd1_va8_10_obj_chara_05", 192, 160),
                54 => ("t_gsd1_va8_10_obj_chara_04", 160, 192),
                55 => ("t_gsd1_va8_10_obj_chara_03", 160, 192),
                56 => ("t_gsd1_va8_10_obj_chara_02", 192, 192),
                _ => ("", 0, 0)
            };
            string parent = h.Slot == 41 ? "t_gsd1_va2_00_obj_post" :
                h.Slot == 42 ? "t_gsd1_va2_00_obj_post2" : name;
            if (scene.gameObject.name != parent) return null;
            var node = h.Slot < 52 ? scene.transform.Find(name) : scene.transform;
            if (!node) return null;
            var target = node.GetComponent<SpriteRenderer>();
            if (!target || target.flipX || target.flipY || !target.sprite) return null;
            var sprite = target.sprite;
            if (sprite.name != name || sprite.rect.width != width || sprite.rect.height != height ||
                sprite.pixelsPerUnit != 1 || sprite.pivot.x != width / 2 || sprite.pivot.y != height / 2) return null;
            Trace.Event(h, "HD owner " + name);
            return new Hd(scene, target);
        }

        internal bool Update(Hold h, Image art)
        {
            try
            {
                if (!_object || !_renderer || !_original || _object.objID != h.Slot || !_renderer.sprite) return false;
                if (_image == null)
                {
                    if (_renderer.sprite.Pointer != _original.Pointer) return false;
                    if (!_renderer.enabled || !_renderer.gameObject.activeInHierarchy) return true;
                    var bands = h.Slot < 52 ? ReadBands(_original) : null;
                    _image = Compose(art, h.Slot, bands);
                    _renderer.sprite = Upload(_image);
                    Trace.Event(h, $"HD setter renderer={_renderer.Pointer} sprite={_image.Cached?.Pointer}");
                }
                if (_renderer.sprite.Pointer != _image.Cached?.Pointer)
                {
                    Trace.Event(h, $"later HD writer sprite={_renderer.sprite.Pointer}"); return false;
                }
                if (Trace.Enabled && !_visible && _renderer.enabled && _renderer.gameObject.activeInHierarchy && _renderer.isVisible)
                {
                    _visible = true;
                    Trace.Event(h, $"first HD visible renderer={_renderer.Pointer} sprite={_renderer.sprite.Pointer}");
                }
                return true;
            }
            catch (Exception ex) { Warn(ex); return false; }
        }

        internal void Release()
        {
            if (_image == null) return;
            try
            {
                if (_renderer && _original && _image.Cached && _renderer.sprite?.Pointer == _image.Cached!.Pointer)
                    _renderer.sprite = _original;
            }
            catch (Exception ex) { Warn(ex); }
            finally { _image.Release(); _image = null; _visible = false; }
        }

        // Both verified prisoner sprites bake the front bindings into rows
        // 60..95 from the top. Read that strip once from the current sprite.
        // Disallow rotated, trimmed or unknown inputs. Never copy the body.
        private static Color32[] ReadBands(Sprite original)
        {
            var rect = original.textureRect;
            var tex = original.texture;
            if (!tex || rect.width != 76 || rect.height != 168 || original.packingRotation != SpritePackingRotation.None)
                throw new InvalidOperationException("Unrecognized restraint texture.");
            var last = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(76, 36, 0, RenderTextureFormat.ARGB32);
            Texture2D? read = null;
            try
            {
                Graphics.Blit(tex, rt, new Vector2(76f / tex.width, 36f / tex.height),
                    new Vector2(rect.x / tex.width, (rect.y + 72f) / tex.height));
                RenderTexture.active = rt;
                read = new Texture2D(76, 36, TextureFormat.RGBA32, false, false);
                read.ReadPixels(new Rect(0, 0, 76, 36), 0, 0, false);
                Color32[] pixels = read.GetPixels32();
                if (pixels.Length != 76 * 36) throw new InvalidOperationException("Incomplete restraint pixels.");
                return pixels;
            }
            finally
            {
                RenderTexture.active = last;
                RenderTexture.ReleaseTemporary(rt);
                if (read) UnityEngine.Object.Destroy(read);
            }
        }

        private static Image Compose(Image art, int slot, Color32[]? bands)
        {
            // Tea uses the same pivot at four HD units per OPD pixel.
            // Both prisoners share a 19,23 body center in classic space.
            // Slot five has center 24,12 (Varkas) or 24,24 (Sydonia).
            int dx = slot < 52 ? 5 : 0, dy = slot == 41 ? 11 : slot == 42 ? -1 : 0;
            int w = 4 * (art.Width + 2 * Math.Abs(dx)), height = 4 * (art.Height + 2 * Math.Abs(dy));
            // Classic donor canvases include cut ends of the post. Only
            // paint the HD child height. Leave its parent post untouched.
            if (bands != null) { w = Math.Max(w, 76); height = 168; }
            var data = new byte[w * height * 4];
            int x0 = (w - 4 * art.Width) / 2 + 4 * dx, y0 = (height - 4 * art.Height) / 2 + 4 * dy;
            for (int y = Math.Max(0, -y0); y < art.Height * 4 && y0 + y < height; ++y)
                for (int x = 0; x < art.Width * 4; ++x)
                    Buffer.BlockCopy(art.Pixels, art.Offset + ((y / 4) * art.Width + x / 4) * 4,
                        data, ((y0 + y) * w + x0 + x) * 4, 4);
            if (bands != null)
                for (int i = 0; i < bands.Length; i++)
                {
                    var c = bands[i];
                    if (c.a == 0) continue;
                    int p = ((height / 2 - 12 + i / 76) * w + w / 2 - 38 + i % 76) * 4;
                    data[p] = c.r; data[p + 1] = c.g; data[p + 2] = c.b; data[p + 3] = c.a;
                }
            return new Image(w, height, data, 0);
        }
    }
}
