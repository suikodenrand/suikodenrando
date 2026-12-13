extern alias GSD1;

using System;
using StarsOfDestiny.Liberation;
using System.Linq;
using HarmonyLib;
using ShareUI;
using ShareUI.Menu;

namespace SuikodenRandomizer.AvatarPlugin;

// Party Items has ten visible rows. Its native Use command indexes the save's
// byte array directly, so additional display rows must never be handed to it.
internal static partial class AvatarPartyItems
{
    private static IntPtr _work, _party;
    private static string[] _extra = Array.Empty<string>();
    private static int _selected;
    private const int PartyItems = 6;
    private const uint Confirm = 0x20, Cancel = 0x40;

    internal static void Refresh()
    {
        _work = IntPtr.Zero;
        _selected = 0;
        _extra = AvatarKeyItems.Names(ToranCampaign.Current).ToArray();
        if (_extra.Length == 0 || GSD1.G_cmd_c.command_work is not { } work ||
            GSD1.WindowManager.Instance?.menuWindow?.menuTool is not { } menu ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party) return;
        _work = work.Pointer;
        _party = party.Pointer;
        Draw(menu, party, false);
    }

    // The original picker refuses to enter Party Items when its native array
    // is empty. Use the same list, description and command state to enter it.
    internal static bool OpenIfOnlyCustom()
    {
        if (GSD1.G_cmd_c.command_work is not { step: 1, index: PartyItems } work ||
            _extra.Length == 0 || _work != work.Pointer || WarehouseMenu.OwnsPicker(work.Pointer) ||
            GSD1.OldSrcBase.game_work?.party_data?.party_item_kazu != 0 ||
            (GSD1.OldSrcBase.sys_work.PadTrig & (Confirm | Cancel)) != Confirm ||
            GSD1.WindowManager.Instance?.menuWindow?.menuTool is not { IsChoosable: true } menu) return false;
        var party = GSD1.OldSrcBase.game_work.party_data;
        if (party.Pointer != _party) return false;
        work.func = (Func<int>)GSD1.G_cmd_c.command_dougu40;
        work.step = 0;
        work.index = _selected = 0;
        menu.OpenItemDescriptionWindow();
        menu.SetPartyListGrayout(true);
        Draw(menu, party, true);
        GSD1.P_sound_c.Qsd_call(0x503, false);
        return true;
    }

    internal static bool HandleList()
    {
        if (_extra.Length == 0 || GSD1.G_cmd_c.command_work is not { } work || work.Pointer != _work ||
            GSD1.WindowManager.Instance?.menuWindow?.menuTool is not { IsChoosable: true } menu ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party || party.Pointer != _party) return false;
        int count = party.party_item_kazu;
        uint buttons = GSD1.OldSrcBase.sys_work.PadTrig;
        if ((buttons & Cancel) != 0)
        {
            _selected = 0;
            Draw(menu, party, false);
            return false;
        }
        if ((buttons & Confirm) != 0)
        {
            if (_selected < count) { work.index = _selected; return false; }
            if ((uint)(_selected - count) < (uint)_extra.Length &&
                _extra[_selected - count] == SuikodenRandomizer.Core.Discovery.LiberationSealPlan.EscapeTalisman)
                UseTalisman(menu);
            return true;
        }
        work.index = _selected;
        int moved = GSD1.G_cmd_c.window_cursor_updown(count + _extra.Length);
        _selected = work.index;
        work.index = _selected < count ? _selected : 0;
        if (moved != 0) Draw(menu, party, true);
        return true;
    }

    static partial void UseTalisman(UIMainItemMenu menu);

    private static void Draw(UIMainItemMenu menu, GSD1.PARTY_DATA party, bool highlight)
    {
        int count = party.party_item_kazu;
        int total = count + _extra.Length;
        int pageSize = Math.Min(10, menu.itemListWindow.cellList.Count);
        if (pageSize == 0) return;
        _selected = Math.Min(_selected, total - 1);
        int page = _selected / pageSize;
        int pages = (total + pageSize - 1) / pageSize;
        var rows = new Il2CppSystem.Collections.Generic.List<UIWindowListCell.Data>();
        for (int index = page * pageSize; index < Math.Min(total, (page + 1) * pageSize); index++)
        {
            string name = index < count ? NativeName(party.party_item[index]) : _extra[index - count];
            rows.Add(new UIWindowListCell.Data { index = rows.Count, leftText = name });
            if (highlight && index == _selected)
                menu.SetItemDescriptionText(name, index < count ? GSD1.G_cmd_c.GetPartyItemDescription(party.party_item[index]) : Description(name));
        }
        menu.SetItemListInfo(rows);
        menu.SetItemListPage(pages > 1 ? page + 1 : 0, pages > 1 ? pages : 0);
        if (highlight) menu.SetItemListSelectCursor(_selected % pageSize);
    }

    private static string NativeName(byte id) => id < GSD1.G_item_c_data.item_data_table.Count &&
        GSD1.G_item_c_data.item_data_table[id] is { } item ? GSD1.G1_string_id_h.G1_SID_MSG((int)item.name) : "";
    private static string Description(string name) => name switch
    {
        "10 arrows" when ToranCampaign.Current is null => "A bundle of ten arrows.",
        "10 arrows" => ToranDialogueText.Read("arrows.description"),
        _ when ToranCampaign.Current?.Liberation is { } story =>
            LiberationItems.Purpose(story.Data.KeyNames.FirstOrDefault(pair => pair.Value == name).Key ?? ""),
        _ => SuikodenRandomizer.Core.Discovery.SealJourney.Purpose(name) ?? ToranDialogueText.Read("seal.description")
    };
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.make_party_item_window))]
internal static partial class AvatarPartyItemsList
{
    [HarmonyPostfix] private static void Postfix() => AvatarPartyItems.Refresh();
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_dougu01))]
internal static partial class AvatarPartyItemsOpen
{
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static bool Prefix(ref int __result)
    {
        if (!AvatarPartyItems.OpenIfOnlyCustom()) return true;
        __result = -1;
        return false;
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_dougu40))]
internal static partial class AvatarPartyItemsRead
{
    [HarmonyPrefix]
    private static bool Prefix(ref int __result)
    {
        if (!AvatarPartyItems.HandleList()) return true;
        __result = -1;
        return false;
    }
}
