using System;
using System.Collections.Generic;

public static class OldSrcBase
{
    private static GAME_WORK? _game;
    public static bool RejectGameAccess;
    public static GAME_WORK? game_work
    {
        get => RejectGameAccess ? throw new InvalidOperationException("Wrong game") : _game;
        set => _game = value;
    }
}
public sealed class GAME_WORK
{
    public PARTY_DATA party_data = new();
    public CHARA_DATA chara_data = new();
    public OVIT_DATA ovit_data = new();
    public TABLE_DATA table_data = new();
    public List<MAGI_DATA> magi_data = new();
}
public sealed class PARTY_DATA
{
    public List<byte> party_cha_no = new(new byte[6]);
    public List<PARTY_ITEM> party_item = new();
}
public sealed class CHARA_DATA
{
    public List<C_VARIA_DAT> c_varia_dat = [new(), new()];
    public List<C_KOTEI_DAT> c_kotei_dat = [new(), new()];
}
public sealed class OVIT_DATA { public List<EMBL_DATA> embl_data = new(); }
public sealed class TABLE_DATA { public List<byte> ms_table = new(new byte[32]); }
public sealed class MAGI_DATA { public byte atrb; }
public sealed class EMBL_DATA
{
    public List<byte> info = new();
    public List<byte> magic_no = new();
}
public sealed class PARTY_ITEM { public byte item_no; public byte use_cnt; }
public sealed class C_VARIA_DAT
{
    public byte level;
    public List<byte> mon_eqp = new(new byte[3]);
}
public sealed class C_KOTEI_DAT
{
    public List<byte> mon_kosu_type = [40, 1, 25];
    public List<byte> mon_zoku_aisyo = [0x33, 0x33, 0x32, 0x33];
    public List<byte> monsyo_seigen = new(new byte[4]);
    public byte soubi_henkou;
}
