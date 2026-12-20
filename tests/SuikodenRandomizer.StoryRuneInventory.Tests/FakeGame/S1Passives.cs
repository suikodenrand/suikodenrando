using System.Collections.Generic;

public sealed class BATTLE_WORK
{
    public int player_kazu;
    public List<BattleMember> p_battle_data = [];
}
public sealed class BattleMember
{
    public PLAYER_DATA player_data = new();
}

public static class h_omise_c
{
    public static void calc_noryoku() { }
}

public static class BattleBase
{
    public static BATTLE_WORK battle_work = new();
    public static void calc_noryoku() { }
    public static void tsujo_kogeki() { }
    public static void player_attack_sub() { }
    public static void check_critical() { }
    public static void hangeki_check() { }
    public static void check_meichu() { }
    public static void battle_main_initialize() { }
    public static void calc_exp() { }
    public static void get_monster_okane() { }
    public static void ac_set_status() { }
    public static void kabau_check() { }
}
