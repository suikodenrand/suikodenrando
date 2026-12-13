using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranDialogueInputTests
{
    internal static void Run()
    {
        var previousRun = ToranCampaign.Current;
        var previousGame = OldSrcBase.game_work;
        var previousPad = OldSrcBase.sys_work;
        try
        {
            var pages = ToranDialoguePages.Wrap("First prize.\nAnother reward.\nNext page.", 2, line => line.Length <= 20);
            Check(pages.ToArray() is [["First prize.", "Another reward."], ["Next page."]],
                "A hand-written line break joined two messages or duplicated text.");
            var manual = ToranDialoguePages.Wrap("\r\nHello!\r\n \r\n\r\nabcdefghij\nNow.\n\n", 2, line => line.Length <= 5);
            Check(manual.ToArray() is [["Hello", "!"], ["abcde", "fghij"], ["Now."]],
                "A long word overflowed or consecutive blank lines produced an empty page.");
            var pause = ToranDialoguePages.Wrap("Wait.\n\nPunchline!", 2, line => line.Length <= 20);
            Check(pause.ToArray() is [["Wait."], ["Punchline!"]],
                "Manual break after a single short line was lost.");
            var run = ToranCampaign.Current = new ToranCampaign();
            var party = (OldSrcBase.game_work = new()).party_data;
            run.Notify("A courier has a message.");
            Check(!ToranDialogueInput.Ready(run), "Queueing a message during room initialization incorrectly marked the chapter as playable.");
            UIManager.IsFadeInEnd = false;
            ToranDialogueInput.ObserveControls();
            Check(!ToranDialogueInput.Ready(run), "A player-control tick opened dialogue over an unfinished native fade.");
            UIManager.IsFadeInEnd = true;
            Check(ToranDialogueInput.Ready(run), "The normal native movement loop did not release queued dialogue.");
            var reading = new ToranDialogueInput.Reading();
            Check(!reading.Matches(new ToranCampaign()), "The page leaked to a different campaign.");
            party.map_no++;
            Check(!ToranDialogueInput.Ready(run) && !ToranDialogueInput.Ready(new ToranCampaign()), "A stale map or campaign claimed input on a new map.");
            ToranDialogueInput.ObserveControls();
            Check(!reading.Matches(run), "A fresh movement tick hid a room change.");
            party.map_no--;
            ToranDialogueInput.ObserveControls();
            UnityEngine.Time.realtimeSinceStartupAsDouble += .5;
            Check(!ToranDialogueInput.Ready(run), "A transition reused an old player-control tick.");
            var pad = OldSrcBase.sys_work = new SYS_WORK { PadData = 1, PadTrig = 2, PadNTrig = 4, PadRTrig = 8 };
            ToranPannu.OwnsInput = true;
            ToranDiscoveryDialogueInput.Postfix();
            Check((pad.PadData | pad.PadTrig | pad.PadNTrig | pad.PadRTrig) == 0, "Board commands reached the field.");
            ToranPannu.OwnsInput = false;
            pad.PadData = pad.PadTrig = pad.PadNTrig = pad.PadRTrig = 0x1020;
            ToranDiscoveryDialogueInput.Postfix();
            Check((pad.PadData & pad.PadTrig & pad.PadNTrig & pad.PadRTrig) == 0x1020, "Field input remained locked after the battle.");
            ToranDialogueInput.FilterPad(pad, true);
            Check((pad.PadData | pad.PadTrig | pad.PadNTrig | pad.PadRTrig) == 0, "The stock map received the message button.");
            ToranDialogueInput.Acknowledge(run);
            Check(run.Dialogue.Count == 0, "The accepted NPC line could be replayed if a room transition interrupted closing.");
            GRInputManager.ConfirmHeld = true;
            for (int tick = 0; tick < 3; tick++)
            {
                UnityEngine.Time.frameCount++;
                pad.PadData = pad.PadTrig = 0x1020;
                ToranDialogueInput.FilterPad(pad, false);
                Check(pad.PadData == 0x1000 && pad.PadTrig == 0x1000, "Dismissing the NPC repeated the interaction or stole movement.");
            }
            GRInputManager.ConfirmHeld = false;
            UnityEngine.Time.frameCount++;
            ToranDialogueInput.FilterPad(pad, false);
            GRInputManager.ConfirmHeld = true;
            pad.PadTrig = 0x20;
            ToranDialogueInput.FilterPad(pad, false);
            Check(pad.PadTrig == 0x20, "A fresh press could not talk to the fountain NPC again.");
            GRInputManager.ConfirmHeld = false;
            ResumeNotice(run);
        }
        finally
        {
            UnityEngine.Application.isFocused = true;
            GRInputManager.Pause = GRInputManager.ConfirmHeld = false;
            ToranCampaign.Current = previousRun;
            ToranPannu.OwnsInput = false;
            OldSrcBase.sys_work = previousPad;
            OldSrcBase.game_work = previousGame;
        }
    }

    private static void ResumeNotice(ToranCampaign run)
    {
        var host = new UnityEngine.MonoBehaviour();
        var chapter = ChapterManager.GR1Instance.activeChapter;
        ChapterManager.GR1Instance.activeChapter = new FieldChapter();
        void Frame(bool decide = false, bool poll = true)
        {
            UnityEngine.Time.frameCount++;
            GRInputManager.ConfirmHeld = decide;
            if (poll) ToranDialogueInput.ObserveControls();
            ToranNativeDialogue.Update(host);
        }
        try
        {
            run.Notify("One\n\nTwo\n\nThree\n\nFour");
            for (int i = 0; i < 8; i++) Frame();
            var window = Share.UI.Window.UIMessageWindow.Latest!;
            Frame(true); Frame(); Frame(true);
            Check(window.Text == "Three" && ToranNativeDialogue.OwnsInput, "Cannot reach the third page.");
            UnityEngine.Application.isFocused = false;
            Frame(false, false);
            UnityEngine.Time.realtimeSinceStartupAsDouble += 10;
            UnityEngine.Application.isFocused = true;
            Frame(false, false);
            Frame();
            GRInputManager.Pause = true;
            Frame();
            GRInputManager.Pause = false;
            Frame(true); Frame();
            Check(!window.gameObject.Destroyed && window.Text == "Three" && run.Dialogue.Count == 1 &&
                ToranNativeDialogue.OwnsInput, "Refocusing or unpausing discarded or skipped the current page.");
            Frame(true); Frame();
            Check(window.Text == "Four", "The resumed message did not advance by one page.");
            Frame(true); Frame();
            Check(run.Dialogue.Count == 0 && !window.IsOpen && !ToranNativeDialogue.OwnsInput, "Acknowledgement failed.");
        }
        finally
        {
            ToranCampaign.Current = null;
            ToranNativeDialogue.Update(host);
            ChapterManager.GR1Instance.activeChapter = chapter;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
