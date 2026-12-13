extern alias GSD1;

using System;
using HarmonyLib;
using ShareUI.Menu;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// The S1 HD Items picker uses native row 6 for Party Items, rows 0–5 for
// fighters, and leaves its second special-item row (7) unused. Keep the
// native command index in its original range even when row 7 has focus.
internal static class WarehouseMenu
{
    private const int Roc = 85, PartyItems = 6, Warehouse = 7;
    private const uint Confirm = 0x20, Cancel = 0x40, Up = 0x1000, Down = 0x4000;
    private static UIMainItemMenu? _menu;
    private static IntPtr _owner;
    private static int _originalSibling;
    private static bool _selected;
    private static GSD1.SHIRO_FUNC_DELEGATE? _warehouseStep;
    private static GSD1.Event_c? _events;
    private static GSD1.D_azukar_c.UIAzukari? _nameWindow;
    private static CanvasGroup? _fieldCanvas;
    private static float _fieldAlpha;
    private static int _previousExitLock;
    private enum Phase { Native, Opening, Browsing, Closing }
    private static Phase _phase;
    private static double _deadline;
    private static bool _inTick, _waitForRelease;
    private static GSD1.G_cmd_c.COMMAND_WORK? _lockedWork;

    // The Items menu has no shopkeeper. The two NPC prompts otherwise wait
    // for a button behind the field menu. Never bypass an inventory decision.
    internal static bool SkipCounterPrompt(GSD1.KAIWA_BUFFER buffer, int message)
    {
        if (!_inTick || _phase is not (Phase.Opening or Phase.Browsing) ||
            _events?.Pointer != GSD1.OldSrcBase.global_work?.event_c?.Pointer ||
            GSD1.D_azukar_c.a_work is not { } storage || storage.kaiwa?.Pointer != buffer.Pointer ||
            storage.data?.message is not { Count: > 12 } messages) return false;
        bool greeting = _phase == Phase.Opening;
        if (message != messages[greeting ? 0 : 12]) return false;
        GSD1.Omise_h.TruncKaiwaBuff(ref buffer);
        if (_fieldCanvas != null) _fieldCanvas.alpha = 0;
        _phase = greeting ? Phase.Browsing : Phase.Closing;
        _deadline = Time.realtimeSinceStartupAsDouble + 10;
        return true;
    }

    internal static bool RocRecruited
    {
        get
        {
            var flags = GSD1.OldSrcBase.game_work?.member_flag;
            return flags != null && flags.Length > Roc && (flags[Roc] & 0x08) != 0;
        }
    }

    internal static bool StorageAvailable => AvatarRuntime.Current?.HasOpenWorldWarehouse == true || RocRecruited;

    // Row 7 deliberately leaves the native index on the previous row (often
    // Party Items). Other command_dougu01 prefixes can still run on a frame
    // claimed by this picker, even when the native method itself is skipped.
    internal static bool OwnsPicker(IntPtr work) =>
        _menu != null && work == _owner && (_selected || _lockedWork != null || _waitForRelease);

    internal static void EnterItems()
    {
        Reset();
        if (AvatarRuntime.Current is not { OwnsExecution: true } runtime ||
            (!runtime.HasOpenWorldWarehouse && (!S1QualityOfLife.WarehouseMenu || !RocRecruited))) return;
        var menu = GSD1.WindowManager.Instance?.menuWindow?.menuTool;
        var work = GSD1.G_cmd_c.command_work;
        if (menu == null || work == null || menu.partyItemList.Count <= Warehouse) return;

        var row = menu.partyItemList[Warehouse];
        var party = menu.partyItemList[PartyItems];
        _originalSibling = row.transform.GetSiblingIndex();
        _menu = menu;
        _owner = work.Pointer;
        row.leftText.text = runtime.HasOpenWorldWarehouse ? "Warehouse" : "Roc's Warehouse";
        row.transform.SetSiblingIndex(party.transform.GetSiblingIndex() + 1);
        row.gameObject.SetActive(true);
    }

    internal static bool RunPicker()
    {
        if (_menu == null) return true;
        var work = GSD1.G_cmd_c.command_work;
        if (work == null || work.Pointer != _owner || AvatarRuntime.Current?.OwnsExecution != true)
        {
            Reset();
            return true;
        }
        if (_warehouseStep != null)
        {
            try
            {
                if (_events?.Pointer != GSD1.OldSrcBase.global_work?.event_c?.Pointer ||
                    (_phase is Phase.Opening or Phase.Closing && Time.realtimeSinceStartupAsDouble >= _deadline))
                {
                    AvatarRuntime.Current?.Trace($"WAREHOUSE: interrupted during {_phase}. Restoring Items.");
                    ReleaseWarehouse(work);
                    return false;
                }
                _inTick = true;
                try { _warehouseStep = _warehouseStep.Invoke().Item2; }
                finally { _inTick = false; }
                if (_warehouseStep == null) ReleaseWarehouse(work);
            }
            catch (Exception error)
            {
                ReleaseWarehouse(work);
                AvatarRuntime.Current?.Trace("WAREHOUSE: native session interrupted: " + error.Message);
            }
            return false;
        }
        if (work.step != 1) return true;
        var pad = GSD1.OldSrcBase.sys_work;
        if (_waitForRelease)
        {
            if (((pad.PadData | pad.PadTrig) & (Confirm | Cancel)) != 0) return false;
            _waitForRelease = false;
        }
        if ((pad.PadTrig & Confirm) != 0)
        {
            if (!_selected) return true;
            BeginWarehouse(work);
            return false;
        }
        if ((pad.PadTrig & Cancel) != 0)
        {
            if (_selected) _menu.partyItemList[Warehouse].SetSelect(false);
            _selected = false;
            return true;
        }
        if (work.cancel_cnt > 0) return true;
        uint move = pad.PadRTrig & (Up | Down);
        if (_selected)
        {
            if (move != Down && move != Up) return false;
            // Let native navigation populate its own preview and consume the input.
            work.index = move == Down ? PartyItems : 0;
            _menu.partyItemList[Warehouse].SetSelect(false);
            _selected = false;
            return true;
        }
        if (!((move == Down && work.index == PartyItems) || (move == Up && work.index == 0))) return true;
        _selected = true;
        _menu.CloseWindow(UIMainItemMenu.WindowType.ToolList);
        SelectWarehouseRow(_menu);
        GSD1.P_sound_c.Qsd_call(0x502, false);
        return false;
    }

    private static void BeginWarehouse(GSD1.G_cmd_c.COMMAND_WORK work)
    {
        var events = GSD1.OldSrcBase.global_work?.event_c;
        if (events == null || events.uiAzukari != null)
        {
            GSD1.P_sound_c.Qsd_call(0x505, false);
            return;
        }
        _previousExitLock = work.exit_kinshi_flg;
        _lockedWork = work;
        try
        {
            // Drive only the warehouse's own init/main/exit delegates. The castle
            // NPC's outer event also changes village and event-script state.
            _warehouseStep = GSD1.D_azukar_c.azukari_demo().Item2;
            _events = events;
            _nameWindow = events.uiAzukari;
            if (_warehouseStep == null) throw new InvalidOperationException("Missing native warehouse handler.");
            var root = GSD1.WindowManager.Instance.menuWindow.gameObject;
            _fieldCanvas = root.GetComponent<CanvasGroup>() ?? root.AddComponent<CanvasGroup>();
            _fieldAlpha = _fieldCanvas.alpha;
            _phase = AvatarRuntime.Current?.HasOpenWorldWarehouse == true ? Phase.Opening : Phase.Native;
            _deadline = Time.realtimeSinceStartupAsDouble + 10;
            // Leave Items visible until the native storage UI is ready to draw.
            if (_phase == Phase.Native) _fieldCanvas.alpha = 0;
            work.exit_kinshi_flg = 1;
            GSD1.P_sound_c.Qsd_call(0x503, false);
            AvatarRuntime.Current?.Trace("WAREHOUSE: opened storage from Items.");
        }
        catch (Exception error)
        {
            ReleaseWarehouse(work);
            AvatarRuntime.Current?.Trace("WAREHOUSE: could not open native warehouse: " + error.Message);
        }
    }

    private static void ReleaseWarehouse(GSD1.G_cmd_c.COMMAND_WORK work)
    {
        // demo_exit normally releases the temporary party-name/UI helper.
        try
        {
            if (_nameWindow != null && _events?.uiAzukari?.Pointer == _nameWindow.Pointer)
            {
                try { _nameWindow.Terminate(); }
                finally { _events.uiAzukari = null; }
            }
        }
        catch (Exception error) { AvatarRuntime.Current?.Trace("WAREHOUSE: cleanup interrupted: " + error.Message); }
        finally
        {
            try
            {
                // A live delegate means the native exit never finished. This
                // includes a deposit or withdrawal failing after the greeting.
                if (_warehouseStep != null && _phase != Phase.Native &&
                    _events?.Pointer == GSD1.OldSrcBase.global_work?.event_c?.Pointer &&
                    GSD1.WindowManager.Instance is { storageWindow: not null } windows)
                {
                    windows.CloseStorageWindowUI((Share.UI.Window.StorageMenuType)(-1), 0);
                    windows.CloseStorageWindowUI((Share.UI.Window.StorageMenuType)(-1), (Share.UI.Window.StorageWindowType)9);
                }
            }
            catch (Exception error) { AvatarRuntime.Current?.Trace("WAREHOUSE: closing storage interrupted: " + error.Message); }
            finally { ReturnToItems(work); }
        }
    }

    private static void ReturnToItems(GSD1.G_cmd_c.COMMAND_WORK work)
    {
        _warehouseStep = null;
        _events = null;
        _nameWindow = null;
        if (_fieldCanvas != null) _fieldCanvas.alpha = _fieldAlpha;
        _fieldCanvas = null;
        _lockedWork = null;
        _waitForRelease = _phase != Phase.Native &&
            ((GSD1.OldSrcBase.sys_work.PadData | GSD1.OldSrcBase.sys_work.PadTrig) & (Confirm | Cancel)) != 0;
        _phase = Phase.Native;
        work.exit_kinshi_flg = _previousExitLock;
        if (_menu != null && GSD1.G_cmd_c.command_work?.Pointer == _owner) SelectWarehouseRow(_menu);
        AvatarRuntime.Current?.Trace("WAREHOUSE: returned to the Items menu.");
    }

    private static void SelectWarehouseRow(UIMainItemMenu menu)
    {
        menu.SetMemberSelectCursor(Warehouse);
        // The stock cursor can skip its normally hidden row on short parties.
        menu.partyItemList[Warehouse].SetSelect(true);
    }

    internal static void Reset()
    {
        if (_lockedWork is { } work) ReleaseWarehouse(work);
        _waitForRelease = false;
        if (_menu != null)
        {
            var row = _menu.partyItemList[Warehouse];
            row.SetSelect(false);
            row.gameObject.SetActive(false);
            row.transform.SetSiblingIndex(_originalSibling);
        }
        if (_fieldCanvas != null) _fieldCanvas.alpha = _fieldAlpha;
        _menu = null;
        _owner = IntPtr.Zero;
        _warehouseStep = null;
        _events = null;
        _nameWindow = null;
        _fieldCanvas = null;
        _selected = false;
    }
}

[HarmonyPatch(typeof(GSD1.D_azukar_c), nameof(GSD1.D_azukar_c.azukari_init_kaiwa_machi))]
internal static class WarehouseCounterPromptPatch
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.KAIWA_BUFFER __0, int __1) => !WarehouseMenu.SkipCounterPrompt(__0, __1);
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), "command_dougu00")]
internal static class WarehouseItemsEntryPatch
{
    [HarmonyPostfix] internal static void Postfix() => WarehouseMenu.EnterItems();
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), "command_dougu01")]
internal static class WarehouseItemsPickerPatch
{
    [HarmonyPrefix]
    internal static bool Prefix(ref int __result)
    {
        if (WarehouseMenu.RunPicker()) return true;
        __result = -1;
        return false;
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), "field_command_exit")]
internal static class WarehouseFieldExitPatch
{
    [HarmonyPrefix] internal static void Prefix() => WarehouseMenu.Reset();
}
