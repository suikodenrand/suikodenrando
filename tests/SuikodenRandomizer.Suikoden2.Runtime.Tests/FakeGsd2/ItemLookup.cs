using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

public class UNI_DATA : NativeObject { }

public sealed class HAVE_DATA : NativeObject
{
    public byte no, kind;
    public UNI_DATA union_data;
}

public sealed partial class GAME_WORK
{
    public Il2CppReferenceArray<HAVE_DATA> have_data { get; set; } = EmptyItemLookup();

    private static Il2CppReferenceArray<HAVE_DATA> EmptyItemLookup()
    {
        var result = new Il2CppReferenceArray<HAVE_DATA>(176);
        for (int i = 0; i < result.Count; ++i) result[i] = new HAVE_DATA();
        return result;
    }
}

public static partial class G2_SYS
{
    public static Action<HAVE_DATA> BeforeDefinition;

    public static int G2_item_search(int kind, int no, int flag)
    {
        var rows = OldSrcBase.game_work.have_data;
        for (int i = 0; i < 176; ++i)
            if (rows[i].no != 0 && rows[i].kind == kind && rows[i].no == no) return i;
        return -1;
    }

    public static void G2_have_data_put(int kind, int no, UNI_DATA definition)
    {
        var rows = OldSrcBase.game_work.have_data;
        for (int i = 0; i < 176; ++i)
        {
            var row = rows[i];
            if (row.no != 0) continue;
            row.no = (byte)no;
            row.kind = (byte)kind;
            BeforeDefinition?.Invoke(row);
            row.union_data = definition;
            return;
        }
    }
}
