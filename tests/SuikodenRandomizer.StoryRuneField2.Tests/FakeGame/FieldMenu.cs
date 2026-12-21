using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

public sealed class SYS_WORK
{
    public MACHICON mcon = new();
    public uint pad_trg, pad_trg3;
}

public sealed class MACHICON
{
    public IntPtr Pointer = 30;
    public COMCON_BASE comcon = new fcommand.COMCON();
}

public class COMCON_BASE
{
    public T? TryCast<T>() where T : class => this as T;
}

public sealed class EMBL_DATA
{
    public int name = 2537;
    public List<byte> info = [0x70, 5];
    public List<byte> magic_no = [1, 2, 3, 4];
}

public sealed class OVIT_DATA
{
    public List<BOGU_DATA> bogu_data = [new(), new(), new()];
    public List<EMBL_DATA> embl_data = Enumerable.Range(0, 17).Select(_ => new EMBL_DATA()).ToList();
}

public sealed class WindowManager
{
    public static WindowManager Instance = new();
    public ShareUI.Menu.UIMainMenu menuWindow = new();
}
namespace ShareUI.Menu
{
    public sealed class UIMainMenu { public UIMainEmblemMenu menuEmblem = new(); }
    public sealed class UIMainEmblemMenu
    {
        public enum WindowType { PartyList, EmblemList, MagicList }
        public sealed class Label { public string text = ""; }
        public sealed class Cell { public Label rightText = new(); }
        public sealed class Rows { public List<Cell> cellList = [new(), new(), new()]; }
        public bool IsChoosable = true;
        public Rows m_emblemList = new();
        public int Hand = -1;
        public bool Open, Grayed;
        public void SetEmblemListSelectCursor(int index) => Hand = index;
        public void OpenWindow(WindowType type) => Open = type == WindowType.EmblemList;
        public void CloseWindow(WindowType type) => Open = false;
        public void SetPartyListGrayout(bool gray) => Grayed = gray;
    }
}

#pragma warning disable CS8981 // Match the native field command type.
public static class fcommand
{
    public sealed class COMCON : COMCON_BASE
    {
        public IntPtr Pointer = 40;
        public byte party_number = 3;
        public Il2CppStructArray<byte> party_cno = new([20, 1, 7, 0, 0, 0]);
        public Il2CppStructArray<byte> box_pos = new(new byte[15]);
        public OVIT_DATA ovit_data = new();
    }

    public static Action<MACHICON>? OnRows;
    public static int CursorRune, HelpRune;
    public static bool CanSelect = true, ThrowOnRefresh;
    public static int CommandMonsyo00(MACHICON map) => 0;
    public static int CommandMonsyo01(MACHICON map) => 0;
    public static int CommandMonsyo10(MACHICON map) => 0;
    public static int CommandMonsyo20(MACHICON map) => 0;
    public static int CommandMonsyo30(MACHICON map) => 0;
    public static int CommandMonsyo31(MACHICON map) => 0;
    public static byte Read(MACHICON map, int slot)
    {
        var work = (COMCON)map.comcon;
        return OldSrcBase.game_work.chara_data.c_varia_dat[work.party_cno[work.box_pos[1]]].mon_eqp[slot];
    }

    public static void FCSetAllMonsyo(MACHICON map)
    {
        var cells = WindowManager.Instance.menuWindow.menuEmblem.m_emblemList.cellList;
        for (int row = 0; row < 3; row++)
            cells[row].rightText.text = Read(map, row) switch
            {
                13 => "Bright Shield",
                3 => "Water",
                1 => "Fire",
                var id => id.ToString()
            };
        OnRows?.Invoke(map);
    }

    public static void FCSetMonsyoCursorHD(MACHICON map, bool isSelect)
    {
        if (ThrowOnRefresh) throw new InvalidOperationException("Injected cursor failure");
        CursorRune = Read(map, ((COMCON)map.comcon).box_pos[isSelect ? 7 : 14]);
    }

    public static void FCSetExplWindow(MACHICON map, int which)
    {
        if (which != 3) throw new InvalidOperationException("Unexpected help page");
        HelpRune = Read(map, ((COMCON)map.comcon).box_pos[14]);
    }

    public static bool IsEmblemInMagic(MACHICON map, int id)
    {
        if (id != Read(map, 1)) throw new InvalidOperationException("Wrong rune in native eligibility check");
        return CanSelect;
    }
}
#pragma warning restore CS8981
