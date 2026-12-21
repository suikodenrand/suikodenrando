using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class PLAYER_DATA
{
    public PLAYER_BASE player_base = new();
    public byte soubi_type, chara_id;
    public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> monsyu_type = new(new byte[8]);
}
public sealed class PLAYER_BASE
{
    public byte chara_no;
    public byte item_kazu;
    public List<PLAYER_ITEM> item = new();
    public PLAYER_MONSYO monsyo_data = new();
}
public sealed class PLAYER_ITEM { public ushort item_id; public byte soubi, data; }
public sealed class PLAYER_MONSYO { public byte monsyo_id, monsyo_level; }
public static class h_monsyo_c
{
    public static MONSYO_WORK monsyo_work = new();
    public static int monsyo_tsukeru03(int d) => 0;
    public sealed class MONSYO_FUUIN { public int monsyo_id, item_id; }
    public static List<MONSYO_FUUIN> monsyo_fuuin_table = [new(), new() { monsyo_id = 10, item_id = 137 }];
    public static int GetMonsyoItemId(int rune) => rune == 10 ? 137 : 0;
    public static int make_monsyo_window(int player)
    {
        var rune = monsyo_work.player_data[player].player_base.monsyo_data;
        return rune.monsyo_level == 0 && GetMonsyoItemId(rune.monsyo_id) > 0 ? 1 : 0;
    }
    public static int monsyo_hazusu02(int tableIndex)
    {
        var target = monsyo_work.player_data[monsyo_work.selected_player].player_base;
        if (tableIndex <= 0 || target.item_kazu >= 9) return -1;
        ushort orb = (ushort)GetMonsyoItemId(target.monsyo_data.monsyo_id);
        target.monsyo_data.monsyo_id = 0;
        target.item.Add(new PLAYER_ITEM { item_id = orb });
        target.item_kazu++;
        return 0;
    }
    public sealed class MONSYO_WORK
    {
        public readonly List<PLAYER_DATA> player_data = new();
        public int selected_player, index, step, player_kazu, fuuin_no;
    }
}

namespace ShareUI
{
    public sealed class UIWindowListCell
    {
        public readonly Menu.Text leftText = new(), rightText = new();
        public readonly GameObject gameObject = new();
        public readonly CanvasGroup m_canvasGroup = new();
        public bool Selected;
        public void SetSelect(bool selected) => Selected = selected;
    }
    public sealed class UIWindowList
    {
        public readonly List<UIWindowListCell> cellList = Enumerable.Range(0, 6).Select(_ => new UIWindowListCell()).ToList();
    }
}
namespace ShareUI.Menu
{
    public sealed class UIMainEquipMenu
    {
        public IntPtr Pointer = new(3);
        public readonly UIWindowList m_charaEquip = new();
        public readonly GameObject m_recommendLine = new();
        public string Summary = "";
        public void SetRecommendEquipSelectCursor() => m_charaEquip.cellList[0].SetSelect(true);
        public void SetNowItemDescriptionText(string title, string description) => Summary = description;
        public void OpenNowDescription() { }
    }
}
