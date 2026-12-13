using System;
using System.Collections.Generic;
using System.Threading;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppReferenceArray<T>(int count)
    {
        private static int _next;
        private readonly T[] _items = new T[count];
        public IntPtr Pointer { get; } = (IntPtr)Interlocked.Increment(ref _next);
        public int Count => _items.Length;
        public T this[int i] { get => _items[i]; set => _items[i] = value; }
    }
}

public class ITEM_BASE
{
    public int nedan;
    public ushort type;
    public T? TryCast<T>() where T : class => this as T;
}
public sealed class BOUGU_DATA : ITEM_BASE
{
    public List<byte> equip_data = new(new byte[8]);
    public byte soubi_type, func_no;
}
public sealed class ITEM_DATA : ITEM_BASE { public byte times; }
public static class G_item_c_data { public static Il2CppReferenceArray<ITEM_BASE> item_data_table = new(180); }
public sealed class PLAYER_DATA { public byte soubi_type, sex; public byte[] monsyu_type = new byte[8]; }
public sealed class MONSYO_DATA { public ushort type; }
public static class G_monsyo_c_data { public static Il2CppReferenceArray<MONSYO_DATA> monsyo_data_table = new(34); }
public static class h_monsyo_c { public static int GetMonsyoItemId(int rune) => rune is >= 2 and <= 31 ? rune + 60 : 0; }
public sealed class PLAYER_BUKI { public byte level = 4, buki_id = 17; public byte[] monsyo = { 1, 2, 3, 4, 5, 6 }; }
public sealed class PLAYER_MONSYO { public byte monsyo_id = 3, monsyo_level, monsyo_exp; }
public sealed class PLAYER_ITEM { public ushort item_id; public byte soubi, data; }
public sealed class PLAYER_BASE
{
    public PLAYER_BUKI buki_data = new();
    public PLAYER_MONSYO monsyo_data = new();
    public byte item_kazu;
    public Il2CppReferenceArray<PLAYER_ITEM> item = new(9);
}

namespace SuikodenRandomizer.AvatarPlugin
{
    public static class AvatarNativeData
    {
        public static void ValidateBase(PLAYER_BASE p)
        {
            if (p.item.Count < 9) throw new InvalidOperationException("Short inventory.");
        }
    }
}
