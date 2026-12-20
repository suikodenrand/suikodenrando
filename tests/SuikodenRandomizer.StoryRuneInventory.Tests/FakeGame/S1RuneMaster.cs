using System.Collections.Generic;

public sealed partial class PLAYER_BASE
{
    private static int _next;
    public System.IntPtr Pointer { get; } = new(++_next);
}

public sealed partial class PLAYER_ITEM { public byte data; }

public static partial class OldSrcBase
{
    public static SYS_WORK sys_work = new();
}
public sealed class SYS_WORK { public uint PadTrig; }

public static class Fmain_c
{
    public static int monsho_party_chk(int id) => 0;
}

public static class P_sound_c
{
    public static int Rejections;
    public static void Qsd_call(int effect, bool _) { if (effect == 0x505) Rejections++; }
}

public static partial class h_monsyo_c
{
    public sealed class MONSYO_WORK
    {
        private static int _next;
        public System.IntPtr Pointer { get; set; } = new(++_next);
        public List<PLAYER_DATA> player_data = [];
        public int player_kazu, index, selected_player, selected_item, fuuin_no, step;
    }

    public sealed record MONSYO_FUUIN(short monsyo_id, short item_id);
    public static MONSYO_WORK? monsyo_work;
    public static List<MONSYO_FUUIN> monsyo_fuuin_table = [];

    // Names bind the production hook declarations. The managed fixture
    // below exercises each callback in native order, without IL2CPP.
    public static int make_monsyo_window(int _) => 0;
    public static int monsyo_tsukeru03(int _) => -1;
    public static int monsyo_hazusu01(int _) => -1;
    public static int monsyo_hazusu02(int _) => -1;
}
