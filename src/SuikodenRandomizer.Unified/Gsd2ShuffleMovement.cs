extern alias GSD2;

using System;
using HarmonyLib;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Suikoden2Plugin;

// Use the saved profile, never the launcher's current defaults. Run outside
// Suikoden Fix's own movement prefix/postfix so Toggle Dash still sees its key.
[HarmonyPatch(typeof(GSD2.EVENTCON), nameof(GSD2.EVENTCON.NewEventPlayerMove))]
internal static class Gsd2ShuffleMovement
{
    [ThreadStatic] private static int _playerDepth;
    [ThreadStatic] private static uint _previous;
    [ThreadStatic] private static Gsd2AvatarProfile? _profile;
    internal static bool MovingPlayer => _playerDepth > 0;
    internal readonly record struct Input(GSD2.SYS_WORK? Pad, uint Buttons, bool Projected, bool Entered,
        GRInputManager.SingleKey? Cancel, bool Pressed);

    [HarmonyPrefix, HarmonyPriority(int.MaxValue)]
    internal static void Prefix(out Input __state)
    {
        __state = default;
        var run = Gsd2Runtime.Current;
        if (run?.IsActive != true || run.Profile is not Gsd2AvatarProfile { Mode: "Shuffle", IncludesProtagonist: true } profile)
        {
            _profile = null;
            return;
        }
        var pad = GSD2.OldSrcBase.sys_work;
        if (pad is null) return;
        if (!ReferenceEquals(_profile, profile))
        {
            _previous = 0;
            _profile = profile;
        }
        uint raw = pad.pad_dat;
        bool replacement = run.MapDisplayId(1) != 1;
        var walk = replacement ? Gsd2Graphics.ProjectedHeroWalk() : null;
        bool safe = !replacement || (pad.mcon?.syuopd is { Length: >= 2 } banks &&
            walk is not null && banks[0]?.Pointer == walk.Pointer && Gsd2NpcDirectionAdapters.EightWay(walk));
        uint projected = safe ? raw : Gsd2CardinalInput.Filter(raw, ref _previous);
        if (safe) _previous = 0;
        // Toggle Dash restores its temporary Cancel state in a postfix. A
        // native exception skips that postfix even on a cardinal movement.
        GRInputManager.SingleKey? cancel = null;
        if (GRInputManager.IsInstantiated && GRInputManager.Instance?.keys is { } keys)
            keys.TryGetValue(GRInputManager.Type.Cancel, out cancel);
        bool pressed = cancel?.press == true;
        if (projected != raw) pad.pad_dat = projected;
        if (replacement) _playerDepth++;
        __state = new Input(pad, raw, projected != raw, replacement, cancel, pressed);
    }

    [HarmonyFinalizer]
    internal static void Restore(Input __state, Exception? __exception)
    {
        if (__state.Entered) _playerDepth--;
        if (__state.Pad is { } pad && (__state.Projected || __exception is not null)) pad.pad_dat = __state.Buttons;
        if (__exception is not null && __state.Cancel is { } cancel) cancel.press = __state.Pressed;
    }
}

// EventSyuoAnmTypChange requests bank 1 for a dash. Redirect only this
// player's request. Never replace the resident bank, velocity or event state.
[HarmonyPatch(typeof(GSD2.MACHICON), nameof(GSD2.MACHICON.EPartyFieldOPDS))]
internal static class Gsd2ShuffleDash
{
    [HarmonyPostfix]
    internal static void PlayerBank(GSD2.MACHICON __instance, byte __0, ref global::OPD_DATA? __result)
    {
        if (__0 != 1 || !Gsd2ShuffleMovement.MovingPlayer || __instance.syuopd is not { Length: > 0 } banks) return;
        var walk = banks[0];
        if (walk is null || walk.Pointer == IntPtr.Zero || Gsd2Graphics.ProjectedHeroWalk()?.Pointer != walk.Pointer) return;
        __result = Gsd2NpcDirectionAdapters.Dash(walk) ?? walk;
    }
}
