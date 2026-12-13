using System;

public sealed class AnimeSPRITE : NativeObject { }
public static class AnimeSpriteManager
{
    public static void Put2DAnime_Field(AnimeSPRITE actor, int priority, float? offset = null) =>
        throw new InvalidOperationException("The generated draw wrapper cannot marshal the empty offset.");
}

namespace Il2CppInterop.Runtime
{
    public static class Il2CppClassPointerStore
    {
        public static Type? RequestedType { get; private set; }
        public static IntPtr GetNativeClassPointer(Type type)
        {
            RequestedType = type;
            return typeof(AnimeSpriteManager) == type ? 0x12000 : IntPtr.Zero;
        }
    }

    public static class IL2CPP
    {
        public static bool CheckedToken { get; private set; }
        public static IntPtr Actor { get; private set; }
        public static int Priority { get; private set; }
        public static byte[]? Offset { get; private set; }
        public static IntPtr NextException { get; set; }

        public static IntPtr il2cpp_class_get_method_from_name(IntPtr type, string name, int parameterCount)
        {
            if (type != 0x12000 || name != "Put2DAnime_Field" || parameterCount != 3)
                throw new InvalidOperationException("The native lookup requires the three-parameter field draw method.");
            return 0x13000;
        }

        public static uint il2cpp_method_get_token(IntPtr method)
        {
            if (method != 0x13000) throw new ArgumentException("Unknown method handle.", nameof(method));
            CheckedToken = true;
            return 0x060017DA;
        }

        public static unsafe IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr instance, void** arguments, ref IntPtr exception)
        {
            if (method != 0x13000 || instance != IntPtr.Zero || arguments == null)
                throw new InvalidOperationException("Expected a static draw call with native arguments.");
            Actor = (IntPtr)arguments[0];
            // Check sentinel and null pointers before reading the by-value parameter buffers.
            if ((nuint)arguments[1] < 0x10000 || (nuint)arguments[2] < 0x10000)
                throw new InvalidOperationException("Missing priority or nullable offset storage.");
            Priority = *(int*)arguments[1];
            Offset = new ReadOnlySpan<byte>(arguments[2], 8).ToArray();
            exception = NextException;
            return IntPtr.Zero;
        }
    }

    public sealed class Il2CppException : Exception
    {
        public IntPtr NativeException { get; }
        private Il2CppException(IntPtr nativeException) => NativeException = nativeException;
        public static void RaiseExceptionIfNecessary(IntPtr nativeException)
        {
            if (nativeException != IntPtr.Zero) throw new Il2CppException(nativeException);
        }
    }
}
