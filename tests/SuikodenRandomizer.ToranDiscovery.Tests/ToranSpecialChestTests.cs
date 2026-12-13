using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

internal static class ToranSpecialChestTests
{
    internal static void Replay(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var previous = ToranCampaign.Current;
        try
        {
            var run = ToranCampaign.Current = new("extra-chests");
            var template = rooms[("vd2", 4)].eventDat[6].eventCom.ToArray();
            foreach (bool shuffled in new[] { false, true })
            {
                run.Runtime.TreasureProfile = shuffled ? TreasureShuffleProfile.Create("extra-chests") : null;
                var plan = run.Seals.Rewards(run.Runtime.TreasureProfile);
                foreach (var (village, map, index) in new[]
                {
                    ("vd2", 4, 5), ("vc3", 32, 1), ("ve2", 10, 0), ("ve2", 13, 0), ("vg2", 4, 0)
                })
                {
                    var stock = rooms[(village, map)];
                    var entry = stock.eventDat[index];
                    var original = entry.eventCom.ToArray();
                    var expected = (byte[])template.Clone();
                    expected[3] = checked((byte)(village == "vc3" ? plan.VaultReward :
                        plan.InventoryItem(S1TreasureCatalog.Chests.Single(c => c.FlagIndex == entry.eventPut[1] &&
                            c.FlagMask == entry.eventPut[2]))!.Value));
                    run.OpenWorld = true;
                    for (int visit = 0; visit < 2; visit++)
                    {
                        var copy = ToranPassageTests.Visit(village, map, stock).eventDat[index];
                        if (run.Runtime.Error != null || !copy.eventCom.SequenceEqual(expected) ||
                            copy.eventPut != entry.eventPut || copy.eventForm != entry.eventForm)
                            throw new InvalidOperationException($"Changed collection bit or missed the native chest flow in {village}/{map}.");
                    }
                    var modified = new EVENT_VL();
                    modified.CopyFrom(stock);
                    modified.eventDat[index].eventCom = new([253]);
                    if (ToranPassageTests.Visit(village, map, modified).eventDat[index].eventCom.Count != 1)
                        throw new InvalidOperationException("Rewrote a foreign chest script.");
                    run.OpenWorld = false;
                    if (!ToranPassageTests.Visit(village, map, stock).eventDat[index].eventCom.SequenceEqual(original))
                        throw new InvalidOperationException("Open World changed the original story reward.");
                }
            }
            Console.WriteLine("Verified the Vault, Blinking Mirror, Window Orb, Sound Orb and Illustrated War Scroll chests on repeated visits.");
            ReplayPayouts(run, rooms);
        }
        finally { ToranCampaign.Current = previous; }
    }

    private static void ReplayPayouts(ToranCampaign run, Dictionary<(string, int), EVENT_VL> rooms)
    {
        var seen = new HashSet<(string, int, bool)>();
        for (int i = -1; i < 48; i++)
        {
            var profile = run.Runtime.TreasureProfile = i < 0 ? null : TreasureShuffleProfile.Create("payout-" + i);
            foreach (var site in OpenWorldPayoutChest.All)
                foreach (string village in site.Village == "va2" ? new[] { "va2", "vz2" } : new[] { site.Village })
                {
                    var stock = rooms[(village, site.Map)];
                    int index = Enumerable.Range(0, stock.mapEventMax).Single(n => stock.eventDat[n] is
                    { flag1: 32, eventPut: { Count: 9 } put } && put[1] == site.FlagIndex && put[2] == site.FlagMask);
                    var original = stock.eventDat[index];
                    run.OpenWorld = false;
                    var story = ToranPassageTests.Visit(village, site.Map, stock).eventDat[index];
                    if (!story.eventCom.SequenceEqual(original.eventCom)) throw new InvalidOperationException("Story payout changed.");
                    run.OpenWorld = true;
                    var entry = ToranPassageTests.Visit(village, site.Map, stock).eventDat[index];
                    var script = entry.eventCom;
                    if (entry.eventPut != original.eventPut || entry.eventForm != original.eventForm ||
                        !script.SequenceEqual(ToranPassageTests.Visit(village, site.Map, stock).eventDat[index].eventCom))
                        throw new InvalidOperationException("Payout changed across visits or lost its collection conditions.");
                    if (profile == null)
                    {
                        if (!script.SequenceEqual(original.eventCom)) throw new InvalidOperationException("Disabled payout changed.");
                        continue;
                    }
                    bool xp = site.IsExperience(profile.Seed);
                    seen.Add((village, site.FlagIndex, xp));
                    if (xp ? !script.SequenceEqual(ToranPayoutScript.Experience) :
                        script.Count != 18 || !script.Take(7).SequenceEqual(new byte[] { 9, site.FlagIndex, site.FlagMask, 65, 116, 76, 3 }) ||
                        script[7] + 100 * script[8] + 10000 * script[9] != site.Reward(profile.Seed) ||
                        !script.Skip(10).SequenceEqual(new byte[] { 2, 12, 70, 253, 253, 253, 253, 253 }))
                        throw new InvalidOperationException($"Incorrect payout or receipt at {village}/{site.Map}/{index}.");
                    var modified = new EVENT_VL();
                    modified.CopyFrom(stock);
                    modified.eventDat[index].eventCom = new([253]);
                    if (ToranPassageTests.Visit(village, site.Map, modified).eventDat[index].eventCom.Count != 1)
                        throw new InvalidOperationException("Replaced a foreign payout script.");
                }
        }
        if (seen.Count != 20) throw new InvalidOperationException("Missing an XP or Potch layout.");
        Console.WriteLine("Verified Potch and XP in every payout room, including Qlon and both alternate layouts.");
    }
}
