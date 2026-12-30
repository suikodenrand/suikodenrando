extern alias GSD1;
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace StarsOfDestiny.ShuffleAnimations;

[BepInPlugin(Id, "Shuffle Animations", "0.4.2")]
[BepInDependency("agilen.starsofdestiny", BepInDependency.DependencyFlags.HardDependency)]
[BepInIncompatibility("stars.private.flikrun")]
public sealed partial class Plugin : BasePlugin
{
    private const string Id = "stars.private.shuffleanimations";
    internal delegate bool ReadLead(out int game, out int actor, out IntPtr walk, out IntPtr dash);
    internal delegate string? ReadSession(out int game);
    private static ReadSession _session = null!;
    private static Func<int, int, int> _storyActor = null!;
    private static ReadSession _screenSession = null!;
    private static Func<int, int, int> _screenActor = null!;
    private static StoryLibrary _stories = null!;
    private static ReadLead _current = null!;
    private static ManualLogSource _log = null!;
    private static Catalog _catalog = null!;
    private static bool _ready, _warned;
    private static readonly Image Neutral = new(1, 1, new byte[] { 128, 128, 255, 255 }, 0);
    private static readonly Image Empty = new(1, 1, new byte[4], 0);

    public override void Load()
    {
        _log = Log;
        try
        {
            SuikodenRandomizer.Plugin.BuildCompatibility.Verify();
            Type? bridge = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "SuikodenRandomizer") continue;
                bridge = assembly.GetType("SuikodenRandomizer.Unified.ShuffleAnimationContext");
                if (bridge is not null) break;
            }
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public;
            var get = bridge?.GetMethod("TryGetLead", flags);
            var enable = bridge?.GetMethod("ActivateAtlas", flags);
            var session = bridge?.GetMethod("StorySession", flags);
            var cast = bridge?.GetMethod("StoryActor", flags);
            var screen = bridge?.GetMethod("ScreenSession", flags);
            var assignment = bridge?.GetMethod("ScreenActor", flags);
            if (get is null || enable is null || session is null || cast is null || screen is null || assignment is null)
            {
                Log.LogWarning("Update Shuffle Animations and Stars of Destiny together. The game will keep its current graphics.");
                return;
            }
            _current = get.CreateDelegate<ReadLead>();
            var start = enable.CreateDelegate<Action>();
            _session = session.CreateDelegate<ReadSession>();
            _storyActor = cast.CreateDelegate<Func<int, int, int>>();
            _screenSession = screen.CreateDelegate<ReadSession>();
            _screenActor = assignment.CreateDelegate<Func<int, int, int>>();
            _catalog = new Catalog();
            _stories = new StoryLibrary(_catalog);
            var harmony = new Harmony(Id);
            harmony.CreateClassProcessor(typeof(Render)).Patch();
            Register(harmony);
            harmony.CreateClassProcessor(typeof(ResumeI)).Patch();
            start();
            _ready = true;
            Log.LogInfo($"Shuffle Animations 0.4.2 ready. 149 protagonist sets, {_stories.FrameCount} story patterns. Name entry, loading and S1 Continue use campaign assignments.");
        }
        catch (Exception ex) { Log.LogError("Shuffle Animations unavailable. " + ex.Message); }
    }

    // The save is admitted before the native roster has been rebuilt.
    // Limit early lookup to the synchronous ChangePattern calls made by
    // the successful branch of this Game Over screen. Never cache a donor.
    [HarmonyPatch(typeof(GSD1.Go_ws_main), "go_coin_loop")]
    private static class ResumeI
    {
        [ThreadStatic] private static GSD1.Go_ws_main? _loop;

        [HarmonyPrefix]
        private static void Prefix(GSD1.Go_ws_main __instance, out GSD1.Go_ws_main? __state)
        {
            __state = _loop;
            _loop = __instance;
        }

        [HarmonyFinalizer]
        private static void Finalizer(GSD1.Go_ws_main? __state) => _loop = __state;

        internal static bool TryResolve(OPDSprite owner, Bank bank, int pattern, out ScreenPose pose)
        {
            pose = default;
            if (bank is not ("opd_res", "gameover_00", 8, 10) ||
                _loop is not { gameover_akirame_flg: false, anime_shu: { } hero } loop ||
                owner.Pointer == IntPtr.Zero || hero.opd_sprite?.Pointer != owner.Pointer ||
                hero.opd_data?.Pointer != owner.data.Pointer) return false;

            // Result 2 goes through the kneeling wait before row 1.
            // Cancel, the quit sequence (row 5) and ordinary loads stay out.
            bool match = hero.anime_no switch
            {
                0 => pattern is 0 or 9 && (loop.go_main_coin_step is 9 or 10 or 11 ||
                    (loop.go_main_coin_step == 16 && loop.main_coin_next_step == 10)),
                1 => (uint)pattern <= 4 && loop.go_main_coin_step is 11 or 12,
                _ => false
            };
            if (match) pose = new ScreenPose(1, 8, 121, pattern);
            return match;
        }
    }

    private static Sprite Upload(Image image)
    {
        if (image.Cached && image.Texture) return image.Cached!;
        image.Release();
        var colors = new Color32[image.Width * image.Height];
        for (int i = 0; i < colors.Length; i++)
        {
            int at = image.Offset + i * 4;
            var data = image.Pixels;
            colors[i] = new Color32(data[at], data[at + 1], data[at + 2], data[at + 3]);
        }
        var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false, image == Neutral);
        try
        {
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixels32(colors);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, image.Width, image.Height),
                new Vector2(.5f, .5f), 1f, 0, SpriteMeshType.FullRect);
            if (!sprite) throw new InvalidOperationException("Sprite creation failed.");
            sprite.hideFlags = HideFlags.HideAndDontSave;
            image.Texture = texture;
            return image.Cached = sprite;
        }
        catch { UnityEngine.Object.Destroy(texture); throw; }
    }

    private static void Warn(Exception ex)
    {
        if (_warned) return;
        _warned = true;
        _log.LogWarning("Shuffle animation skipped. " + ex.Message);
    }

    // A position-only change owns neither the sprite nor its depth. Assigning
    // any new sprite, including a blank, can reset the native size.
    private readonly record struct State(GRSpriteRenderer Target, Sprite Original, Sprite? Normal,
        float HalfX, float HalfY, Sprite? Replacement, Image? Art, Vector3 From, Vector3 To)
    {
        internal void Apply()
        {
            if (Art is not null)
            {
                Target.sprite = Replacement;
                if (Normal) Target.normal = Neutral.Cached;
                Target.SetSize(Art.Width, Art.Height);
            }
            if (From.x != To.x || From.y != To.y) Target.transform.localPosition = To;
        }

        internal void Restore(bool force)
        {
            if (!Target || !Original) return;
            if (!force && Target.sprite?.Pointer != (Art is null ? Original.Pointer : Replacement?.Pointer)) return;
            if (Art is not null)
            {
                Target.sprite = Original;
                Target.normal = Normal;
                Target.SetSize((int)Math.Round(HalfX * 2), (int)Math.Round(HalfY * 2));
            }
            if (From.x == To.x && From.y == To.y) return;
            var transform = Target.transform;
            var pos = transform.localPosition;
            if (force || (pos.x == To.x && pos.y == To.y))
                transform.localPosition = new Vector3(From.x, From.y, pos.z);
        }
    }

    [HarmonyPatch(typeof(OPDSprite), nameof(OPDSprite._ChangePattern))]
    private static partial class Render
    {
        private static readonly Dictionary<IntPtr, State[]> Active = new();
        private static readonly Stack<State[]> Pool = new();
        private static readonly HashSet<(int, Movement)> Seen = new();
        private static readonly HashSet<int> Mismatches = new();
        private static readonly HashSet<(int, int, int)> StorySeen = new();
        private static (int Game, string? Binding) _bound;
        private static bool _screenOnly;
        private static Lead? _lead;
        private static PoseLibrary? _library;

        private static void Restore(State[] states, int touched = PoseLibrary.MaxParts, bool force = false)
        {
            for (int i = touched - 1; i >= 0; i--)
            {
                try { if (states[i].Target is not null) states[i].Restore(force); }
                catch (Exception ex) { Warn(ex); }
            }
            Array.Clear(states);
            if (Pool.Count < 32) Pool.Push(states);
        }

        private static void Reset(string reason)
        {
            Trace.Reset(reason);
            Suspend();
            if (_bound.Binding is null) return;
            _bound = default;
            _screenOnly = false;
            StorySeen.Clear();
            foreach (var states in Active.Values) Restore(states);
            Active.Clear();
            Seen.Clear();
            Mismatches.Clear();
            _lead = null;
            var previous = _library;
            _library = null;
            previous?.Release();
            _stories.Release();
        }

        [HarmonyPrefix]
        private static void Prefix(OPDSprite __instance)
        {
            // Native code can reuse the same renderer and skip an unchanged
            // pattern. Restore our previous layer and offsets on every call.
            Forget(__instance.Pointer, "pattern");
            Remove(__instance.Pointer);
        }

        private static bool Matches(OPD_DATA.PatternTable row, Pose pose)
        {
            if (pose.CenterX != row.center_x || pose.CenterY != row.center_y ||
                row.obj_table is not { } parts || parts.Count != pose.Layers.Length) return false;
            for (int i = 0; i < pose.Layers.Length; i++)
            {
                var o = parts[i];
                if (o is null || pose.Layers[i].Expected !=
                    new Part(o.sprite_name, o.flag, o.offset_x, o.offset_y, o.size_x, o.size_y)) return false;
            }
            return true;
        }

        private static bool Matches(OPD_DATA.PatternTable row, StoryFrame frame)
        {
            if (frame.CenterX != row.center_x || frame.CenterY != row.center_y ||
                row.obj_table is not { } parts || parts.Count != frame.Layout.Length) return false;
            for (int i = 0; i < frame.Layout.Length; i++)
            {
                var o = parts[i];
                if (o is null || frame.Layout[i] !=
                    new Part(o.sprite_name, o.flag, o.offset_x, o.offset_y, o.size_x, o.size_y)) return false;
            }
            return true;
        }

        private static void Prune()
        {
            var stale = new List<IntPtr>();
            foreach (var pair in Active)
                if (!pair.Value[0].Target) stale.Add(pair.Key);
            foreach (var ptr in stale)
                if (Active.Remove(ptr, out var states)) Restore(states);
        }

        [HarmonyPostfix]
        private static void Postfix(OPDSprite __instance, int __0)
        {
            if (!_ready) return;
            try
            {
                Capture(__instance, __0);
                Trace.Begin(__instance, __0);
            }
            catch (Exception ex) { Warn(ex); }
            ApplyPattern(__instance, __0);
            Trace.Sample(__instance, "initial");
        }

        private static void ApplyPattern(OPDSprite __instance, int __0)
        {
            State[]? pending = null;
            int touched = 0;
            try
            {
                if (!_ready) return;
                var bank = __instance.data;
                if (bank is null || bank.Pointer == IntPtr.Zero || (uint)__0 >= bank.pattern_kazu) return;
                var signature = new Bank(bank.path, bank.id, bank.anime_kazu, bank.pattern_kazu);
                bool heroBank = _catalog.Contains(signature);
                if (!heroBank && !_stories.Contains(signature)) return;
                // These UI banks use the campaign before the field views exist.
                // Keep normal OPD scenes and player motion on their usual gates.
                bool screen = NamingScreen.TryResolve(signature, __0, out var ui) ||
                    LoadingScreen.TryResolve(signature, __0, out ui) ||
                    ResumeI.TryResolve(__instance, signature, __0, out ui);
                var resolve = screen ? _screenActor : _storyActor;
                string? binding = (screen ? _screenSession : _session)(out int game);
                if (binding is null)
                {
                    // Map setup can draw an unrelated OPD behind a loading
                    // screen. Don't release that same campaign's UI textures
                    // while waiting for the first usable field view.
                    if (!screen && _screenOnly && _screenSession(out int pendingGame) is { } pendingBinding &&
                        _bound == (pendingGame, pendingBinding)) return;
                    Reset("session unavailable");
                    return;
                }
                // Actors may already be onstage when the first player
                // movement view is constructed. Attaching that view must
                // never restore, unload or flash an unrelated story actor.
                if (screen && ui.Game != game) return;
                int leadRole = game == 1 ? 8 : 1;
                int saved = heroBank ? resolve(game, leadRole) : -1;
                bool early = screen && _session(out _) == null;
                if (_bound != (game, binding) || (early && !_screenOnly) ||
                    (heroBank && _lead is { } old && saved != old.Actor))
                {
                    Reset(_bound != (game, binding) ? "binding or game" : early ? "pre-field" : "lead changed");
                    _bound = (game, binding);
                }
                _screenOnly = early;
                int actor = saved;
                IntPtr walk = IntPtr.Zero, dash = IntPtr.Zero;
                bool ready = heroBank && (screen
                    ? ui.Role == leadRole && actor >= 0 && actor != leadRole
                    : _current(out int which, out actor, out walk, out dash) && game == which && saved == actor);
                var assigned = new Lead(game, actor);
                if (ready && _library is null && _catalog.Supports(assigned))
                {
                    _library = _catalog.Load(assigned);
                    _lead = assigned;
                    _log.LogInfo($"Shuffle lead S{game} #{actor}. Hero Atlas loaded {assigned}.");
                }
                var motion = bank.Pointer == walk ? Movement.Walk : bank.Pointer == dash ? Movement.Dash : Movement.None;
                var key = new Request(signature, motion, __0);
                var pose = ready ? _library?.Find(key) : null;
                var story = _stories.Find(game, key);
                if ((pose is null && story is null) || bank.pattern_table is not { } rows || rows.Count != signature.Count ||
                    rows[__0] is not { } row || __instance.objList is not { } list) return;
                int group = pose?.Group ?? story!.Group;
                while (pose is not null && !Matches(row, pose)) pose = pose.Alternate;
                while (story is not null && !Matches(row, story)) story = story.Alternate;
                if (screen && (group != ui.Group || ui.Frame != __0 || pose is not null && pose.Anchor != ui.Anchor)) return;
                int parts = pose?.Layers.Length ?? story?.Layout.Length ?? 0;
                if (parts == 0 || list.Count < parts)
                {
                    if (Mismatches.Add(group))
                        _log.LogWarning($"Hero Atlas S{game} left {signature.Path}/{signature.Id} pattern {__0} native. Layout mismatch.");
                    return;
                }
                if (Active.Count >= 128)
                {
                    Prune();
                    if (Active.Count >= 128) return;
                }
                pending = Pool.TryPop(out var buffer) ? buffer : new State[PoseLibrary.MaxParts];
                int changes = 0;
                // Pick each role once. Do not feed the donor's ID back through
                // the permutation. A partner's contact shift belongs to its
                // original slot even when that partner also gets a new sprite.
                Image?[]? artBySlot = null;
                Span<int> donors = stackalloc int[PoseLibrary.MaxParts];
                // Both silhouettes in a carry must be prepared together.
                // If only the lead changed we retain the existing lead pose.
                bool composed = false;
                if (story is { SharedCarry: true })
                {
                    int companion = _storyActor(game, 18);
                    if (companion != 18 && companion > 0)
                    {
                        int rider = _storyActor(game, 1);
                        if (rider < 1 || rider == companion) return;
                        var both = new Image?[parts];
                        for (int j = 0; j < story.Cast.Length; j++)
                        {
                            var subject = story.Cast[j];
                            int donor = subject.Role == 1 ? rider : companion;
                            donors[j] = donor;
                            var image = _stories.Get(game, subject, donor);
                            if (image is null) return;
                            foreach (int slot in subject.Slots) both[slot] = slot == subject.Slots[0] ? image : Empty;
                        }
                        artBySlot = both;
                        composed = true;
                        pose = null;
                    }
                    else story = null;
                }
                if (!composed && story is not null)
                {
                    for (int j = 0; j < story.Cast.Length; j++)
                    {
                        var subject = story.Cast[j];
                        if (screen && (subject.Role != ui.Role || subject.Slots[0] != ui.Anchor)) continue;
                        int donor = resolve(game, subject.Role);
                        donors[j] = -1;
                        if (donor < 0 || donor == subject.Role) continue;
                        if (pose is not null)
                        {
                            bool conflict = false;
                            foreach (int slot in subject.Slots)
                                if (pose.Layers[slot].Change is Change.Replace or Change.Hide) conflict = true;
                            if (conflict) continue;
                        }
                        var image = _stories.Get(game, subject, donor, out var foreground);
                        if (image is null) continue;
                        donors[j] = donor;
                        artBySlot ??= new Image?[parts];
                        foreach (int slot in subject.Slots)
                            artBySlot[slot] = slot == subject.Slots[0] ? image : Empty;
                        if (foreground is not null) artBySlot[subject.Slots[^1]] = foreground;
                    }
                }
                if (pose is null && artBySlot is null) return;
                for (int i = 0; i < parts; i++)
                {
                    var target = list[i];
                    if (!target || !target.sprite) return;
                    for (int j = 0; j < i; j++)
                        if (list[j].Pointer == target.Pointer) return;
                    var layer = pose is null ? default : pose.Layers[i];
                    var art = artBySlot?[i] ?? (layer.Change == Change.Replace ? pose!.Image :
                        layer.Change == Change.Hide ? Empty : null);
                    if (art is null && layer.Change != Change.Shift) continue;
                    Vector3 pos = default, next = default;
                    if (layer.Change == Change.Shift)
                    {
                        pos = target.transform.localPosition;
                        next = new Vector3(pos.x + (__instance.xFlip ? -layer.Dx : layer.Dx),
                            pos.y + (__instance.yFlip ? layer.Dy : -layer.Dy), pos.z);
                    }
                    if (art is not null && target.normal) Upload(Neutral);
                    pending[changes++] = new State(target, target.sprite, target.normal, target._halfX,
                        target._halfY, art is null ? null : Upload(art), art, pos, next);
                }
                if (changes == 0) return;
                // Validate the complete layout and prepare every texture before
                // writing anything. Include the failing setter in rollback.
                while (touched < changes) pending[touched++].Apply();
                Active.Add(__instance.Pointer, pending);
                pending = null;
                if (story is not null)
                    for (int j = 0; j < story.Cast.Length; j++)
                    {
                        int role = story.Cast[j].Role;
                        if (donors[j] >= 0 && StorySeen.Add((story.Group, role, donors[j])))
                            _log.LogInfo($"Story animation S{game} role #{role} -> #{donors[j]} {key.Bank.Id} (atlas {story.Group}.{__0}).");
                    }
                if (pose is not null && Seen.Add((pose.Group, motion)))
                    _log.LogInfo($"Shuffle animation S{game} #{actor} {key.Bank.Id} {motion} pattern {__0} (atlas {pose.Group}.{pose.Source}).");
            }
            catch (Exception ex) { Warn(ex); }
            finally { if (pending is not null) Restore(pending, touched, true); }
        }
    }
}
