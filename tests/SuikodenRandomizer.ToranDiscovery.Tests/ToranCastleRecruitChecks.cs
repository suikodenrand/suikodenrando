using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Scenes;
using SuikodenRandomizer.Core.Avatars;

internal static class ToranCastleRecruitChecks
{
    // Inspect native condition instructions. Bytes following END in a placement
    // table are sprite parameters and can contain arbitrary opcode values.
    private static byte[] OpenMinimum(byte[] original)
    {
        var expected = (byte[])original.Clone();
        for (int i = 0; i < original.Length;)
        {
            int op = original[i];
            if (op == 6) break;
            int width = op switch
            {
                3 or 5 or 26 => 1,
                4 or (>= 13 and <= 18) or (>= 21 and <= 25) => 2,
                1 or 2 or (>= 7 and <= 12) or 19 or 20 => 3,
                _ => 0
            };
            if (width == 0 || i + width > original.Length) break;
            if (op == 20) expected[i + 2] = 0;
            i += width;
        }
        return expected;
    }

    internal static void Run(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var registry = RecruitmentSceneRegistry.Entries.Select(s => (s.AssetName, s.EventTableIndex, s.EventIndex)).ToHashSet();
        int handled = 0;
        foreach (var ((village, map), stock) in rooms)
        {
            var working = new EVENT_VL();
            working.CopyFrom(stock);
            ToranCastleRecruitRequirements.Apply(village, map, working, stock);
            for (int i = 0; i < stock.eventDat.Count; i++)
            {
                var source = stock.eventDat[i];
                var current = working.eventDat[i];
                bool covered = !village.StartsWith("vb5", StringComparison.Ordinal) && (village, map, i) != ("vb2", 6, 12) &&
                    !registry.Contains((village, map, i));
                byte[] form = source.eventForm.ToArray(), placement = source.eventPut.ToArray();
                var expectedForm = covered ? OpenMinimum(form) : form;
                var expectedPlacement = covered ? OpenMinimum(placement) : placement;
                if (!current.eventForm.SequenceEqual(expectedForm) || !current.eventPut.SequenceEqual(expectedPlacement) ||
                    !current.eventCom.SequenceEqual(source.eventCom) || current.x != source.x || current.y != source.y ||
                    current.flag1 != source.flag1 || current.image != source.image)
                    throw new InvalidOperationException($"Unexpected native recruit change at {village}:{map}:{i}.");
                if (!form.SequenceEqual(expectedForm) || !placement.SequenceEqual(expectedPlacement)) handled++;
            }
        }
        if (rooms.Values.Sum(room => room.eventDat.Count) == 4847 && handled != 43)
            throw new InvalidOperationException($"Only {handled} of 43 additional recruit events matched the installed game.");
        Console.WriteLine($"Verified {handled} additional native recruitment events and their original commands, actors and remaining conditions.");
        var cases = new (string Village, int Map, int Event, int[] Offsets, int[] Identities)[]
        {
            ("vf4", 1, 0, new[] { 4, 6, 8, 10 }, new[] { 70, 69, 72, 5 }),
            ("vb6", 12, 5, new[] { 4, 6 }, new[] { 4, 4 }),
            ("vb6", 12, 6, new[] { 4 }, new[] { 4 }),
            ("vb6", 12, 7, new[] { 1 }, new[] { 4 }),
            ("ve1", 4, 0, new[] { 4, 6, 8 }, new[] { 70, 69, 5 }),
            ("vc2", 5, 2, new[] { 4 }, new[] { 70 }),
            ("vf3", 1, 2, new[] { 4 }, new[] { 21 })
        };
        var previous = ToranCampaign.Current;
        try
        {
            var run = ToranCampaign.Current = new() { OpenWorld = true };
            foreach (var profile in new[] { AvatarShuffleProfile.CreateOpenWorld("smith-a", true),
                AvatarShuffleProfile.CreateOpenWorld("smith-b", true), AvatarShuffleProfile.CreateOpenWorld("fixed", false) })
            {
                run.Runtime.Profile = profile;
                foreach (var (village, map, index, offsets, identities) in cases)
                {
                    var stock = rooms[(village, map)];
                    var working = new EVENT_VL(); working.CopyFrom(stock);
                    ToranDiscoveryRecruit.OpenCastleRequirements(village, map, working, stock);
                    var source = stock.eventDat[index]; var current = working.eventDat[index];
                    var expected = OpenMinimum(source.eventForm.ToArray());
                    for (int i = 0; i < offsets.Length; i++)
                        expected[offsets[i]] = checked((byte)profile.Assignments.Single(p => p.Value == identities[i]).Key);
                    if (!current.eventForm.SequenceEqual(expected) || !current.eventCom.SequenceEqual(source.eventCom) ||
                        !current.eventPut.SequenceEqual(source.eventPut))
                        throw new InvalidOperationException($"Wrong identity gate or changed grant in {village}:{map}:{index}.");
                }
                foreach (var (village, map, index) in new[] { ("vf3", 0, 5) })
                {
                    var stock = rooms[(village, map)];
                    var working = new EVENT_VL(); working.CopyFrom(stock);
                    ToranDiscoveryRecruit.OpenCastleRequirements(village, map, working, stock);
                    var source = stock.eventDat[index]; var current = working.eventDat[index];
                    if (!current.eventForm.SequenceEqual(source.eventForm.ToArray()) ||
                        !current.eventPut.SequenceEqual(OpenMinimum(source.eventPut.ToArray())))
                        throw new InvalidOperationException($"Unexpected membership or placement gate change in {village}:{map}:{index}.");
                }
            }
        }
        finally { ToranCampaign.Current = previous; }
        Console.WriteLine("Seven build-matched identity predicate branches including Meese membership, and Fuma placement checked with two shuffle seeds and original identities.");
    }
}
