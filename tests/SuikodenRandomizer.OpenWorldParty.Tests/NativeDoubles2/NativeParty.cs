#pragma warning disable CS8981 // Native IL2CPP type names.
using System;
using System.Collections.Generic;
using System.Linq;

public class GAME_WORK
{
    public PARTY_DATA party_data = new();
    public CHARA_DATA chara_data = new();
    public List<byte> event_flag = new(new byte[256]);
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
public class PM_DATA
{
    public byte dead_flg, disp_dead_flg, party_player_no, chara_id;
    public short hp, disp_hp;
    public void CharaKillFunc(int target) { }
}
public class BATTLE_WORK { public int player_kazu; public List<PM_DATA> pm_data = new(); }
public class BattleManager
{
    public static BattleManager Instance = new();
    public BATTLE_WORK battle_work = new();
    public void CalcDeadChara() { }
    public int TotalCount;
    public void BattleCharaInit()
    {
        var combat = OldSrcBase.game_work.party_data.party_cha_no.Take(6).ToArray();
        battle_work.player_kazu = combat.Count(id => id != 0);
        TotalCount = battle_work.player_kazu + 2; // Two opponents in the fixture.
        battle_work.pm_data = combat.Select((id, slot) => new PM_DATA { chara_id = id, party_player_no = (byte)slot })
            .Where(actor => actor.chara_id != 0).ToList();
    }
    public void SetDeadCharaHpOne() { }
}
public class MapChapter { public void Update() { } }
public class BattleChapter
{
    public BattleManager manager = BattleManager.Instance;
    public int Update() => 0;
    public void OnDestroy() { }
}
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
    public static int G2_chara_size(int role) => role is 49 or 50 or 72 or 74 ? 3 : 1;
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
    public EVENTCON? econ;
    public int ano, vno, mno, memtyp;
    public MACHIDAT? mdat;
    public List<object> syuopd = new();
    public fcommand.COMCON? comcon;
    public void ESyuOpdAdrSet() { }
}
public class MACHIDAT
{
    public bool Unreadable;
    private string _name = "";
    public string name
    {
        get => Unreadable ? throw new InvalidOperationException("Invalid Unity object name") : _name;
        set => _name = value;
    }
}
public static class MachiLoader
{
    private static readonly Dictionary<(int, int), string> Ids = new();
    public static int Lookups { get; private set; }
    public static string GetMachiID(int area, int town)
    {
        Lookups++;
        return Ids[(area, town)];
    }
    public static EVENTCON Scene(string id, int room, int area = 1, int town = 2)
    {
        Ids[(area, town)] = id;
        return new()
        {
            mno = room,
            mdat = new() { Unreadable = true },
            mcon = new() { ano = area, vno = town, mno = room, mdat = new() { name = id + "(Clone)" } }
        };
    }
}
public class yado { public void SYKirokusruOpen() { } }
public class EVENTCON
{
    public MACHICON? mcon;
    public MACHIDAT? mdat;
    public ushort syust;
    public int mno, pnin, sstep;
    public byte wscnt, wcscnt;
    public List<COMMAND_LINE> coml = [new()];
    public List<EVENT_HUMAN> ehuman = Enumerable.Range(0, 8).Select(_ => new EVENT_HUMAN()).ToList();
    public void ECSaveGo() { }
    public int EventFormTbl(EVENT_WK wk, int mask) => 0;
    public int ECPartySetFuncCom(sbyte line, sbyte kind) => 0;
    public void ECInitPartySet(sbyte line) { }
    public void EventPartyHumanInit(int index) => ehuman[index] = new();
    public void ECPartySetFunc1(EVENT_HUMAN actor, int slot, int anchor)
    {
        actor.SourceSlot = slot;
        actor.otyp = 1;
        actor.disp = 0;
        actor.fpno = OldSrcBase.game_work.party_data.party_cha_no[slot];
        actor.opd = (int)actor.fpno;
        EventHumanStaInit(anchor);
    }
    public void EventHumanStaInit(int anchor)
    {
        var actor = ehuman[anchor];
        actor.Anchor = anchor;
        actor.InitialRole = actor.fpno;
        actor.InitialField = actor.opd;
    }
}
public class COMMAND_LINE { public int cmdIdx, compos; public IList<byte> command = new List<byte>(); }
public class EVENT_HUMAN
{
    public ushort fpno, InitialRole;
    public byte otyp, disp;
    public object? opd, InitialField;
    public int Anchor, SourceSlot = -1;
}
public class EVENT_WK
{
    public byte etyp;
    public ByteData eventForm = new(), eventCom = new();
}
public class ByteData : List<byte>
{
    public static implicit operator ByteData(byte[] values)
    {
        var result = new ByteData();
        result.AddRange(values);
        return result;
    }
}
public class P_GRAPH_DATA { public PLAYER_FIELD field_data = new(); }
public class PLAYER_FIELD { public object? opd_data; }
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
