extern alias GSD1;

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipInput
{
    private const uint FieldMenu = 0x80;
    private const double BufferSeconds = 0.35;
    private static ToranCampaign? _campaign;
    private static GSD1.Fmain_c? _field;
    private static int _step;
    private static IntPtr _stepPointer;
    private static bool _eligible;
    private static int _edgeFrame = -1, _claimedMenuFrame = -1;
    private static double _pressExpires = double.NegativeInfinity;
    private static bool _pressUsesMenu;
    private static string _label = "X / V";
    private static double _refreshLabel;

    internal static string Label
    {
        get
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _refreshLabel) return _label;
            _refreshLabel = now + 1;
            var inputs = GRInputManager.IsInstantiated ? GRInputManager.Instance?.gsdPlayerInput : null;
            var keyboard = inputs?.KeybordBase.Square;
            var binding = keyboard is null ? null : InputActionRebindingExtensions.GetBindingDisplayString(keyboard, 0, default);
            _label = string.IsNullOrWhiteSpace(binding) ? "X / V" : "X / " + binding;
            return _label;
        }
    }

    internal static void Clear()
    {
        if (_field is not null) ToranDiscoveryAirship.ClearQueuedInput();
        _campaign = null;
        _field = null;
        _eligible = false;
        _stepPointer = IntPtr.Zero;
        _pressExpires = double.NegativeInfinity;
        _claimedMenuFrame = -1;
        // Keep _edgeFrame: leaving and reentering in one render frame cannot
        // turn the press that just boarded the ship into a landing press.
    }

    private static bool FieldIsActive(ToranCampaign campaign, GSD1.Fmain_c field, bool fromRender)
    {
        if (!Application.isFocused || !GRInputManager.IsInstantiated || GRInputManager.Pause ||
            !ReferenceEquals(ToranCampaign.Current, campaign) ||
            GSD1.OldSrcBase.game_work?.party_data?.field_village_flag != 1 ||
            field.f_work is not { isLoaded: true } || field.auto_exe != byte.MaxValue ||
            field.field_exit_flg != 0 || field.field_win is not null) return false;
        var activeField = GSD1.OldSrcBase.global_work?.fmain_c;
        var chapter = GSD1.ChapterManager.GR1Instance?.activeChapter;
        // The fieldMain prefix itself identifies the running field if the game
        // hasn't published its chapter or field yet. A render sample needs both.
        return (activeField is null ? !fromRender : activeField.Pointer == field.Pointer) &&
            (chapter is null ? !fromRender : chapter.TryCast<GSD1.FieldChapter>() is not null);
    }

    private static IntPtr StepPointer(int step)
    {
        var steps = GSD1.ChapterManager.GR1Instance?.g1_game_step;
        return steps is not null && (uint)step < steps.Count ? steps[step]?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
    }

    internal static bool InField(GSD1.Fmain_c field) =>
        _field?.Pointer == field.Pointer && _campaign is { } campaign &&
        FieldIsActive(campaign, field, true) && StepPointer(_step) == _stepPointer;

    internal static void SetContext(ToranCampaign campaign, GSD1.Fmain_c field, bool eligible, int step = 0)
    {
        if (!campaign.HasAirship || !FieldIsActive(campaign, field, false))
        {
            Clear();
            return;
        }
        var pointer = StepPointer(step);
        if (!ReferenceEquals(campaign, _campaign) || _field?.Pointer != field.Pointer || _step != step || _stepPointer != pointer)
            Clear();
        if (!eligible && (_eligible || _pressExpires != double.NegativeInfinity))
        {
            _pressExpires = double.NegativeInfinity;
            _claimedMenuFrame = -1;
            ToranDiscoveryAirship.ClearQueuedInput();
        }
        _campaign = campaign;
        _field = field;
        _step = step;
        _stepPointer = pointer;
        _eligible = eligible;
    }

    internal static void Update()
    {
        if (_campaign is not { } campaign || _field is not { } field) return;
        // The status menu can replace fieldMain at the same native step while
        // the party and the active FieldChapter still point to the overworld.
        if (!FieldIsActive(campaign, field, true) || StepPointer(_step) != _stepPointer)
        {
            Clear();
            return;
        }
        if (_stepPointer != IntPtr.Zero) SamplePress(true);
    }

    private static void SamplePress(bool checkDistance)
    {
        int frame = Time.frameCount;
        if (_edgeFrame == frame || GRInputManager.Instance is not { } manager || manager.gsdPlayerInput is not { } inputs) return;
        var pad = inputs.GamePadBase.Square;
        var keyboard = inputs.KeybordBase.Square;
        bool padPressed = pad?.WasPressedThisFrame() == true;
        bool keyPressed = keyboard?.WasPressedThisFrame() == true;
        if (!padPressed && !keyPressed) return;
        _edgeFrame = frame;
        // Native movement changes the destination tile after the field prefix.
        // A tap made as the player enters boarding range belongs to that tile.
        if (checkDistance && !ToranDiscoveryAirship.CanInteract(_campaign!, _field!))
        {
            _pressExpires = double.NegativeInfinity;
            return;
        }
        _pressExpires = Time.realtimeSinceStartupAsDouble + BufferSeconds;
        _pressUsesMenu = false;
        if (manager.keys is { } keys && keys.TryGetValue(GRInputManager.Type.Menu, out var menu) &&
            menu?.action is { } actions)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                if (actions[i] is not { } action) continue;
                if ((padPressed && action.Pointer == pad!.Pointer) || (keyPressed && action.Pointer == keyboard!.Pointer))
                    _pressUsesMenu = true;
                else if (action.WasPressedThisFrame())
                {
                    // A separately bound menu key was pressed at the same time.
                    _pressUsesMenu = false;
                    break;
                }
            }
        }
    }

    private static bool FreshMenuPress()
    {
        if (GRInputManager.Instance?.keys is { } keys && keys.TryGetValue(GRInputManager.Type.Menu, out var menu) &&
            menu?.action is { } actions)
            for (int i = 0; i < actions.Count; i++)
                if (actions[i]?.WasPressedThisFrame() == true) return true;
        return false;
    }

    internal static bool TakePress()
    {
        if (!_eligible) return false;
        // The field prefix and overlay may run in either order on a render frame.
        SamplePress(false);
        int frame = Time.frameCount;
        bool pressed = Time.realtimeSinceStartupAsDouble <= _pressExpires;
        // A new menu input can arrive while a different, earlier Square press
        // is waiting for the game. The native menu still owns that new input.
        if (pressed && _pressUsesMenu && (_edgeFrame == frame || !FreshMenuPress())) _claimedMenuFrame = frame;
        _pressExpires = double.NegativeInfinity;
        // Each native tick can populate PadTrig again in the same render frame.
        if (_claimedMenuFrame == frame && GSD1.OldSrcBase.sys_work is { } native)
            native.PadTrig &= ~FieldMenu;
        return pressed;
    }
}
