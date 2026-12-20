using System.Runtime.InteropServices;
using StarsOfDestiny.ShuffleAnimations;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;
using UnityEngine;

internal static class ScreenChecks
{
    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidOperationException($"Screen render check failed on line {line}.");
    }

    private static void CheckArt(GRSpriteRenderer target, Image expected)
    {
        var tex = target.sprite.tex;
        Check(tex && tex.W == expected.Width && tex.H == expected.Height && tex.filterMode == FilterMode.Point);
        Check(MemoryMarshal.AsBytes(tex.pixels.AsSpan()).SequenceEqual(
            expected.Pixels.AsSpan(expected.Offset, expected.Width * expected.Height * 4)));
    }

    internal static void Run(Catalog catalog, Action<OPDSprite, int> draw, Action<OPDSprite> restore,
        Func<Lead, Pose, bool, OPDSprite> make)
    {
        var route = UnifiedPlugin.Router;
        var old = (route.CurrentGame, AvatarRuntime.Current, Gsd2Runtime.Current);
        var one = AvatarRuntime.Current = new() { IsActive = false, HasProxy = false };
        var two = Gsd2Runtime.Current = new() { IsActive = false };
        int naming = 0, loading = 0;
        var stories = new StoryLibrary(catalog);
        void Choose(int game, int id, string fingerprint)
        {
            route.CurrentGame = game == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
            one.Profile = new(false, true, fingerprint);
            two.Profile = new("Shuffle", true, fingerprint);
            one.Lead = two.Lead = id;
            Check(ShuffleAnimationContext.StorySession(out _) == null);
            Check(!ShuffleAnimationContext.TryGetLead(out _, out _, out _, out _));
        }

        try
        {
            // The menu owns its own OPD, with no walk/dash pointers. Compare
            // the actual uploaded pixels and every unowned native layer.
            foreach (var lead in catalog.Leads)
            {
                Choose(lead.Game, lead.Actor, lead.ToString());
                var poses = catalog.Load(lead);
                foreach (var pose in poses.Entries.Where(p => p.Group is 118 or 122 or 1776 or 1782))
                {
                    int frame = pose.Key.Number;
                    var obj = make(lead, pose, true);
                    var original = obj.objList.Select(t => (t.sprite, t.normal, t._halfX, t._halfY)).ToArray();
                    draw(obj, frame);
                    CheckArt(obj.objList[pose.Anchor], pose.Image);
                    for (int i = 0; i < pose.Layers.Length; i++)
                    {
                        var layer = obj.objList[i];
                        if (pose.Layers[i].Change == Change.Keep)
                            Check((layer.sprite, layer.normal, layer._halfX, layer._halfY) == original[i]);
                        if (pose.Layers[i].Change == Change.Hide)
                            Check(layer.sprite.tex.pixels.Single().a == 0);
                    }
                    restore(obj);
                    Check(original.SequenceEqual(obj.objList.Select(t => (t.sprite, t.normal, t._halfX, t._halfY))));
                    if (pose.Group is 118 or 1782) naming++;
                    else loading++;
                }
                poses.Release();
            }
            Check(naming == 2970 && loading == 2676);

            foreach (var frame in stories.Frames.Where(f => f.Group is 117 or 124 or 1781))
            {
                int game = frame.Game;
                var subject = frame.Cast.Single();
                var map = game == 1 ? one.Assignments : two.Assignments;
                var model = new Pose(frame.Group, frame.Key.Number, frame.Key, frame.CenterX, frame.CenterY,
                    subject.Slots[0], new Image(1, 1, new byte[4], 0),
                    frame.Layout.Select(p => new Layer(p, Change.Keep, 0, 0)).ToArray(), null);
                var obj = make(new Lead(game, 0), model, true);
                var original = obj.objList.Select(t => t.sprite).ToArray();
                // Include the reverse shuffle, with a hero in the guest's role.
                foreach (var match in stories.Pairs.Where(k => k.Game == game && k.Role == subject.Role))
                {
                    Choose(game, subject.Role, $"{game}.{subject.Role}.{match.Actor}");
                    map[subject.Role] = match.Actor;
                    draw(obj, frame.Key.Number);
                    CheckArt(obj.objList[model.Anchor], stories.Get(game, subject, match.Actor)!);
                    for (int i = 0; i < original.Length; i++)
                        if (!subject.Slots.Contains((byte)i)) Check(obj.objList[i].sprite == original[i]);
                    restore(obj);
                    Check(original.SequenceEqual(obj.objList.Select(t => t.sprite)));
                    loading++;
                }
                map.Clear();
            }
            Check(loading == 6252);
            foreach (int game in new[] { 1, 2 })
            {
                int role = game == 1 ? 8 : 1;
                int first = game == 1 ? 35 : 3, next = game == 1 ? 0 : 2;
                var lead = new Lead(game, first);
                var lib = catalog.Load(lead);
                var pose = lib.Entries.First(p => p.Group == (game == 1 ? 122 : 1776));
                var ui = make(lead, pose, true);
                int p = pose.Key.Number;
                var anchor = ui.objList[pose.Anchor];
                var original = anchor.sprite;
                Choose(game, first, "A");
                one.IsAdmitted = two.IsAdmitted = false;
                draw(ui, p);
                Check(anchor.sprite == original);
                one.IsAdmitted = two.IsAdmitted = true;
                draw(ui, p);
                var shown = anchor.sprite;
                CheckArt(anchor, pose.Image);
                var other = lib.Entries.First(x => x.Group == (game == 1 ? 121 : 1804));
                var behind = make(lead, other, true);
                var native = behind.objList[other.Anchor].sprite;
                draw(behind, other.Key.Number);
                Check(behind.objList[other.Anchor].sprite == native && anchor.sprite == shown && shown);
                // New binding, same loading animation and same renderer.
                Choose(game, next, "B");
                restore(ui);
                draw(ui, p);
                var second = catalog.Load(new Lead(game, next));
                Check(shown.Destroyed && anchor.sprite != original);
                CheckArt(anchor, second.Find(pose.Key)!.Image);
                Choose(game, role, "self");
                restore(ui);
                draw(ui, p);
                Check(anchor.sprite == original);
                Choose(game, next, "C");
                draw(ui, p);
                Check(anchor.sprite != original);
                route.CurrentGame = ActiveGame.None;
                restore(ui);
                draw(ui, p);
                Check(anchor.sprite == original);
                second.Release();
                lib.Release();
            }

            Check(!LoadingScreen.TryResolve(new("opd_res", "loading_01", 1, 12), 0, out _));
            Check(!LoadingScreen.TryResolve(new("system", "boot_01", 4, 24), 12, out _));
            Check(!NamingScreen.TryResolve(new("system", "boot_06", 9, 30), 30, out _));
            Check(!NamingScreen.TryResolve(new("opd_res", "boot_01", 2, 10), -1, out _));
            var sample = AvatarShuffleProfile.Create("179", true);
            Console.WriteLine($"New S1 seed 179 maps Tir to #{sample.GetDonor(8)}. S2 seed 2313 maps Riou to #{Gsd2AvatarProfile.Create("2313", true).GetDonor(1)}.");
            Console.WriteLine($"Before field graphics: {naming} naming and {loading} loading draws passed, including save changes, restoration and fixed guests.");
        }
        finally
        {
            stories.Release();
            (route.CurrentGame, AvatarRuntime.Current, Gsd2Runtime.Current) = old;
        }
    }
}
