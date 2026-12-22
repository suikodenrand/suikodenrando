using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace BepInEx
{
    public static class Paths { public static string ConfigPath = ""; }
}

public sealed partial class C_VARIA_DAT
{
    public ushort exp, max_hp;
    public byte buki_lv, buki_mon;
    public Il2CppStructArray<byte> mp = new(4), para = new(7), mon_eqp = new(3), bogu_eqp = new(3);
    public Il2CppReferenceArray<PARTY_ITEM> item_eqp = new(3);
}

public sealed partial class ExitWork
{
    public PARTY_ITEM? monster_item;
    public Il2CppStructArray<ushort>? org_level, new_level, org_exp, new_exp;
}
public sealed partial class MONSTER_DATA
{
    public int name_id;
    public ushort seishitsu_flg;
    public Il2CppStructArray<byte> aisyo = new(11), taisei = new(4);
}

public sealed partial class BattleManager
{
    public void BattleCharaInit() { }
    public void WinEnd() { }
    public void NotWinEnd() { }
    public void StorePlayerData() { }
    public int battle_exit99() => 0;
    public int BattleFree() => 0;
}

public sealed class BATTLE_CHARA : ActorView
{
    public int chara_no;
    public bool BattleDamageDisp(ushort damage, int type) => true;
}

public sealed class MAGI_DATA { public int name; public short eff_val; public byte atrb; }
public sealed class REACTION_DATA
{
    public sbyte mokuhyo;
    public ushort damage, sub_damage;
    public byte reaction_type;
    public uint reaction_status;
}

public sealed class ACTION_DATA
{
    public sbyte chara_no;
    public byte action_type;
    public Il2CppSystem.Collections.Generic.List<REACTION_DATA> reaction_data = new();
}

public partial class PM_DATA
{
    public void StatusSet(int id) { }
    public int chara_no;
    public sbyte c_monsyo, c_mode;
    public ACTION_DATA? action_data;
    public Il2CppStructArray<int> base_para = new(7), calc_para = new(7), para_bonus = new(7);
    public ushort disp_damage;
    public int DamageSetReActionData(ACTION_DATA action, int target, short amount, byte kind, byte element) => amount;
    public int RecoverSetReActionData(ACTION_DATA action, int target, short amount, byte kind) => amount;
    public int DeadSetReactionData(ACTION_DATA action, int target) => 0;
    public void ReactionDataSetChara(int index) { }
}

public sealed class BattlePlayerCharacter : PM_DATA
{
    public int PlayerHitCheck(int target) => 1;
    public bool PlayerCriticalCheck(int target) => true;
    public int CalcPlayerDamage(int target) => throw new InvalidOperationException("Do not repeat a roll.");
    public int PlayerCalcMagicDamage(MAGI_DATA spell, int target) => throw new InvalidOperationException("Do not recast.");
    public int PlayerCalcBouhatuDamage(MAGI_DATA spell, int target) => throw new InvalidOperationException("Do not recast.");
    public int PlayerCalcSpcDamage(MAGI_DATA spell, int target) => throw new InvalidOperationException("Do not recast.");
    public int PlayerClacCombMagicDamage(int spell, int target, int input) => throw new InvalidOperationException("Do not recast.");
    public int CalcMagicDamageAtrbHosei(int element, int amount) => throw new InvalidOperationException("Do not repeat an affinity check.");
}

public sealed class BattleMonsterCharacter : PM_DATA
{
    public bool MonsterHitCheck(int target, MONSTER_ATTACK_DATA move) => true;
    public bool MonsterCriticalCheck(int target, MONSTER_ATTACK_DATA move) => false;
    public int CalcMonsterDamage(int target, int index) => throw new InvalidOperationException("Do not repeat a roll.");
    public int CalcMonsterHangekiDamage(int target) => throw new InvalidOperationException("Do not roll a counter.");
}
