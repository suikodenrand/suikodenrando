using System;
using System.Collections.Generic;
using Share.UI.Window;

public static class Pad { public static void PadUpdate() { } }

public sealed class WindowManager
{
    public static WindowManager Instance = new();
    public UnityEngine.GameObject Parent = new();
    public bool IsFirstLoaded = true;
    public UIMessageWindow? hdMessageWindow, menuWindow;
    public bool IsOpenCommonDialogWindow() => false;
    public int openFromPos, closeToPos;
    public int GetWindowFrameSprite() => 0;
    public int GetWindowColor() => 0;
}

namespace UnityEngine
{
    public sealed class MonoBehaviour { public void StartCoroutine(Action step) => step(); }
}

namespace Share.UI
{
    public static class UISystemDialog { public static bool IsDialogOpen; }
}

namespace Share.UI.Window
{
    public sealed class NoticeLine : UnityEngine.Object
    {
        public UnityEngine.RectTransform rectTransform = new() { rect = new(0, 0, 200, 48) };
        public UnityEngine.Canvas canvas = new();
        public UnityEngine.GameObject gameObject = new();
        public UnityEngine.Vector4 margin;
        public UnityEngine.Vector2 GetPreferredValues(string text, int width, int height) => new(text.Length, 1);
    }

    // Complete the prefab and animation callbacks on the next state-machine
    // step. Record the text drawn by the actual keeper/pickup renderer.
    public sealed class UIMessageWindow : UnityEngine.Object
    {
        public static UIMessageWindow? Latest;
        public static Action CreateUIMessageWindow(Action<UIMessageWindow> callback, UnityEngine.GameObject parent,
            object? options, object? sound) => () => callback(Latest = new());
        public readonly UnityEngine.GameObject gameObject = new();
        public bool IsOpen, IsOpening, IsClosing;
        public object? playSEDelegate;
        public UIMessageWindow messageWindow => this;
        public List<NoticeLine> messageTextList = [new(), new()];
        public string Text = "";
        public void ChangeWindowFrame(int sprite, int color) { }
        public void SetCharacterFace(object? portrait, bool hide) { }
        public void AddNameText(string name) { }
        public Action OpenMessageWindow(int from) => () => IsOpen = true;
        public void CloseWindow(int to) => IsOpen = false;
        public void ClearMessageText() => Text = "";
        public void SetKaigyouCode() => Text += '\n';
        public void AddMessageText(char c) => Text += c;
        public void SetInputWaitImage() { }
    }
}
