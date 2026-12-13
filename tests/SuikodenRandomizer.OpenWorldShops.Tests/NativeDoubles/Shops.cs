using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type type, string method) { }
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public sealed class HarmonyTargetMethods : Attribute { }
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public static class Priority { public const int Last = 0; }
    public static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type type, string method) => type.GetMethod(method);
    }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppStructArray<T>(T[] values) : List<T>(values) { }
}

public abstract class NativeRecord
{
    private static long _next;
    public readonly IntPtr Pointer = new(++_next);
}
public sealed class PARTY_DATA : NativeRecord { public byte area_no, vil_no, field_village_flag; public int mochi_kin; }
public sealed class GAME_WORK { public PARTY_DATA party_data = new(); }
public sealed class SYS_WORK { public uint PadTrig, PadData, PadRTrig; }
public static class OldSrcBase { public static GAME_WORK game_work = new(); public static SYS_WORK sys_work = new(); }
public sealed class MAPINFO { public int index; }
public static class VillageManager
{
    public static MAPINFO GetVillageInfo(int area, int village) => new() { index = village };
}
public class ITEM_BASE : NativeRecord
{
    public int nedan;
    public ushort type;
    public T? TryCast<T>() where T : class => this as T;
}
public sealed class BOUGU_DATA : ITEM_BASE { public byte soubi_type; }
public sealed class PLAYER_ITEM : NativeRecord { public ushort item_id; public byte soubi, data; }
public sealed class PLAYER_BASE : NativeRecord
{
    public byte item_kazu;
    public List<PLAYER_ITEM> item = new();
}
public sealed class PLAYER_DATA : NativeRecord { public PLAYER_BASE player_base = new(); public byte chara_id, sex, soubi_type; }
public sealed class WIN : NativeRecord
{
    public readonly Dictionary<int, string> Rows = new();
    public int Row, TextRow, Refreshes;
}
public static class Q_window_c
{
    public static void QClearWindow(WIN window)
    {
        window.Rows.Clear();
        window.Row = window.TextRow = 0;
    }
    public static void QSetCursorWindow(WIN window, int x, int y) => window.Row = y;
    public static string QAddStrWindow(WIN window, string text, int n, bool group)
    {
        // The native grouped text call copies the normal cursor to the row-text cursor.
        if (group) window.TextRow = window.Row;
        window.Rows[window.TextRow] = text;
        return "";
    }
}
public static class sd_calls_c
{
    public static short LastSound;
    public static void sd_call(short sound, bool disable) => LastSound = sound;
}
public static class G1_string_id_h { public static string G1_SID_MSG(int id) => "Item " + id; }
public static class G_cmd_c
{
    // G_cmd_c::.cctor at 0x181203DC4 through 0x181203E4D. These are
    // ITEM_BASE.type categories and worn flags, separate from wearability masks.
    public readonly record struct SOUBI_DATA(ushort moji_no, byte item_type, sbyte item_data);
    public static List<SOUBI_DATA> soubi_table = [new(0, 0x80, 1), new(1, 0xA0, 2), new(2, 0xC0, 3),
        new(3, 0xE0, 4), new(4, 0xE0, 5)];
}
public static class G_item_c_data { public static List<ITEM_BASE> item_data_table = new(); }
public sealed class OMISE_DATA
{
    private static long _next;
    public readonly IntPtr Pointer = new(++_next);
    public Il2CppStructArray<byte> syohin = new([]);
    public Il2CppStructArray<int> message = new([]);
}
public static class h_omise_c
{
    public const int ITEM_WIN = 6;
    public sealed class OMISE_WORK : NativeRecord
    {
        public OMISE_DATA omise_data = new();
        public int step, selected_item, selected_player, player_kazu;
        public List<PLAYER_DATA> player_data = new();
        public List<WIN> window = new();
    }

    public static OMISE_WORK omise_work = new();
    public static void init_omise() { }
    public static void omise_exit() { }
    public static void make_syohin_list() { }
    public static void omise_kau() { }
    public static void omise_kau01() { }
    public static void omise_kau02() { }
    public static void omise_kau04() { }
    public static void omise_kau99() { }
    public static int get_player_item_name(PLAYER_ITEM item) => item.item_id;
    public static int make_item_window(WIN window, PLAYER_DATA player)
    {
        window.Refreshes++;
        window.Rows.Clear();
        return player.player_base.item_kazu;
    }
}
