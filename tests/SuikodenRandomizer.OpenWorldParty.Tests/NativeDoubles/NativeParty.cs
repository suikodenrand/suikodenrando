using System;
using System.Collections.Generic;
using System.Linq;

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type type, string method) { } }
    public sealed class HarmonyFinalizer : Attribute { }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name) => type.GetMethod(name)!;
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public static class Priority { public const int First = 800, Last = 0; }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppStructArray<T>(T[] values) : List<T>(values) { }
    public sealed class Il2CppStringArray(string[] values) : List<string>(values) { }
}

public class NativeObject
{
    private static int _next;
    public IntPtr Pointer { get; } = new(++_next);
}

namespace ShareUI
{
    public sealed class Label { public string text = ""; }
    public sealed class Cell { public Label leftText = new(); public bool CursorActive; }
    public sealed class UIWindowListTop : NativeObject
    {
        public List<Cell> cellList = new();
        public int m_enableCellNum, Selected = -1, DataWrites;
        public IEnumerable<Cell> VisibleCells => cellList.Take(m_enableCellNum);
        // Retail SetSelectCell enables just one marker; SetSelectOneCell first clears the entire pool.
        public void SetSelectCell(int index)
        {
            if ((uint)index >= m_enableCellNum) throw new InvalidOperationException("Cursor outside list.");
            cellList[index].CursorActive = true;
            Selected = index;
        }
        public void ClearSelect()
        {
            foreach (var cell in cellList) cell.CursorActive = false;
            Selected = -1;
        }
        public void SetSelectOneCell(int index) { ClearSelect(); SetSelectCell(index); }
        public void SetData(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray values)
        {
            // Shrinking a native list hides surplus cells. Their marker state survives reuse.
            while (cellList.Count < values.Count) cellList.Add(new());
            for (int i = 0; i < values.Count; i++) cellList[i].leftText.text = values[i];
            m_enableCellNum = values.Count;
            DataWrites++;
        }
    }
}

public sealed class WindowManager
{
    public static WindowManager Instance = new();
    public MenuWindow menuWindow = new();
    public UnityEngine.Panel hdMessageWindow = new();
    public bool IsOpenCommonDialogWindow() => false;
    public UnityEngine.Panel commonHeader = new();
    public sealed class MenuWindow : UnityEngine.Panel
    {
        public MenuCommon menuCommon = new();
        public ShareUI.Menu.UIMainItemMenu menuTool = new();
        public Formation menuFormation = new();
        public PartyList menuFormationPartyList = new(), menuTopPartyList = new();
    }
    public sealed class Formation
    {
        public List<int> characterOPDList = [1, 2, 3, 4, 5, 6], selectObjectList = [1, 2, 3, 4, 5, 6];
        public (int, int) Selection = (1, 4);
        public void DestroyCharacterOPD() => characterOPDList.Clear();
        public void SetSelectCursor(int a, int b) => Selection = (a, b);
    }
    public sealed class PartyList : UnityEngine.Panel
    {
        public List<bool> partyItemList = [true, true, true, true, true, true];
        public (int, int) Selection = (3, 2);
        public void SetItemActive(int n, bool visible) => partyItemList[n] = visible;
        public void SetCursor(int a, int b) => Selection = (a, b);
    }
    public sealed class MenuCommon : UnityEngine.Panel { public ShareUI.UIWindowListTop windowList = new(); }
}

public sealed class PARTY_DATA : NativeObject
{
    public byte party_item_kazu;
    public byte[] party_item = new byte[16];
    public byte field_village_flag = 1, map_no, area_no, vil_no, party_ido_syudan, player_kazu = 1;
    public int x, y;
    public List<byte> member = [255, 255, 255, 255, 255, 255];
    public List<sbyte> b_chara = [-1, -1, -1, -1, -1, -1];
    public List<sbyte> narabi_log = [-1, -1, -1, -1, -1, -1];
    public List<short> chara_code = [8, -1, -1, -1, -1, -1];
    public List<sbyte> narabi = [0, -1, -1, -1, -1, -1];
}
public sealed record OPD_DATA(int Donor);
public sealed class PLAYER_FIELD { public OPD_DATA? opd_data; }
public sealed class AnimeSPRITE(OPD_DATA model, int direction) : NativeObject
{
    public readonly OPD_DATA opd_data = model;
    public readonly int anime_no = direction;
}
public static class AnimeSpriteManager
{
    public static AnimeSPRITE Create2DAnime(OPD_DATA model, int direction, object? parent, bool first, bool second) =>
        parent == null && !first && !second ? new(model, direction) : throw new InvalidOperationException("Unexpected event sprite arguments.");
}
public sealed class PLAYER_DATA : NativeObject
{
    public int chara_id;
    public PLAYER_FIELD? field_data;
    private PLAYER_BASE? _base;
    public PLAYER_BASE player_base
    {
        get => _base ??= OldSrcBase.game_work.player_base.Single(fighter => fighter.chara_no == chara_id);
        set => _base = value;
    }
}
public sealed class PLAYER_BASE : NativeObject
{
    public int chara_no;
    public ushort hp = 31, max_hp = 100, status, exp = 610;
    public byte level = 4;
    public byte[] magic_point = [0, 2, 0, 0, 0];
}
public enum CHARACTER_ID { }
public sealed class PlayerManager
{
    private readonly Dictionary<CHARACTER_ID, PLAYER_DATA> _cache = new();
    public PLAYER_DATA GetPlayerData(CHARACTER_ID id)
    {
        var resident = OldSrcBase.game_work.player_data.FirstOrDefault(fighter => fighter?.chara_id == (int)id);
        if (resident != null) return resident;
        if (!_cache.TryGetValue(id, out var fighter)) _cache[id] = fighter = new() { chara_id = (int)id };
        return fighter;
    }
}
public sealed class SHIRO_DATA { public byte level; }
public sealed class GAME_WORK : NativeObject
{
    public SHIRO_DATA shiro_data = new();
    public string playerCName = "";
    public int prevgame_step_no, nextgame_step_no;
    public PARTY_DATA party_data = new();
    public BATTLE_DATA battle_data = new();
    public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> tmpEventFlagS = new(new byte[240]), storyFlagS = new(new byte[20]);
    public List<PLAYER_BASE> player_base = Enumerable.Range(0, 110).Select(id => new PLAYER_BASE { chara_no = id }).ToList();
    public List<byte> member_flag = new(new byte[128]);
    public List<PLAYER_DATA?> player_data = [new() { chara_id = 8 }, null, null, null, null, null];
}

public static class OldSrcBase
{
    public static GAME_WORK game_work = new();
    public static Global global_work = new();
    public static Pad sys_work = new();
}
public sealed class Pad { public uint PadTrig, PadRTrig; }
public sealed class Global
{
    public Eventdat_c eventdat_c = new();
    public Field fmain_c = new();
    public Village_c village_c = new();
    public PlayerManager player_manager = new();
    public Teventf4_c? teventf4_c = new();
}
public sealed class Eventdat_c { public byte eventDoingF; }
public sealed class Field { public ushort map_offsetX, map_offsetY; public byte field_apx; }
public sealed class ChapterManager
{
    public static ChapterManager GR1Instance = new();
    public int chapter_result;
    public NativeObject activeChapter = new();
}
public sealed class Village_c
{
    public VillageWork v_work = new();
    public VillageAsset vil = new();
    public VillageMap mapVillage = new();
    private PARTY_DATA? _scene;
    public PARTY_DATA fm_party_data { get => _scene ?? OldSrcBase.game_work.party_data; set => _scene = value; }
    public Human? player;
    public void InitPlayer() { }
}
public sealed class Human { public int map_x, map_y; }
public sealed class Fmain_c { public void fieldInit(int step) { } }
public static class UIManager { public static bool IsFadeInEnd = true; }
public sealed class VillageMap { public List<int> party_member_id = new(); }
public sealed class VillageWork { public List<short> party_chara = [-1, -1, -1, -1, -1, -1]; }
public sealed class G1_i_main_c
{
    public int g_ikki_no;
    public List<int> player_id = [0, 6, 8, 8];
    public void player_initialize() { }
}
public sealed class VillageAsset { public string name = ""; public List<EVENT_VL> eventData = new(); }
public sealed class EVENT_VL : NativeObject { public int mapEventMax; public List<EVENT_WK> eventDat = new(); public void CopyFrom(EVENT_VL source) { } }
public sealed class BATTLE_DATA : NativeObject { }
public sealed class EVENT_WK : NativeObject { public byte flag1; public List<byte> eventCom = new(), eventForm = new(), eventPut = new(); }
public enum EVENT_COMMAND { EVENTFSET = 9, STORYFSET = 22, PADD = 31, EVENTFRSET = 41, JUNBAN = 59, EVENTBATTLE = 71 }
public sealed class Event_c : NativeObject
{
    public int eventNo, eventComTMPindex;
    public sbyte eventKettei;
    public EVENT_WK eventWK = new();
    public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> eventComTMP = new([]);
    public void GoEventCommand() { }
    public int BaseLevelChecks;
    public void base_level_chk() => BaseLevelChecks++;
    public void AddPartyMember() { }
    // The original event factory resolves only active residents. A role
    // missing from the formation cannot supply a field sprite.
    public AnimeSPRITE? h2DACreateEvent(int role)
    {
        var party = OldSrcBase.global_work.village_c.fm_party_data;
        for (int i = 0; i < party.player_kazu; i++)
        {
            var actor = OldSrcBase.game_work.player_data[party.narabi[i]]!;
            if (actor.chara_id == role && actor.field_data?.opd_data is { } model)
                return AnimeSpriteManager.Create2DAnime(model, 1, null, false, false);
        }
        return null;
    }
    public void seiretuPartyMember()
    {
        var village = OldSrcBase.global_work.village_c;
        int count = eventComTMP[eventComTMPindex++];
        for (int i = 0; i < 6; i++)
            village.v_work.party_chara[i] = i < count && i < village.fm_party_data.player_kazu
                ? eventComTMP[eventComTMPindex++] : (short)-1;
    }
    public short[] SetPartyHuman()
    {
        var village = OldSrcBase.global_work.village_c;
        return village.v_work.party_chara.Skip(1).Take(village.fm_party_data.player_kazu - 1).ToArray();
    }
    public void eventItem() { }
    public void set_party_money() { }
    public void eventCommandFunction(EVENT_COMMAND command) { }
    public byte GoEventForm(int index, int mode) => 1;
    public int SetEventMap() => 0;
}

public static class P_player_c
{
    public static bool FailNextAdd;
    public static int DelPlayer(int slot)
    {
        var party = OldSrcBase.game_work.party_data;
        int index = party.narabi.IndexOf((sbyte)slot);
        if ((uint)index >= party.player_kazu) return -1;
        for (int i = index; i + 1 < party.player_kazu; i++) party.narabi[i] = party.narabi[i + 1];
        party.chara_code[slot] = -1;
        return --party.player_kazu;
    }
    public static int LoadPlayer(int role)
    {
        var game = OldSrcBase.game_work;
        int slot = game.party_data.chara_code.IndexOf(-1);
        if (slot < 0) return -1;
        game.party_data.chara_code[slot] = (short)role;
        game.player_data[slot] = OldSrcBase.global_work.player_manager.GetPlayerData((CHARACTER_ID)role);
        return slot;
    }
    public static int AddPlayer(int slot)
    {
        if (FailNextAdd) { FailNextAdd = false; return -1; }
        var party = OldSrcBase.game_work.party_data;
        party.narabi[party.player_kazu++] = (sbyte)slot;
        return party.player_kazu;
    }
}

public static partial class G_cmd_c
{
    public static COMMAND_WORK command_work = new();
    public sealed class COMMAND_WORK : NativeObject
    {
        public int step = 3, index, cancel_cnt, player_kazu;
        public int selected_player, selected_item_mokuhyo;
        public PLAYER_DATA? selected_player_data;
        public Func<int>? func;
        public List<PLAYER_DATA?> player_data = new(new PLAYER_DATA?[6]);
    }
    public static void field_command() { }
    public static void field_command_exit() { }
    public static void make_player_window() { }
}
public static class P_sound_c { public static int Qsd_call(int id, bool repeat) => 0; }
public static class G_monsyo_h
{
    public static void calc_magic_point(PLAYER_BASE fighter) => fighter.magic_point[1] = fighter.level;
}
public static class BattleBase
{
    public static int FailGrowthFor = -1;
    public static void g1_level_up(PLAYER_BASE fighter)
    {
        if (fighter.exp != 0 || fighter.level >= 99) throw new InvalidOperationException("Invalid level-up call.");
        fighter.level++;
        fighter.max_hp += 4;
        fighter.hp += 4;
        if (fighter.chara_no == FailGrowthFor) throw new InvalidOperationException("Simulated growth error.");
    }
    public static BattleWork battle_work = new();
    public static void battle() { }
    public static void battle_end_free() { }
    public static void battle_game_over() { }
    public static void dead_chara(int index) { }
    public static void dead_player(int index) { }
    public static void SingleRevive_IrekaeFunc(int index) { }
}
public sealed class BattleWork : NativeObject
{
    public int player_kazu;
    public List<bool> flg_table = new(new bool[32]);
    public List<BattlerState> pm_data = new();
    public List<Battler> p_battle_data = new();
}
public sealed class Battler { public PLAYER_DATA? player_data; }
public sealed class BattlerState { public int dead_flg, finished_flg, hp = 31; }
public sealed class BattleChapter { public int Update() => 0; }
public sealed class FieldChapter { public void Update() { } }
public sealed class MapChapter { public void Update() { } }
