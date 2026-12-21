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
    public sealed class HarmonyTargetMethods : Attribute { }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type type, string name) => type.GetMethod(name);
    }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppStructArray<T> : List<T>
    {
        private static long _id;
        public IntPtr Pointer { get; } = new(System.Threading.Interlocked.Increment(ref _id));
        public Il2CppStructArray(IEnumerable<T> source) : base(source) { }
    }
}

public sealed class C_VARIA_DAT
{
    public IntPtr Pointer = 12;
    public byte buki_mon;
    public Il2CppStructArray<byte> mon_eqp = new([5, 13, 7]);
    public List<PARTY_ITEM> item_eqp = [new(), new(), new()];
}

public sealed class SP_PARTY { public byte cno; }
public sealed class SHOP_DOUGU { public short kin = 500; }
public sealed class DOUGUCON
{
    public IntPtr Pointer = 121;
    public sbyte mstep = 1, wtim = 1, pano = 1, dno;
    public byte by = 1;
    public List<SP_PARTY> pst = [new() { cno = 21 }, new() { cno = 1 }];
    public SHOP_DOUGU ddat = new();
}

public sealed class PARTY_ITEM { public byte item_no, use_cnt; }
public sealed class PARTY_DATA
{
    public List<PARTY_ITEM> party_item = new();
    public uint gold;
    public IntPtr Pointer = 53;
}
public sealed class C_KOTEI_DAT { public byte soubi_henkou; }
public sealed class ARMS_DATA
{
    public Il2CppStructArray<byte> info = new([0, 0]);
    public byte mon_no;
}
public sealed class CHARA_DATA
{
    public List<C_VARIA_DAT> c_varia_dat = [new(), new()];
    public List<C_KOTEI_DAT> c_kotei_dat = [new(), new()];
}
public sealed class BOGU_DATA { public List<byte> info = [0, 0]; }
public sealed class UNI_DATA { public BOGU_DATA? bogu_data; public EMBL_DATA? embl_data; }
public sealed class GAME_WORK
{
    public List<ARMS_DATA> arms_data = [];
    public OVIT_DATA ovit_data = new();
    public CHARA_DATA chara_data = new();
    public PARTY_DATA party_data = new();
}

public static class OldSrcBase
{
    public static SYS_WORK sys_work = new();
    public static GAME_WORK game_work = new();
    public static int SD_call(int effect, string? file) => effect;
}

public static class G2_SYS
{
    public static int Available = 1;
    public static int G2_cha_flag(int mode, int hero) => mode == 2 && hero == 1 ? Available : 0;
    public static int G2_embl_seigen(object data, int role, int rune, int place) => 0;
    public static Func<int, int, int>? SlotCheck;
    public static int G2_eqp_chk(int role, int place) => SlotCheck?.Invoke(role, place) ?? -1;
    public static int G2_CharaEquip_seigen(int role, int place) => -1;
    public static int G2_bogu_seigen(OVIT_DATA catalog, UNI_DATA item, int role, int place) => -1;
}

#pragma warning disable CS8981 // Match generated interop class names.
public static class monsyo
{
    public static void SMMaidoCom(DOUGUCON shop) { }
    public static void SMMaidoFuinCom(DOUGUCON shop) { }
    public static void SMSoudouFunc1() { }
    public static void SMSoudouFunc2() { }
    public static void SMSouchk2() { }
    public static void SMSoudaredouOk() { }
    public static void SMSoudaredouCom() { }
    public static void SMDokofuinOpen() { }
    public static void SMDokofuinOk() { }
    public static void SMDokofuinCom() { }
    public static void SMPartyWinFunc1() { }
    public static void IsHazusuOk() { }
}
namespace EventOverlayClass
{
    public static class hmonsyo
    {
        public static void SMMaidoCom(DOUGUCON shop) { }
        public static void SMMaidoFuinCom(DOUGUCON shop) { }
        public static void SMSoudouFunc1() { }
        public static void SMSoudouFunc2() { }
        public static void SMSouchk2() { }
        public static void SMSoudaredouOk() { }
        public static void SMSoudaredouCom() { }
        public static void SMDokofuinOpen() { }
        public static void SMDokofuinOk() { }
        public static void SMDokofuinCom() { }
        public static void SMPartyWinFunc1() { }
    }
}
#pragma warning restore CS8981
