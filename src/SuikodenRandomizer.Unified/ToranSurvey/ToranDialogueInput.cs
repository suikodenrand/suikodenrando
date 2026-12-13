extern alias GSD1;

using HarmonyLib;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// InitPlayer runs during reconstruction. The native movement handlers run once
// the chapter starts polling the player's controls, including while standing still.
internal static class ToranDialogueInput
{
    private static ToranCampaign? _owner;
    private static (int Field, int Area, int Village, int Room) _location;
    private static double _lastControl;
    private static ToranCampaign? _dismissedRun;
    private static int _dismissedFrame;

    internal static void ObserveControls()
    {
        if (ToranCampaign.Current is not { } run || (run.Dialogue.Count == 0 && run.Liberation is null) ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party) return;
        _owner = run;
        _location = (party.field_village_flag, party.area_no, party.vil_no, party.map_no);
        _lastControl = Time.realtimeSinceStartupAsDouble;
    }

    internal static bool Ready(ToranCampaign run)
    {
        // The player loop can tick less often than Unity renders. A stale observation
        // from another room, campaign or a busy cutscene cannot open a message.
        return ReferenceEquals(run, _owner) && Application.isFocused && GRInputManager.IsInstantiated && !GRInputManager.Pause &&
            GSD1.OldSrcBase.game_work?.party_data is { } party &&
            _location == (party.field_village_flag, party.area_no, party.vil_no, party.map_no) &&
            Time.realtimeSinceStartupAsDouble - _lastControl < .25 && UIManager.IsFadeInEnd;
    }

    // Anchor an open page to the room it was drawn in. ObserveControls can
    // already have polled a different room before the next Unity frame.
    internal sealed class Reading
    {
        private readonly ToranCampaign? _run = _owner;
        private readonly (int Field, int Area, int Village, int Room) _room = _location;
        private bool _suspended;

        internal bool Matches(ToranCampaign run) => ReferenceEquals(_run, run) &&
            GSD1.OldSrcBase.game_work?.party_data is { } party &&
            _room == (party.field_village_flag, party.area_no, party.vil_no, party.map_no);

        internal bool Hold(ToranCampaign run)
        {
            if (!Matches(run)) return false;
            if (!Application.isFocused || !GRInputManager.IsInstantiated || GRInputManager.Pause)
                _suspended = true;
            else if (_suspended && Ready(run) && !GRInputManager.IsPress(GRInputManager.Type.Decide))
                _suspended = false;
            return _suspended;
        }
    }

    internal static void Acknowledge(ToranCampaign run)
    {
        // Record the acknowledgment before starting the asynchronous close.
        // An intervening room transition must not replay this NPC's line.
        run.Dialogue.Dequeue();
        _dismissedRun = run;
        _dismissedFrame = Time.frameCount;
    }

    internal static void FilterPad(GSD1.SYS_WORK? pad, bool reading)
    {
        if (pad == null) return;
        uint mask = uint.MaxValue;
        if (!reading)
        {
            if (_dismissedRun == null) return;
            if (!ReferenceEquals(_dismissedRun, ToranCampaign.Current) ||
                (Time.frameCount != _dismissedFrame && !GRInputManager.IsPress(GRInputManager.Type.Decide)))
            {
                _dismissedRun = null;
                return;
            }
            // A held dismiss button must not become a fresh NPC or door press
            // when PadUpdate sees the previous masked pad. Leave directions live.
            mask = 0x20;
        }
        pad.PadData &= ~mask;
        pad.PadTrig &= ~mask;
        pad.PadNTrig &= ~mask;
        pad.PadRTrig &= ~mask;
    }
}

[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.NewPlayerMove))]
internal static class ToranDiscoveryDialogueVillageInput
{
    [HarmonyPostfix]
    private static void Postfix() => ToranDialogueInput.ObserveControls();
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.padReaction))]
internal static class ToranDiscoveryDialogueFieldInput
{
    [HarmonyPostfix]
    private static void Postfix() => ToranDialogueInput.ObserveControls();
}
