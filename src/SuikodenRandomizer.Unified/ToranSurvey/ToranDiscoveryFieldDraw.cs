extern alias GSD1;

using Il2CppInterop.Runtime;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryFieldDraw
{
    // GSD1 AnimeSpriteManager.Put2DAnime_Field(AnimeSPRITE, int, float?) in the supported HD player.
    private static readonly IntPtr Method = ResolveRenderer();

    private static IntPtr ResolveRenderer()
    {
        var owner = Il2CppClassPointerStore.GetNativeClassPointer(typeof(GSD1.AnimeSpriteManager));
        if (owner == IntPtr.Zero) return IntPtr.Zero;
        var method = IL2CPP.il2cpp_class_get_method_from_name(owner, nameof(GSD1.AnimeSpriteManager.Put2DAnime_Field), 3);
        return method != IntPtr.Zero && IL2CPP.il2cpp_method_get_token(method) == 0x060017DA ? method : IntPtr.Zero;
    }

    internal static unsafe void Draw(GSD1.AnimeSPRITE actor)
    {
        if (Method == IntPtr.Zero) throw new MissingMethodException("GSD1 field sprite renderer unavailable.");

        // The generated wrapper passes a null pointer for an omitted offset. The native
        // invoker reads eight bytes from that address even when HasValue is false.
        // Supply the same empty value as the game's own _fdraw (flag, padding, float).
        long emptyOffset = 0;
        int priority = 1;
        void** args = stackalloc void*[3];
        args[0] = actor.Pointer.ToPointer();
        args[1] = &priority;
        args[2] = &emptyOffset;
        IntPtr exception = IntPtr.Zero;
        IL2CPP.il2cpp_runtime_invoke(Method, IntPtr.Zero, args, ref exception);
        GC.KeepAlive(actor);
        Il2CppException.RaiseExceptionIfNecessary(exception);
    }
}
