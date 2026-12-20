using System.Runtime.InteropServices;
using HarmonyLib;
using StarsOfDestiny.ShuffleAnimations;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;
using UnityEngine;

internal static class HeldChecks
{
    private static void Check(bool pass, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!pass) throw new InvalidOperationException("Held object test " + line);
    }
    private static void Call(string key, params object[] args) => Harmony.hooks[key].Invoke(null, args);
    private static Sprite Native(string name, int width, int height)
    {
        var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
        pixels.pixels = Enumerable.Range(0, width * height).Select(i => new Color32((byte)i, (byte)(i >> 8), 91, 255)).ToArray();
        return new Sprite { name = name, tex = pixels, rect = new Rect(0, 0, width, height), textureRect = new Rect(0, 0, width, height), pivot = new Vector2(width / 2, height / 2) };
    }
    private sealed record Body(OPDSprite Op, TATEMONO Item, Sprite[] Before, int[] Slots, Image Expected,
        MapEventObjectHD Hd, SpriteRenderer Target, Sprite Original, Sprite Post);

    internal static void Run(Catalog catalog, Action<OPDSprite, int> draw, Action<OPDSprite> restore, Func<Lead, Pose, bool, OPDSprite> make, BepInEx.Logging.ManualLogSource log)
    {
        var old1 = AvatarRuntime.Current; var old2 = Gsd2Runtime.Current;
        var router = UnifiedPlugin.Router; var game = router.CurrentGame;
        var one = AvatarRuntime.Current = new AvatarRuntime();
        var two = Gsd2Runtime.Current = new Gsd2Runtime();
        bool trace = Environment.GetEnvironmentVariable("SOD_ANIMATION_TRACE") == "1";
        Check(Harmony.hooks.ContainsKey("ContinueI") == trace);
        bool oldWalk = Gsd2Graphics.HasWalkView; Gsd2Graphics.HasWalkView = true;
        var plan = AvatarShuffleProfile.Create("179", true);
        var lib = catalog.Load(new Lead(1, 102)); var stories = new StoryLibrary(catalog);
        var blank = new Image(1, 1, new byte[4], 0);
        void Start()
        {
            router.CurrentGame = ActiveGame.Gsd1;
            one.IsActive = one.IsAdmitted = one.HasProxy = true;
            one.Profile = new(false, true, "seed179");
            one.Lead = plan.GetDonor(8);
            foreach (int r in new[] { 1, 2, 6, 12, 31, 35 }) one.Assignments[r] = plan.GetDonor(r);
        }
        Start();
        var go = lib.Entries.Single(x => x.Group == 121 && x.Source == 0);
        var signal = make(new Lead(1, 102), go, true);
        void Signal() { restore(signal); draw(signal, 0); }
        Signal();
        string? scope = Environment.GetEnvironmentVariable("SOD_CHECK_TRACE_SCOPE");
        foreach (int group in new[] { 469, 462 }.Where(z => scope == null || scope == z.ToString()))
        {
            var v = (OldSrcBase.global_work = new GlobalWork()).village_c;
            bool tea = group == 469;
            v.mapVillage.tatemono_kazu = tea ? 52 : 41;
            var frames = stories.Frames.Where(x => x.Group == group).ToDictionary(f => f.Key.Number);
            var cols = new List<Body>();
            OPD_DATA bank = null!;
            int[] patterns = tea ? new[] { 30, 34, 33, 32, 31 } : new[] { 90, 91 };
            string[] names = tea ? new[] { "chara_01", "chara_05", "chara_04", "chara_03", "chara_02" } : new[] { "anim88", "anim89" };
            for (int i = 0; i < patterns.Length; i++)
            {
                int n = patterns[i]; Pose p; int[] slots; Image expected;
                if (n == 34)
                {
                    p = lib.Entries.Single(x => x.Group == group && x.Source == n); slots = new[] { 0 }; expected = p.Image;
                }
                else
                {
                    var f = frames[n]; var part = f.Cast.Single(); slots = part.Slots.Select(j => (int)j).ToArray();
                    expected = stories.Get(1, part, plan.GetDonor(part.Role))!;
                    p = new Pose(f.Group, n, f.Key, f.CenterX, f.CenterY, 0, blank, f.Layout.Select(x => new Layer(x, Change.Keep, 0, 0)).ToArray(), null);
                }
                var op = make(new Lead(1, 102), p, true);
                if (i == 0) { bank = op.data; v.mapVillage.opd_table = new[] { bank }; }
                else { bank.pattern_table[n] = op.data.pattern_table[n]; op.data = bank; }
                op.currentPatternNumber = n;
                var item = new TATEMONO { id = v.mapVillage.tatemono_kazu + i, anime_sprite = new AnimeSPRITE { opd_data = bank, opd_sprite = op, anime_no = tea ? n : n - 2 } };
                v.map_tatemono.Add(item);
                string name = (tea ? "t_gsd1_va8_10_obj_" : "t_gsd1_va2_00_obj_") + names[i];
                var hd = new MapEventObjectHD { objID = item.id };
                hd.gameObject.name = tea ? name : "t_gsd1_va2_00_obj_post" + (i == 1 ? "2" : "");
                var sprite = Native(name, tea ? n == 31 || n == 34 ? 192 : 160 : 76, tea ? n == 30 ? 128 : n == 34 ? 160 : 192 : 168);
                var target = new SpriteRenderer { sprite = sprite };
                var post = Native(hd.gameObject.name, 56, 244);
                hd.transform.target = tea ? target : new SpriteRenderer { sprite = post };
                if (!tea) hd.transform.child = new Transform { name = name, target = target };
                cols.Add(new Body(op, item, op.objList.Select(x => x.sprite).ToArray(), slots, expected, hd, target, sprite, post));
            }
            var prop = new MapEventObjectHD { objID = tea ? 57 : 43 };
            var cup = Native("original", 32, 32); prop.transform.target = new SpriteRenderer { sprite = cup };
            void Request()
            {
                foreach (var b in cols) { restore(b.Op); draw(b.Op, b.Op.currentPatternNumber); }
            }
            void Tick()
            {
                Time.frameCount++;
                foreach (var b in cols)
                    Call("Refresh", v.bg_manager, b.Item.id, true, false, b.Hd);
                Call("Refresh", v.bg_manager, prop.objID, true, false, prop);
                Call("Scenery", v);
                Check(prop.transform.target.sprite == cup);
            }
            void Verify(bool on)
            {
                foreach (var b in cols)
                {
                    Check(b.Target.sprite && (b.Target.sprite != b.Original) == on);
                    if (!tea) Check(b.Hd.transform.target.sprite == b.Post);
                    for (int i = 0; i < b.Before.Length; i++)
                    {
                        var shown = b.Op.objList[i].sprite;
                        if (!on || !b.Slots.Contains(i)) Check(shown == b.Before[i]);
                        else if (i == b.Slots[0])
                        {
                            Check(shown && MemoryMarshal.AsBytes(shown.tex.pixels.AsSpan()).SequenceEqual(
                                b.Expected.Pixels.AsSpan(b.Expected.Offset, b.Expected.Width * b.Expected.Height * 4)));
                        }
                        else Check(shown.tex.pixels.All(p => p.a == 0));
                    }
                    if (!on) continue;
                    var t = b.Target.sprite.tex;
                    if (!tea) Check(t.H == 168);
                    int dx = tea ? 0 : 5, dy = tea ? 0 : b.Item.id == 41 ? 11 : -1;
                    int x0 = t.W / 2 - 2 * b.Expected.Width + 4 * dx, y0 = t.H / 2 - 2 * b.Expected.Height + 4 * dy;
                    for (int j = 0; j < t.pixels.Length; j++)
                    {
                        int x = j % t.W, y = j / t.W, rx = x - t.W / 2 + 38, ry = y - t.H / 2 + 84;
                        if (!tea && rx >= 0 && rx < 76 && ry >= 72 && ry < 108)
                        { Check(t.pixels[j] == b.Original.tex.pixels[ry * 76 + rx]); continue; }
                        int sx = x - x0, sy = y - y0;
                        if (sx < 0 || sy < 0 || sx >= b.Expected.Width * 4 || sy >= b.Expected.Height * 4)
                        { Check(t.pixels[j].a == 0); continue; }
                        int k = b.Expected.Offset + 4 * ((sy / 4) * b.Expected.Width + sx / 4);
                        var raw = b.Expected.Pixels;
                        Check(t.pixels[j] == new Color32(raw[k], raw[k + 1], raw[k + 2], raw[k + 3]));
                    }
                }
            }
            Request(); Tick(); Verify(true);
            foreach (var b in cols) { b.Target.isVisible = true; b.Op.objList[b.Slots[0]]._meshRenderer.isVisible = true; }
            var stable = cols.Select(b => b.Target.sprite).ToArray();
            for (int n = 0; n < 255; n++) Tick();
            Check(stable.SequenceEqual(cols.Select(b => b.Target.sprite)));
            one.IsActive = false; Signal(); Verify(false); Check(stable.All(x => x.Destroyed && x.tex.Destroyed));
            one.IsActive = true; Tick(); Verify(true);
            one.IsActive = false; Tick(); Verify(false); one.IsActive = true; Tick(); Verify(true);
            Call("RoomEnd"); Verify(false);
            one.IsActive = false; Request(); Tick(); Verify(false); one.IsActive = true; Tick(); Verify(true);
            Call("SaveBoundary"); Tick(); Verify(false);
            var first = cols[0];
            Request(); Tick(); Verify(true);
            var other = new Sprite(); first.Target.sprite = other; Tick(); Tick(); Check(first.Target.sprite == other);
            first.Target.sprite = first.Original;
            var external = new Sprite(); first.Op.objList[first.Slots[0]].sprite = external;
            if (trace) Call("Writer", first.Op.objList[first.Slots[0]]);
            Tick(); Call("RoomEnd"); Check(first.Op.objList[first.Slots[0]].sprite == external);
            first.Op.objList[first.Slots[0]].sprite = first.Before[first.Slots[0]];
            Request(); Tick(); Verify(true); one.Profile = new(false, true, "different save");
            Tick(); Verify(false); Start(); Tick(); Verify(false);
            Request(); Tick(); Verify(true);
            foreach (var k in one.Assignments.Keys.ToArray()) one.Assignments[k] = k;
            one.Lead = 8; Tick(); Verify(false); Start(); Tick(); Verify(false);
            Request(); Tick(); Verify(true); router.CurrentGame = ActiveGame.Gsd2; Tick(); Verify(false);
            Start(); Tick(); Verify(false);
            Request(); Tick(); Verify(true); one.Profile = new(false, true, "transient other");
            Signal(); Start(); Tick(); Verify(false); Signal();
            Request(); Tick(); Verify(true); var room = v.mapVillage; v.mapVillage = new MAP(); Tick(); Verify(false);
            v.mapVillage = room; Tick(); Verify(false);
            Request(); Tick(); Verify(true); foreach (var b in cols) Call("Gone", b.Op);
            Tick(); Verify(false);
            Request(); Tick(); Verify(true); one.IsAdmitted = one.IsActive = false; Tick(); Verify(false);
            Start(); Tick(); Verify(false);
            Request(); Tick(); Verify(true); v.map_tatemono.Clear(); Tick(); Verify(false);
            v.map_tatemono.AddRange(cols.Select(x => x.Item)); Tick(); Verify(false);
            // Same bank and role do not grant permission over a new renderer.
            Request(); Tick(); Verify(true); one.IsActive = false; Tick(); Verify(false);
            var anchor = first.Slots[0]; var beforeSwap = first.Op.objList[anchor];
            first.Op.objList[anchor] = new GRSpriteRenderer { sprite = first.Before[anchor] };
            one.IsActive = true; Tick(); Check(first.Target.sprite == first.Original);
            first.Op.objList[anchor] = beforeSwap; Call("RoomEnd"); Verify(false);
            // An unchanged role and an excluded protagonist must remain native.
            if (tea)
            {
                one.Profile = new(false, false, "locked"); one.Lead = 8; one.Assignments[2] = 2;
                Request(); Tick();
                foreach (var b in cols) Check((b.Target.sprite == b.Original) == (b.Item.id == 53 || b.Item.id == 55));
                Call("RoomEnd"); Start(); Signal(); Verify(false);
            }
            var valid = first.Original.name; first.Original.name = "unknown"; Request(); Tick();
            Check(first.Target.sprite == first.Original); first.Original.name = valid; Call("RoomEnd"); Verify(false);
            Console.WriteLine($"PASS {group} {cols.Count} held objects. 255 stable updates, admitted arrival, recovery without a new pattern, native props, HD pixels, ownership, reload, room, game, unload and assignment controls.");
        }
        OldSrcBase.global_work = null!;
        // Replay the gap recorded on both seed 179 continues. Save admission
        // precedes the return of active party views by over seven seconds.
        if (scope is null or "S1")
        {
            Start();
            Signal();
            one.IsActive = one.HasProxy = false;
            var lead = new Lead(1, 102);
            var poses = lib.Entries.Where(p => p.Group == 121).ToDictionary(p => p.Source);
            var op = make(lead, poses[0], true);
            foreach (var p in poses.Values)
                op.data.pattern_table[p.Source] = make(lead, p, true).data.pattern_table[p.Source];
            var anchor = op.objList[0];
            var native = anchor.sprite;
            var a = new AnimeSPRITE { opd_data = op.data, opd_sprite = op };
            var ui = new Go_ws_main { anime_shu = a };
            Check(Harmony.hooks.TryGetValue("ResumeI", out var enter));
            var leave = enter?.DeclaringType?.GetMethod("Finalizer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            bool Frame(int step, int row, int number, int ticks, bool inside = true)
            {
                restore(op);
                Check(anchor.sprite == native);
                ui.go_main_coin_step = step;
                a.anime_no = row;
                a.pattern_no = op.currentPatternNumber = number;
                a.timer = ticks;
                var args = new object[] { ui, null! };
                if (inside) enter!.Invoke(null, args);
                try { draw(op, number); }
                finally { if (inside) leave!.Invoke(null, new[] { args[1] }); }
                Check(a.anime_no == row && a.timer == ticks && ui.go_main_coin_step == step);
                return anchor.sprite != native;
            }
            void Pixels(Image img)
            {
                var tex = anchor.sprite.tex;
                Check(tex && tex.W == img.Width && tex.H == img.Height);
                Check(MemoryMarshal.AsBytes(tex.pixels.AsSpan()).SequenceEqual(
                    img.Pixels.AsSpan(img.Offset, img.Width * img.Height * 4)));
            }
            foreach (int step in new[] { 9, 16, 10 })
            {
                ui.main_coin_next_step = 10;
                foreach (int pattern in new[] { 0, 9 })
                    Check(Frame(step, 0, pattern, 6));
            }
            int seen = 0;
            int[] durations = { 1, 8, 8, 24, 32 };
            for (int i = 0; i < durations.Length; i++)
            {
                if (!Frame(11, 1, i, durations[i])) continue;
                Pixels(poses[i].Image);
                seen++;
            }
            Console.WriteLine($"Seed 179 Continue with admitted save and unavailable party. {seen}/5 rise poses matched, 73 native ticks.");
            Check(seen == 5);
            Check(!Frame(11, 1, 3, 24, false));
            Check(!Frame(5, 1, 3, 24) && !Frame(13, 5, 7, 8) && !Frame(11, 5, 0, 1));
            ui.main_coin_next_step = 13;
            Check(!Frame(16, 0, 0, 6));
            ui.gameover_akirame_flg = true;
            Check(!Frame(11, 1, 3, 24));
            ui.gameover_akirame_flg = false;
            a.opd_sprite = signal; Check(!Frame(11, 1, 3, 24)); a.opd_sprite = op;
            a.opd_data = signal.data; Check(!Frame(11, 1, 3, 24)); a.opd_data = op.data;
            one.IsAdmitted = false; Check(!Frame(11, 1, 3, 24)); one.IsAdmitted = true;
            one.ScreenPreviewDismissed = true; Check(!Frame(11, 1, 3, 24)); one.ScreenPreviewDismissed = false;
            one.Profile = new(false, false, "fixed"); Check(!Frame(11, 1, 3, 24));
            one.Profile = new(false, true, "other"); one.Lead = 17;
            Check(Frame(11, 1, 3, 24));
            Pixels(catalog.Load(new Lead(1, 17)).Entries.Single(x => x.Group == 121 && x.Source == 3).Image);
            router.CurrentGame = ActiveGame.None; Check(!Frame(11, 1, 4, 32));
            Start(); Check(Frame(11, 1, 4, 32, false)); Pixels(poses[4].Image);
            restore(op); Call("Gone", op);
            Console.WriteLine("PASS save switch, fixed Tir, unbound, decline, unrelated renderer, exit and active field controls.");
        }
        foreach (int g in new[] { 1, 2 }.Where(z => scope == null || scope == "S" + z))
        {
            var lead = new Lead(g, g == 1 ? 102 : 3);
            var poses = catalog.Load(lead).Entries.Where(p => p.Group == (g == 1 ? 121 : 1806)).ToArray();
            Check(poses.Length == (g == 1 ? 10 : 33));
            router.CurrentGame = g == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
            two.Lead = 3; two.Profile = new("Shuffle", true, "2313");
            foreach (var p in poses)
            {
                var op = make(lead, p, true); op.currentPatternNumber = p.Source;
                var originals = op.objList.Select(t => t.sprite).ToArray();
                one.IsActive = two.IsActive = false; draw(op, p.Source); Check(originals.SequenceEqual(op.objList.Select(t => t.sprite)));
                one.IsActive = two.IsActive = true;
                if (g == 1) one.HasProxy = false; else Gsd2Graphics.HasWalkView = false;
                restore(op); draw(op, p.Source); Check(originals.SequenceEqual(op.objList.Select(t => t.sprite)));
                one.HasProxy = Gsd2Graphics.HasWalkView = true;
                restore(op); draw(op, p.Source); Check(op.objList[p.Anchor].sprite.tex);
                if (trace)
                {
                    if (g == 1)
                    {
                        var a = new AnimeSPRITE { opd_data = op.data, opd_sprite = op, anime_no = 1, timer = 24 };
                        var ui = new Go_ws_main { anime_shu = a, go_main_coin_step = 11 };
                        Call("ContinueI", new Go_ws_main { go_main_coin_step = 9, anime_shu = null! });
                        Call("ContinueI", ui); Check(a.timer == 24 && a.anime_no == 1);
                        ui.gameover_akirame_flg = true; ui.go_main_coin_step = 13; a.anime_no = 5;
                        Call("ContinueI", ui); Check(a.timer == 24 && a.anime_no == 5);
                    }
                    else
                    {
                        var a = new ANIME { data = op.data, opdSprite = op, anime_no = 2, pattern_no = p.Source, timer = 16 };
                        var ui = new over_main(); ui.go.anime = a; Call("ContinueII", ui);
                        Check(a.timer == 16 && a.anime_no == 2);
                    }
                    Call("AfterFrame", op);
                }
                restore(op); router.CurrentGame = ActiveGame.None; draw(op, p.Source);
                Check(originals.SequenceEqual(op.objList.Select(t => t.sprite)));
                router.CurrentGame = g == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
                Call("Gone", op);
            }
            Console.WriteLine($"PASS S{g} {poses.Length} Continue patterns with inactive, no proxy/view, active and no shuffle controls.");
        }
        AvatarRuntime.Current = old1; Gsd2Runtime.Current = old2; router.CurrentGame = game;
        Gsd2Graphics.HasWalkView = oldWalk;
        Check(log.lines.Count(x => x.StartsWith("AnimTrace ")) <= (trace ? 385 : 0));
        if (trace && scope != null)
        {
            bool Has(string word) => log.lines.Any(x => x.Contains(word, StringComparison.Ordinal));
            if (scope == "S1") Check(Has("missing=gameover_00") && Has("proxy=missing") && Has("row=1") && Has("quit=True row=5") && Has("timer=24"));
            else if (scope == "S2") Check(Has("S2 step=") && Has("row=2") && Has("timer=16"));
            else Check(Has("first HD visible") && Has("later HD writer") && Has("reapplied") && Has("session unavailable"));
        }
    }
}
