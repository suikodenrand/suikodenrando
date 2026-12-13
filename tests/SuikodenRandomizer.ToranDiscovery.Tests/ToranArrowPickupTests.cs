using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Share.UI.Window;
using SuikodenRandomizer.AvatarPlugin;
using UnityEngine;
using UnityEngine.UI;

internal static class ToranArrowPickupTests
{
    private static readonly byte[] TestPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAA4AAAAQCAYAAAAmlE46AAAAGklEQVR4nGNQ3hTdQA5mGNU4qnFU4yYqawQAJv96EOx94w8AAAAASUVORK5CYII=");

    private sealed class Output(short[] samples, int channels, int rate) : IDisposable
    {
        internal short[] Samples { get; } = samples;
        internal int Channels { get; } = channels;
        internal int Rate { get; } = rate;
        internal int Releases { get; private set; }
        public void Dispose() => Releases++;
    }

    private static byte[] BuildWave()
    {
        using var wave = new MemoryStream();
        using var writer = new BinaryWriter(wave);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(44100);
        writer.Write(176400);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("JUNK"u8);
        writer.Write(1);
        writer.Write((short)0); // payload and RIFF padding
        writer.Write("data"u8);
        writer.Write(8);
        writer.Write(short.MinValue);
        writer.Write((short)16384);
        writer.Write(short.MaxValue);
        writer.Write((short)-1001);
        wave.Position = 4;
        writer.Write((int)wave.Length - 8);
        return wave.ToArray();
    }

    internal static void Run()
    {
        var previous = ToranCampaign.Current;
        var previousGame = OldSrcBase.game_work;
        var chapter = ChapterManager.GR1Instance.activeChapter;
        var manager = WindowManager.Instance;
        var stock = manager.hdMessageWindow;
        float priorVolume = SoundManager.SEVolume;
        bool priorMute = SoundManager.SEMute;
        var host = new MonoBehaviour();
        var testWave = BuildWave();
        var outputs = new List<Output>();
        int assetReads = 0, attempts = 0;
        bool deviceUnavailable = false;
        string? missing = null;
        Stream? Asset(string extension)
        {
            assetReads++;
            return missing == "all" || missing == extension ? null : new MemoryStream(extension == "png" ? TestPng : testWave);
        }
        IDisposable Play(short[] samples, int channels, int rate)
        {
            attempts++;
            if (deviceUnavailable) throw new IOException("Test audio output unavailable.");
            var output = new Output(samples, channels, rate);
            outputs.Add(output);
            return output;
        }
        void Frame(bool decide = false)
        {
            Time.frameCount++;
            GRInputManager.ConfirmHeld = decide;
            ToranDialogueInput.ObserveControls();
            ToranNativeDialogue.Update(host, Asset, Play);
        }
        UIMessageWindow Open()
        {
            for (int i = 0; i < 8; i++) Frame();
            Check(ToranNativeDialogue.OwnsInput, "The pickup did not open through native dialogue.");
            return UIMessageWindow.Latest!;
        }

        try
        {
            ChapterManager.GR1Instance.activeChapter = new FieldChapter();
            OldSrcBase.game_work = new();
            var run = ToranCampaign.Current = new();
            SoundManager.SEMute = false;
            SoundManager.SEVolume = .4f;
            run.Notify("Found 10 arrows.");
            run.Notify("Found 10 arrows.", arrows: true);
            run.Notify("Found 10 arrows.", arrows: true);
            var ordinary = Open();
            Check(assetReads == 0 && ordinary.Text == "Found 10 arrows." && run.Dialogue.Count == 2,
                "A matching ordinary line triggered the media or suppressed the real pickup.");
            Frame(true);
            var pickup = Open();
            var icon = RawImage.Last!;
            Check(pickup.Text == "Found 10 arrows." && icon.texture!.filterMode == FilterMode.Point && !icon.raycastTarget &&
                icon.rectTransform.Parent == pickup.messageTextList[0].rectTransform &&
                icon.rectTransform.sizeDelta == new Vector2(42, 48) && pickup.messageTextList.All(line => line.margin.x == 50),
                "The transparent icon did not reserve text space at an integer scale inside the native window.");
            Check(assetReads == 2 && attempts == 1 &&
                outputs is [{ Channels: 2, Rate: 44100, Samples: [-13107, 6554, 13107, -400], Releases: 0 }],
                "The pickup did not play one interleaved stereo sound at the native effects level.");

            Frame();
            Frame(true);
            Check(outputs[0].Releases == 1 && icon.gameObject!.Destroyed && icon.texture!.Destroyed &&
                pickup.messageTextList.All(line => line.margin.x == 0) && attempts == 1,
                "Dismissing the pickup leaked assets, text indentation or replayed audio.");
            run.Notify("A custom seal receipt.\n\nAn edited keepsake line.", arrows: true);
            pickup = Open();
            Frame(true);
            Check(pickup.Text == "An edited keepsake line." && attempts == 2 && outputs[1].Releases == 0 && assetReads == 4,
                "Custom text or a page turn changed the media trigger.");

            icon = RawImage.Last!;
            manager.hdMessageWindow = new() { IsOpen = true };
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed && outputs[1].Releases == 1,
                "A competing native dialogue retained the custom media.");
            manager.hdMessageWindow = null;
            pickup = Open();
            Check(pickup.Text == "A custom seal receipt." && attempts == 2 && assetReads == 4,
                "Restoring an interrupted receipt replayed its media.");
            Frame(true);
            Frame();
            Frame(true);

            run.Notify("Another chest receipt.", arrows: true);
            pickup = Open();
            icon = RawImage.Last!;
            OldSrcBase.game_work.party_data.map_no++;
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed && outputs[2].Releases == 1,
                "A room change retained the pickup image or sound.");

            run = ToranCampaign.Current = new();
            SoundManager.SEMute = true;
            run.Notify("A pickup with sound effects muted.", arrows: true);
            pickup = Open();
            icon = RawImage.Last!;
            Check(attempts == 3 && assetReads == 7 && icon.gameObject!.activeInHierarchy,
                "Muting effects also hid the image, or the sound bypassed the native mute setting.");

            run = ToranCampaign.Current = new();
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed, "A campaign load retained the pickup image.");
            SoundManager.SEMute = false;
            SoundManager.SEVolume = 0;
            run.Notify("Silent pickup.", arrows: true);
            pickup = Open();
            Check(attempts == 3 && assetReads == 8 && RawImage.Last!.gameObject!.activeInHierarchy,
                "Zero effects volume loaded sound data, opened a sound device or hid the image.");
            Frame(true);

            SoundManager.SEVolume = 1;
            missing = "all";
            run.Notify("The arrow text still displays.", arrows: true);
            var fallback = Open();
            Check(fallback.Text == "The arrow text still displays." && fallback.messageTextList.All(line => line.margin.x == 0) &&
                attempts == 3,
                "Missing media removed the receipt, changed the layout or played an unrelated sound.");
            Frame(true);
            Check(run.Dialogue.Count == 0, "The fallback receipt could not be dismissed.");

            missing = "wav";
            run.Notify("No sound file.", arrows: true);
            pickup = Open();
            Check(attempts == 3 && RawImage.Last!.gameObject!.activeInHierarchy, "Missing audio also removed the icon.");
            Frame(true);

            missing = null;
            deviceUnavailable = true;
            run.Notify("Found 10 arrows.", arrows: true);
            pickup = Open();
            Check(pickup.Text == "Found 10 arrows." && attempts == 4 && outputs.Count == 3 && RawImage.Last!.gameObject!.activeInHierarchy,
                "An unavailable audio device interfered with the pickup.");
            Frame(true);
            Check(run.Dialogue.Count == 0 && RawImage.Last!.gameObject!.Destroyed, "An output failure prevented dismissal.");

            deviceUnavailable = false;
            missing = "png";
            run.Notify("Another 10 arrows.", arrows: true);
            pickup = Open();
            Check(attempts == 5 && outputs[3].Samples is [short.MinValue, 16384, short.MaxValue, -1001] &&
                pickup.messageTextList.All(line => line.margin.x == 0), "A missing image or prior output failure suppressed the next sound.");
            ToranCampaign.Current = new();
            Frame();
            Check(outputs.All(output => output.Releases == 1), "Pickup sound handles were leaked or released more than once.");
        }
        finally
        {
            ToranCampaign.Current = null;
            ToranNativeDialogue.Update(host, Asset, Play);
            ToranCampaign.Current = previous;
            OldSrcBase.game_work = previousGame;
            ChapterManager.GR1Instance.activeChapter = chapter;
            manager.hdMessageWindow = stock;
            GRInputManager.ConfirmHeld = false;
            SoundManager.SEVolume = priorVolume;
            SoundManager.SEMute = priorMute;
        }
        Console.WriteLine("Verified arrow-only presentation, stereo PCM, mute, page turns, interruptions, output failure and media cleanup.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
