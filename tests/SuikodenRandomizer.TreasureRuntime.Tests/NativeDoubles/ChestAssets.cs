using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

public sealed class VIL
{
    public string name = "";
    public Il2CppReferenceArray<EVENT_VL> eventData = new(32);
}
public sealed class EVENT_VL
{
    public List<EVENT_WK?> eventDat = new();
    public int mapEventMax => eventDat.Count;
}
public sealed class GameWork
{
    public Il2CppStructArray<byte> tmpEventFlagS = new(256);
}
public static class OldSrcBase
{
    public static GameWork game_work = new();
    public static Global global_work = new();
    public sealed class Global
    {
        public Global village_c => this;
        public VIL? vil;
    }
}
namespace Il2CppSystem
{
    public sealed record String(string Value)
    {
        public static explicit operator String(string s) => new(s);
    }
}
namespace UnityEngine
{
    public static class Time { public static double realtimeSinceStartupAsDouble; }
}
namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus { Failed, Succeeded }
    public sealed class AsyncOperationHandle<T>(T? result)
    {
        public T? Result { get; } = result;
        public bool Released;
        public bool IsValid() => !Released;
        public bool IsDone => AddressableAssets.Addressables.Done;
        public AsyncOperationStatus Status => Result == null ? AsyncOperationStatus.Failed : AsyncOperationStatus.Succeeded;
    }
}
namespace UnityEngine.AddressableAssets
{
    using ResourceManagement.AsyncOperations;
    public static class Addressables
    {
        public static bool Done = true;
        public static int Outstanding;
        public static readonly Dictionary<string, VIL> Tables = new();
        public static AsyncOperationHandle<T> LoadAssetAsync<T>(Il2CppSystem.String key) where T : class
        {
            Outstanding++;
            return new(Tables.GetValueOrDefault(key.Value) as T);
        }
        public static void Release<T>(AsyncOperationHandle<T> handle)
        {
            if (handle.Released) throw new System.InvalidOperationException("Duplicate release.");
            handle.Released = true;
            Outstanding--;
        }
    }
}
