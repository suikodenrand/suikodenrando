extern alias GSD2;

using System;
using System.IO;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace StarsOfDestiny.FlikPreview;

[BepInPlugin(Id, "Flik Field Preview", "0.4.0")]
[BepInDependency("agilen.starsofdestiny", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Preview : BasePlugin
{
    private const string Id = "stars.private.flikrun";
    private static FieldMap _map = null!;
    private static SceneMap _scenes = null!;
    private static Sprite? _empty;
    private static readonly HashSet<string> Reported = new(StringComparer.Ordinal);
    private static ManualLogSource _log = null!;
    private static readonly Sprite?[] Sprites = new Sprite?[FieldMap.Count + 478];
    private static readonly bool[] Failed = new bool[FieldMap.Count + 478];
    private static readonly ulong[] Seen = new ulong[2];
    private static byte[] _pixels = Array.Empty<byte>();
    private static Sprite? _neutral;
    private static bool _warned;
    private static bool _bridgeLogged;

    public override void Load()
    {
        _log = Log;
        var hooks = new Harmony(Id);
        try
        {
            SuikodenRandomizer.Plugin.BuildCompatibility.Verify();
            _pixels = ReadResource("Flik.frames");
            _map = new FieldMap(_pixels, ReadResource("Flik.map"));
            _scenes = new SceneMap(ReadResource("Flik.scenes"));
            hooks.CreateClassProcessor(typeof(Render)).Patch();
            Log.LogInfo("Flik 0.4 ready. S1 dash and S2 field preview. 388 field and 868 scene patterns verified.");
        }
        catch (Exception ex)
        {
            Log.LogError("Flik preview unavailable. " + ex.Message);
            return;
        }

        // Only the private P1 build has this fallback. Stock profiles need no movement patches.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name != "SuikodenRandomizer" ||
                assembly.GetType("SuikodenRandomizer.Suikoden2Plugin.Gsd2ShuffleDash") is null) continue;
            try { hooks.CreateClassProcessor(typeof(FlikDash)).Patch(); }
            catch (Exception ex) { Log.LogWarning("P1 Flik lead support unavailable. " + ex.Message); }
            break;
        }
    }

    private static byte[] ReadResource(string name)
    {
        using var stream = typeof(Preview).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing preview data.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static Sprite Create(int index)
    {
        int side = FieldMap.Side(index);
        bool scene = index >= FieldMap.Count;
        var cell = scene ? _scenes.Cells[index - FieldMap.Count] :
            new SceneMap.Cell(side, side, FieldMap.Offset(index));
        int offset = cell.Offset;
        var data = scene ? _scenes.Pixels : _pixels;
        var colors = new Color32[cell.Width * cell.Height];
        for (int i = 0; i < colors.Length; i++)
        {
            int at = offset + i * 4;
            colors[i] = index == -2 ? default : index < 0 ? new Color32(128, 128, 255, 255) :
                new Color32(data[at], data[at + 1], data[at + 2], data[at + 3]);
        }
        var texture = new Texture2D(cell.Width, cell.Height, TextureFormat.RGBA32, false, index == -1);
        try
        {
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixels32(colors);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, cell.Width, cell.Height), new Vector2(.5f, .5f), 1f, 0, SpriteMeshType.FullRect);
            if (!sprite) throw new InvalidOperationException("Unity declined the new sprite.");
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
        catch
        {
            UnityEngine.Object.Destroy(texture);
            throw;
        }
    }

    // Save only draw state. Never edit the OPD data shared with other actors.
    private readonly record struct Original(GRSpriteRenderer Target, Sprite Sprite, Sprite? Normal,
        float HalfX, float HalfY, Sprite Replacement, bool Anchor)
    {
        internal void Restore(bool force)
        {
            if (Replacement is null || !Target || !Sprite || (!force && Target.sprite?.Pointer != Replacement.Pointer)) return;
            Target.sprite = Sprite;
            if (!Anchor) return;
            Target.normal = Normal;
            Target.SetSize((int)Math.Round(HalfX * 2), (int)Math.Round(HalfY * 2));
        }
    }

    [HarmonyPatch(typeof(OPDSprite), nameof(OPDSprite._ChangePattern))]
    private static class Render
    {
        private static readonly Dictionary<IntPtr, Original[]> Active = new();
        private static readonly Stack<Original[]> Pool = new();

        private static void Restore(Original[] saved, bool force)
        {
            foreach (var part in saved)
            {
                try { part.Restore(force); }
                catch (Exception ex) { Warn("Restoring field renderer", ex); }
            }
            Array.Clear(saved);
            if (Pool.Count < 32) Pool.Push(saved);
        }

        // Native code can reuse a renderer or keep the same texture across two
        // adjacent patterns. Hand its own graphics back before each transition.
        [HarmonyPrefix]
        private static void Prefix(OPDSprite __instance)
        {
            if (Active.Count != 0 && Active.Remove(__instance.Pointer, out var saved)) Restore(saved, false);
        }

        [HarmonyPostfix]
        private static void Postfix(OPDSprite __instance, int __0)
        {
            if ((uint)__0 >= 213) return;
            int slot = -1;
            Original[]? saved = null;
            bool started = false;
            try
            {
                var bank = __instance.data;
                if (bank is null || __0 >= bank.pattern_kazu) return;
                var id = bank.id;
                var path = bank.path;
                if (path is not ("person" or "machi")) return;
                var rule = _map.Find(id, path, bank.anime_kazu, bank.pattern_kazu, __0);
                var scene = rule is null ? _scenes.Find(id, path, bank.anime_kazu, bank.pattern_kazu, __0) : null;
                var expected = rule?.Parts ?? scene?.Parts;
                if (expected is null || (rule is not null && Failed[rule.Slot]) || bank.pattern_table is not { } rows ||
                    rows.Count != bank.pattern_kazu || rows[__0]?.obj_table is not { } parts ||
                    parts.Count != expected.Length || __instance.objList is not { } list || list.Count < parts.Count) return;

                if (Active.Count >= 128)
                {
                    var expired = new List<IntPtr>();
                    foreach (var pair in Active) if (!pair.Value[0].Target) expired.Add(pair.Key);
                    foreach (var key in expired) Active.Remove(key);
                    if (Active.Count >= 128) return;
                }

                // Check the entire composite before touching even its first piece.
                saved = Pool.TryPop(out var buffer) ? buffer : new Original[8];
                for (int i = 0; i < expected.Length; i++)
                {
                    var obj = parts[i];
                    var target = list[i];
                    if (obj is null || !target || !target.sprite ||
                        new FieldMap.Part(obj.sprite_name, obj.flag, obj.offset_x, obj.offset_y,
                            obj.size_x, obj.size_y) != expected[i]) return;
                    for (int p = 0; p < i; p++) if (saved[p].Target.Pointer == target.Pointer) return;
                    saved[i] = new Original(target, target.sprite, target.normal, target._halfX,
                        target._halfY, null!, i == rule?.Anchor || scene?.Resize == true);
                }

                if (scene is not null)
                {
                    // Prepare all replacements before the first renderer write. Keep the
                    // native normal, pivot, size and layering for same-size fragments.
                    for (int i = 0; i < expected.Length; i++)
                    {
                        if (scene.Slots[i] < 0) continue;
                        slot = FieldMap.Count + scene.Slots[i];
                        if (Failed[slot]) return;
                        if (!Sprites[slot]) Sprites[slot] = Create(slot);
                        saved[i] = saved[i] with { Replacement = Sprites[slot]! };
                        if (scene.Resize && saved[i].Normal && !_neutral) _neutral = Create(-1);
                    }
                    for (int i = 0; i < expected.Length; i++)
                    {
                        if (scene.Slots[i] < 0) continue;
                        slot = FieldMap.Count + scene.Slots[i];
                        var part = saved[i];
                        started = true;
                        part.Target.sprite = part.Replacement;
                        if (!scene.Resize) continue;
                        if (part.Normal) part.Target.normal = _neutral;
                        var cell = _scenes.Cells[scene.Slots[i]];
                        part.Target.SetSize(cell.Width, cell.Height);
                    }
                    Active.Add(__instance.Pointer, saved);
                    saved = null;
                    if (Reported.Add(id)) _log.LogInfo($"Flik S2 {id} first scene pattern {__0}, {expected.Length} piece(s).");
                    return;
                }

                slot = rule!.Slot;
                var next = Sprites[slot];
                if (!next) Sprites[slot] = next = Create(slot);
                if (rule.Parts.Length > 1 && !_empty) _empty = Create(-2);
                if (saved[rule.Anchor].Normal && !_neutral) _neutral = Create(-1);
                int side = FieldMap.Side(slot);
                for (int i = 0; i < rule.Parts.Length; i++)
                {
                    var state = saved[i];
                    var sprite = state.Anchor ? next! : _empty!;
                    saved[i] = state with { Replacement = sprite };
                    started = true;
                    state.Target.sprite = sprite;
                    if (!state.Anchor) continue;
                    if (state.Normal) state.Target.normal = _neutral;
                    state.Target.SetSize(side, side);
                }
                Active.Add(__instance.Pointer, saved);
                var anchor = saved[rule.Anchor].Target;
                saved = null;
                if (slot >= FieldMap.RunCount)
                {
                    if (Reported.Add(id)) _log.LogInfo($"Flik S2 {id} first pattern {__0}, {rule.Parts.Length} piece(s).");
                    return;
                }
                int game = rule.Game;
                ref ulong seen = ref Seen[game - 1];
                ulong before = seen;
                seen |= 1UL << __0;
                int direction = __0 / 6;
                ulong mask = 63UL << (6 * direction);
                if (before == 0) _log.LogInfo($"Flik S{game} first dash pattern {__0}.");
                if ((before & mask) == 0)
                {
                    try
                    {
                        var scale = anchor.transform.lossyScale;
                        _log.LogInfo($"Flik S{game} direction {direction} quad {anchor._halfX * 2}x{anchor._halfY * 2}, world scale {scale.x:F3} x {scale.y:F3}.");
                    }
                    catch (Exception ex) { Warn("Reading preview scale", ex); }
                }
                if ((before & mask) != mask && (seen & mask) == mask)
                    _log.LogInfo($"Flik S{game} direction {direction} submitted all six frames.");
            }
            catch (Exception ex)
            {
                if (slot >= 0) Failed[slot] = true;
                Warn("Pattern " + __0, ex);
            }
            finally
            {
                if (saved is not null)
                {
                    if (started) Restore(saved, true);
                    else
                    {
                        Array.Clear(saved);
                        Pool.Push(saved);
                    }
                }
            }
        }
    }

    // P1 can substitute a detached four-row faster walk for the actual Flik lead.
    // Use the resident dash only on that exact projection. Preserve P1 input protection.
    [HarmonyPatch(typeof(GSD2.MACHICON), nameof(GSD2.MACHICON.EPartyFieldOPDS))]
    private static class FlikDash
    {
        [HarmonyPostfix, HarmonyAfter("agilen.starsofdestiny.Gsd2")]
        private static void Postfix(GSD2.MACHICON __instance, byte __0, ref OPD_DATA? __result)
        {
            if (__0 != 1 || __result is null) return;
            try
            {
                if (__result.id != "fri" || __result.anime_kazu != 4 || __result.pattern_kazu != 12 ||
                    __instance.syuopd is not { Length: >= 2 } banks || banks[0] is not { } walk ||
                    banks[1] is not { } run || walk.id != "fri" || walk.Pointer == __result.Pointer ||
                    walk.atlas is null || walk.atlas.Pointer != __result.atlas?.Pointer ||
                    RunMap.Game(run.id, run.path, run.anime_kazu, run.pattern_kazu) != 2 ||
                    !run.atlas || run.anime_table?.Count != 19 || run.pattern_table?.Count != 48) return;
                __result = run;
                if (!_bridgeLogged) _log.LogInfo("Flik P1 dash bank selected. Cardinal protection retained.");
                _bridgeLogged = true;
            }
            catch (Exception ex) { Warn("P1 dash", ex); }
        }
    }

    private static void Warn(string stage, Exception ex)
    {
        if (_warned) return;
        _warned = true;
        _log.LogWarning("Flik preview skipped at " + stage + ". " + ex.Message);
    }
}
