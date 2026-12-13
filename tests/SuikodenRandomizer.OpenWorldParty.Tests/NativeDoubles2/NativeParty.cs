#pragma warning disable CS8981 // Native IL2CPP type names.
using System;
using System.Collections.Generic;
using System.Linq;

public class GAME_WORK
{
    public PARTY_DATA party_data = new();
    public CHARA_DATA chara_data = new();
}
public class PARTY_DATA { public List<byte> party_cha_no = [1, 2, 3, 80, 0, 0, 9, 0]; }
public class CHARA_DATA { public List<C_VARIA_DAT> c_varia_dat = Enumerable.Range(0, 100).Select(_ => new C_VARIA_DAT()).ToList(); }
public class C_VARIA_DAT { public int now_hp = 50; }
public static class OldSrcBase { public static GAME_WORK game_work = new(); public static SYS_WORK sys_work = new(); }
public class SYS_WORK { public uint pad_trg; public MACHICON? mcon; }
public static class g2_pad_h
{
    public const uint P1_SELECT = 1, P1_UP = 2, P1_DOWN = 4, P1_OK = 8, P1_CANCEL = 16;
}
public class PM_DATA { public byte dead_flg, party_player_no, chara_id; public void CharaKillFunc(int target) { } }
public class BATTLE_WORK { public int player_kazu; public List<PM_DATA> pm_data = new(); }
public class BattleManager
{
    public static BattleManager Instance = new();
    public BATTLE_WORK battle_work = new();
    public void CalcDeadChara() { }
    public void SetDeadCharaHpOne() { }
}
public class MapChapter { public void Update() { } }
public static class G2_SYS
{
    public static HashSet<int> Recruits = new();
    public static HashSet<int> Locked = new();
    public static int G2_cha_flag(int mode, int role) => mode switch
    {
        4 => Recruits.Contains(role) ? 1 : 0,
        8 => !Locked.Contains(role) ? 1 : 0,
        9 => OldSrcBase.game_work.party_data.party_cha_no.Contains((byte)role) ? 1 : 0,
        _ => 0
    };
    public static int G2_p_chano_get(int slot) => OldSrcBase.game_work.party_data.party_cha_no[slot];
    public static int G2_pamem_out(int slot) { OldSrcBase.game_work.party_data.party_cha_no[slot] = 0; return 0; }
    public static int G2_pamem_in(int slot, int role, int flag)
    {
        var party = OldSrcBase.game_work.party_data.party_cha_no;
        int target = party.IndexOf(0);
        if (target is < 0 or >= 6) return -1;
        party[target] = (byte)role;
        return target;
    }
    public static int G2_pload_wait(int slot, int role) => 0;
}
public class MACHICON
{
    public int ano, vno, mno, memtyp;
    public MACHIDAT? mdat;
    public List<object> syuopd = new();
    public fcommand.COMCON? comcon;
    public void ESyuOpdAdrSet() { }
}
public class MACHIDAT { public string name = ""; }
public class yado { public void SYKirokusruOpen() { } }
public class EVENTCON { public MACHICON? mcon; public void ECSaveGo() { } }
public static class fcommand
{
    public class COMCON { public IntPtr Pointer = new(12); }
    public static void MCommandInit() { }
    public static void CommandTairetsu01() { }
    public static void FCSetPartyCno(MACHICON map) { }
    public static void FCSetPartyWindow(MACHICON map, int row) { }
}
namespace EventOverlayClass
{
    public class ysave { public void Entry() { } }
    public class Overlay_partychg { }
    public class Overlay_partychg1 { }
}
