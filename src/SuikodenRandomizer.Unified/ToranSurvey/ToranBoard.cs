extern alias GSD1;

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranBoard
{
    private static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
    private static GUIStyle? _text;
    private const float Width = 386, Height = 360, Margin = 12, FirstRow = 64, Row = 23;

    private static bool OnMap()
    {
        var chapter = GSD1.ChapterManager.GR1Instance?.activeChapter;
        return chapter?.TryCast<GSD1.MapChapter>() is not null || chapter?.TryCast<GSD1.FieldChapter>() is not null;
    }

    internal static void Update()
    {
        if (ToranSurveyCampaign.Current is not { } s || !s.Runtime.IsActive || !OnMap()) return;
        s.PrepareCompanions();
        s.Travel.Update();
        var kb = Keyboard.current;
        if (kb?.f8Key.wasPressedThisFrame == true) s.BoardOpen = !s.BoardOpen;
        if (!s.BoardOpen) return;
        for (int i = 0; kb is not null && i < Digits.Length; i++)
        {
            if (kb[Digits[i]].wasPressedThisFrame) { s.Travel.Choose(i + 1); return; }
        }
        if (Mouse.current is not { } mouse || !mouse.leftButton.wasPressedThisFrame) return;
        var pos = mouse.position.ReadValue();
        float scale = Scale;
        float x = (pos.x - Left(scale)) / scale, y = (Screen.height - pos.y) / scale - Margin;
        if (x < 0 || x >= Width || y < FirstRow || y >= FirstRow + Row * 9) return;
        s.Travel.Choose(1 + (int)((y - FirstRow) / Row));
    }

    private static float Scale => Math.Min(1.45f, Math.Min(Screen.width / 700f, Screen.height / 500f));
    private static float Left(float scale) => Screen.width - (Width + Margin) * scale;

    internal static void Draw()
    {
        if (Screen.width < 320) return;
        var s = ToranSurveyCampaign.Current;
        bool title = AvatarPlugin.StartToranSurvey && ToranPrivateSlots.PrivatePlayer
            && AvatarRuntime.Current?.OwnsExecution == true
            && GSD1.ChapterManager.GR1Instance?.activeChapter?.TryCast<GSD1.TitleChapter>() is not null;
        if (!title && (s is null || !OnMap())) return;
        _text ??= new GUIStyle { fontSize = 15, richText = false, wordWrap = true };
        _text.normal.textColor = Color.white;
        var oldMatrix = GUI.matrix;
        var oldColor = GUI.color;
        var oldContent = GUI.contentColor;
        try
        {
            float scale = Scale;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Left(scale), Margin * scale, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            GUI.color = new Color(.045f, .085f, .10f, .95f);
            GUI.DrawTexture(new Rect(0, 0, Width, !title && s!.BoardOpen ? Height : 76), Texture2D.whiteTexture);
            GUI.color = GUI.contentColor = Color.white;
            if (title)
            {
                Label(10, 5, "TORAN SURVEY PLAYTEST");
                Label(10, 30, "New Game starts at Toran. Continue loads a survey save.", 44);
                return;
            }
            if (s is null) return;
            Label(10, 5, "TORAN SURVEY   |   F8 " + (s.BoardOpen ? "close" : "open board"));
            if (!s.BoardOpen) { Label(10, 29, s.Message, 44); return; }
            Label(10, 30, "Forest " + (ToranSurveyPlan.ForestSurveyed(s.Mask) ? "surveyed" : "pending")
                + "    /    Mountains " + (ToranSurveyPlan.MountainsSurveyed(s.Mask) ? "surveyed" : "pending"));
            for (int i = 0; i < ToranTravel.Stops.Length; i++)
            {
                var dest = ToranTravel.Stops[i];
                string suffix = dest.Check < 0 ? "" : ToranSurveyPlan.Has(s.Mask, dest.Check) ? "  (done)"
                    : s.Plan.Admits(dest.Check, s.Mask) ? "" : "  (locked)";
                Label(12, FirstRow + Row * i, (i + 1) + "   " + dest.Name + suffix);
            }
            Label(12, FirstRow + Row * 8, s.Reported ? "9   Report filed" : "9   File report at Toran");
            Label(10, 278, s.Message, 60);
            Label(10, 337, "Press a number or click a destination.");
        }
        finally { GUI.matrix = oldMatrix; GUI.color = oldColor; GUI.contentColor = oldContent; }
    }

    private static void Label(float x, float y, string label, float height = 24)
        => GUI.Label(new Rect(x, y, Width - x - 8, height), GUIContent.Temp(label), _text);
}
