using System;
using System.IO;
using Il2CppInterop.Runtime;
using Share.UI.Window;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranArrowPickup(Func<string, Stream?>? openAsset = null,
    Func<short[], int, int, IDisposable>? playSound = null) : IDisposable
{
    private const string AssetPrefix = "StarsOfDestiny.ToranArrows.";
    private GameObject? _icon;
    private Texture2D? _texture;
    private Action? _restoreMargins;
    private IDisposable? _sound;

    private Stream? OpenAsset(string extension) => openAsset != null ? openAsset(extension) :
        typeof(ToranArrowPickup).Assembly.GetManifestResourceStream(AssetPrefix + extension);

    internal void Show(UIMessageWindow window, Action<string> trace)
    {
        try
        {
            using var png = OpenAsset("png");
            if (png == null) return;
            using var bytes = new MemoryStream();
            png.CopyTo(bytes);
            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(_texture, bytes.ToArray(), true) || _texture.width != 14 || _texture.height != 16)
                throw new InvalidDataException("Expected a 14 by 16 PNG.");
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;

            var lines = window.messageWindow.messageTextList;
            var first = lines[0];
            var parent = first.rectTransform;
            var canvas = first.canvas;
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var origin = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.zero));
            var unitX = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(new Vector3(1, 0, 0)));
            var unitY = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(new Vector3(0, 1, 0)));
            float pixelsX = Math.Abs(unitX.x - origin.x), pixelsY = Math.Abs(unitY.y - origin.y);
            float boxWidth = parent.rect.width * pixelsX, boxHeight = parent.rect.height * pixelsY;
            int scale = (int)Math.Min(3, Math.Floor(Math.Min(boxWidth / (4 * _texture.width), boxHeight / _texture.height)));
            if (scale < 1)
            {
                ClearImage();
                return;
            }

            float left = Math.Max(0, first.margin.x);
            float width = _texture.width * scale / pixelsX;
            float height = _texture.height * scale / pixelsY;
            float inset = left + width + 8 / pixelsX;
            if (inset + first.margin.z >= parent.rect.width / 2)
            {
                ClearImage();
                return;
            }

            _icon = new GameObject("10 arrows", new[] { Il2CppType.Of<RectTransform>() }) { layer = first.gameObject.layer };
            var image = _icon.AddComponent<RawImage>();
            image.texture = _texture;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.pivot = new Vector2(0, .5f);
            rect.anchoredPosition = new Vector2(left, 0);
            rect.sizeDelta = new Vector2(width, height);

            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var margin = line.margin;
                _restoreMargins += () =>
                {
                    if (line != null) line.margin = margin;
                };
                line.margin = new Vector4(Math.Max(inset, margin.x), margin.y, margin.z, margin.w);
            }
        }
        catch (Exception error)
        {
            ClearImage();
            trace("Open World arrow image unavailable: " + error.Message);
        }
    }

    internal void Play(Action<string> trace)
    {
        string stage = "effects settings";
        try
        {
            if (_sound != null || SoundManager.SEMute) return;
            float volume = Math.Clamp(SoundManager.SEVolume, 0, 1);
            if (!(volume > 0)) return;
            stage = "embedded WAV";
            using var wave = OpenAsset("wav");
            if (wave == null) return;
            var (samples, channels, rate) = ReadWave(wave, volume);
            stage = "PCM output";
            _sound = (playSound ?? ToranArrowSound.Play)(samples, channels, rate);
        }
        catch (Exception error)
        {
            trace($"Open World arrow sound unavailable ({stage}): {error.Message}");
        }
    }

    private static (short[] Samples, int Channels, int Rate) ReadWave(Stream stream, float volume)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("Expected RIFF audio.");
        long end = 8L + reader.ReadUInt32();
        if (end > stream.Length || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Expected WAVE audio.");
        int channels = 0, rate = 0, frameSize = 0;
        long audioStart = 0;
        uint audioLength = 0;
        while (stream.Position + 8 <= end)
        {
            uint kind = reader.ReadUInt32(), length = reader.ReadUInt32();
            long start = stream.Position;
            if (start + length > end) throw new InvalidDataException("Truncated WAV chunk.");
            if (kind == 0x20746d66 && length >= 16) // fmt
            {
                int format = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                rate = reader.ReadInt32();
                reader.ReadUInt32(); // bytes per second
                frameSize = reader.ReadUInt16();
                int bits = reader.ReadUInt16();
                if (format != 1 || bits != 16 || channels is < 1 or > 2 || frameSize != 2 * channels || rate <= 0)
                    throw new InvalidDataException("Expected 16-bit PCM mono or stereo.");
            }
            else if (kind == 0x61746164) // data
            {
                audioStart = start;
                audioLength = length;
            }
            stream.Position = start + length + (length & 1);
        }
        if (frameSize == 0 || audioLength == 0 || audioLength % frameSize != 0)
            throw new InvalidDataException("WAV samples or format are missing.");
        stream.Position = audioStart;
        var samples = new short[audioLength / 2];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (short)Math.Round(reader.ReadInt16() * volume);
        return (samples, channels, rate);
    }

    public void Dispose()
    {
        _sound?.Dispose();
        _sound = null;
        ClearImage();
    }

    private void ClearImage()
    {
        if (_icon != null)
        {
            _icon.SetActive(false);
            Object.Destroy(_icon);
        }
        if (_texture != null) Object.Destroy(_texture);
        _restoreMargins?.Invoke();
        _restoreMargins = null;
        _icon = null;
        _texture = null;
    }
}
