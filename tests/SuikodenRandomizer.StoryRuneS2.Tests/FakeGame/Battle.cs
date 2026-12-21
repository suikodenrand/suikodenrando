using System;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

public class PM_DATA : NativeObject
{
    public short hp = 120;
    public byte dead_flg;
    public byte chara_id, party_player_no;
    public sbyte c_koudou, c_monsyo, c_item;
    public int chara_no;
    public BATTLE_WORK battle_work;
}
public sealed class BattlePlayerCharacter : PM_DATA
{
    public int PlayerCalcMagic() => 0;
    public int PlayerGetMagicAisyo(int attribute)
    {
        var grades = OldSrcBase.game_work.chara_data.c_kotei_dat[chara_id].mon_zoku_aisyo;
        int pair = grades[(attribute - 1) / 2];
        return (attribute & 1) == 1 ? pair >> 4 : pair & 15;
    }
    public int CalcMagicDamageAtrbHosei(int attribute, int power) =>
        PlayerGetMagicAisyo(attribute) switch
        {
            1 => power * 140 / 100,
            2 or 5 => power * 120 / 100,
            3 => power,
            4 => power * 80 / 100,
            _ => 0
        };
}

public sealed class BATTLE_WORK : NativeObject
{
    public byte battle_phase_no = 3;
    public int player_kazu;
    public WINDOW_WORK window_work = new();
    public Il2CppReferenceArray<PM_DATA> pm_data = new(6);
    public Il2CppReferenceArray<C_VARIA_DAT> c_varia_dat = new(6);
}

public sealed class WINDOW_WORK : NativeObject
{
    public int window_step = 2, window_index;
    public int embl_index, selected_monsyo;
    public byte embl_eqp_kazu, embl_kazu;
    public Il2CppStructArray<byte> embl_use_flg = new(3), embl_window_data = new(3);
    public Il2CppStructArray<byte> command_flg = new(6);
    public byte selected_player;
    public C_VARIA_DAT selected_player_data;
}

public sealed class BattleManager
{
    public BATTLE_WORK battle_work = new();
    public bool IsAuto;
    public int Draws;
    public Func<byte, byte> Available = id => id == 0 ? (byte)0 : (byte)1;
    public int GetEqpEmblNo(int slot)
    {
        int first = -1;
        var w = battle_work.window_work;
        w.embl_eqp_kazu = w.embl_kazu = 0;
        for (byte row = 0; row < 3; row++)
        {
            byte rune = w.selected_player_data.mon_eqp[row];
            if ((rune & 128) != 0) continue;
            byte i = w.embl_eqp_kazu++;
            w.embl_window_data[i] = row;
            byte flag = w.embl_use_flg[i] = Available(rune);
            if (rune != 0) w.embl_kazu++;
            if (flag == 1 && first == -1) first = row;
        }
        return first;
    }
    public int make_command_data(int slot)
    {
        var w = battle_work.window_work;
        w.selected_monsyo = GetEqpEmblNo(slot);
        w.command_flg[2] = w.selected_monsyo < 0 ? (byte)0 : (byte)1;
        return 0;
    }
    public void make_embl_window(int slot) => Draws++;
    public int command01() => 0;
    public int command_magic() => 0;
    public int command_magic00() => 0;
    public int command_magic01() => 0;
    public int MagicSelectBeforeFunc() => 0;
    public int make_magic_mokuhyo_data(int slot) => 0;
    public void PlayerInit() { }
    public int init_player_command() => 0;
    public int omakase_window() => 0;
    public void CalcPanicCharaAction(int slot) { }
    public int BattleFree() => 0;
}

public static class g2_pad_h
{
    public const uint P1_UP = 0x1000, P1_RIGHT = 0x2000, P1_DOWN = 0x4000, P1_LEFT = 0x8000,
        P1_OK = 0x20, P1_CANCEL = 0x40;
}
namespace SuikodenRandomizer.Unified
{
    public static class S2BattleInput
    {
        public static uint Pressed, Repeated;
        public static (uint Pressed, uint Repeated) Read() => (Pressed, Repeated);
    }
    public static class UnifiedPlugin
    {
        public static class HostLog { public static void LogWarning(string warning) => throw new InvalidOperationException(warning); }
    }
}
namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type type, string method) { } }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public sealed class HarmonyTargetMethods : Attribute { }
    public static class AccessTools { public static MethodBase DeclaredMethod(Type type, string name) => type.GetMethod(name); }
}
