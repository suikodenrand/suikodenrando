extern alias GSD1;

using System;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.Unified;

// Only the private atlas add-on opts in. Do not publish a wider bank through
// PLAYER_DATA: the very same asset is also used by h2DACreate for NPCs.
internal static class Gsd1ShuffleMovement
{
    private static bool _enabled, _warned;
    private static Projection? _active;
    [ThreadStatic] private static Projection? _building;

    internal sealed record Projection(IntPtr Village, int Actor, IntPtr Proxy,
        Gsd1MovementBank Walk, Gsd1MovementBank Dash)
    {
        internal int Calls;
    }

    internal static void EnableAtlas() => _enabled = true;

    private static bool Shuffled(AvatarRuntime? runtime) =>
        runtime is { IsActive: true, IsFixedRoster: false, State.Profile: { IsOpenWorld: false, IncludesTir: true } };

    internal static Projection? Begin(GSD1.Village_c village)
    {
        var previous = _building;
        _building = null;
        if (previous is null) _active = null;
        var runtime = AvatarRuntime.Current;
        if (!_enabled || runtime is null) return previous;
        try
        {
            if (!Shuffled(runtime) || village.player is null || village.player_normal is null || village.player_dash is null)
                return previous;
            int actor = runtime.MapDisplayId(CombatCatalog.TirId);
            if (actor < 0 || actor == CombatCatalog.TirId ||
                runtime.ProxyFor(CombatCatalog.TirId) is not { } proxy || proxy.Pointer == IntPtr.Zero ||
                proxy.field_data?.opd_data is not { } walk || !runtime.TryGetOriginal(actor, out var original) ||
                original?.field_data?.opd_data?.Pointer != walk.Pointer ||
                village.v_work?.dash_opd is not { } dash || walk.Pointer == dash.Pointer)
                return previous;
            _building = new Projection(village.Pointer, actor, proxy.Pointer,
                Gsd1MovementBank.FindOrCreate(village.Pointer, walk, dash.Pointer, false),
                Gsd1MovementBank.FindOrCreate(village.Pointer, dash, walk.Pointer, true));
        }
        catch (Exception error)
        {
            if (!_warned)
            {
                _warned = true;
                try { runtime.Trace("[SHUFFLE ANIMATIONS] S1 player uses native sprites. " + error.Message); }
                catch (Exception) { /* Diagnostics must not interrupt native sprite creation. */ }
            }
        }
        return previous;
    }

    // InitPlayerSprite creates main, reflection and secondary sprites from
    // the resident role 8 walk bank, then the same three from v_work.dash_opd.
    // Only these calls see the views. The original tables stay installed.
    internal static void Select(GSD1.Village_c village, ref global::OPD_DATA data)
    {
        if (_building is not { Calls: < 6 } scope || scope.Village != village.Pointer) return;
        var next = scope.Calls < 3 ? scope.Walk : scope.Dash;
        if (data?.Pointer != next.Source.Pointer) return;
        data = next.View;
        scope.Calls++;
    }

    internal static void End(Projection? previous, Exception? error)
    {
        var finished = _building;
        _building = previous;
        if (previous is null)
            _active = error is null && finished?.Calls == 6 ? finished : null;
    }

    internal static void Release(GSD1.Village_c village)
    {
        if (!_enabled || _building?.Village == village.Pointer) return;
        if (_active?.Village == village.Pointer) _active = null;
        if (village.player is not null) Gsd1MovementBank.Release(village.Pointer);
    }

    internal static bool TryGetViews(AvatarRuntime first, out IntPtr walk, out IntPtr dash)
    {
        walk = dash = IntPtr.Zero;
        var current = _building ?? _active;
        if (current is not { Calls: > 0 } || !ReferenceEquals(first, AvatarRuntime.Current) || !Shuffled(first) ||
            first.MapDisplayId(CombatCatalog.TirId) != current.Actor ||
            first.ProxyFor(CombatCatalog.TirId) is not { } proxy || proxy.Pointer != current.Proxy ||
            proxy.field_data?.opd_data?.Pointer != current.Walk.Source.Pointer ||
            !current.Walk.Ready || !current.Dash.Ready) return false;
        walk = current.Walk.View.Pointer;
        dash = current.Dash.View.Pointer;
        return true;
    }
}
