extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShareUI;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

// field_command step 3 owns seven stock rows. Custom pages keep their own
// selection so the game never receives an out-of-range command index.
internal static class ToranPartyMenu
{
    private enum Page { Root, Members, Reserve }
    private const uint Accept = 0x20, Cancel = 0x40, Up = 0x1000, Down = 0x4000;
    private const int Add = -1, Back = -2, NoMembers = -3;
    private static UIWindowListTop? _list;
    private static ToranMathiuMenu? _mathiu;
    private static ToranOpenParty.PartySession? _campaign;
    private static string[] _root = Array.Empty<string>();
    private static (int Role, string Text)[] _choices = Array.Empty<(int, string)>();
    private static Page _page;
    private static int _extraSelection = -1;
    private static int _choice, _outgoing;
    private static IntPtr _work, _lastRoom;
    private static bool _hasSave;

    private static bool Allowed(ToranOpenParty.PartySession run)
    {
        if (!run.Runtime.IsActive) return false;
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (party is null) return false;
        if (run.Discovery?.Options.RecruitmentMode == OpenWorldRecruitmentMode.FieldExchange)
        {
            int[] active = party.field_village_flag == 1 ? ToranOpenParty.ActiveRoles() : Array.Empty<int>();
            return run.Record.Recruited.Any(role => !active.Contains(role) && ToranOpenParty.CanSelectHere(run, role));
        }
        if (party.field_village_flag == 1) return true;
        var vil = GSD1.OldSrcBase.global_work?.village_c?.vil;
        var rooms = vil?.eventData;
        if (rooms is null || party.map_no >= rooms.Count || rooms[party.map_no] is not { } room) return false;
        if (_lastRoom != room.Pointer)
        {
            _hasSave = ToranSaveRooms.Contains(room);
            _lastRoom = room.Pointer;
        }
        return _hasSave;
    }

    internal static bool Run()
    {
        var run = ToranOpenParty.Current;
        var work = GSD1.G_cmd_c.command_work;
        if (_mathiu != null)
        {
            // Finish the native page even when the last eligible Field Exchange
            // reserve just joined. Re-evaluate the Party row after closing it.
            if (work is not { step: 3 } || work.Pointer != _work || !ReferenceEquals(run, _campaign) ||
                run is null || !run.Runtime.IsActive || GSD1.WindowManager.Instance?.menuWindow?.menuCommon?.windowList?.Pointer != _list?.Pointer)
            {
                Reset(-1);
                return true;
            }
            if (!_mathiu.Update())
            {
                CloseMathiu();
                RefreshNativeParty(work, true);
                if (Allowed(run)) ShowRoot(_extraSelection);
                else Reset(work.index);
            }
            return false;
        }
        if (work is null || run is null || !Allowed(run))
        { Reset(); return true; }
        if (work.step != 3) return true;
        var list = GSD1.WindowManager.Instance?.menuWindow?.menuCommon?.windowList;
        if (list == null) { Reset(-1); return true; }
        if (!ReferenceEquals(_campaign, run) || _work != work.Pointer || _list?.Pointer != list.Pointer)
        {
            Reset(-1);
            if (list.cellList is not { Count: >= 7 } cells) return true;
            _root = Enumerable.Range(0, 7).Select(i => cells[i].leftText.text).ToArray();
            _work = work.Pointer;
            _list = list;
            _campaign = run;
            ShowRoot(work.index);
        }
        else if (_page == Page.Root && list.m_enableCellNum == 7)
            ShowRoot(_extraSelection >= 0 ? _extraSelection : work.index);
        var pad = GSD1.OldSrcBase.sys_work;
        uint direction = pad.PadRTrig & (Up | Down);
        if (_page == Page.Root)
        {
            if (_extraSelection < 0)
            {
                if ((pad.PadTrig & (Cancel | Accept)) != 0)
                {
                    Reset(work.index);
                    return true;
                }
                if (!((direction == Up && work.index == 0) || (direction == Down && work.index == 6))) return true;
                _extraSelection = 7;
                list.SetSelectOneCell(_extraSelection);
                Sound(0x502);
                return false;
            }
            if ((pad.PadTrig & Cancel) != 0) { Reset(); return true; }
            if ((pad.PadTrig & Accept) != 0)
            {
                if (run.Discovery != null)
                {
                    _mathiu = new ToranMathiuMenu(run);
                    list.ClearSelect();
                    _mathiu.Open();
                }
                else ShowMembers(run);
                Sound(0x503);
            }
            else if (direction is Up or Down)
            {
                _extraSelection = -1;
                work.index = direction == Up ? 6 : 0;
                list.SetSelectOneCell(work.index);
                Sound(0x502);
            }
            return false;
        }
        if ((pad.PadTrig & Cancel) != 0) { GoBack(run); Sound(0x504); return false; }
        if ((pad.PadTrig & Accept) != 0)
        {
            int role = _choices[_choice].Role;
            if (role == NoMembers) return false;
            if (role == Back) GoBack(run);
            else if (_page == Page.Members) ShowReserve(run, role);
            else if ((role < 0 || ToranOpenParty.CanSelectHere(run, role)) && ToranOpenParty.TryExchange(run, role, _outgoing))
            {
                RefreshNativeParty(work, run.Discovery != null);
                ShowMembers(run);
            }
            else { Sound(0x505); return false; }
            Sound(0x503);
        }
        else if (direction is Up or Down)
        {
            SelectChoice((_choice + (direction == Down ? 1 : -1) + _choices.Length) % _choices.Length);
            Sound(0x502);
        }
        return false;
    }

    private static void RefreshNativeParty(GSD1.G_cmd_c.COMMAND_WORK work, bool openWorld)
    {
        var game = GSD1.OldSrcBase.game_work;
        var party = game.party_data;
        work.player_kazu = party.player_kazu;
        for (int n = 0; n < work.player_data.Count; n++)
            work.player_data[n] = n < party.player_kazu ? game.player_data[party.narabi[n]] : null;
        if (openWorld)
        {
            work.selected_player = 0;
            work.selected_item_mokuhyo = 0;
            work.selected_player_data = null;
            // The HD Formation page pools a second set of sprites and cursors.
            // Invalidate it while closed. Its native open routine then loads the
            // new roster by visible position, including any reused resident ID.
            var menu = GSD1.WindowManager.Instance?.menuWindow;
            var formation = menu?.menuFormation;
            if (formation?.characterOPDList is { Count: > 0 })
                formation.DestroyCharacterOPD();
            if (formation?.selectObjectList is { Count: > 0 })
                formation.SetSelectCursor(-1, -1);
            if (menu?.menuFormationPartyList is { partyItemList.Count: > 0 } rows)
            {
                rows.SetCursor(-1, -1);
                for (int n = 0; n < rows.partyItemList.Count; n++)
                    rows.SetItemActive(n, n < party.player_kazu);
            }
            if (menu?.menuTopPartyList is { partyItemList.Count: > 0 } top)
                top.SetCursor(-1, -1);
        }
        GSD1.G_cmd_c.make_player_window();
    }

    private static void ShowRoot(int selected)
    {
        _page = Page.Root;
        _list!.SetData(new Il2CppStringArray(_root.Append("Party").ToArray()));
        _list.SetSelectOneCell(selected);
    }

    private static void GoBack(ToranOpenParty.PartySession run)
    {
        if (_page == Page.Reserve) ShowMembers(run);
        else ShowRoot(_extraSelection);
    }

    private static void ShowMembers(ToranOpenParty.PartySession run)
    {
        int[] active = ToranOpenParty.ActiveRoles();
        var choices = new List<(int, string)>();
        if (active.Length < 6 && CombatCatalog.NormalCombatIds.Any(id => !active.Contains(id) && ToranOpenParty.CanSelectHere(run, id)))
            choices.Add((Add, "Add a fighter"));
        foreach (int role in active.Where(role => ToranOpenParty.CanRemove(run, role)))
            choices.Add((role, ToranOpenParty.Name(run, role)));
        if (choices.Count == 0) choices.Add((NoMembers, "No other fighters available"));
        choices.Add((Back, "Back"));
        _page = Page.Members;
        SetChoices(choices);
    }

    private static void ShowReserve(ToranOpenParty.PartySession run, int outgoing)
    {
        var active = ToranOpenParty.ActiveRoles();
        var choices = CombatCatalog.NormalCombatIds.Where(id => !active.Contains(id) && ToranOpenParty.CanSelectHere(run, id))
            .Select(id => (id, ToranOpenParty.Name(run, id))).OrderBy(pair => pair.Item2, StringComparer.Ordinal).ToList();
        _outgoing = outgoing;
        if (outgoing >= 0) choices.Insert(0, (Add, "Remove " + ToranOpenParty.Name(run, outgoing)));
        choices.Add((Back, "Back"));
        _page = Page.Reserve;
        SetChoices(choices);
    }

    private static void SetChoices(List<(int, string)> choices)
    {
        _choices = choices.ToArray();
        _choice = -1;
        SelectChoice(0);
    }

    private static void SelectChoice(int choice)
    {
        const int visible = 7;
        int page = choice / visible;
        if (_choice < 0 || page != _choice / visible)
            _list!.SetData(new Il2CppStringArray(_choices.Skip(page * visible).Take(visible).Select(pair => pair.Text).ToArray()));
        _choice = choice;
        // Each pooled row owns its cursor. SetSelectOneCell clears all rows,
        // including inactive rows from the previous page, before selecting one.
        _list!.SetSelectOneCell(choice % visible);
    }

    private static void Sound(int id) => GSD1.P_sound_c.Qsd_call(id, false);

    internal static void Close()
    {
        _lastRoom = IntPtr.Zero;
        Reset(-1);
    }

    internal static void Reset()
    {
        if (_campaign == null) return;
        var work = GSD1.G_cmd_c.command_work;
        var current = GSD1.WindowManager.Instance?.menuWindow?.menuCommon?.windowList;
        Reset(work is { step: 3 } && work.Pointer == _work && current != null && current.Pointer == _list?.Pointer
            ? work.index : -1);
    }

    private static void CloseMathiu()
    {
        var current = _mathiu;
        _mathiu = null;
        current?.Close();
    }

    private static void Reset(int selected)
    {
        CloseMathiu();
        var list = _list;
        var root = _root;
        _list = null;
        _campaign = null;
        _root = Array.Empty<string>();
        _page = Page.Root;
        _extraSelection = -1;
        if (list == null || root.Length == 0 || list.cellList is not { Count: > 0 } cells) return;
        if (cells.Count < root.Length)
        {
            list.ClearSelect();
            return;
        }
        list.SetData(new Il2CppStringArray(root));
        if ((uint)selected < (uint)root.Length) list.SetSelectOneCell(selected);
        else list.ClearSelect();
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.field_command))]
internal static class CampaignPartyCommand
{
    [HarmonyPrefix]
    private static bool Prefix(ref int __result)
    {
        try
        {
            if (ToranPartyMenu.Run()) return true;
            __result = -1;
            return false;
        }
        catch (Exception error)
        {
            ToranPartyMenu.Reset();
            ToranOpenParty.Current?.Runtime.Trace("Party menu closed: " + error.Message);
            return true;
        }
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.field_command_exit))]
internal static class CampaignPartyCommandExit
{
    [HarmonyPrefix] private static void Prefix() => ToranPartyMenu.Close();
}
