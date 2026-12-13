using System.Collections.Generic;
using UnityEngine.InputSystem;

public static class UIManager { public static bool IsFadeInEnd = true; }

public sealed class SYS_WORK { public uint PadData, PadTrig, PadNTrig, PadRTrig; }

public sealed class GRInputManager
{
    public enum Type { Menu, Decide }
    public static bool ConfirmHeld;
    public static bool IsOn(Type type) => IsPress(type);
    public static bool IsPress(Type type) => type == Type.Decide && ConfirmHeld;
    public sealed class Key { public List<InputAction> action = new(); }
    public static GRInputManager Instance = new();
    public static bool IsInstantiated => Instance != null;
    public static bool Pause;
    public Dictionary<Type, Key> keys = new();
    public PlayerActions gsdPlayerInput = new();
}

public sealed class PlayerActions
{
    public sealed class Bindings { public InputAction Square = new(); }
    public Bindings GamePadBase = new(), KeybordBase = new();
}

namespace UnityEngine
{
    public static class Application { public static bool isFocused = true; }
    public static class Time { public static int frameCount; public static double realtimeSinceStartupAsDouble; }
}

namespace UnityEngine.InputSystem
{
    public sealed class Keyboard
    {
        public static Keyboard? current;
        public readonly InputAction escapeKey = new();
    }

    public sealed class InputAction : NativeObject
    {
        private int _pressFrame = -1;
        public void Press() => _pressFrame = Time.frameCount;
        public bool WasPressedThisFrame() => _pressFrame == Time.frameCount;
        public bool wasPressedThisFrame => WasPressedThisFrame();
    }
    public static class InputActionRebindingExtensions
    {
        public static string GetBindingDisplayString(InputAction action, int binding, int options) => "V";
    }
}
