using System;
using System.IO;
using Il2CppInterop.Runtime;
using Share.UI.Window;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranArrowPickup(Func<string, Stream?>? openAsset = null) : IDisposable
{
    private const string AssetPrefix = "StarsOfDestiny.ToranArrows.";
    private GameObject? _icon;
    private Texture2D? _texture;
    private Action? _restoreMargins;
    private AudioSource? _source;
    private AudioClip? _clip;
    private AudioListener? _listener;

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

    internal void Play(UIMessageWindow window, Action<string> trace)
    {
        try
        {
            using var wave = OpenAsset("wav");
            if (wave == null || SoundManager.SEMute) return;
            float volume = Math.Clamp(SoundManager.SEVolume, 0, 1);
            if (volume <= 0) return;
            var (samples, channels, rate) = ReadWave(wave);
            _clip = AudioClip.Create("10 arrows", samples.Length / channels, channels, rate, false);
            if (!_clip.SetData(samples, 0)) throw new InvalidDataException("The PCM samples could not be uploaded.");
            _source = window.gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.clip = _clip;
            _source.loop = false;
            _source.spatialBlend = 0;
            _source.volume = volume;
            // The game normally plays effects through CRI. Keep Unity playback
            // audible even in a scene whose active camera has no listener.
            bool hasListener = false;
            foreach (var listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener.isActiveAndEnabled) { hasListener = true; break; }
            if (!hasListener) _listener = window.gameObject.AddComponent<AudioListener>();
            _source.Play();
        }
        catch (Exception error)
        {
            ClearSound();
            trace("Open World arrow sound unavailable: " + error.Message);
        }
    }

    private static (float[] Samples, int Channels, int Rate) ReadWave(Stream stream)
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
        var samples = new float[audioLength / 2];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = reader.ReadInt16() / 32768f;
        return (samples, channels, rate);
    }

    public void Dispose()
    {
        ClearImage();
        ClearSound();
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

    private void ClearSound()
    {
        if (_source != null)
        {
            _source.Stop();
            Object.Destroy(_source);
        }
        if (_clip != null) Object.Destroy(_clip);
        if (_listener != null)
        {
            _listener.enabled = false;
            Object.Destroy(_listener);
        }
        _source = null;
        _clip = null;
        _listener = null;
    }
}
