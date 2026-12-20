using System;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type owner, string name) { } }
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyTargetMethods : Attribute { }
    internal static class AccessTools
    {
        internal static System.Reflection.MethodInfo Method(Type owner, string name) => owner.GetMethod(name)!;
    }
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyPrefix : Attribute { }
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyPostfix : Attribute { }
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyFinalizer : Attribute { }
}

namespace SuikodenRandomizer.Unified
{
    internal static class UnifiedPlugin
    {
        internal static class HostLog
        {
            internal static void LogWarning(string message) => throw new InvalidOperationException(message);
        }
    }
    internal static class StoryRuneSlots
    {
        internal static StoryRuneSelection? Session;
        internal static StoryRuneSelection? Field(int game) => Session?.Game == game ? Session : null;
    }
}
