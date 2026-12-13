using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Treasure;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string name) { }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyPriority : Attribute
    {
        public HarmonyPriority(int priority) { }
    }
    public static class Priority { public const int First = 800; }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyFinalizer : Attribute { }
}

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ToranDiscoveryChest
    {
        internal static bool BytesMatch(Il2CppStructArray<byte>? command, IReadOnlyList<byte> expected)
        {
            if (command?.Count != expected.Count) return false;
            for (int i = 0; i < expected.Count; i++)
                if (command[i] != expected[i]) return false;
            return true;
        }
    }

    internal static class ToranOpenParty
    {
        internal static bool Enabled(ToranCampaign run) => run.OpenWorld;
    }

    internal sealed class ToranCampaign
    {
        internal StarsOfDestiny.Liberation.Session? Liberation { get; set; }
        internal void Notify(string message) => Runtime.Trace(message);
        internal void Hint(string message) => Runtime.Trace(message);
        internal bool OpenWorld = true;
        internal static ToranCampaign? Current;
        internal AvatarRuntime Runtime => AvatarRuntime.Current!;
        internal SuikodenRandomizer.Core.Discovery.LiberationSealPlan Seals { get; } = new("treasure-runtime-regression");
    }

    internal sealed class AvatarRuntime
    {
        internal static AvatarRuntime? Current;
        internal bool Enabled = true;
        internal TreasureShuffleProfile? TreasureProfile;
        internal bool TreasureActive => Enabled && FaultReason is null && TreasureProfile is not null;
        internal readonly List<string> Messages = new();
        internal string? FaultReason;
        internal void Trace(string message) => Messages.Add(message);
        internal void Fail(string reason) => FaultReason ??= reason;
    }

    internal static class AvatarNativeData
    {
        internal static Il2CppStructArray<byte> CloneBytes(Il2CppStructArray<byte> source)
        {
            var copy = new Il2CppStructArray<byte>(source.Count);
            for (int index = 0; index < source.Count; index++) copy[index] = source[index];
            return copy;
        }
    }
}
