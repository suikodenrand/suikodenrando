using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

public sealed partial class FIELD_WORK
{
    public FieldBGManager bg_manager = new();
    public Il2CppStructArray<ChartVillage> map_info = new([]);
    public ScrollPlane Fsrn = new(), FsrnB = new();
    public ushort move_counter, spd = 4;
    public byte mpad_flag, moveEnd_flag;
}

public sealed partial class Fmain_c
{
    public Action? Draw, CheckVillage;
    public void DispFieldBG() => Draw?.Invoke();
    public void ElfVillageHouKaiCheck() => CheckVillage?.Invoke();
}

public sealed class FieldManager
{
    public readonly Dictionary<int, FIELD_DATA> field_cache = new();
    public void UnloadFieldData() => field_cache.Clear();
    public object FieldDataLoadAsync(int area) => field_cache[area] = new();
}

namespace BepInEx.Unity.IL2CPP.Utils.Collections
{
    public static class FlightCoroutine
    {
        public static Action WrapToIl2Cpp(this System.Collections.IEnumerator routine) =>
            () => { while (routine.MoveNext()) { } };
    }
}

public sealed class FIELD_DATA : NativeObject
{
    public ushort atari;
    public MinimapData smap = new();
    public ChartMap map_data = new();
}

public sealed class ScrollPlane { public ChartCamera bg = new(); }
public sealed class ChartCamera { public short scrollx, scrolly; }
public sealed class ChartMap { public List<ushort> index = new(); }
public sealed class ChartVillage { public ushort villageZX, villageZY; public byte mapEMapNo = 13, mapFZX = 5, mapFZY = 7; }
public static class VillageManager
{
    public static Il2CppStructArray<ChartVillage> GetAreaInfo(int area) => new([new()]);
}

public sealed class FieldBGManager
{
    public static FieldBGManager? m_instance;
    public bool Retired, LayerActive;
    public ChartArt mapInfoHD = new();
    public void SetLayerActive(int layer, bool active) => LayerActive = active;
}

public sealed class ChartArt { public ChartSettings commonSetting = new(); }
public sealed class ChartSettings { public Transform mainScrollTarget = new(); }
