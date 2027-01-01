using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type type, string name) { } }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public sealed class HarmonyPriority(int priority) : Attribute { public int Value { get; } = priority; }
    public static class Priority { public const int First = 800, Last = 0; }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public class Il2CppReferenceArray<T>(int size) : UnityEngine.Object
    {
        private readonly T[] _items = new T[size];
        public Il2CppReferenceArray(T[] items) : this(items.Length) => Array.Copy(items, _items, items.Length);
        public T this[int i] { get => _items[i]; set => _items[i] = value; }
        public int Count => _items.Length;
        public T[] ToArray() => (T[])_items.Clone();
        public static implicit operator Il2CppReferenceArray<T>(T[] items)
        {
            var result = new Il2CppReferenceArray<T>(items.Length);
            for (int i = 0; i < items.Length; i++) result[i] = items[i];
            return result;
        }
    }
    public sealed class Il2CppStructArray<T>(int size) : Il2CppReferenceArray<T>(size)
    {
        public Il2CppStructArray(T[] items) : this(items.Length)
        {
            for (int i = 0; i < items.Length; i++) this[i] = items[i];
        }
    }
}

namespace Il2CppSystem
{
    public sealed record String(string Text) { public static implicit operator String(string text) => new(text); }
}

namespace Il2CppSystem.Collections.Generic
{
    public sealed class List<T>(int capacity = 0) : UnityEngine.Object
    {
        private readonly System.Collections.Generic.List<T> _values = new(capacity);
        public int Count => _values.Count;
        public T this[int i] => _values[i];
        public void Add(T value) => _values.Add(value);
    }
}

namespace UnityEngine
{
    public class Object
    {
        private static long _next;
        public IntPtr Pointer { get; private set; } = (IntPtr)(++_next);
        public string name = "";
        public bool Destroyed;
        public T Cast<T>() where T : Object => (T)this;
        public static Object Instantiate(Object source)
        {
            var result = (Object)source.MemberwiseClone();
            result.Pointer = (IntPtr)(++_next);
            return result;
        }
        public static void Destroy(Object source) => source.Destroyed = true;
    }
    public readonly record struct Color(float r, float g, float b, float a);
    public static class Time { public static double realtimeSinceStartupAsDouble; }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus { None, Succeeded, Failed }
    public sealed class AsyncOperationHandle<T>
    {
        public bool IsDone, Released;
        public bool IsValid() => !Released;
        public AsyncOperationStatus Status;
        public T? Result;
    }
}

namespace UnityEngine.AddressableAssets
{
    public static class Addressables
    {
        public static string LastKey = "";
        public static int Count;
        public static readonly System.Collections.Generic.Dictionary<string, object> Handles = new();
        public static object? LastHandle;
        public static AsyncOperationHandle<T> LoadAssetAsync<T>(Il2CppSystem.String key)
        {
            Count++;
            LastKey = key.Text;
            var result = new AsyncOperationHandle<T>();
            Handles[key.Text] = result;
            LastHandle = result;
            return result;
        }
        public static void Release<T>(AsyncOperationHandle<T> result) => result.Released = true;
    }
}

public class GAME_WORK
{
    public Il2CppReferenceArray<PLAYER_BASE> player_base = new(new PLAYER_BASE[] { new() { chara_no = 5 }, new() { chara_no = 8 } });
}
public sealed class PLAYER_ITEM { public ushort item_id; public byte soubi; }
public sealed class PLAYER_BUKI
{
    public byte buki_id, level;
    public Il2CppStructArray<byte> monsyo = new(6);
}
public sealed class PLAYER_BASE
{
    public ushort exp;
    public Il2CppStructArray<byte> noryoku = new(6);
    public byte item_kazu;
    public Il2CppReferenceArray<PLAYER_ITEM> item = new(0);
    public PLAYER_BUKI buki_data = new();
    public int chara_no;
    public int level, hp;
    public PLAYER_MONSYO monsyo_data = new();
    public Il2CppStructArray<byte> magic_point = new(5);
}
public sealed class PLAYER_MONSYO { public byte monsyo_id = 1, monsyo_level; }
public sealed class PLAYER_DATA { public byte chara_id; public PLAYER_BASE player_base = new(); }
public sealed class P_BATTLE_DATA { public PLAYER_DATA player_data = new(); }
public sealed class MONSYO_DATA : UnityEngine.Object
{
    public ushort mahou_kazu;
    public Il2CppStructArray<byte> magic = new(8);
}
public static class G_monsyo_c_data
{
    public static Il2CppReferenceArray<MONSYO_DATA> monsyo_data_table = new(new MONSYO_DATA[] { new(), new() });
}
public static class G_monsyo_h { public static void calc_magic_point(PLAYER_BASE player) { } }
public static class G_cmd_c { public static Il2CppStructArray<byte> create_mp_list(PLAYER_BASE player) => new(8); }
public sealed class Game : GAME_WORK
{
    public Il2CppStructArray<byte> tmpEventFlagS = new(256);
    public BATTLE_DATA battle_data = new();
    public FixtureParty party_data = new();
    public FixtureCharacters chara_data = new();
    public int war_no;
    public SYS_WORK sys_work = new();
}
public sealed class FixtureParty
{
    public Il2CppStructArray<byte> chara_code = new(6);
    public Il2CppStructArray<int> party_cha_no = new(6);
}
public sealed class FixtureCharacters { public Il2CppReferenceArray<C_VARIA_DAT> c_varia_dat = new(0); }
public sealed partial class C_VARIA_DAT { public byte level; public ushort now_hp; }
public static class OldSrcBase
{
    public static Game game_work = new();
    public static SYS_WORK sys_work => game_work.sys_work;
    public static Global global_work = new();
    public static int Rolls, NextRow;
    public static int get_rand_maxlimit(int limit) { Rolls++; return Math.Clamp(NextRow, 0, limit); }
}
public static class mf_dog_c
{
    // The front-row branch of the native controller retries when no
    // eligible player remains. Do not simulate a successful attack.
    public static int dog_attack_sub(BATTLE_WORK work)
    {
        for (int i = 1; i <= work.player_kazu; i++)
            if (work.pm_data[i].dead_flg == 0) return -1;
        return 0;
    }
}
public sealed class BattleBase
{
    public sealed class WINDOW_WORK
    {
        public Il2CppStructArray<int> monster_window_data = new(6);
        public Il2CppStructArray<byte> monster_position_data = new(6);
    }
    public static WINDOW_WORK? window_work;
    public static Il2CppStructArray<int>? g1_exp_table;
    public static Il2CppStructArray<bool>? monster_yattuke_flg;
    public static BattleWork? battle_work;
    public static ExitWork? exit_work;
    public static int calc_attack_damage(int source, int target) => 0;
    public static int check_meichu(int source, int target) => -1;
    public static int set_status(int actor, int id) => -1;
    public static int DamageHantei(int level, int element, int target, int source, int amount) => amount;
    public static int DamageHantei2(int element, int other, int target, int source, int amount) => amount;
    public static int battle(int step) => -1;
    public static int battle_turn02(int step)
    {
        var work = battle_work!;
        if (mf_dog_c.dog_attack_sub(work) == 0 && work.pm_data[work.battle_chara_no].finished_flg == 1)
            work.flg_table![0] = true;
        return -1;
    }
    public static int battle_main_initialize(int step) => -1;
    public static int battle_main(int step) => -1;
    public static int damage_disp(int target, int damage, bool flag) => 0;
    public static void calc_exp() { }
    public static void battle_draw() { }
    public static void battle_end_free() { }
    public static int get_monster_okane() => -1;
}
public sealed class BattleWork : BATTLE_WORK { }
public sealed partial class ExitWork { public Il2CppReferenceArray<int>? exp; public int monster_okane, nokori_player_kazu; }
public sealed class BattleChapter : UnityEngine.Object
{
    public void OnDestroy() { }
    public sealed class _Start_d__12
    {
        public int __1__state;
        public object? __2__current;
        public BattleChapter __4__this = new();
        public bool MoveNext() => false;
    }
}
public sealed class ChapterManager
{
    public static ChapterManager GR1Instance = new();
    public BattleChapter activeChapter = new();
}
public sealed class BATTLE_FIELD_DATA : UnityEngine.Object
{
    public string id = "", hd_field_id = "";
    public uint battle_field_type;
}
public sealed class BATTLE_DATA : UnityEngine.Object
{
    public VIL_BATTLE_SO battle_ground = new();
    public string id = "";
    public uint monster_party_num;
    public bool is_battle_field_data;
    public BATTLE_FIELD_DATA battle_field_data = new();
    public Il2CppReferenceArray<MONSTER_PARTY_DATA> monster_party = new(0);
    public Il2CppReferenceArray<MONSTER_DATA> monster_data = new(0);
}
public sealed class SYS_WORK : UnityEngine.Object
{
    public MACHICON mcon = new();
    public Il2CppStructArray<byte> yobi = new(1);
    public BATTLE_DATA? battle_data;
}
public sealed class MONSTER_PARTY_DATA : UnityEngine.Object
{
    public string id = "";
    public int monster_kazu, item_no;
    public uint party_flg;
    public Il2CppStructArray<sbyte> monster_code = new(6);
    public Il2CppStructArray<sbyte> monster_id = new(6);
    public MONSTER_PARTY_SUB_DATA data = new();
}
public sealed class MONSTER_PARTY_SUB_DATA
{
    public Il2CppStructArray<short> monster_position = new(18);
    public int battle_start_func_index, phase_start_func_index, phase_end_func_index, battle_end_func_index, command_func_index, battle_main_func_index;
    public EndData be_data = new();
}
public sealed class EndData { public int command_num; }
public sealed class VIL_BATTLE_SO : UnityEngine.Object
{
    public string id = "", hd_scene_name = "source backdrop";
    public Il2CppReferenceArray<MONSTER_DATA_SO> monster_data = new(0);
    public Il2CppReferenceArray<MONSTER_PARTY_DATA_SO> monster_party = new(0);
}
public sealed class MONSTER_DATA_SO : UnityEngine.Object
{
    public string id = "", ArtAndAi = "";
    public int monster_function_index;
    public Il2CppStructArray<short> action_function_index = new(0);
    public Il2CppReferenceArray<ActionCommand> action_table = new(0);
    public sealed class ActionCommand { public Il2CppStructArray<short> action_cmd = new(0); }
    public UnityEngine.Object opd_data = new();
    public byte level = 1;
    public int mochi_kin;
    public Il2CppStructArray<byte> item = new(6);
    public ushort hp = 100, seishitsu_flg;
    public Il2CppStructArray<ushort> noryoku = new(6);
}
public sealed class MONSTER_PARTY_DATA_SO : UnityEngine.Object
{
    public string id = "";
    public int monster_kazu, party_flg = 100, item_no;
    public Il2CppReferenceArray<byte> monster_code = new(6);
    public PartyData data = new();
}
public sealed class PartyData { public Il2CppReferenceArray<short> function_index = new(7); }

public sealed partial class BattleManager : UnityEngine.Object
{
    public static BattleManager? Instance;
    public BATTLE_WORK? battle_work;
    public int BattleMakeInitialize() => -1;
    public Il2CppStructArray<int>? exp_table;
    public void BattleDraw() { }
    public void BattleDataSetup() { }
    public void calc_exp(BATTLE_WORK battle) { }
    public int get_monster_okane(BATTLE_WORK battle) => -1;
}
public class BATTLE_WORK : UnityEngine.Object
{
    public int battle_phase_no, monster_party_index;
    public int battle_kaisuu, next_chara_no, nokori_monster, phase_func_flg, chara_timer;
    public object? monster_func;
    public MONSTER_PARTY_DATA? monster_party_data;
    public object? action_top, action_sp;
    public byte dead_monster;
    public Il2CppReferenceArray<MONSTER_DEAD_DATA>? dead_monster_data;
    public Il2CppReferenceArray<C_VARIA_DAT>? c_varia_dat;
    public int pm_kazu;
    public int monster_kazu;
    public Il2CppStructArray<bool>? flg_table;
    public Il2CppReferenceArray<MONSTER_DATA>? monster_data_table;
    public Il2CppReferenceArray<P_BATTLE_DATA> p_battle_data = new(0);
    public int player_kazu, battle_chara_no;
    public Il2CppReferenceArray<ActorView> b_chara = new(0);
    public Il2CppReferenceArray<PM_DATA> pm_data = new(0);
    public ExitWork? exit_work;
    public Il2CppReferenceArray<MONSTER_DATA>? monster_data;
}
public sealed class MONSTER_DEAD_DATA { public byte chara_id; }
public sealed class OPD_RES2 : UnityEngine.Object
{
    public Il2CppSystem.Collections.Generic.List<OPD_DATA> opd_tbl = new();
}
public sealed class OPD_DATA : UnityEngine.Object { }
public static class OverlayFunctionBase
{
    public static OPD_DATA GetBossOPD(int slot) => new() { name = "native-" + slot };
}
public sealed class ACTION_TABLE_DATA
{
    public Il2CppStructArray<short> action = new(0);
    public int action_num, overlay_func_index;
}
public sealed class MONSTER_ATTACK_DATA
{
    public byte attack_prob, attack_type, kaisu, status_prob, status;
    public ushort attack, tech, attack_zokusei, attack_seishitsu;
    public int attack_func_index, attack_disp_func_index;
}
public sealed partial class MONSTER_DATA : UnityEngine.Object
{
    public UnityEngine.Object opd_data = new();
    public string id = "";
    public byte level;
    public byte tokitama_data, tokitama_prob;
    public int action_table_kazu;
    public Il2CppSystem.Collections.Generic.List<ACTION_TABLE_DATA> action_table = new();
    public Il2CppReferenceArray<MONSTER_ATTACK_DATA> attack_data = new(4);
    public ushort hp, mochi_kin;
    public Il2CppStructArray<ushort> para = new(7);
    public Il2CppReferenceArray<PARTY_ITEM> item_data = new(3);
    public Il2CppStructArray<byte> item_prob = new(3);
}
public sealed class PARTY_ITEM { public byte item_no, use_cnt; }
public sealed class UNI_DATA : UnityEngine.Object { public int NameID = 1; }
public sealed class HAVE2_DATA
{
    public byte kind, no;
    public UNI_DATA? union_data = new();
}
public sealed class MACHICON
{
    public int ano, vno;
    public EVENTCON econ = new();
}
public sealed class EVENTCON
{
    public int mno;
    public Il2CppReferenceArray<COMMAND_LINE> coml = new(2);
}
public sealed class COMMAND_LINE
{
    public int cno, cmdIdx;
    public Il2CppStructArray<byte> command = new(0);
}
namespace EventOverlayClass
{
    public sealed class Overlay_AddItem2
    {
        public MACHICON mcon = OldSrcBase.sys_work.mcon;
        public byte cno;
        public Il2CppStructArray<byte> para = new(4);
        public sealed class ADD_ITEM2_EV { public ADD_ITEM_WIN ai_win = new(); }
        public sealed class ADD_ITEM_WIN
        {
            public byte add_item_no, add_use_cnt, wflg;
            public UNI_DATA? get_item;
        }
        public void AI2EV_SetItem(ADD_ITEM2_EV ev)
        {
            var win = ev.ai_win;
            var row = BootProgram.GetTakaraItemTableData(mcon.ano, mcon.vno);
            for (int i = 0; i < row.Count; i++)
            {
                var item = row[i];
                if (item.kind == 255 || item.no == 255) break;
                if (item.no != win.add_item_no || ((item.kind ^ win.add_use_cnt) & 0x70) != 0) continue;
                win.get_item = item.union_data;
                return;
            }
        }
    }
}
public sealed class NestData<T> { public Il2CppSystem.Collections.Generic.List<T> data = new(); }
public sealed class IMPORT_GAME_DATA : UnityEngine.Object
{
    public Il2CppSystem.Collections.Generic.List<NestData<NestData<HAVE2_DATA>>> g_takara_item_tbl = new();
}
public sealed class BootProgram
{
    public static IMPORT_GAME_DATA? _game_data_src;
    public static Il2CppSystem.Collections.Generic.List<HAVE2_DATA> GetTakaraItemTableData(int n1, int n2) => _game_data_src!.g_takara_item_tbl[n1].data[n2].data;
}

public sealed class Global { public Village village_c = new(); }
public sealed class Village { public MAP mapVillage = new(); }
public sealed class MAP { public Il2CppReferenceArray<VIL_BATTLE_SO>? opd_ext_patch = new(0); }
public class ActorView : UnityEngine.Object
{
    public ActorView? anime_xyz;
    public byte action_ukeire_flg;
    public object? action_func;
    public byte chara_id;
    public Anime anime_sp = new();
    public ACTION_WORK action_work = new();
}
public sealed class ACTION_WORK { public ushort step; }
public partial class PM_DATA : UnityEngine.Object
{
    public Il2CppStructArray<ushort> noryoku = new(8);
    public byte position;
    public bool DeadCheck() => dead_flg != 0;
    public int GetPosition(bool column) => column ? (position - 1) % 3 + 1 : (position - 1) / 3 + 1;
    public bool CheckRowFormation(int row) => row == 2 && position > 3;
    // This fixture assembly serves both aliases. S1 HP is ushort, S2 HP is short.
    public int hp;
    public ushort max_hp;
    public byte chara_id, dead_flg, finished_flg, disp_dead_flg, kougeki_position;
    public object? func;
    public bool turn_end_dead_flg;
    public uint status, disp_status;
    public short damage, disp_hp;
    public sbyte c_mokuhyo, c_koudou, c_item;
}
public static class NativeAttackFixture
{
    public static string? Called;
    public static int Count;
    public static int Invoke(string name, BATTLE_WORK work, int actor)
    {
        Called = name;
        Count++;
        work.b_chara[actor].action_work.step++;
        return -1;
    }
}
public static class mf_ain_c { public static int mf_ain_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("AinFire", w, n); }
public static class mf_gig_c { public static int gig_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("GigantesFire", w, n); }
public static class mf_sni_c { public static int mf_sni_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("SonyaWater", w, n); }
public static class mf_doz_c { public static int mf_doz_doragon_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("ZombieDark", w, n); }
public static class mf_sor_c { public static int sor_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("SorcererFire", w, n); }
public static class mf_unz_c { public static int unz_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("UnicornWater", w, n); }
public static class mf_coc_c { public static int coc_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("KoboldFire", w, n); }
public static class mf_sos_c { public static int sos_func(BATTLE_WORK w, int n) => NativeAttackFixture.Invoke("MagusDark", w, n); }
public sealed class Anime
{
    public UnityEngine.Object data => opd_data;
    public SpriteView opdSprite => opd_sprite;
    public UnityEngine.Object opd_data = new();
    public UnityEngine.Color color = new(1, 1, 1, 0.75f);
    public SpriteView opd_sprite = new();
}
public sealed class SpriteView
{
    public UnityEngine.Color Last;
    public void SetColor(UnityEngine.Color tint) => Last = tint;
}
public sealed class Event_c
{
    public int eventComTMPindex;
    public Il2CppStructArray<byte> eventComTMP = new(0);
    public EventRow eventWK = new();
    public void GoEventCommand() { }
}
public sealed class EventRow
{
    public byte flag1 = 32;
    public Il2CppStructArray<byte> eventPut = new(0);
}
