using System.Collections.Generic;

public static partial class OldSrcBase
{
    public static GAME_WORK? game_work;
}
public sealed class GAME_WORK
{
    public PARTY_DATA party_data = new();
    public List<PLAYER_DATA> player_data = new();
}
public sealed class PARTY_DATA
{
    public List<short> chara_code = new();
    public List<sbyte> narabi = new();
    public byte player_kazu;
}
public sealed class PLAYER_DATA
{
    public int chara_id;
    public PLAYER_BASE player_base = new();
    public byte[] monsyu_type = [];
}
public sealed partial class PLAYER_BASE
{
    public int chara_no;
    public PLAYER_MONSYO monsyo_data = new();
    public List<PLAYER_ITEM> item = new();
    public byte item_kazu;
}
public sealed class PLAYER_MONSYO { public byte monsyo_id; }
public sealed partial class PLAYER_ITEM { public ushort item_id; public byte soubi; }
public sealed class MONSYO_DATA
{
    public ushort type;
    public int name;
    public List<byte> magic = [0, 0, 0, 0, 0];
}
public static class G_monsyo_c_data
{
    public static List<MONSYO_DATA> monsyo_data_table = new();
}
public static partial class h_monsyo_c
{
    public static readonly Dictionary<int, int> OrbIds = new()
    {
        [2] = 62,
        [3] = 63,
        [4] = 64,
        [5] = 65,
        [6] = 66,
        [7] = 164,
        [8] = 135,
        [9] = 136,
        [10] = 137,
        [11] = 138,
        [12] = 139,
        [13] = 140,
        [14] = 141,
        [15] = 142,
        [16] = 143,
        [17] = 144,
        [18] = 145,
        [19] = 146,
        [20] = 147,
        [21] = 148,
        [22] = 149,
        [23] = 150,
        [24] = 151,
        [25] = 152,
        [26] = 153,
        [27] = 165,
        [28] = 166,
        [29] = 167,
        [30] = 168,
        [31] = 169
    };
    public static int GetMonsyoItemId(int rune) => OrbIds.GetValueOrDefault(rune);
}
