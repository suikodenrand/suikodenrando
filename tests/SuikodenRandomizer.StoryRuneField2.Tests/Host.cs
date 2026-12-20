using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal static class Gsd2NativeData
    {
        internal static Il2CppStructArray<byte> Bytes(Il2CppStructArray<byte> source) => new(source);
    }
}

namespace SuikodenRandomizer.Unified
{
    internal static class StoryRuneSlots
    {
        internal static StoryRuneSelection? Current = new(2);
        internal static StoryRuneSelection? Field(int game) => Current?.Game == game ? Current : null;
    }

    internal static class UnifiedPlugin
    {
        internal static class HostLog
        {
            internal static List<string> Warnings { get; } = [];
            internal static void LogWarning(string message) => Warnings.Add(message);
        }
    }

    internal static class OrbInventory
    {
        internal static bool HasStoryRune(int game) =>
            game == 2 && OldSrcBase.game_work.chara_data.c_varia_dat[1].mon_eqp[1] == 13;
    }
}
