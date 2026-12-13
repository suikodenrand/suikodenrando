extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.Core.Suikoden2;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2StoryPartyMenu
{
    private sealed record Choice(int Role, int Slot, string Text);
    private static Gsd2Runtime? _owner;
    private static IntPtr _command;
    private static Choice[] _choices = Array.Empty<Choice>();
    private static int _selected, _seen = -10, _consumed = -1, _loadingRole, _loadingSlot;
    private static bool _open;
    private static string _status = "";
    private static GUIStyle? _style;

    internal static void Begin(GSD2.fcommand.COMCON? command)
    {
        _owner = Gsd2StoryParty.Current;
        _command = command?.Pointer ?? IntPtr.Zero;
        _open = false;
        _loadingRole = 0;
        _seen = -10;
        _consumed = -1;
    }

    internal static bool Frame(GSD2.MACHICON map)
    {
        if (_owner is not { } run || !ReferenceEquals(run, Gsd2StoryParty.Current) || map?.comcon?.Pointer != _command ||
            !Gsd2RosterRooms.Allows(map)) return true;
        _seen = Time.frameCount;
        if (_consumed == _seen) return false;
        var trigger = GSD2.OldSrcBase.sys_work.pad_trg;
        bool toggle = (trigger & GSD2.g2_pad_h.P1_SELECT) != 0 || Keyboard.current?.rKey.wasPressedThisFrame == true;
        if (!_open)
        {
            if (!toggle) return true;
            _consumed = _seen;
            _open = true;
            _selected = 0;
            _status = "";
            RefreshChoices(run);
            return false;
        }
        _consumed = _seen;
        if (_loadingRole != 0)
        {
            if (GSD2.G2_SYS.G2_pload_wait(_loadingSlot, _loadingRole) == 0)
            {
                _loadingRole = 0;
                RefreshParty(map);
                RefreshChoices(run);
            }
            return false;
        }
        if (toggle || (trigger & GSD2.g2_pad_h.P1_CANCEL) != 0)
        {
            _open = false;
            return false;
        }
        if (_choices.Length == 0) return false;
        if ((trigger & GSD2.g2_pad_h.P1_UP) != 0) _selected = (_selected + _choices.Length - 1) % _choices.Length;
        else if ((trigger & GSD2.g2_pad_h.P1_DOWN) != 0) _selected = (_selected + 1) % _choices.Length;
        else if ((trigger & GSD2.g2_pad_h.P1_OK) != 0)
        {
            var choice = _choices[_selected];
            if (choice.Slot >= 0 && GSD2.G2_SYS.G2_p_chano_get(choice.Slot) == choice.Role && Gsd2StoryParty.CanRemove(choice.Role))
            {
                GSD2.G2_SYS.G2_pamem_out(choice.Slot);
                RefreshParty(map);
                _status = "";
            }
            else if (choice.Slot < 0 && Gsd2StoryParty.CanAdd(run, choice.Role))
            {
                // Native slot 8 selects a compatible free position, including the front
                // and rear column required for a two-slot creature.
                int slot = GSD2.G2_SYS.G2_pamem_in(8, choice.Role, 1);
                if (slot is >= 0 and < 6)
                {
                    _loadingRole = choice.Role;
                    _loadingSlot = slot;
                    _status = "";
                }
                else _status = "Free a compatible formation slot first.";
            }
            RefreshChoices(run);
        }
        return false;
    }

    private static void RefreshParty(GSD2.MACHICON map)
    {
        if (map.syuopd is { Count: >= 5 }) map.ESyuOpdAdrSet();
        GSD2.fcommand.FCSetPartyCno(map);
        GSD2.fcommand.FCSetPartyWindow(map, 0);
    }

    private static void RefreshChoices(Gsd2Runtime run)
    {
        var choices = new List<Choice>();
        for (int slot = 0; slot < 6; slot++)
        {
            int role = GSD2.G2_SYS.G2_p_chano_get(slot);
            if (Gsd2StoryParty.CanRemove(role))
                choices.Add(new(role, slot, "Remove " + Gsd2CharacterCatalog.GetName(run.MapDisplayId(role))));
        }
        choices.AddRange(Gsd2CharacterCatalog.NormalCombatIds.Where(role => Gsd2StoryParty.CanAdd(run, role))
            .Select(role => new Choice(role, -1, "Add " + Gsd2CharacterCatalog.GetName(run.MapDisplayId(role))))
            .OrderBy(choice => choice.Text, StringComparer.Ordinal));
        _choices = choices.ToArray();
        _selected = Math.Min(_selected, Math.Max(0, choices.Count - 1));
    }

    internal static void Draw()
    {
        if (Time.frameCount - _seen > 1 || _owner is null || !ReferenceEquals(_owner, Gsd2StoryParty.Current)) return;
        const int width = 350;
        string message = "Party roster   ·   Select / R";
        if (_open)
        {
            var rows = _choices.Skip(_selected / 7 * 7).Take(7).Select((choice, i) =>
                (i == _selected % 7 ? "›  " : "    ") + choice.Text);
            message = "Party roster\n" + (_choices.Length == 0 ? "No fighters available to change." : string.Join("\n", rows))
                + "\n" + (_loadingRole != 0 ? "Loading fighter…" : _status.Length > 0 ? _status : "Confirm to change   ·   Cancel to return");
        }
        _style ??= new GUIStyle { fontSize = 16, wordWrap = true };
        _style.normal.textColor = Color.white;
        float height = _style.CalcHeight(GUIContent.Temp(message), width - 24) + 22;
        var panel = new Rect(Screen.width - width - 16, Screen.height - height - 16, width, height);
        Color old = GUI.color;
        try
        {
            GUI.color = new Color(0.06f, 0.08f, 0.14f, 0.96f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(panel.x + 12, panel.y + 9, width - 24, height - 15), GUIContent.Temp(message), _style);
        }
        finally { GUI.color = old; }
    }
}

[HarmonyPatch(typeof(GSD2.fcommand), nameof(GSD2.fcommand.MCommandInit))]
internal static class Gsd2StoryPartyMenuStart
{
    [HarmonyPostfix] private static void Postfix(GSD2.fcommand.COMCON __result) => Gsd2StoryPartyMenu.Begin(__result);
}

[HarmonyPatch(typeof(GSD2.fcommand), nameof(GSD2.fcommand.CommandTairetsu01))]
internal static class Gsd2StoryPartyMenuFormation
{
    [HarmonyPrefix]
    private static bool Prefix(GSD2.MACHICON __0, ref int __result)
    {
        if (Gsd2StoryPartyMenu.Frame(__0)) return true;
        __result = 0;
        return false;
    }
}
