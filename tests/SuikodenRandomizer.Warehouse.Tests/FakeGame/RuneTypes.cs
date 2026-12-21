using System;
using System.Collections.Generic;

namespace Il2CppInterop.Runtime.InteropTypes.Arrays;

public sealed class Il2CppStructArray<T>(IEnumerable<T> values) : List<T>(values)
{
    private static long _next;
    public IntPtr Pointer { get; } = new(++_next);
}
