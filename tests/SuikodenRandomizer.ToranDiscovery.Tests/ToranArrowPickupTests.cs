using System;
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
        writer.Write(4);
        writer.Write(short.MinValue);
        writer.Write((short)16384);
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
        var priorListener = AudioListener.Last;
        float priorVolume = SoundManager.SEVolume;
        bool priorMute = SoundManager.SEMute;
        var host = new MonoBehaviour();
        var testWave = BuildWave();
        int previousPlays = AudioSource.Plays, assetReads = 0;
        bool missing = false;
        Stream? Asset(string extension)
        {
            assetReads++;
            return missing ? null : new MemoryStream(extension == "png" ? TestPng : testWave);
        }
        void Frame(bool decide = false)
        {
            Time.frameCount++;
            GRInputManager.ConfirmHeld = decide;
            ToranDialogueInput.ObserveControls();
            ToranNativeDialogue.Update(host, Asset);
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
            AudioListener.Last = null;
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
            var source = AudioSource.Last!;
            var clip = source.clip!;
            var listener = AudioListener.Last!;
            Check(pickup.Text == "Found 10 arrows." && icon.texture!.filterMode == FilterMode.Point && !icon.raycastTarget &&
                icon.rectTransform.Parent == pickup.messageTextList[0].rectTransform &&
                icon.rectTransform.sizeDelta == new Vector2(42, 48) && pickup.messageTextList.All(line => line.margin.x == 50),
                "The transparent icon did not reserve text space at an integer scale inside the native window.");
            Check(assetReads == 2 && AudioSource.Plays == previousPlays + 1 && !source.loop && !source.playOnAwake &&
                source.volume == .4f && clip.Frames == 1 && clip.Channels == 2 && clip.Rate == 44100 && !clip.Stream &&
                clip.Samples is [-1f, .5f] && listener.isActiveAndEnabled,
                "The opening did not play one correctly decoded clip at the native effects level.");

            Frame();
            Frame(true);
            Check(source.Stopped && source.Destroyed && clip.Destroyed && listener.Destroyed && !listener.enabled &&
                icon.gameObject!.Destroyed && icon.texture!.Destroyed &&
                pickup.messageTextList.All(line => line.margin.x == 0) && AudioSource.Plays == previousPlays + 1,
                "Dismissing the pickup leaked assets, text indentation or replayed audio.");
            run.Notify("A custom seal receipt.\n\nAn edited keepsake line.", arrows: true);
            pickup = Open();
            Frame(true);
            Check(pickup.Text == "An edited keepsake line." && AudioSource.Plays == previousPlays + 2 && assetReads == 4,
                "Custom text or a page turn changed the media trigger.");

            icon = RawImage.Last!;
            source = AudioSource.Last!;
            manager.hdMessageWindow = new() { IsOpen = true };
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed && source.Stopped,
                "A competing native dialogue retained the custom media.");
            manager.hdMessageWindow = null;
            pickup = Open();
            Check(pickup.Text == "A custom seal receipt." && AudioSource.Plays == previousPlays + 2 && assetReads == 4,
                "Restoring an interrupted receipt replayed its media.");
            Frame(true);
            Frame();
            Frame(true);

            run.Notify("Another chest receipt.", arrows: true);
            var nativeListener = new AudioListener();
            pickup = Open();
            icon = RawImage.Last!;
            source = AudioSource.Last!;
            OldSrcBase.game_work.party_data.map_no++;
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed && source.Stopped &&
                ReferenceEquals(nativeListener, AudioListener.Last) && nativeListener.isActiveAndEnabled,
                "A room change retained the pickup assets or removed the native listener.");

            run = ToranCampaign.Current = new();
            SoundManager.SEMute = true;
            run.Notify("A pickup with sound effects muted.", arrows: true);
            pickup = Open();
            icon = RawImage.Last!;
            Check(AudioSource.Plays == previousPlays + 3 && icon.gameObject!.activeInHierarchy,
                "Muting effects also hid the image, or the sound bypassed the native mute setting.");

            run = ToranCampaign.Current = new();
            Frame();
            Check(pickup.gameObject.Destroyed && icon.gameObject!.Destroyed, "A campaign load retained the pickup image.");
            SoundManager.SEMute = false;
            missing = true;
            run.Notify("The arrow text still displays.", arrows: true);
            var fallback = Open();
            Check(fallback.Text == "The arrow text still displays." && fallback.messageTextList.All(line => line.margin.x == 0) &&
                assetReads == 10 && AudioSource.Plays == previousPlays + 3,
                "Missing media removed the receipt, changed the layout or played an unrelated sound.");
            Frame(true);
            Check(run.Dialogue.Count == 0, "The fallback receipt could not be dismissed.");
        }
        finally
        {
            ToranCampaign.Current = null;
            ToranNativeDialogue.Update(host);
            ToranCampaign.Current = previous;
            OldSrcBase.game_work = previousGame;
            ChapterManager.GR1Instance.activeChapter = chapter;
            manager.hdMessageWindow = stock;
            GRInputManager.ConfirmHeld = false;
            AudioListener.Last = priorListener;
            SoundManager.SEVolume = priorVolume;
            SoundManager.SEMute = priorMute;
        }
        Console.WriteLine("Verified arrow-only native presentation, page turns, interruptions, travel and missing media.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
