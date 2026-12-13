extern alias GSD1;

using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipShadow
{
    private static IntPtr _owner;
    private static GameObject? _object;
    private static Texture2D? _texture;
    private static Sprite? _sprite;

    internal static void Draw(GSD1.Fmain_c field, GSD1.AnimeSPRITE hull, int lift)
    {
        if (hull.opd_sprite is not { } art || art.transform.parent is not { } canvas) return;
        var parts = art.renderers;
        // Each direction of the field ship has a single rendered mesh.
        var mesh = parts is { Count: > 0 } ? parts[0]?._meshRenderer : null;
        if (_owner != hull.Pointer || !_object)
        {
            Clear();
            _object = new GameObject("Toran airship ground shadow");
            _object.SetActive(false);
            _object.layer = art.gameObject.layer;
            _object.transform.SetParent(canvas, false);
            _sprite = CreateSprite();
            var renderer = _object.AddComponent<SpriteRenderer>();
            renderer.sprite = _sprite;
            var group = art.sortingGroup;
            renderer.sortingLayerID = group?.sortingLayerID ?? mesh?.sortingLayerID ?? 0;
            renderer.sortingOrder = (group?.sortingOrder ?? mesh?.sortingOrder ?? art.sortingOrder) - 2;
            _object.SetActive(true);
            _owner = hull.Pointer;
        }

        var center = new Vector3(0, 0, art.transform.localPosition.z);
        float width = 18f, depth = 7f;
        if (mesh?.bounds is { } bounds && bounds.size.x > 0f)
        {
            center = canvas.InverseTransformPoint(bounds.center);
            // Put2DAnime_Field writes one local Y unit per pixel of lift. Subtract
            // the amount used for this native draw, including the takeoff frames.
            center.y -= lift;
            var span = canvas.InverseTransformPoint(bounds.max) - canvas.InverseTransformPoint(bounds.min);
            width = Math.Max(6f, Math.Abs(span.x) * .82f);
            depth = Math.Max(3f, Math.Abs(span.y) * .35f);
        }
        var shadow = _object!.transform;
        shadow.localPosition = center;
        if (field.f_work?.Fsrn?.bg is { } scroll)
        {
            // The lower edge of the ellipse meets the tilted terrain first.
            var rim = canvas.TransformVector(new Vector3(0, -depth * .5f, 0));
            shadow.position = ToranAirshipSurface.InFrontOfGround(field, shadow.position, scroll.scrollx, scroll.scrolly, rim);
        }
        shadow.localScale = new Vector3(width, depth, 1f);
    }

    private static Sprite CreateSprite()
    {
        const int size = 32;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (2f * x + 1f) / size - 1f, dy = (2f * y + 1f) / size - 1f;
                float edge = Math.Clamp((1f - dx * dx - dy * dy) * 2f, 0f, 1f);
                pixels[y * size + x] = new Color32(18, 21, 29, (byte)(130f * edge));
            }
        _texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _texture.wrapMode = TextureWrapMode.Clamp;
        _texture.filterMode = FilterMode.Bilinear;
        _texture.SetPixels32(pixels);
        _texture.Apply(false, false);
        return Sprite.Create(_texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
    }

    internal static void Clear()
    {
        if (_object)
        {
            _object!.SetActive(false);
            Object.Destroy(_object);
        }
        if (_sprite) Object.Destroy(_sprite);
        if (_texture) Object.Destroy(_texture);
        _object = null;
        _sprite = null;
        _texture = null;
        _owner = IntPtr.Zero;
    }
}
