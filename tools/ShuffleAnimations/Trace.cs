extern alias GSD1;
extern alias GSD2;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace StarsOfDestiny.ShuffleAnimations;

public sealed partial class Plugin
{
    private static class Trace
    {
        internal static readonly bool Enabled = Environment.GetEnvironmentVariable("SOD_ANIMATION_TRACE") == "1";
        private static int _left = 384;
        private static readonly Dictionary<IntPtr, Probe> Watches = new();
        private static string _lastI = "", _lastII = "";
        private static bool Live => Enabled && _left > 0;
        private sealed class Probe
        {
            internal int Pattern;
            internal IntPtr Renderer, Sprite;
            internal bool Visible;
            internal int Slot;
        }

        internal static void Install(Harmony h)
        {
            if (!Enabled) return;
            foreach (var type in new[] { typeof(AfterFrame), typeof(Writer), typeof(ContinueI), typeof(ContinueII) })
                try { h.CreateClassProcessor(type).Patch(); }
                catch (Exception ex) { _log.LogWarning("Trace unavailable " + type.Name + " " + ex.GetType().Name); }
            Write("enabled limit=384");
        }
        private static void Write(string message)
        {
            if (!Live) return;
            try
            {
                _log.LogInfo($"AnimTrace frame={UnityEngine.Time.frameCount} {message}");
                if (--_left == 0) { Watches.Clear(); _log.LogInfo("AnimTrace budget exhausted"); }
            }
            catch { _left = 0; Watches.Clear(); }
        }
        internal static void Event(Hold h, string message)
        {
            if (Live) Write($"held owner={h.Owner} slot={h.Slot} p={h.Pattern} role={h.Role} donor={h.Donor} {message}");
        }
        internal static void Reset(string reason)
        {
            if (Live && Watches.Count > 0) Write("reset " + reason);
        }
        internal static void End(IntPtr owner) { if (Live) Watches.Remove(owner); }

        private static string Context(int g)
        {
            int role = g == 1 ? 8 : 1;
            bool admitted = _screenSession(out int sg) != null && sg == g;
            bool active = _session(out int ag) != null && ag == g;
            int saved = admitted ? _screenActor(g, role) : -1;
            bool ready = _current(out int game, out int actor, out _, out _) && game == g;
            string proxy = "n/a";
            if (g == 1 && active && saved >= 0 && saved != 8)
            {
                // Query only on trace transitions. The optional bridge deliberately
                // reports readiness rather than exposing an actual player object.
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var rt = _current.Method.DeclaringType?.Assembly.GetType("SuikodenRandomizer.AvatarPlugin.AvatarRuntime");
                var current = rt?.GetProperty("Current", flags)?.GetValue(null) ?? rt?.GetField("Current", flags)?.GetValue(null);
                if (current != null && rt?.GetMethod("ProxyFor", flags) is { } lookup)
                    proxy = lookup.Invoke(current, new object[] { 8 }) == null ? "missing" : "present";
            }
            return $"admitted={admitted} saved={saved} active={active} ready={ready} actor={(ready ? actor : -1)} proxy={proxy}";
        }

        internal static void Begin(OPDSprite op, int p)
        {
            if (!Live) return;
            Watches.Remove(op.Pointer);
            if (op.data is not { } b || Watches.Count >= 16) return;
            int game = (b.path, b.id, b.anime_kazu, b.pattern_kazu) switch
            {
                ("opd_res", "gameover_00", 8, 10) when (uint)p < 10 => 1,
                ("system", "over_08", 6, 33) when (uint)p < 33 => 2,
                ("vil", "va8_map_00_00", 37, 37) when p >= 30 && p <= 34 => 1,
                ("vil", "va2_map_00_00", 93, 95) when p == 90 || p == 91 => 1,
                _ => 0
            };
            if (game == 0) return;
            int slot = p == 90 || p == 91 ? 5 : game == 2 && p < 25 ? 1 : 0;
            if (op.objList is not { } list || list.Count <= slot || !list[slot]) return;
            var t = list[slot];
            Watches[op.Pointer] = new Probe { Pattern = p, Slot = slot, Renderer = t.Pointer, Sprite = t.sprite?.Pointer ?? IntPtr.Zero };
            Write($"request S{game} {b.id} owner={op.Pointer} p={p} slot={slot} renderer={t.Pointer} original={t.sprite?.Pointer} {Context(game)}");
        }
        internal static void Sample(OPDSprite op, string stage)
        {
            if (!Live) return;
            try
            {
                if (!Watches.TryGetValue(op.Pointer, out var v) || op.objList is not { } list ||
                    list.Count <= v.Slot || !list[v.Slot] || list[v.Slot].Pointer != v.Renderer) return;
                var t = list[v.Slot];
                var now = t.sprite?.Pointer ?? IntPtr.Zero;
                bool visible = t._meshRenderer && t._meshRenderer.enabled && t._meshRenderer.gameObject.activeInHierarchy && t._meshRenderer.isVisible;
                bool first = !v.Visible && visible;
                if (stage == "initial" || first || now != v.Sprite)
                    Write($"{stage} owner={op.Pointer} p={v.Pattern} sprite={now} texture={t.sprite?.texture?.Pointer} firstVisible={first} visible={visible} changed={now != v.Sprite}");
                v.Visible |= visible; v.Sprite = now;
            }
            catch (Exception ex) { Write("sample unavailable " + ex.GetType().Name); }
        }

        [HarmonyPatch(typeof(OPDSprite), "LateUpdate")]
        private static class AfterFrame
        {
            [HarmonyPostfix]
            private static void Postfix(OPDSprite __instance) => Sample(__instance, "late");
        }

        [HarmonyPatch(typeof(GRSpriteRenderer), "set_sprite")]
        private static class Writer
        {
            [HarmonyPostfix]
            private static void Postfix(GRSpriteRenderer __instance)
            {
                if (!Live || Watches.Count == 0) return;
                try
                {
                    foreach (var entry in Watches)
                        if (entry.Value.Renderer == __instance.Pointer)
                        {
                            Write($"setter owner={entry.Key} p={entry.Value.Pattern} renderer={__instance.Pointer} previous={entry.Value.Sprite} now={__instance.sprite?.Pointer}");
                            break;
                        }
                }
                catch (Exception ex) { Write("writer unavailable " + ex.GetType().Name); }
            }
        }
        [HarmonyPatch(typeof(GSD1.Go_ws_main), "go_coin_loop")]
        private static class ContinueI
        {
            [HarmonyPostfix]
            private static void Postfix(GSD1.Go_ws_main __instance)
            {
                if (!Live) return;
                try
                {
                    var a = __instance.anime_shu;
                    string branch = $"S1 step={__instance.go_main_coin_step} next={__instance.main_coin_next_step} quit={__instance.gameover_akirame_flg}";
                    if (a?.opd_data?.id != "gameover_00" || a.opd_data.path != "opd_res")
                    {
                        if (_lastI != branch) Write($"{branch} missing=gameover_00 {Context(1)}");
                        _lastI = branch;
                        return;
                    }
                    string key = $"{branch} row={a.anime_no} index={a.pattern_no} p={a.opd_sprite?.currentPatternNumber} owner={a.opd_sprite?.Pointer}";
                    if (_lastI == key) return;
                    _lastI = key;
                    Write($"{key} timer={a.timer} {Context(1)}");
                }
                catch (Exception ex) { Write("S1 timing unavailable " + ex.GetType().Name); }
            }
        }
        [HarmonyPatch(typeof(GSD2.over_main), "go_main")]
        private static class ContinueII
        {
            [HarmonyPostfix]
            private static void Postfix(GSD2.over_main __instance)
            {
                if (!Live) return;
                try
                {
                    var a = __instance.go?.anime;
                    if (a?.data?.id != "over_08" || a.data.path != "system") return;
                    string key = $"S2 step={__instance.go!.step} row={a.anime_no} index={a.timer_no} p={a.pattern_no}";
                    if (_lastII == key) return;
                    _lastII = key;
                    Write($"{key} timer={a.timer} owner={a.opdSprite?.Pointer} {Context(2)}");
                }
                catch (Exception ex) { Write("S2 timing unavailable " + ex.GetType().Name); }
            }
        }
    }
}
