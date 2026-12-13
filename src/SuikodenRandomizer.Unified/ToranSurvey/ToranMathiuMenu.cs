extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.Core;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// Mathiu's village service normally deletes the scene on entry (member_main00)
// and copies a village HUMAN's coordinates back to the save on exit (member_main99).
// The command menu already owns the background. Run only the stock dialog, its
// selection dispatcher and its add/remove pages on a private event work record.
internal sealed class ToranMathiuMenu
{
    private readonly GSD1.Teventf4_c _driver = new() { main_work = new() };
    private readonly GSD1.VILLAGE_WORK _work = new() { party_chara = new(new short[6]), event_func = null };
    private readonly List<GameObject> _hidden = new();
    private readonly ToranOpenParty.PartySession _session;
    private int _count;
    private bool _editing;
    private static ToranMathiuMenu? _stepping;

    internal ToranMathiuMenu(ToranOpenParty.PartySession session)
    {
        _session = session;
        _count = GSD1.OldSrcBase.game_work.party_data.player_kazu;
    }

    internal void Open()
    {
        var windows = GSD1.WindowManager.Instance;
        var menu = windows.menuWindow;
        // CharacterDetailSetter lives on this same menu. Hiding the parent
        // would prevent its open callback from releasing the native picker.
        Hide(menu.menuCommon.gameObject);
        Hide(menu.menuTopPartyList.gameObject);
        Hide(windows.commonHeader?.gameObject);
        void Hide(GameObject? panel)
        {
            if (panel == null || !panel.activeSelf || panel == menu.gameObject) return;
            _hidden.Add(panel);
            panel.SetActive(false);
        }
    }

    // Run once per field_command frame. Every return consumes that frame's input.
    internal bool Update()
    {
        if (!_editing)
        {
            _driver.member_main01(_work);
            if (_work.event_func is null) return true;
            if (_driver.main_work.cursol >= 2) return false;
            _driver.member_main02(_work);
            _editing = true;
            return true;
        }

        // Remove's select_window_moji2 and Add's party_window_moji read
        // GlobalWork.teventf4_c.func_work, even when the callback belongs
        // to our private controller. Bind it only for this native step.
        var step = _work.event_func ?? throw new InvalidOperationException("Missing native party page.");
        var global = GSD1.OldSrcBase.global_work ?? throw new InvalidOperationException("Missing party window context.");
        var previous = global.teventf4_c;
        try
        {
            global.teventf4_c = _driver;
            _stepping = this;
            step.Invoke(_work);
        }
        finally
        {
            _stepping = null;
            global.teventf4_c = previous;
        }
        var party = GSD1.OldSrcBase.game_work.party_data;
        if (_count != party.player_kazu)
        {
            _count = party.player_kazu;
            for (int n = _count; n < party.narabi.Count; n++) party.narabi[n] = -1;
            ToranOpenParty.SyncVillage();
            _session.Runtime.EnsureProxy("Mathiu party selection", false, force: true);
        }
        if (_work.event_func is null)
        {
            // Tflg is false on our private controller. Both native page
            // destructors release their faces and return control here.
            _driver.main_work = new();
            _editing = false;
        }
        return true;
    }

    internal void Close()
    {
        try
        {
            // The normal path already released these. An abrupt menu close
            // (including the menu shortcut) can interrupt any animation.
            if (!_editing && _work.event_func is null) Destroy(_driver.main_work?.winS);
            if (_driver.func_work is { } edit)
            {
                Destroy(edit.winS);
                Destroy(edit.winM);
                Destroy(edit.winY);
                Destroy(edit.winP);
                Destroy(edit.winE);
                if (edit.hd_status != null) edit.hd_status.gameObject.SetActive(false);
                if (edit.face != null) edit.face.DestroyFaceBuff();
            }
        }
        finally
        {
            foreach (var panel in _hidden)
                if (panel != null) panel.SetActive(true);
            _hidden.Clear();
        }
        static void Destroy(GSD1.WIN? window)
        {
            if (window != null) GSD1.Q_window_c.QDestroyWindow(ref window);
        }
    }

    // The native picker builds this list initially and again immediately after
    // each add, before it asks the HD status panel for the next character.
    internal static void Filter(GSD1.Teventf4_c controller)
    {
        if (_stepping is not { } menu || controller.Pointer != menu._driver.Pointer) return;
        var edit = controller.func_work;
        // Keep the game's player-base order, using the same availability rule
        // as campaign recovery. Some earned reserves retain only membership
        // bit 8 in older saves and the original castle filter skips them.
        var present = new HashSet<int>(ToranOpenParty.ActiveRoles());
        var pool = edit.pool;
        int count = 0;
        foreach (var basis in GSD1.OldSrcBase.game_work.player_base)
        {
            if (count == pool.Length) break;
            if (basis is null) continue;
            int role = basis.chara_no;
            if (CombatCatalog.IsNormalCombat(role) && present.Add(role) && ToranOpenParty.CanSelectHere(menu._session, role))
                pool[count++] = (byte)role;
        }
        edit.p_kazu = (byte)count;
        // setWorkData stores 255 in the unsigned cursor for an empty list.
        // The status panel reads it even on the final frame before auto-close.
        if (count == 0) pool[0] = CombatCatalog.TirId;
        edit.cursol = edit.cursol == byte.MaxValue ? (byte)0 : (byte)Math.Max(0, Math.Min(edit.cursol, count - 1));
        edit.page = (byte)Math.Min(edit.page, edit.cursol / 10);
    }

    internal static bool ReuseStaged(int role, ref int result)
    {
        if (_stepping == null) return true;
        var game = GSD1.OldSrcBase.game_work;
        var party = game.party_data;
        for (int slot = 0; slot < party.chara_code.Count; slot++)
            if (party.chara_code[slot] == role)
            {
                // LoadPlayer normally claims the first empty slot even if this
                // role is already resident outside narabi's active prefix.
                result = game.player_data[slot]?.chara_id == role &&
                    !party.narabi.Take(party.player_kazu).Contains((sbyte)slot) ? slot : -1;
                return false;
            }
        return true;
    }
}

[HarmonyPatch(typeof(GSD1.Teventf4_c), nameof(GSD1.Teventf4_c.setWorkData))]
internal static class ToranDiscoveryMathiuCandidates
{
    [HarmonyPostfix] internal static void Postfix(GSD1.Teventf4_c __instance) => ToranMathiuMenu.Filter(__instance);
}

[HarmonyPatch(typeof(GSD1.P_player_c), nameof(GSD1.P_player_c.LoadPlayer))]
internal static class ToranDiscoveryMathiuResident
{
    [HarmonyPrefix] internal static bool Prefix(int __0, ref int __result) => ToranMathiuMenu.ReuseStaged(__0, ref __result);
}
