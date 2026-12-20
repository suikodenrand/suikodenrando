using System;
using System.Collections.Generic;
using System.Linq;

public sealed class PLAYER_MONSYO
{
    public IntPtr Pointer = 10;
    public byte monsyo_id = 1;
    public byte monsyo_level = 3;
}

public sealed class PLAYER_BASE
{
    public IntPtr Pointer = 11;
    public int chara_no = 8;
    public PLAYER_MONSYO monsyo_data = new();
    public byte[] magic_point = [0, 4, 3, 2, 1];
}

public sealed class PLAYER_DATA { public PLAYER_BASE player_base = new(); }
public sealed class P_BATTLE_DATA { public PLAYER_DATA player_data = new(); }
public sealed class PM_DATA
{
    public IntPtr Pointer = 12;
    public ushort hp = 80;
    public byte dead_flg;
    public ushort status;
    public sbyte c_koudou = -1, c_item;
}

public sealed class BATTLE_WORK
{
    public IntPtr Pointer = 13;
    public int battle_phase_no = 2, battle_kaisuu, battle_chara_no;
    public int player_kazu = 6, party_attack_flg;
    public bool is_auto;
    public List<bool> flg_table = new(new bool[7]);
    public List<P_BATTLE_DATA> p_battle_data = Enumerable.Range(0, 7).Select(_ => new P_BATTLE_DATA()).ToList();
    public List<PM_DATA> pm_data = Enumerable.Range(0, 7).Select(_ => new PM_DATA()).ToList();
}

public sealed class WINDOW_WORK
{
    public int window_step = 2, selected_player, window_index = 2, command_kazu = 5;
    public List<byte> command_flg = [1, 1, 1, 1, 1];
    public PLAYER_DATA? selected_player_data;
}

public sealed class MONSYO_DATA
{
    public ushort type, mahou_kazu;
    public List<byte> magic = new(new byte[5]);
}

public static class G_monsyo_c_data
{
    public static List<MONSYO_DATA> monsyo_data_table = Enumerable.Range(0, 34).Select(_ => new MONSYO_DATA()).ToList();
}

public static class BattleBase
{
    public static BATTLE_WORK battle_work = new();
    public static WINDOW_WORK window_work = new();
    public static Func<int, bool, int>? Magic;
    public static int make_magic_window(int slot, bool update) => Magic?.Invoke(slot, update) ?? 4;
    public static void command_magic() { }
    public static void command_magic01() { }
    public static void command_magic02() { }
    public static void player_magic_sub() { }
    public static void battle_turn_magic_load() { }
}

namespace SuikodenRandomizer.Core
{
    public static class CombatCatalog { public const int TirId = 8; }
}

namespace SuikodenRandomizer.AvatarPlugin
{
    public static class ViktorCheckpointData { public const byte SoulEaterRune = 1; }
}
