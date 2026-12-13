using System;
using System.Linq;

namespace Il2CppSystem.Collections.Generic
{
    public class List<T> : System.Collections.Generic.List<T> { }
}
namespace ShareUI
{
    public class UIWindowListCell
    {
        public class Data { public int index; public string leftText = ""; }
    }
}
namespace ShareUI.Menu
{
    public class UIMainItemMenu
    {
        public sealed class Window { public System.Collections.Generic.List<int> cellList = Enumerable.Range(0, 10).ToList(); }
        public Window itemListWindow = new();
        public bool IsChoosable = true, DescriptionOpen, PartyGray;
        public int Selected, Page, Pages;
        public string Description = "";
        public string[] Rows = [];
        public void OpenItemDescriptionWindow() => DescriptionOpen = true;
        public void SetPartyListGrayout(bool flag) => PartyGray = flag;
        public void SetItemDescriptionText(string name, string text) => Description = text;
        public void SetItemListInfo(Il2CppSystem.Collections.Generic.List<UIWindowListCell.Data> items) => Rows = items.Select(i => i.leftText).ToArray();
        public void SetItemListPage(int page, int total) => (Page, Pages) = (page, total);
        public void SetItemListSelectCursor(int index) => Selected = index;
    }
}
public static partial class G_cmd_c
{
    public static void make_party_item_window() { }
    public static int command_dougu01() => -1;
    public static int command_dougu40() => -1;
    public static int window_cursor_updown(int total)
    {
        if (OldSrcBase.sys_work.PadRTrig == 0) return 0;
        command_work.index = (command_work.index + 1) % total;
        return 1;
    }
    public static string GetPartyItemDescription(int id) => "Native description " + id;
}
public static class G_item_c_data
{
    public class Item { public int name; }
    public static System.Collections.Generic.List<Item> item_data_table = Enumerable.Range(0, 256).Select(id => new Item { name = id }).ToList();
}
public static class G1_string_id_h { public static string G1_SID_MSG(int id) => "Native " + id; }
