using System;
using SuikodenRandomizer.AvatarPlugin;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin
{
    // The field owns proximity and movement. This test exercises the input sampler at that boundary.
    internal static partial class ToranDiscoveryAirship
    {
        internal static bool InRange = true;
        internal static bool Flying;
        internal static bool UsingWorld => false;
        internal static bool CanOpenWorldMap(double now) => true;
        internal static bool IsFlying(ToranCampaign campaign) => Flying && ToranCampaign.Current == campaign;
        internal static bool CanInteract(ToranCampaign campaign, Fmain_c field) => InRange;
        internal static void ClearQueuedInput() { }
    }
}

internal static class ToranAirshipInputTests
{
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    // A field tick can run before or after the overlay's Update, or skip a render frame.
    private static void NextFrame(double seconds = 1.0 / 144)
    {
        Time.frameCount++;
        Time.realtimeSinceStartupAsDouble += seconds;
    }

    internal static void Run()
    {
        var campaign = ToranCampaign.Current = new();
        var field = OldSrcBase.global_work.fmain_c = new() { auto_exe = byte.MaxValue };
        OldSrcBase.game_work.party_data.field_village_flag = 1;
        var manager = GRInputManager.Instance;
        var pad = manager.gsdPlayerInput.GamePadBase.Square;
        var key = manager.gsdPlayerInput.KeybordBase.Square;
        manager.keys[GRInputManager.Type.Menu] = new() { action = new() { pad } };
        var steps = ChapterManager.GR1Instance.g1_game_step;
        steps.Add(new());
        ToranAirshipInput.Clear();
        ToranAirshipInput.SetContext(campaign, field, true);
        NextFrame();
        pad.Press();
        OldSrcBase.sys_work.PadTrig = 0x81;
        ToranAirshipInput.Update();
        NextFrame();
        campaign.HasAirship = true;
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress() && OldSrcBase.sys_work.PadTrig == 0x81,
            "An input from before construction was claimed by the newly built airship.");

        NextFrame();
        pad.Press();
        ToranAirshipInput.Update();
        NextFrame();
        ToranAirshipInput.Update();
        OldSrcBase.sys_work.PadTrig = 0x81;
        Check(ToranAirshipInput.TakePress(), "A one-frame controller tap disappeared before the next field tick.");
        Check(OldSrcBase.sys_work.PadTrig == 1, "The buffered controller tap also triggered the native field menu.");
        Check(!ToranAirshipInput.TakePress(), "A second field tick reused the first controller tap.");

        NextFrame();
        key.Press();
        OldSrcBase.sys_work.PadTrig = 0x81;
        Check(ToranAirshipInput.TakePress(), "A keyboard tap before the overlay Update was ignored.");
        Check(OldSrcBase.sys_work.PadTrig == 0x81, "The keyboard tap suppressed a different binding's menu press.");
        ToranAirshipInput.Update();
        NextFrame();
        Check(!ToranAirshipInput.TakePress(), "The later overlay Update turned the same press into another action.");

        var otherMenuKey = new UnityEngine.InputSystem.InputAction();
        manager.keys[GRInputManager.Type.Menu].action.Add(otherMenuKey);
        NextFrame();
        pad.Press();
        ToranAirshipInput.Update();
        NextFrame();
        otherMenuKey.Press();
        OldSrcBase.sys_work.PadTrig = 0x81;
        Check(ToranAirshipInput.TakePress() && OldSrcBase.sys_work.PadTrig == 0x81,
            "A delayed airship action swallowed an independent menu key on its consumption frame.");

        NextFrame();
        pad.Press();
        ToranAirshipInput.Update();
        ToranAirshipInput.SetContext(campaign, field, false);
        NextFrame();
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress(), "Leaving and reentering boarding range kept a previous tap.");

        NextFrame();
        ToranDiscoveryAirship.InRange = false;
        pad.Press();
        OldSrcBase.sys_work.PadTrig = 0x81;
        ToranAirshipInput.Update();
        NextFrame();
        ToranDiscoveryAirship.InRange = true;
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress() && OldSrcBase.sys_work.PadTrig == 0x81,
            "A menu press outside boarding range was captured before the next field tick.");

        NextFrame();
        ChapterManager.GR1Instance.activeChapter = new Chapter();
        key.Press();
        ToranAirshipInput.Update();
        NextFrame();
        ChapterManager.GR1Instance.activeChapter = new FieldChapter();
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress(), "A tap in another chapter carried into field input.");

        NextFrame();
        var fieldStep = steps[0];
        steps[0] = new(); // The status menu can borrow the active field chapter and field slot.
        key.Press();
        ToranAirshipInput.Update();
        NextFrame();
        steps[0] = fieldStep;
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress(), "A tap inside the status menu carried into the resumed field.");

        NextFrame();
        key.Press();
        ToranAirshipInput.Update();
        NextFrame();
        GRInputManager.Pause = true;
        ToranAirshipInput.Update();
        GRInputManager.Pause = false;
        NextFrame();
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress(), "A keyboard tap during the previous field state survived pausing.");

        NextFrame();
        pad.Press();
        ToranAirshipInput.Update();
        NextFrame();
        Application.isFocused = false;
        ToranAirshipInput.Update();
        Application.isFocused = true;
        NextFrame();
        ToranAirshipInput.SetContext(campaign, field, true);
        Check(!ToranAirshipInput.TakePress(), "Refocusing the window replayed an earlier tap.");

        NextFrame();
        pad.Press();
        ToranAirshipInput.Update();
        NextFrame();
        var nextField = OldSrcBase.global_work.fmain_c = new() { auto_exe = byte.MaxValue };
        ToranAirshipInput.SetContext(campaign, nextField, true);
        Check(!ToranAirshipInput.TakePress(), "A different field inherited the previous field's buffered tap.");

        NextFrame();
        key.Press();
        ToranAirshipInput.Update();
        NextFrame(5);
        Check(!ToranAirshipInput.TakePress(), "A stale tap fired after a long break between field ticks.");

        NextFrame();
        steps.Clear();
        ToranAirshipInput.SetContext(campaign, nextField, true);
        pad.Press();
        ToranAirshipInput.Update();
        NextFrame();
        Check(!ToranAirshipInput.TakePress(), "A render-frame tap was accepted with no identifiable native field step.");
        NextFrame();
        key.Press();
        Check(ToranAirshipInput.TakePress(), "The field's own binding was disabled without a native step delegate.");
        ToranAirshipInput.Clear();
    }
}
