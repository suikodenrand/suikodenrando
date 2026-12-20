extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.Suikoden2Plugin;
using Manager = GSD2.BattleManager;

namespace SuikodenRandomizer.Unified;

// Keep the normal three-slot battle layout, including native input, MP,
// targeting and spell resolution. Only the hero can get a longer list.
internal static class S2BattleStoryRune
{
    internal static Func<byte>? ReadOrdinaryRune { get; set; }
    private const int Hero = 1, Hand = 1, Shield = 13;
    private static Choice? _choice;

    internal static void Reset() => _choice = null;

    private static bool HeroSelected(GSD2.BATTLE_WORK work, int index)
    {
        if (work is not { player_kazu: >= 1 and <= 6 } || (uint)index >= work.player_kazu ||
            work.pm_data is not { } actors || index >= actors.Count ||
            actors[index] is not { chara_id: Hero, party_player_no: < 6 } actor ||
            work.c_varia_dat is not { } rows || index >= rows.Count ||
            rows[index] is not { mon_eqp: { Count: 3 } runes } fighter || runes[Hand] != Shield ||
            GSD2.OldSrcBase.game_work is not { } game ||
            game.party_data?.party_cha_no is not { Count: >= 6 } party || party[actor.party_player_no] != Hero ||
            game.chara_data?.c_varia_dat is not { Count: > Hero } roster ||
            roster.Pointer == rows.Pointer || roster[Hero]?.Pointer != fighter.Pointer) return false;
        return true;
    }

    // BattleManager.PlayerInit copies references from the persistent roster
    // to a separate array in battle order. Never write to the roster or its
    // rune array. Only the battle row and the menu's cached reference change.
    internal sealed class Choice
    {
        private readonly GSD2.BATTLE_WORK _work;
        private readonly GSD2.PM_DATA _actor;
        private readonly GSD2.C_VARIA_DAT _original;
        private readonly int _index;
        private GSD2.C_VARIA_DAT? _page;
        private GSD2.WINDOW_WORK? _window;
        private readonly S2BattlePages _pages;
        private int _queuedSpell = -1;
        private sbyte _displaySlot, _nativeSlot;
        private bool _extra, _resolving;
        internal readonly byte Rune;
        internal Choice(GSD2.BATTLE_WORK work, int index, byte rune)
        {
            _work = work;
            _index = index;
            Rune = rune;
            _actor = work.pm_data[index];
            _original = work.c_varia_dat[index];
            var runes = _original.mon_eqp;
            _pages = new S2BattlePages(runes[0], runes[Hand], runes[2], rune);
        }

        internal bool Matches(GSD2.BATTLE_WORK work, int index) =>
            work.Pointer == _work.Pointer && index == _index && HeroSelected(work, index) &&
            work.pm_data[index].Pointer == _actor.Pointer && work.c_varia_dat[index].Pointer == _original.Pointer;

        internal void Reopen() => _queuedSpell = -1;

        internal void Remember(GSD2.BATTLE_WORK work, int slot)
        {
            if (slot != _index || work.Pointer != _work.Pointer || _page == null ||
                work.c_varia_dat[slot]?.Pointer != _page.Pointer) return;
            _queuedSpell = -1;
            if (_actor is not { c_koudou: 2, c_monsyo: >= 0 and < 3, c_item: >= 0 }) return;
            _displaySlot = _actor.c_monsyo;
            byte id = _pages[_displaySlot];
            _extra = id == Rune;
            // Use the original body position again during action calculation.
            // For the extra rune, the physical right hand is free in the
            // detached battle record, never in the campaign's own roster.
            _nativeSlot = Hand;
            if (!_extra)
            {
                if (id == _original.mon_eqp[_displaySlot]) return;
                if (id == _original.mon_eqp[0]) _nativeSlot = 0;
                else if (id == _original.mon_eqp[2]) _nativeSlot = 2;
                else if (id != Shield) return;
            }
            _queuedSpell = _actor.c_item;
        }

        internal bool ClaimedBy(GSD2.BattlePlayerCharacter actor) =>
            _queuedSpell >= 0 && actor.Pointer == _actor.Pointer && actor.c_koudou == 2 &&
            actor.c_monsyo == _displaySlot && actor.c_item == _queuedSpell && Matches(actor.battle_work, actor.chara_no);

        internal void Enter(GSD2.WINDOW_WORK? window)
        {
            _window = window;
            _resolving = window == null;
            try
            {
                if (_resolving) _actor.c_monsyo = _nativeSlot;
                if (_resolving && !_extra) return;
                SetRow();
                Gsd2NativeData.Store(_work.c_varia_dat, _index, _page!);
                if (window != null) window.selected_player_data = _page!;
            }
            catch { Restore(); throw; }
        }

        internal void PrepareList(Manager manager) => _pages.Prepare(manager, _page!, _window!);
        internal void Navigate(Manager manager, string method) => _pages.Navigate(manager, _page!, _window!, method);

        private void SetRow()
        {
            // Share MP, inventory and stats. Only mon_eqp is a private copy.
            _page ??= new GSD2.C_VARIA_DAT { mon_eqp = Gsd2NativeData.Bytes(_original.mon_eqp) };
            var row = _page;
            row.level = _original.level;
            row.exp = _original.exp;
            row.now_hp = _original.now_hp;
            row.max_hp = _original.max_hp;
            row.mp = _original.mp;
            row.para = _original.para;
            row.buki_lv = _original.buki_lv;
            row.buki_mon = _original.buki_mon;
            row.bogu_eqp = _original.bogu_eqp;
            row.item_eqp = _original.item_eqp;
            row.todome = _original.todome;
            if (!_resolving) _pages.Populate(row);
            else
            {
                row.mon_eqp[0] = _original.mon_eqp[0];
                row.mon_eqp[Hand] = Rune;
                row.mon_eqp[2] = _original.mon_eqp[2];
            }
        }

        internal void Restore()
        {
            if (_resolving)
            {
                _resolving = false;
                _actor.c_monsyo = _displaySlot;
            }
            if (_page == null) return;
            try
            {
                if (_work.c_varia_dat[_index]?.Pointer == _page.Pointer)
                    Gsd2NativeData.Store(_work.c_varia_dat, _index, _original);
            }
            finally
            {
                if (_window?.selected_player_data?.Pointer == _page.Pointer) _window.selected_player_data = _original;
                _window = null;
            }
        }
    }

    private static void Failed(Exception error)
    {
        Reset();
        UnifiedPlugin.HostLog.LogWarning("Story Rune Slot II battle page unavailable. " + error.Message);
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.make_command_data))]
    internal static class Prepare
    {
        [HarmonyPrefix]
        internal static void Prefix(Manager __instance, int __0, out Choice? __state)
        {
            __state = null;
            try
            {
                var work = __instance.battle_work;
                if (work is not { battle_phase_no: 3, window_work: { } window } || !HeroSelected(work, __0)) return;
                Reset();
                if (__instance.IsAuto || window.selected_player != __0 ||
                    window.selected_player_data?.Pointer != work.c_varia_dat[__0].Pointer ||
                    work.pm_data[__0] is not { hp: > 0, dead_flg: 0 } ||
                    ReadOrdinaryRune?.Invoke() is not { } rune || rune is not (>= 1 and <= 10 or 12 or 15 or 16))
                    return;
                var choice = new Choice(work, __0, rune);
                choice.Enter(window);
                __state = choice;
                choice.PrepareList(__instance);
                _choice = choice;
            }
            catch (Exception error)
            {
                __state?.Restore();
                __state = null;
                Failed(error);
            }
        }

        [HarmonyFinalizer] internal static void Finalizer(Choice? __state) => __state?.Restore();
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.command01))]
    internal static class Commands
    {
        [HarmonyPrefix]
        internal static void Prefix(Manager __instance)
        {
            if (_choice is not { } choice) return;
            try
            {
                var work = __instance.battle_work;
                if (work?.window_work is not { } window || !choice.Matches(work, window.selected_player)) return;
                if (__instance.IsAuto) Reset();
                else choice.Reopen();
            }
            catch (Exception error) { Failed(error); }
        }
    }

    [HarmonyPatch]
    internal static class Clear
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            foreach (string name in new[] { nameof(Manager.PlayerInit), nameof(Manager.init_player_command),
                nameof(Manager.omakase_window), nameof(Manager.BattleFree) })
                yield return AccessTools.DeclaredMethod(typeof(Manager), name) ?? throw new MissingMethodException(name);
        }

        [HarmonyPrefix] internal static void Prefix() => Reset();
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.CalcPanicCharaAction))]
    internal static class Panic
    {
        [HarmonyPrefix]
        internal static void Prefix(Manager __instance, int __0)
        {
            if (_choice is not { } choice) return;
            try { if (choice.Matches(__instance.battle_work, __0)) Reset(); }
            catch (Exception error) { Failed(error); }
        }
    }

    [HarmonyPatch]
    internal static class Menu
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            foreach (string name in new[] { nameof(Manager.command_magic), nameof(Manager.command_magic00),
                nameof(Manager.command_magic01), nameof(Manager.MagicSelectBeforeFunc) })
                yield return AccessTools.DeclaredMethod(typeof(Manager), name) ?? throw new MissingMethodException(name);
        }

        [HarmonyPrefix]
        internal static void Prefix(Manager __instance, MethodBase __originalMethod, out Choice? __state)
        {
            __state = null;
            if (_choice is not { } choice) return;
            try
            {
                var work = __instance.battle_work;
                if (work?.window_work is not { } window || !choice.Matches(work, window.selected_player) ||
                    window.selected_player_data?.Pointer != work.c_varia_dat[window.selected_player].Pointer) return;
                // Validate the link on opening, then keep the page stable
                // until cancellation or execution. Never silently substitute
                // a different spell after the player chose its targets.
                if (__instance.IsAuto || (__originalMethod.Name == nameof(Manager.command_magic) &&
                    ReadOrdinaryRune?.Invoke() != choice.Rune))
                {
                    Reset();
                    return;
                }
                choice.Enter(window);
                __state = choice;
                choice.Navigate(__instance, __originalMethod.Name);
            }
            catch (Exception error)
            {
                __state?.Restore();
                __state = null;
                Failed(error);
            }
        }

        [HarmonyFinalizer]
        internal static void Finalizer(Choice? __state) => __state?.Restore();
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.make_magic_mokuhyo_data))]
    internal static class Targeting
    {
        // Native command_magic01 has just filled the hand and spell index.
        [HarmonyPostfix]
        internal static void Postfix(Manager __instance, int __0)
        {
            if (_choice is not { } choice) return;
            try { choice.Remember(__instance.battle_work, __0); }
            catch (Exception error) { Failed(error); }
        }
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCalcMagic))]
    internal static class Resolve
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.BattlePlayerCharacter __instance, out Choice? __state)
        {
            __state = null;
            if (_choice is not { } choice) return;
            try
            {
                if (!choice.ClaimedBy(__instance)) return;
                choice.Reopen();
                choice.Enter(null);
                __state = choice;
            }
            catch (Exception error) { Failed(error); }
        }

        [HarmonyFinalizer]
        internal static void Finalizer(Choice? __state) => __state?.Restore();
    }
}
