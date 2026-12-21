extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Suikoden2Plugin;
using Command = GSD2.fcommand;
using Menu = ShareUI.Menu.UIMainEmblemMenu;

namespace SuikodenRandomizer.Unified;

// S2 has three fixed physical rows. The right hand can show either rune.
// These indices belong to the field command, not the battle menu.
[HarmonyPatch]
internal static class S2FieldStoryRune
{
    private const int Hero = 1, Hand = 1, Shield = 13;
    private const int Member = 1, ConfirmedHand = 7, Emblem = 14;
    private const uint Left = 0x8000, Right = 0x2000, Vertical = 0x5000;

    private static View? _selected;
    [ThreadStatic] private static View? _active;
    private static string? _lastError;

    // Cache the detached preview, never the equipment change. The game reads
    // C_VARIA_DAT again when selecting a target and spending a charge.
    internal sealed class View
    {
        private readonly StoryRuneSelection _slot;
        private readonly IntPtr _work;
        private readonly int _member;
        private readonly GSD2.C_VARIA_DAT _hero;
        private readonly Il2CppStructArray<byte> _original, _body;

        internal View(StoryRuneSelection slot, Command.COMCON work, GSD2.C_VARIA_DAT hero)
        {
            _slot = slot;
            _work = work.Pointer;
            _member = work.box_pos[Member];
            _hero = hero;
            _original = hero.mon_eqp;
            _body = Gsd2NativeData.Bytes(_original);
            _body[Hand] = slot.Equipped;
        }

        internal bool Matches(StoryRuneSelection slot, Command.COMCON work, GSD2.C_VARIA_DAT hero) =>
            ReferenceEquals(slot, _slot) && slot.Equipped == _body[Hand] &&
            work.Pointer == _work && work.box_pos[Member] == _member &&
            hero.Pointer == _hero.Pointer && hero.mon_eqp.Pointer == _original.Pointer &&
            _original[0] == _body[0] && _original[2] == _body[2];

        internal void Open()
        {
            _active = this;
            _hero.mon_eqp = _body;
        }

        internal void Close()
        {
            if (!ReferenceEquals(_active, this)) return;
            try
            {
                if (_hero.mon_eqp?.Pointer == _body.Pointer) _hero.mon_eqp = _original;
            }
            finally { _active = null; }
        }
    }

    internal static void Reset()
    {
        _selected = null;
        _active?.Close();
    }

    [HarmonyTargetMethods]
    internal static IEnumerable<MethodBase> Targets()
    {
        foreach (string name in new[]
        {
            nameof(Command.CommandMonsyo00), nameof(Command.CommandMonsyo01), // open, party
            nameof(Command.CommandMonsyo10), nameof(Command.CommandMonsyo20), // rune, spell
            nameof(Command.CommandMonsyo30), nameof(Command.CommandMonsyo31)  // all, single target
        })
            yield return AccessTools.DeclaredMethod(typeof(Command), name) ?? throw new MissingMethodException(name);
    }

    // FCSetPartyCno compacts the active party. Resolve the caster by role
    // even when Riou has a different appearance, position or healing target.
    private static Command.COMCON? Caster(GSD2.MACHICON map)
    {
        if (map?.comcon?.TryCast<Command.COMCON>() is not
            {
                party_number: >= 1 and <= 6,
                box_pos: { Count: > Emblem } pos, party_cno: { } party
            } work ||
            pos[Member] >= work.party_number || pos[Member] >= party.Count || party[pos[Member]] != Hero ||
            work.Pointer == IntPtr.Zero || map.Pointer == IntPtr.Zero ||
            GSD2.OldSrcBase.sys_work?.mcon?.Pointer != map.Pointer) return null;
        return work;
    }

    // G2_data_get resolves the current GAME_WORK catalog. The command's
    // copy can be missing or stale when the field menu is reopened.
    private static bool HasSpells(byte id) =>
        GSD2.OldSrcBase.game_work?.ovit_data?.embl_data is { } catalog && id < catalog.Count &&
        catalog[id]?.magic_no is { Count: >= 4 } spells && spells[0] != 0;

    [HarmonyPrefix]
    internal static void Prefix(GSD2.MACHICON __0, MethodBase __originalMethod, out View? __state)
    {
        __state = null;
        if (_active != null) return;
        bool refreshing = false, rune = false;
        try
        {
            string phase = __originalMethod.Name;
            if (phase == nameof(Command.CommandMonsyo00)) { Reset(); return; }
            bool party = phase == nameof(Command.CommandMonsyo01);
            rune = phase == nameof(Command.CommandMonsyo10);
            var input = GSD2.OldSrcBase.sys_work;
            // Only a fresh horizontal press on the member or rune list may
            // switch pages. Leave repeats, mixed input, spells and targets alone.
            bool horizontal = (party || rune) && input != null && input.pad_trg is Left or Right &&
                (input.pad_trg3 & Vertical) == 0;
            if (_selected == null && !horizontal) return;
            if (StoryRuneSlots.Field(2) is not { Equipped: > 0 } slot || Caster(__0) is not { } work ||
                !OrbInventory.HasStoryRune(2) || !HasSpells(slot.Equipped) ||
                GSD2.OldSrcBase.game_work?.chara_data?.c_varia_dat is not { Count: > Hero } roster ||
                roster[Hero] is not { mon_eqp: { Count: 3 } runes } hero || runes[Hand] != Shield ||
                hero.Pointer == IntPtr.Zero)
            {
                _selected = null;
                return;
            }
            if (_selected != null && !_selected.Matches(slot, work, hero)) _selected = null;

            bool toggle = horizontal && (party || work.box_pos[Emblem] == Hand) &&
                GSD2.WindowManager.Instance?.menuWindow?.menuEmblem is { IsChoosable: true };
            if (toggle) _selected = _selected == null ? new View(slot, work, hero) : null;

            if (_selected != null && (party || rune || work.box_pos[ConfirmedHand] == Hand ||
                phase == nameof(Command.CommandMonsyo20)))
            {
                __state = _selected;
                __state.Open();
            }
            if (toggle)
            {
                refreshing = true;
                Refresh(__0, rune, _selected != null ? slot.Equipped : Shield);
                GSD2.OldSrcBase.SD_call(0x501, null);
            }
        }
        catch (Exception error)
        {
            __state?.Close();
            __state = null;
            _selected = null;
            Warn(error);
            // The label may already have changed before a cursor/help error.
            // Redraw the restored hand so it agrees with the next confirmation.
            if (refreshing)
            {
                try { Refresh(__0, rune, Shield); }
                catch (Exception retry) { Warn(retry); }
            }
        }
    }

    // Match the native row-change path, including its magic eligibility check.
    private static void Refresh(GSD2.MACHICON map, bool onRune, int id)
    {
        Command.FCSetAllMonsyo(map);
        if (!onRune) return;
        var menu = GSD2.WindowManager.Instance.menuWindow.menuEmblem;
        menu.SetEmblemListSelectCursor(Hand);
        Command.FCSetMonsyoCursorHD(map, false);
        Command.FCSetExplWindow(map, 3);
        if (Command.IsEmblemInMagic(map, id)) menu.OpenWindow(Menu.WindowType.EmblemList);
        else
        {
            menu.CloseWindow(Menu.WindowType.EmblemList);
            menu.SetPartyListGrayout(true);
        }
    }

    [HarmonyFinalizer]
    internal static void Restore(View? __state) => __state?.Close();

    [HarmonyPatch(typeof(Command), nameof(Command.FCSetAllMonsyo))]
    internal static class Rows
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.MACHICON __0)
        {
            try
            {
                if (StoryRuneSlots.Field(2) is not { Equipped: > 0 } slot || Caster(__0) == null ||
                    !HasSpells(slot.Equipped) ||
                    (_active == null && !OrbInventory.HasStoryRune(2)) ||
                    GSD2.WindowManager.Instance?.menuWindow?.menuEmblem?.m_emblemList?.cellList is not { Count: > Hand } rows ||
                    rows[Hand]?.rightText is not { } cell || string.IsNullOrWhiteSpace(cell.text) ||
                    cell.text.StartsWith("< ", StringComparison.Ordinal)) return;
                cell.text = $"< {cell.text} >";
            }
            catch (Exception error) { Warn(error); }
        }
    }

    private static void Warn(Exception error)
    {
        if (_lastError == error.Message) return;
        _lastError = error.Message;
        UnifiedPlugin.HostLog.LogWarning("S2 field rune menu unavailable. " + error.Message);
    }
}
