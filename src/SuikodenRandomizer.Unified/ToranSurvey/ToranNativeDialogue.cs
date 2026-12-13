extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Share.UI.Window;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// S1 opens the shared message prefab, writes characters through its native text
// methods, and waits for Decide. Use a separate instance under S1's own canvas so
// a pending item receipt never overwrites the native chest or NPC event's window.
internal static class ToranNativeDialogue
{
    private enum Stage { Idle, Loading, Opening, Reading, Closing }
    private static Stage _stage;
    private static ToranCampaign? _owner;
    private static UIMessageWindow? _window;
    private static IntPtr _parent;
    private static int _generation, _shownFrame, _quietFrame = -1;
    private static double _deadline;
    private static IEnumerator<string[]>? _pages;
    private static ToranDialogueInput.Reading? _reading;
    private static ToranArrowPickup? _arrowPickup;
    internal static bool OwnsInput => _owner != null && ReferenceEquals(_owner, ToranCampaign.Current) &&
        _stage == Stage.Reading && _reading?.Matches(_owner) == true && ToranDialogueInput.Ready(_owner);

    internal static void Update(MonoBehaviour host, Func<string, Stream?>? arrowAssets = null,
        Func<short[], int, int, IDisposable>? arrowSound = null)
    {
        var run = ToranCampaign.Current;
        try
        {
            if (!ReferenceEquals(run, _owner))
            {
                Reset();
                _owner = run;
            }
            if (run == null) return;
            run.ObservePassage();
            if (_stage == Stage.Idle && run.Dialogue.Count == 0) return;
            var chapter = GSD1.ChapterManager.GR1Instance?.activeChapter;
            var manager = GSD1.WindowManager.Instance;
            if ((chapter?.TryCast<GSD1.MapChapter>() == null && chapter?.TryCast<GSD1.FieldChapter>() == null) ||
                manager?.Parent is not { } parent || !manager.IsFirstLoaded)
            {
                Reset();
                return;
            }
            if (_parent != IntPtr.Zero && _parent != parent.Pointer) Reset();
            if (_reading != null)
            {
                if (!_reading.Matches(run) || _window == null) Reset();
                else if (_reading.Hold(run))
                {
                    // Keep the visible page and iterator through Alt-Tab and
                    // pause. A held resume button must not advance the page.
                    _shownFrame = Time.frameCount;
                    return;
                }
            }
            var stock = manager.hdMessageWindow;
            var menu = manager.menuWindow;
            if (!ToranDialogueInput.Ready(run) || stock != null && (stock.IsOpen || stock.IsOpening || stock.IsClosing) ||
                manager.IsOpenCommonDialogWindow() || Share.UI.UISystemDialog.IsDialogOpen ||
                menu != null && (menu.IsOpen || menu.IsOpening))
            {
                // A stock event, a focus change, or a new map can take ownership
                // while the prefab loads. Keep the queued text for a playable frame.
                if (_stage != Stage.Idle) Reset();
                _quietFrame = -1;
                return;
            }
            if (_stage is Stage.Loading or Stage.Opening or Stage.Closing && Time.realtimeSinceStartupAsDouble >= _deadline)
                throw new InvalidOperationException("The native message window did not finish its animation or load.");
            switch (_stage)
            {
                case Stage.Idle:
                    // Let the event interpreter and any existing message animate
                    // before taking input, especially after a native chest grant.
                    if (_quietFrame < 0) { _quietFrame = Time.frameCount; return; }
                    if (Time.frameCount <= _quietFrame + 1) return;
                    _quietFrame = -1;
                    if (_window == null)
                    {
                        _stage = Stage.Loading;
                        _deadline = Time.realtimeSinceStartupAsDouble + 10;
                        _parent = parent.Pointer;
                        int token = ++_generation;
                        Action<UIMessageWindow> ready = window =>
                        {
                            if (token == _generation) _window = window;
                            else if (window != null) UnityEngine.Object.Destroy(window.gameObject);
                        };
                        host.StartCoroutine(UIMessageWindow.CreateUIMessageWindow(ready, parent, null, manager.hdMessageWindow?.playSEDelegate));
                    }
                    else Open(host, manager);
                    break;
                case Stage.Loading:
                    if (_window != null) Open(host, manager);
                    break;
                case Stage.Opening:
                    if (!_window!.IsOpen || _window.IsOpening) break;
                    var notice = run.Dialogue.Peek();
                    if (notice.TakeArrowPresentation())
                    {
                        _arrowPickup = new ToranArrowPickup(arrowAssets, arrowSound);
                        _arrowPickup.Show(_window, run.Runtime.Trace);
                    }
                    var lines = _window.messageWindow.messageTextList;
                    var first = lines[0];
                    var width = first.rectTransform.rect.width - first.margin.x - first.margin.z;
                    // Measure only the current page. Long custom notices should
                    // never block a frame on thousands of native font lookups.
                    _pages = ToranDialoguePages.Wrap(notice.Text, lines.Count, candidate =>
                        width > 0 ? first.GetPreferredValues(candidate, 30000, 30000).x <= width : candidate.Length <= 36).GetEnumerator();
                    if (!DisplayPage()) throw new InvalidOperationException("Empty message.");
                    _arrowPickup?.Play(run.Runtime.Trace);
                    _reading = new ToranDialogueInput.Reading();
                    _stage = Stage.Reading;
                    break;
                case Stage.Reading:
                    // IsOn(Decide) is the edge used by the game's own
                    // UIMessageWindow.MessageInputMonitor for keyboard and pad.
                    if (!Application.isFocused || Time.frameCount <= _shownFrame || !GRInputManager.IsOn(GRInputManager.Type.Decide)) break;
                    if (DisplayPage()) break;
                    _pages!.Dispose();
                    _pages = null;
                    _reading = null;
                    ToranDialogueInput.Acknowledge(run);
                    ClearArrowPickup();
                    _stage = Stage.Closing;
                    _deadline = Time.realtimeSinceStartupAsDouble + 5;
                    _window!.CloseWindow(manager.closeToPos);
                    break;
                case Stage.Closing:
                    if (_window!.IsOpen || _window.IsClosing) break;
                    _stage = Stage.Idle;
                    break;
            }
        }
        catch (Exception error)
        {
            if (_stage == Stage.Closing) run?.Runtime.Trace("Open World dialogue close interrupted: " + error.Message);
            else if (run?.Dialogue.Count > 0) run.Runtime.Trace("Open World dialogue could not display: " + run.Dialogue.Dequeue().Text + " (" + error.Message + ")");
            Reset();
        }
    }

    private static bool DisplayPage()
    {
        if (!_pages!.MoveNext()) return false;
        _window!.ClearMessageText();
        string[] lines = _pages.Current;
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) _window.SetKaigyouCode();
            foreach (char letter in lines[i]) _window.AddMessageText(letter);
        }
        _window.SetInputWaitImage();
        _shownFrame = Time.frameCount;
        return true;
    }

    private static void Open(MonoBehaviour host, GSD1.WindowManager manager)
    {
        _window!.ChangeWindowFrame(manager.GetWindowFrameSprite(), manager.GetWindowColor());
        _window.SetCharacterFace(null, true);
        _window.AddNameText(string.Empty);
        _stage = Stage.Opening;
        _deadline = Time.realtimeSinceStartupAsDouble + 5;
        host.StartCoroutine(_window.OpenMessageWindow(manager.openFromPos));
    }

    private static void Reset()
    {
        ++_generation;
        ClearArrowPickup();
        if (_window != null) UnityEngine.Object.Destroy(_window.gameObject);
        _pages?.Dispose();
        _pages = null;
        _reading = null;
        _window = null;
        _stage = Stage.Idle;
        _parent = IntPtr.Zero;
        _quietFrame = -1;
    }

    private static void ClearArrowPickup()
    {
        _arrowPickup?.Dispose();
        _arrowPickup = null;
    }
}

// Block field controls behind messages and the tactical board. Unity input
// stays live so the overlay can still receive commands.
[HarmonyPatch(typeof(GSD1.Pad), nameof(GSD1.Pad.PadUpdate))]
internal static class ToranDiscoveryDialogueInput
{
    [HarmonyPostfix]
    internal static void Postfix() => ToranDialogueInput.FilterPad(GSD1.OldSrcBase.sys_work,
        ToranNativeDialogue.OwnsInput || ToranLiberationField.OwnsInput || ToranPannu.OwnsInput);
}
