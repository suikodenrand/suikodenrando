using System.Runtime.InteropServices;
using StarsOfDestiny.ShuffleAnimations;
using SuikodenRandomizer.Unified;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using UnityEngine;

internal static class StoryChecks
{
    private static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool ok,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new InvalidOperationException($"Story check failed at line {line}.");
    }

    private static (Sprite Sprite, Sprite Normal, float HalfX, float HalfY, Vector3 Position) Capture(GRSpriteRenderer s) =>
        (s.sprite, s.normal, s._halfX, s._halfY, s.localPosition);

    private static void CheckArt(GRSpriteRenderer current, Image wanted)
    {
        var tex = current.sprite.tex;
        Check(tex && tex.W == wanted.Width && tex.H == wanted.Height && current._halfX * 2 == tex.W && current._halfY * 2 == tex.H);
        Check(tex.filterMode == FilterMode.Point && tex.wrapMode == TextureWrapMode.Clamp);
        Check(MemoryMarshal.AsBytes(tex.pixels.AsSpan()).SequenceEqual(
            wanted.Pixels.AsSpan(wanted.Offset, tex.W * tex.H * 4)));
    }

    private static IEnumerable<StoryFrame> Entries(StoryLibrary lib)
    {
        foreach (var first in lib.Frames)
            for (var f = first; f is not null; f = f.Alternate) yield return f;
    }

    internal static void Run(Catalog catalog, Action<OPDSprite, int> draw, Action<OPDSprite> restore,
        Func<Lead, Pose, bool, OPDSprite> make)
    {
        var stories = new StoryLibrary(catalog);
        var one = AvatarRuntime.Current;
        var two = Gsd2Runtime.Current;
        var route = UnifiedPlugin.Router;
        var frames = Entries(stories).ToArray();
        var subjects = frames.SelectMany(frame => frame.Cast.Select(actor => (frame, actor)))
            .ToLookup(t => (t.frame.Game, t.actor.Role));
        Check(frames.Length == stories.FrameCount);
        Check(frames.All(f => f.Key.Motion == Movement.None && f.Key.Bank.Path != "player" && f.Key.Bank.Path != "battle"));
        Check(frames.Count(f => f.SharedCarry) == 67);
        Check(frames.Any(f => f.Group == 266 && f.Cast.Length == 2) && frames.Any(f => f.Group == 1352 && f.Cast.Length == 2));
        int n = 0, blank = 0, kept = 0, draws = 0, pairs = 0, rollbacks = 0, simultaneous = 0, carries = 0;
        int overprints = 0, depthRollbacks = 0;
        var failureCases = new HashSet<(int, int)>();
        Gsd2Graphics.HasWalkView = false; // independent story draws with the session ready
        var placeholder = new Image(1, 1, new byte[4], 0);
        OPDSprite Native(StoryFrame f) => make(new Lead(f.Game, 0),
            new Pose(f.Group, f.Key.Number, f.Key, f.CenterX, f.CenterY, 0, placeholder,
                f.Layout.Select(x => new Layer(x, Change.Keep, 0, 0)).ToArray(), null), true);
        void Choose(int game, int hero, bool lead)
        {
            route.CurrentGame = game == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
            one.Assignments.Clear(); two.Assignments.Clear();
            if (game == 1)
            {
                one.Lead = hero;
                one.Profile = new(false, lead, "story1." + ++n);
            }
            else
            {
                two.Lead = hero;
                two.Profile = new("Shuffle", lead, "story2." + ++n);
            }
        }
        foreach (var (game, role, donor) in stories.Pairs)
        {
            bool rider = game == 2 && role == 1;
            int hero = rider ? donor : game == 1 ? 8 : donor == 1 ? 18 : 1;
            Choose(game, hero, rider || (game == 2 && donor == 1));
            var map = game == 1 ? one.Assignments : two.Assignments;
            if (rider) map[18] = donor == 2 ? 3 : 2;
            else map[role] = donor;
            Check(ShuffleAnimationContext.StorySession(out int current) != null && current == game);
            Check(ShuffleAnimationContext.StoryActor(game, role) == donor);
            Check(ShuffleAnimationContext.StoryActor(3 - game, role) < 0);
            Check(subjects[(game, role)].Any());
            foreach (var (frame, subject) in subjects[(game, role)])
            {
                var output = Native(frame);
                int p = frame.Key.Number;
                var before = output.objList.Select(Capture).ToArray();
                bool NativeStill() => before.SequenceEqual(output.objList.Select(Capture));
                var expected = stories.Get(game, subject, donor, out var front);
                bool hasFront = game == 2 && (frame.Group switch
                {
                    1242 => p is >= 40 and <= 42,
                    1312 => p is >= 12 and <= 22,
                    1332 => p is >= 11 and <= 14,
                    1567 => p is >= 15 and <= 18,
                    1688 => p is >= 62 and <= 65,
                    _ => false
                });
                Check(hasFront == (front != null));
                Check(expected != null);
                var nodes = output.objList;
                if (!frame.SharedCarry && failureCases.Add((game, frame.Group)))
                {
                    var end = nodes[subject.Slots[^1]];
                    end.ThrowSprite = true; draw(output, p); Check(NativeStill() && !end.ThrowSprite);
                    end.Fail = true; draw(output, p); Check(NativeStill() && !end.Fail);
                    var part = output.data.pattern_table[p].obj_table[^1];
                    part.flag ^= 1; draw(output, p); Check(NativeStill()); part.flag ^= 1;
                    var last = nodes[^1].sprite;
                    nodes[^1].sprite = null; draw(output, p); nodes[^1].sprite = last; Check(NativeStill());
                    output.data.path = "player"; draw(output, p); Check(NativeStill()); output.data.path = frame.Key.Bank.Path;
                    if (nodes.Count > 1)
                    {
                        var tmp = nodes[^1]; nodes[^1] = nodes[0]; draw(output, p); nodes[^1] = tmp; Check(NativeStill());
                    }
                    rollbacks += 2;
                }
                if (front != null)
                {
                    nodes[subject.Slots[^1]].ThrowSprite = true;
                    draw(output, p);
                    Check(NativeStill() && !nodes[subject.Slots[^1]].ThrowSprite);
                    depthRollbacks++;
                }
                draw(output, p);
                foreach (var i in subject.Slots)
                {
                    var part = nodes[i];
                    Check(part.sprite != before[i].Sprite && part.localPosition == before[i].Position);
                    if (i == subject.Slots[0]) CheckArt(part, expected);
                    else if (front != null && i == subject.Slots[^1])
                    {
                        CheckArt(part, front);
                        overprints++;
                    }
                    else
                    {
                        Check(part.sprite.tex.pixels.Single().a == 0);
                        blank++;
                    }
                }
                for (int i = 0; i < nodes.Count && !frame.SharedCarry; i++)
                    if (!subject.Slots.Contains((byte)i))
                    {
                        Check(Capture(nodes[i]) == before[i]);
                        kept++;
                    }
                restore(output); Check(NativeStill());
                draws++;
            }
            stories.Release();
            pairs++;
        }
        Gsd2Graphics.HasWalkView = true;
        Check(pairs == stories.BlockCount);
        Check(overprints == 1924 && depthRollbacks == overprints);
        Console.WriteLine($"Foreground contacts. {overprints} actor details in front of retained objects, {depthRollbacks} write failures restored.");
        Console.WriteLine($"Story corpus. {pairs} pairs, {draws} actor draws, {blank} hides, {kept} other layers unchanged. {rollbacks} forced failures restored.");
        // Real planner permutations exercise swaps in both directions and
        // self assignments. No donor lookup may chain through a second role.
        int runs = 0, leadOnly = 0, native = 0, exchange = 0;
        foreach (var (game, seed, withLead) in new[] { (1, "18", false), (1, "8868", true), (2, "7", false),
            (2, "178", true), (2, "2313", true), (2, "51", true), (2, "93", true),
            (1, "1", false), (1, "2313", true), (2, "1", false), (2, "8868", true),
            (2, "2", true), (2, "446", true), (2, "6765", true) })
        {
            runs++;
            var s1 = AvatarShuffleProfile.Create(seed, withLead);
            var s2 = Gsd2AvatarProfile.Create(seed, withLead);
            int Donor(int id) => !withLead && id == (game == 1 ? 8 : 1) ? id : game == 1 ? s1.GetDonor(id) : s2.GetDonor(id);
            int protagonist = game == 1 ? 8 : 1, hero = Donor(protagonist);
            if (game == 2 && seed == "2") Check(hero == 43 && Donor(18) == 18);
            if (game == 2 && seed == "446") Check(hero == 1 && Donor(18) == 18);
            if (game == 2 && seed == "6765") Check(hero == 18 && Donor(18) == 1);
            if (game == 2 && seed == "1") Check(hero == 1 && Donor(18) == 2);
            Choose(game, hero, withLead);
            var map = game == 1 ? one.Assignments : two.Assignments;
            foreach (var id in frames.Where(f => f.Game == game).SelectMany(f => f.Cast).Select(p => p.Role).Distinct())
                if (id != protagonist) map.Add(id, Donor(id));
            var saved = map.ToArray();
            var lead = new Lead(game, hero);
            var lib = catalog.Supports(lead) ? catalog.Load(lead) : null;
            foreach (var f in frames.Where(f => f.Game == game))
            {
                var test = Native(f);
                var before = test.objList.Select(Capture).ToArray();
                var pose = lib?.Find(f.Key);
                while (pose != null && (pose.CenterX != f.CenterX || pose.CenterY != f.CenterY ||
                       !pose.Layers.Select(l => l.Expected).SequenceEqual(f.Layout))) pose = pose.Alternate;
                bool joint = f.SharedCarry && Donor(18) != 18;
                int number = f.Key.Number;
                if (joint)
                {
                    var end = test.objList[^1];
                    end.ThrowSprite = true;
                    draw(test, number);
                    Check(!end.ThrowSprite && before.SequenceEqual(test.objList.Select(Capture)));
                    carries++;
                }
                draw(test, number);
                int active = 0;
                foreach (var actor in f.Cast)
                {
                    if (f.SharedCarry && !joint) continue;
                    var donor = Donor(actor.Role);
                    if (!joint && actor.Role == donor) continue;
                    var expected = stories.Get(game, actor, donor, out var front);
                    Check(expected != null);
                    CheckArt(test.objList[actor.Slots[0]], expected);
                    if (front != null) CheckArt(test.objList[actor.Slots[^1]], front);
                    active++;
                }
                if (pose != null && !joint)
                {
                    CheckArt(test.objList[pose.Anchor], pose.Image);
                    active++;
                }
                if (active > 1) simultaneous++;
                if (f.SharedCarry)
                {
                    if (!joint && hero == 1) { Check(active == 0); native++; }
                    if (!joint && hero != 1) { Check(active == 1); leadOnly++; }
                    if (hero == 18 && Donor(18) == 1) { Check(active == 2); exchange++; }
                }
                if (active == 0) Check(before.SequenceEqual(test.objList.Select(Capture)));
                restore(test);
                Check(before.SequenceEqual(test.objList.Select(Capture)));
            }
            Check(saved.SequenceEqual(map));
            stories.Release();
        }
        Check(carries > 0 && simultaneous > carries);
        Check(leadOnly >= 67 && native >= 67 && exchange >= 67);
        Console.WriteLine($"{runs} planner profiles across both games. {simultaneous} simultaneous draws including {carries} joint carrier draws under forced failure and recovery.");
        Console.WriteLine($"Carry controls. {leadOnly} lead only, {native} unmodified, {exchange} reciprocal swaps.");
        // The early story actor is already visible when a map rebuilds
        // the player proxy. Simulate both edges and keep the same texture.
        foreach (var (game, group, role, donor, assigned) in new[] { (1, 266, 63, 0, 35), (2, 1352, 64, 2, 3) })
        {
            Choose(game, assigned, true);
            (game == 1 ? one.Assignments : two.Assignments).Add(role, donor);
            var frame = frames.First(f => f.Game == game && f.Group == group && f.Cast.Any(s => s.Role == role));
            var background = Native(frame);
            var before = background.objList.Select(Capture).ToArray();
            int anchor = frame.Cast.First(s => s.Role == role).Slots[0];
            one.HasProxy = Gsd2Graphics.HasWalkView = false;
            draw(background, frame.Key.Number);
            var seen = background.objList[anchor].sprite;
            Check(seen.tex && seen != before[anchor].Sprite);
            var current = new Lead(game, assigned);
            var lib = catalog.Load(current);
            var action = lib.Entries.First(t => t.Key.Motion == Movement.Dash);
            var player = make(current, action, false);
            var original = player.objList[action.Anchor].sprite;
            foreach (var visible in new[] { true, false, true })
            {
                one.HasProxy = Gsd2Graphics.HasWalkView = visible;
                // Run the same prefix as a real _ChangePattern call before
                // the postfix. Only this player's previous draw is retired.
                restore(player);
                draw(player, action.Key.Number);
                Check((player.objList[action.Anchor].sprite != original) == visible);
                Check(background.objList[anchor].sprite == seen && seen && seen.tex);
            }
            // Losing the whole graphics session must unbind on the next
            // recognized draw. This differs from a missing player view.
            one.IsActive = Gsd2Graphics.IsReady = false;
            restore(player);
            draw(player, action.Key.Number);
            Check(player.objList[action.Anchor].sprite == original);
            Check(before.SequenceEqual(background.objList.Select(Capture)) && seen.Destroyed && seen.tex.Destroyed);
            one.IsActive = Gsd2Graphics.IsReady = true;
            draw(background, frame.Key.Number);
            var resumed = background.objList[anchor].sprite;
            Check(resumed != seen && resumed.tex && resumed != before[anchor].Sprite);
            restore(background); restore(player);
            Check(before.SequenceEqual(background.objList.Select(Capture)));
            lib.Release();
        }
        Console.WriteLine("Both games retained story actors across player view changes and released them on full graphics loss. Redraw after reactivation passed.");
        // Switch a saved campaign while both leads are locked. This must
        // relinquish the old body's textures even though the lead is null.
        foreach (var (game, group, original, d1, d2) in new[] { (1, 266, 63, 0, 17), (2, 1352, 64, 2, 3) })
        {
            var frame = frames.First(f => f.Game == game && f.Group == group && f.Cast.Any(s => s.Role == original));
            int anchor = frame.Cast.First(s => s.Role == original).Slots[0];
            var old = Native(frame);
            var before = old.objList.Select(Capture).ToArray();
            int p = frame.Key.Number;
            Choose(game, game == 1 ? 8 : 1, false);
            var map = game == 1 ? one.Assignments : two.Assignments;
            map[original] = original; draw(old, p); Check(before.SequenceEqual(old.objList.Select(Capture)));
            map[original] = d1; draw(old, p);
            var previous = old.objList[anchor].sprite;
            Check(previous && previous != before[anchor].Sprite);
            Choose(game, game == 1 ? 8 : 1, false);
            map[original] = d2;
            var fresh = Native(frame); draw(fresh, p);
            Check(before.SequenceEqual(old.objList.Select(Capture)) && previous.Destroyed && previous.tex.Destroyed);
            Check(fresh.objList[anchor].sprite.tex);
            route.CurrentGame = ActiveGame.None; draw(old, p);
            Check(!fresh.objList[anchor].sprite.tex && before.SequenceEqual(old.objList.Select(Capture)));
            route.CurrentGame = game == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
            one.IsFixedRoster = true; two.Profile = ("Fixed", true);
            draw(old, p); Check(before.SequenceEqual(old.objList.Select(Capture)));
            one.IsFixedRoster = false;
            one.Profile = (true, true);
            Check(ShuffleAnimationContext.StorySession(out _) == null);
            if (game == 1)
            {
                one.Profile = (false, false);
                one.Survey = new object();
                Check(ShuffleAnimationContext.StorySession(out _) == null);
                one.Survey = null;
                one.Discovery = new object();
                Check(ShuffleAnimationContext.StorySession(out _) == null);
                one.Discovery = null;
                one.Profile = one.Profile with { ProfileId = AvatarShuffleProfile.ToranDiscoveryProfileId };
                Check(ShuffleAnimationContext.StorySession(out _) == null);
                one.Profile = one.Profile with { ProfileId = "unknown" };
                Check(ShuffleAnimationContext.StorySession(out _) == null);
            }
            one.IsActive = false; two.IsActive = false;
            draw(old, p); Check(before.SequenceEqual(old.objList.Select(Capture)));
            one.IsActive = true; two.IsActive = true;
        }
        one.Assignments.Clear(); two.Assignments.Clear();
        one.Profile = (false, true); two.Profile = ("Shuffle", true);
        Console.WriteLine("Lead locked, self, unknown mapping, cross-game, fixed roster, open world, unload and save switching passed.");
    }
}
