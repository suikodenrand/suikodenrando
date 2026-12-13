#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationSites;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationScenes;

internal sealed class SceneTests
{
    private readonly Dictionary<(string, int, int), byte[]> scripts = new();
    private readonly HashSet<Scene> seen = new();
    private static void Assert(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    internal SceneTests()
    {
        foreach (var site in ToranLiberationSites.All)
        {
            bool scripted = site.Type != Kind.Travel && !site.Asset.StartsWith("vz", StringComparison.Ordinal) &&
                site.Id is not ("gigantes" or "dragon");
            Assert((Original(site) != null) == scripted, "Wrong event binding for " + site);
        }
        var pictures = ToranLiberationSites.All.Where(s => s.Type == Kind.Painting).OrderBy(s => s.Left);
        Assert(pictures.Select(s => s.Picture).SequenceEqual(new[] { 1, 2, 3, 4 }), "Native painting positions");
        Assert(Clock("hideout", null).SequenceEqual(new byte[] { 3, 1, 37, 9, 253 }) &&
            Clock("inn", new byte[] { 9 }).SequenceEqual(new byte[] { 3, 2, 56, 11, 253 }), "Clock fallback transfers");
        string path = Environment.GetEnvironmentVariable("STARS_S1_EVENTS");
        if (string.IsNullOrEmpty(path)) return;
        var want = ToranLiberationScenes.All.Select(s => (s.Asset, s.Room, s.Row)).ToHashSet();
        want.Add(("va3", 2, 2));
        want.Add(("va3", 1, 2));
        foreach (var raw in File.ReadLines(path))
        {
            using var doc = JsonDocument.Parse(raw);
            var e = doc.RootElement;
            var key = (e.GetProperty("assetName").GetString(), e.GetProperty("mapIndex").GetInt32(), e.GetProperty("eventIndex").GetInt32());
            if (want.Contains(key)) scripts.Add(key, e.GetProperty("eventCom").EnumerateArray().Select(x => x.GetByte()).ToArray());
        }
        Assert(scripts.Count == want.Count, "Missing original S1 events");
        Assert(Clock("hideout", scripts[("va3", 2, 2)]).Take(16).SequenceEqual(new byte[]
            { 65, 164, 10, 10, 64, 254, 41, 53, 5, 65, 97, 3, 1, 37, 9, 253 }), "Original clock slide and entry");
        Assert(Clock("inn", scripts[("va3", 1, 2)]).Take(7).SequenceEqual(new byte[]
            { 65, 46, 3, 2, 56, 11, 253 }), "Original stairs");
    }

    internal void Check(Session session, string id)
    {
        if (scripts.Count == 0) return;
        foreach (var site in ToranLiberationSites.All.Where(s => s.Id == id && Original(s) != null))
        {
            var scene = Original(site);
            byte[] Read(int map, int row) => scripts[(site.Asset, map, row)];
            int history = session.History.Length;
            var cut = Build(site, session, Read);
            Assert(cut != null && cut.Commands.Length > 3, "No abridgement for " + site);
            bool choice = id is "teo" or "paintings";
            Assert(Trace(cut, false) == 1 && Trace(cut, true) == (choice ? 0 : 1), "Unbalanced branch at " + site);
            Assert(cut.Edits.All(e => e.Operand > 0 && cut.Commands[e.Operand - 1] == 28 &&
                e.TextId > 0 && e.Value.Length is > 0 and < 400), "Unscoped dialogue at " + site);
            if (seen.Add(scene))
            {
                var changed = (byte[])Read(scene.Room, scene.Row).Clone();
                changed[^1] ^= 1;
                Assert(Build(site, session, (_, _) => changed) == null, "Unknown event revision accepted");
                Assert(Build(site, session, (_, _) => null) == null, "Missing event accepted");
            }
            if (cut.IncludesKasim)
            {
                Assert(id == "warren" && session.Has("milich"), "Kasim surrendered early");
                seen.Add(ToranLiberationScenes.All.Single(s => s.Id == "kasim"));
            }
            Assert(history == session.History.Length && !session.Has(id) && !session.Pending, "Opening the scene advanced progress");
        }
    }

    // Parse every instruction. No party, chapter, movement, reward, transition
    // or battle command is permitted in a cut. Decline must bypass the commit.
    private static int Trace(Cut cut, bool decline)
    {
        var c = cut.Commands;
        int commits = 0, windows = 0, messages = 0;
        for (int i = 0; i < c.Length;)
        {
            int op = c[i];
            if (op is 0 or 11 or 23) windows++;
            if (op is 11 or 23) Assert(c[i + 1] == 128, "Missing actor anchor");
            if (op is 1 or 12 or 24) windows--;
            Assert(windows is 0 or 1, "Unbalanced window");
            if (op == 28) messages++;
            if (op == 47 && decline)
            {
                Assert(c[i + 1] == 130 && c[i + 2] is 251 or 252, "Bad choice destination");
                int target = Array.IndexOf(c, c[i + 2], i + 3);
                Assert(target == c.Length - 2, "Choice jumps inside the event");
                i = target + 1;
                continue;
            }
            if (op == 84)
            {
                Assert(cut.IsCommit(i + 1) && !cut.IsCommit(i) && c[i - 1] == 70 && windows == 0, "Early completion");
                commits++;
            }
            if (op == 253)
            {
                Assert(windows == 0 && messages > 0, "Missing dialogue or unclosed window");
                return commits;
            }
            i += op switch
            {
                0 => 6,
                5 or 28 => 4,
                18 or 47 => 3,
                1 or 10 or 11 or 23 or 65 => 2,
                2 or 12 or 24 or 70 or 84 => 1,
                _ => throw new InvalidDataException("Unexpected native opcode " + op)
            };
        }
        throw new InvalidDataException("Event failed to end");
    }

    internal void Report()
    {
        if (scripts.Count == 0) return;
        var missed = ToranLiberationScenes.All.Except(seen).Select(s => s.Id).ToArray();
        Assert(missed.Length == 0, "Unplayed events " + string.Join(", ", missed));
        Console.WriteLine($"Checked {seen.Count} original event cuts, both answer paths, window balance and altered scripts.");
    }
}
