using System;
using Il2CppInterop.Runtime.Attributes;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SuikodenRandomizer.Unified;

/// <summary>The only Unity frame/input/UI component in the combined randomizer.</summary>
public sealed class UnifiedOverlay : MonoBehaviour
{
    private GUIStyle? _style;
    private bool _inputFailed, _drawFailed;
    private int _fallenPage, _fallenCount;
    private long _rosterGeneration = -1, _refreshRoster;
    private string _fallen = "";
    public UnifiedOverlay(IntPtr pointer) : base(pointer) { }
    public void Start()
    {
        Gsd2Graphics.Initialize(this);
        SuikodenRandomizer.AvatarPlugin.ToranFlightTerrain.Host = this;
    }
    public void OnDestroy()
    {
        BattleEnemyDisplay.Clear();
        SuikodenRandomizer.AvatarPlugin.ToranPannu.Close(false);
        SuikodenRandomizer.AvatarPlugin.SealGuardians.Close();
        SuikodenRandomizer.AvatarPlugin.ToranTracker.Stop();
    }
    public void Update()
    {
        UnifiedPlugin.Observe();
        BattleEnemyDisplay.Refresh();
        UnifiedPlugin.Ui.Tick();
        RunRecorder.Tick();
        SuikodenRandomizer.AvatarPlugin.ToranTracker.Tick();
        if (SuikodenRandomizer.AvatarPlugin.ToranPannu.Update())
        {
            SuikodenRandomizer.AvatarPlugin.ToranAirshipInput.Clear();
            return;
        }
        SuikodenRandomizer.AvatarPlugin.ToranLiberationSaveQueue.Update();
        SuikodenRandomizer.AvatarPlugin.LiberationChests.Update(SuikodenRandomizer.AvatarPlugin.ToranCampaign.Current);
        SuikodenRandomizer.AvatarPlugin.SealGuardians.Update();
        SuikodenRandomizer.AvatarPlugin.ToranLiberationField.Update();
        SuikodenRandomizer.AvatarPlugin.ToranWorldRenderer.Update();
        SuikodenRandomizer.AvatarPlugin.ToranFlightMinimap.Update();
        SuikodenRandomizer.AvatarPlugin.ToranNativeDialogue.Update(this);
        if (SuikodenRandomizer.AvatarPlugin.ToranNativeDialogue.OwnsInput || SuikodenRandomizer.AvatarPlugin.ToranLiberationField.OwnsInput)
        {
            SuikodenRandomizer.AvatarPlugin.ToranAirshipInput.Clear();
            return;
        }
        try { SuikodenRandomizer.AvatarPlugin.ToranAirshipInput.Update(); }
        catch (Exception e)
        {
            SuikodenRandomizer.AvatarPlugin.ToranAirshipInput.Clear();
            SuikodenRandomizer.AvatarPlugin.ToranCampaign.Current?.Runtime.Fail("Airship controls failed: " + e.Message);
        }
        StoryRuneSlots.Update();
        if (_inputFailed || !Application.isFocused) return;
        if (SuikodenRandomizer.AvatarPlugin.ToranCampaign.Current is { } discovery)
        {
            try { SuikodenRandomizer.AvatarPlugin.ToranDiscoveryGear.Update(discovery); }
            catch (Exception e) { discovery.Runtime.Fail("Discovery controls failed: " + e.Message); }
        }
        try { SuikodenRandomizer.AvatarPlugin.ToranBoard.Update(); }
        catch (Exception e) { SuikodenRandomizer.AvatarPlugin.ToranSurveyCampaign.Current?.Runtime.Fail("Toran input failed: " + e.Message); }
        try
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && Application.isFocused && UnifiedPlugin.ViewMode == PanelView.Full &&
                _fallenCount > FallenRoster.PageSize && _rosterGeneration == UnifiedPlugin.Router.Generation)
            {
                int turn = keyboard.pageDownKey.wasPressedThisFrame ? 1 : keyboard.pageUpKey.wasPressedThisFrame ? -1 : 0;
                if (turn != 0) { _fallenPage += turn; _refreshRoster = 0; }
            }
            if (UnifiedPlugin.Ui.DispatchF6(Time.frameCount, Application.isFocused,
                keyboard is not null && keyboard.f6Key.wasPressedThisFrame))
                UnifiedPlugin.ViewMode = UnifiedPlugin.ViewMode switch
                {
                    PanelView.Full => PanelView.Compact,
                    PanelView.Compact => PanelView.Hidden,
                    _ => PanelView.Full
                };
        }
        catch (Exception error)
        { _inputFailed = true; UnifiedPlugin.HostLog.LogWarning("F6 status toggle unavailable: " + error.Message); }
    }
    public void OnGUI()
    {
        if (SuikodenRandomizer.AvatarPlugin.ToranPannu.Draw()) return;
        if (_drawFailed || !Application.isFocused || Event.current is null
            || Event.current.type != EventType.Repaint || Screen.width < 480 || Screen.height < 270) return;
        try
        {
            SuikodenRandomizer.AvatarPlugin.ToranDiscoveryAirship.DrawWorld();
            Draw();
            SuikodenRandomizer.AvatarPlugin.ToranBoard.Draw();
            if (!SuikodenRandomizer.AvatarPlugin.ToranDiscoveryAirship.UsingWorld &&
                SuikodenRandomizer.AvatarPlugin.ToranCampaign.Current is { } run)
                SuikodenRandomizer.AvatarPlugin.ToranFlightMinimap.Draw(run);
            Gsd2StoryPartyMenu.Draw();
        }
        catch (Exception error)
        { _drawFailed = true; UnifiedPlugin.HostLog.LogWarning("Shared status panel unavailable: " + error.Message); }
    }
    [HideFromIl2Cpp]
    private void Draw()
    {
        UnifiedPlugin.Observe();
        var state = UnifiedPlugin.Ui.SelectUi();
        if (!state.HasBackend) return;
        var mode = state.Faulted ? PanelView.Full : UnifiedPlugin.ViewMode;
        if (mode == PanelView.Hidden) return;

        _style ??= new GUIStyle { fontSize = 16, wordWrap = true, richText = false };
        _style.normal.textColor = Color.white;
        _style.padding.left = _style.padding.right = _style.padding.top = _style.padding.bottom = 0;
        string hint = state.Faulted ? "Attention required" : mode == PanelView.Full ? "F6: Compact" : "F6: Hide";
        string heading = "Stars of Destiny " + UnifiedPlugin.Version + " | " + state.DisplayName + " | " + hint;
#if SOD_PLAYTEST
        heading += " | Private playtest P1";
#endif
        string body = state.Status;
        if (mode == PanelView.Compact)
        {
            int detailStart = body.IndexOf('\n');
            if (detailStart >= 0) body = body.Substring(0, detailStart);
        }
        else if (!state.Faulted)
            body += "\n" + DialogueNative.Status(state.Game);

        const float margin = 14, padding = 12, gap = 6;
        float width = Math.Min(850, Screen.width - 2 * margin);
        float textWidth = width - 2 * padding;
        float headingHeight = _style.CalcHeight(GUIContent.Temp(heading), textWidth);
        if (!state.Faulted && mode == PanelView.Full)
        {
            long generation = UnifiedPlugin.Router.Generation;
            if (generation != _rosterGeneration || Environment.TickCount64 >= _refreshRoster)
            {
                if (generation != _rosterGeneration) _fallenPage = 0;
                string[] names = state.Game switch
                {
                    ActiveGame.Gsd1 => SuikodenRandomizer.AvatarPlugin.ToranOpenParty.FallenNames(),
                    ActiveGame.Gsd2 => Gsd2StoryParty.FallenNames(),
                    _ => Array.Empty<string>()
                };
                _fallenCount = names.Length;
                _fallen = FallenRoster.Format(names, ref _fallenPage);
                _rosterGeneration = generation;
                _refreshRoster = Environment.TickCount64 + 500;
            }
            if (_fallen.Length != 0)
            {
                string combined = body + "\n" + _fallen;
                float available = Screen.height - 2 * (margin + padding) - gap - headingHeight;
                body = _style.CalcHeight(GUIContent.Temp(combined), textWidth) <= available ? combined : _fallen + "\n" + body;
            }
        }
        float bodyHeight = _style.CalcHeight(GUIContent.Temp(body), textWidth);
        var color = GUI.color; var content = GUI.contentColor; var matrix = GUI.matrix;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.color = GUI.contentColor = Color.white;
            GUI.Label(new Rect(margin + padding, margin + padding, textWidth, headingHeight), GUIContent.Temp(heading), _style);
            GUI.Label(new Rect(margin + padding, margin + padding + headingHeight + gap, textWidth, bodyHeight), GUIContent.Temp(body), _style);
        }
        finally { GUI.color = color; GUI.contentColor = content; GUI.matrix = matrix; }
    }
}
