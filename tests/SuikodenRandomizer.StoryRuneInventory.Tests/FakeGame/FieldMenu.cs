using System;
using System.Collections.Generic;
using System.Linq;

public static class G_cmd_c
{
    public sealed class COMMAND_WORK
    {
        public IntPtr Pointer = 1;
        public List<PLAYER_DATA> player_data = [];
        public int player_kazu, index, selected_player, step;
    }

    public static COMMAND_WORK command_work = new();
    public static int command_monsyo00() => 0;
    public static int command_monsyo01() => 0;
    public static int command_monsyo02() => 0;
    public static int command_monsyo03() => 0;
    public static int command_monsyo10() => 0;
    public static int make_monsyo_window(int row, bool explain) => 0;
}

public sealed partial class PLAYER_BASE
{
    public int hp = 60;
    public byte[] magic_point = [0, 2, 2, 1, 0];
}

public static class G1_string_id_h
{
    public static string G1_SID_MSG(int name) => name switch { 1 => "Soul Eater", 3 => "Water Rune", _ => "?" };
}

public sealed class WindowManager
{
    public static WindowManager Instance = new();
    public WindowManager menuWindow => this;
    public WindowManager menuEmblem => this;
    public WindowManager m_emblemList => this;
    public bool IsChoosable = true;
    public List<ShareUI.UIWindowListCell> cellList = [new(), new(), new()];
    public string[] Names = [];
    public int Dimmed = -1;
    public void SetEmblemList(Il2CppSystem.Collections.Generic.List<ShareUI.UIWindowListCell.Data> rows) =>
        Names = rows.Select(row => row.rightText).ToArray();
    public void SetEmblemListFontColor(int row, bool disabled) => Dimmed = disabled ? row : -1;
}

namespace ShareUI
{
    public sealed class UIWindowListCell
    {
        public sealed class Data { public string rightText = ""; }
        public sealed class Label { public string text = ""; }
        public Label leftText = new(), rightText = new();
    }
}

namespace Il2CppSystem.Collections.Generic
{
    public sealed class List<T> : System.Collections.Generic.List<T> { }
}
