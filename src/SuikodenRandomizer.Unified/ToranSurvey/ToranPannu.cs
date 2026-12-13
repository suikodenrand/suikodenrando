extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using StarsOfDestiny.Liberation;
using UnityEngine;
using UnityEngine.InputSystem;
using Button = GRInputManager.Type;

namespace SuikodenRandomizer.AvatarPlugin;

// No native event pointers survive Dispatch. The room interpreter finishes the
// marker normally. The next fresh Decide uses the unchanged travel or boss path.
internal static class ToranPannu
{
    private static ToranCampaign? _owner;
    private static Session? _session;
    private static PannuController? _board;
    private static UnityBoard? _view;
    private static int _map, _release;
    private static bool _armed;
    internal static bool OwnsInput => _board != null || _release > 0;

    internal static bool Entry(Session story, ToranLiberationSites.Site site) =>
        story.NeedsPannu && site.Asset == "vc6" && (site.Room, site.Id) is (0, "throne") or (13, "dragon");

    internal static void Start(ToranCampaign run, Session story, int map)
    {
        if (OwnsInput || run.AwaitingStart || !run.Runtime.IsActive) return;
        try
        {
            if (ToranOpenParty.Current is not { } party || !ReferenceEquals(party.Discovery, run))
            {
                run.Notify("The army is still assembling. Please try again.");
                return;
            }
            var ids = party.Record.Recruited.Where(role => ToranOpenParty.CanChoose(party, role))
                .Select(role => run.Runtime.MapDisplayId(role)).ToList();
            if (!party.Record.Lost.Contains(SuikodenRandomizer.Core.CombatCatalog.TirId))
                ids.Add(SuikodenRandomizer.Core.CombatCatalog.TirId);
            if (story.BeginPannu(ids) is not { } battle) return;
            _session = story;
            _owner = run;
            _map = map;
            _armed = false;
            _board = new PannuController(battle);
            run.Runtime.Trace("PANNU YAKUTA muster at vc6/" + map + ", Stars " + battle.Roster.Count + ", advance " + PannuBattle.Label(battle.AdvanceBridge));
        }
        catch (Exception e) { Abort(e); }
    }

    private static PannuKey Key()
    {
        var kb = Keyboard.current;
        if (kb?.escapeKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Cancel)) return PannuKey.Back;
        if (kb?.spaceKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Menu)) return PannuKey.Menu;
        if (kb?.enterKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Decide)) return PannuKey.Ok;
        if (kb?.tabKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.R1)) return PannuKey.Next;
        if (GRInputManager.IsOn(Button.L1)) return PannuKey.Previous;
        if (kb?.upArrowKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Up)) return PannuKey.Up;
        if (kb?.downArrowKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Down)) return PannuKey.Down;
        if (kb?.leftArrowKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Left)) return PannuKey.Left;
        if (kb?.rightArrowKey.wasPressedThisFrame == true || GRInputManager.IsOn(Button.Right)) return PannuKey.Right;
        return PannuKey.None;
    }

    private static bool Held() => GRInputManager.IsPress(Button.Decide) || GRInputManager.IsPress(Button.Cancel) ||
        GRInputManager.IsPress(Button.Menu) || Keyboard.current?.enterKey.isPressed == true || Keyboard.current?.escapeKey.isPressed == true;

    internal static bool Update()
    {
        if (!OwnsInput) return false;
        try
        {
            var run = ToranCampaign.Current;
            if (_board is not { } v)
            {
                if (run != _owner || !GRInputManager.IsInstantiated || !Held() && --_release == 0)
                {
                    _owner = null;
                    _release = 0;
                }
                return true;
            }
            if (run == null || run != _owner || run.Liberation != _session || !run.Runtime.IsActive ||
                _session?.Pending != true || GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party ||
                party.map_no != _map || GSD1.OldSrcBase.global_work?.village_c?.vil?.name != "vc6")
            {
                Close(false);
                return true;
            }
            if (!Application.isFocused || !GRInputManager.IsInstantiated || GRInputManager.Pause)
            {
                _armed = false;
                return true;
            }
            if (!_armed) { _armed = !Held() && _view != null; return true; }
            v.Tick(Math.Min(.15f, Time.unscaledDeltaTime));
            var key = Key();
            if (key != PannuKey.None) v.Input(key);
            else if (Mouse.current is { } m)
            {
                if (m.rightButton.wasPressedThisFrame) v.Input(PannuKey.Back);
                else if (m.leftButton.wasPressedThisFrame)
                {
                    var xy = m.position.ReadValue();
                    float scale = UnityBoard.Scale;
                    v.Click((int)((xy.x - (Screen.width - 1280 * scale) / 2) / scale),
                        (int)((Screen.height - xy.y - (Screen.height - 720 * scale) / 2) / scale));
                }
                else if (v.Page == PannuPage.Assign)
                {
                    float wheel = m.scroll.ReadValue().y;
                    if (wheel != 0) v.Input(wheel > 0 ? PannuKey.Up : PannuKey.Down);
                }
            }
            if (v.Closed) Close(v.Accepted);
        }
        catch (Exception e) { Abort(e); }
        return true;
    }

    internal static bool Draw()
    {
        if (_board == null) return false;
        if (Event.current is null || Event.current.type != EventType.Repaint || !Application.isFocused) return true;
        try { (_view ??= new UnityBoard()).Draw(_board); }
        catch (Exception e) { Abort(e); }
        return true;
    }

    private static void Abort(Exception error)
    {
        var run = _owner ?? ToranCampaign.Current;
        Close(false);
        run?.Runtime.Trace("PANNU YAKUTA returned to the field: " + error);
        run?.Notify("The battle could not continue. Your company can regroup here.");
    }

    internal static void Close(bool accept)
    {
        var board = _board;
        var session = _session;
        _board = null;
        _session = null;
        _release = _owner == null ? 0 : 2;
        if (board != null && session != null)
        {
            bool won = session.FinishPannu(board.Battle, accept && _owner == ToranCampaign.Current && _owner?.Liberation == session);
            _owner?.Runtime.Trace("PANNU YAKUTA " + (won ? "victory" : "left") + ", round " + board.Battle.Round);
        }
        var view = _view;
        _view = null;
        view?.Release();
    }

    private sealed class UnityBoard : PannuView
    {
        private readonly Dictionary<int, Texture2D> _art = new();
        private readonly GUIStyle _font = new() { richText = false, wordWrap = true };
        internal static float Scale => Math.Min(Screen.width / 1280f, Screen.height / 720f);

        private static Color ColorOf(int rgb, float opacity = 1) =>
            new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, opacity);

        internal void Draw(PannuController v)
        {
            var oldM = GUI.matrix;
            var oldColor = GUI.color;
            var oldContent = GUI.contentColor;
            int depth = GUI.depth;
            try
            {
                GUI.depth = -100;
                GUI.contentColor = Color.white;
                GUI.matrix = Matrix4x4.identity;
                Box(0, 0, Screen.width, Screen.height, 0x070e18);
                float s = Scale;
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280 * s) / 2, (Screen.height - 720 * s) / 2, 0),
                    Quaternion.identity, new Vector3(s, s, 1));
                Paint(v, false);
            }
            finally { GUI.matrix = oldM; GUI.color = oldColor; GUI.contentColor = oldContent; GUI.depth = depth; }
        }

        internal void Release()
        {
            foreach (var texture in _art.Values) UnityEngine.Object.Destroy(texture);
            _art.Clear();
        }

        protected override void Box(int x, int y, int w, int h, int color, float opacity = 1)
        {
            GUI.color = ColorOf(color, opacity);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        }
        protected override void Text(int x, int y, int width, string value, int size, int color, int lines = 1)
        {
            GUI.color = Color.white;
            _font.fontSize = size;
            _font.normal.textColor = ColorOf(color);
            GUI.Label(new Rect(x, y, width, lines * (size + 6) + 3), GUIContent.Temp(value), _font);
        }
        protected override unsafe void Picture(int key, int x, int y, int w, int h)
        {
            if (!_art.TryGetValue(key, out var tex))
            {
                var data = PannuArt.Create(key);
                tex = new Texture2D(data.Width, data.Height, TextureFormat.RGBA32, false);
                _art.Add(key, tex);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                fixed (byte* p = data.Pixels) tex.LoadRawTextureData((IntPtr)p, data.Pixels.Length);
                tex.Apply(false, true);
            }
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x, y, w, h), tex);
        }
    }
}
