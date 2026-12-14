using System;
using System.Collections.Generic;
using System.Threading;

namespace Il2CppInterop.Runtime.InteropTypes
{
    public abstract class Il2CppObjectBase
    {
        private static long _next;
        private readonly IntPtr _pointer = new(Interlocked.Increment(ref _next));
        [ThreadStatic] private static Dictionary<IntPtr, Il2CppObjectBase> _arguments;
        internal static Dictionary<IntPtr, Il2CppObjectBase> Arguments => _arguments ??= new();
        public IntPtr Pointer
        {
            get { Arguments[_pointer] = this; return _pointer; }
        }
    }
}

namespace Il2CppInterop.Runtime
{
    public interface IReferenceSlots { void Put(int index, object value); }

    // Fake addresses are handles only. Decode the production slot offset without
    // touching native memory, and reject unaligned or out-of-bounds writes.
    public static class IL2CPP
    {
        public static void il2cpp_gc_wbarrier_set_field(IntPtr owner, IntPtr slot, IntPtr item)
        {
            var args = InteropTypes.Il2CppObjectBase.Arguments;
            try
            {
                long offset = slot.ToInt64() - owner.ToInt64() - 32;
                if (offset < 0 || offset % 8 != 0) throw new ArgumentOutOfRangeException(nameof(slot));
                ((IReferenceSlots)args[owner]).Put(checked((int)(offset / 8)), args[item]);
            }
            finally { args.Clear(); }
        }
    }
}
