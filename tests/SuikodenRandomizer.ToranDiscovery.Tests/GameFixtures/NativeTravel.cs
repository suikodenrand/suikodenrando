using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method, params Type[] arguments) { } }
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public static class Priority { public const int First = 800, High = 600; }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppStructArray<T>(T[] values) : List<T>(values)
    {
        public Il2CppStructArray(int count) : this(new T[count]) { }
        private static int _next;
        public IntPtr Pointer { get; } = new(++_next);
    }
}

public abstract class NativeObject
{
    private static int _next;
    public IntPtr Pointer { get; } = new(++_next);
}

public sealed class EVENT_WK : NativeObject
{
    public ushort flag1, image, x, y;
    public Il2CppStructArray<byte> eventForm = new([6]), eventPut = new([]), eventCom = new([253]);
}

public sealed class EVENT_VL : NativeObject
{
    public List<EVENT_WK> eventDat = new();
    private int? _mapEventMax;
    public int mapEventMax { get => _mapEventMax ?? eventDat.Count; set => _mapEventMax = value; }
    public void CopyFrom(EVENT_VL source)
    {
        mapEventMax = source.mapEventMax;
        foreach (var entry in source.eventDat)
            eventDat.Add(new() { flag1 = entry.flag1, image = entry.image, x = entry.x, y = entry.y, eventForm = entry.eventForm, eventPut = entry.eventPut, eventCom = entry.eventCom });
    }
}

public sealed class VIL { public string name = ""; public List<EVENT_VL> eventData = new(); }
public sealed class MAP { public List<int> party_member_id = new(); public List<BATTLE_FIELD> opd_ext_patch = new(); }
public sealed class Village_c
{
    public MAP mapVillage = new();
    public PARTY_DATA fm_party_data = new();
    public VIL vil = new();
    public HUMAN player = new();
    public ushort PERAtariCheck(HUMAN actor, short x, short y) => 0;
    public void NewPlayerMove(int step) { }
    public int village_exit(int step) => 0;
    // Native InitPlayer allocates a new actor. InitPlayerSprite runs separately.
    public void InitPlayer(int x, int y) { player = new HUMAN { map_x = (byte)x, map_y = (byte)y }; }
    public void map_offset_adjust() { }
    public void map_offset_limit() { }
}
public static class P_sound_c
{
    public static readonly List<int> Requests = new();
    public static int Qsd_call(int cue, bool repeat) { Requests.Add(cue); return 1; }
}
public sealed class HUMAN : NativeObject
{
    public byte map_x, map_y;
    public int map_dx, map_dy;
    public byte? SpriteDirection;
    public byte dir => SpriteDirection ?? throw new InvalidOperationException("Nullable object must have a value.");
}
public sealed class PARTY_DATA
{
    public byte area_no, vil_no, map_no, field_village_flag, party_ido_syudan, player_kazu, party_item_kazu;
    public int x, y;
    public Il2CppStructArray<short> chara_code = new([8, -1, -1, -1, -1, -1]);
    public Il2CppStructArray<sbyte> narabi = new([0, -1, -1, -1, -1, -1]);
    public Il2CppStructArray<byte> party_item = new(new byte[256]);
}
public sealed class SaveDataManager { public sealed class SaveData { public PARTY_DATA? party_data; } }
public sealed class GAME_WORK { public PARTY_DATA party_data = new(); public int nextgame_step_no; public Il2CppStructArray<byte> member_flag = new(new byte[110]); public List<byte> tmpEventFlagS = new(new byte[240]); public BATTLE_DATA? battle_data; }
public sealed class BATTLE_DATA : NativeObject { public BATTLE_FIELD? ground, battle_ground; }
public sealed class BATTLE_FIELD { public string id = ""; public List<MONSTER_DATA> monster_data = new(); }
public sealed class MONSTER_DATA { public string id = ""; }
public sealed class BATTLE_WORK
{
    public int player_kazu, monster_kazu, pm_kazu;
    public List<PM_DATA> pm_data = new();
    public List<bool> flg_table = new();
    public List<BattleActor> b_chara = new();
}
public sealed class BattleActor { public byte chara_id; }
public sealed class PM_DATA { public int hp, dead_flg; }
public static class BattleBase
{
    public static BATTLE_WORK? battle_work;
    public static List<bool>? monster_yattuke_flg;
    public static void calc_exp() { }
    public static void battle_end_free() { }
}
public sealed class Event_c
{
    public int eventNo, eventComTMPindex;
    public uint backLogMessageId;
    public void AddBackLog() { }
    public Il2CppStructArray<byte> eventComTMP = new([]);
    public EVENT_WK eventWK = new();
    public byte GoEventForm(int eventIndex, int background) => 1;
    public void eventMemberIn() { }
    public void SetEventMsg() { }
    public void SetEventMsg2() { }
    public void GoEventCommand() { }
    public void eventCommandFunction(EVENT_COMMAND command) { }
}
public enum EVENT_COMMAND { PADD = 0x1f, PDEL = 0x20, PADDGM = 0x3c, MEMADD = 0x45, EVENTLV = 0x4b }
public sealed class GlobalWork
{
    public Village_c village_c = new();
    public Fmain_c fmain_c = new();
    public bool is_hd_mode;
    public FieldManager field_manager = new();
}
public static class OldSrcBase
{
    public static GAME_WORK game_work = new();
    public static GlobalWork global_work = new();
    public static SYS_WORK sys_work = new();
}
public sealed partial class FIELD_WORK
{
    public List<ushort> field_index = new(new ushort[160 * 120]);
    public bool isLoaded = true;
    public FieldAsset? a_data_hd;
    public byte move_dir;
    public FIELD_DATA fdata = new();
}
public sealed class FieldAsset : NativeObject { }
public sealed class MinimapData { public string sprite_name = "destination"; public object smap_zahyou = new(); }

namespace UnityEngine.AddressableAssets
{
    public static partial class Addressables { public static AddressablesImpl? m_AddressablesInstance; }
    public sealed class AddressablesImpl { public Dictionary<NativeObject, int> m_resultToHandle = new(); }
}

public sealed partial class Fmain_c : NativeObject
{
    public UnityEngine.UI.Image? smap, player_marker;
    public List<UnityEngine.UI.Image> marker_list = new();
    public void SetLandmarkMarker(object locations) { }
    public void DestroySmap() { }

    public static bool smap_chk()
    {
        var party = OldSrcBase.game_work.party_data;
        for (int i = 0; i < party.party_item_kazu; i++)
            if (party.party_item[i] == 0x52) return true;
        return false;
    }

    public byte field_apx, auto_exe;
    public ushort map_offsetX, map_offsetY;
    public int field_exit_flg;
    public object? field_win;
    public FIELD_WORK f_work = new();
    public static short[] xhos8 = [0, 1, 0, -1, -1, 1, -1, 1], yhos8 = [-1, 0, 1, 0, 1, 1, -1, -1];
    public int fieldMain(int step) => -1;
    public int field_exit(int step) => 0;
    public void padReaction() { }
    public bool cell_chk(int direction, int input) => false;
}
public sealed class ChapterManager
{
    public enum ChapterType { Title, Map, Field }
    public static ChapterManager GR1Instance = new();
    public ChapterType startUpChapter;
    public int chapter_result;
    public Chapter? activeChapter = new FieldChapter();
    public List<GameStep> g1_game_step = new();
}
public sealed class GameStep : NativeObject { }
public class Chapter { public T? TryCast<T>() where T : class => this as T; }
public sealed class FieldChapter : Chapter { }
public sealed class TitleChapter { public int Update() => 0; }
public sealed class MapChapter { public int Update() => 0; }
