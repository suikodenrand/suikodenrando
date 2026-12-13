using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Core.Treasure;

internal static class Program
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        catch (NotSupportedException) { return; }
        throw new InvalidOperationException("Invalid operation was accepted.");
    }

    private static int Main()
    {
        var tests = new (string Name, Action Run)[]
        {
            ("Reusable talisman plan is unique, deterministic, early and replaces ordinary consumables", () =>
            {
                foreach (int index in Enumerable.Range(0, 1000))
                {
                    string seed = "talisman-" + index;
                    foreach (var travel in new[] { SealTravel.Free, SealTravel.Progressive })
                    {
                        var old = new LiberationSealPlan(seed, false, travel);
                        var shops = new OpenWorldShopPlan(seed, variety: true, reusableTalisman: true);
                        foreach (var shop in OpenWorldShopPlan.OriginalShops())
                            foreach (bool shuffle in new[] { false, true })
                                Check(!shops.Stock(shop.Stock, shop.Index, shuffle, shuffle).Contains((byte)73), "Consumable survived on a shelf.");
                        foreach (bool shuffle in new[] { false, true })
                        {
                            byte[] drops = { 73, 5, 25, 10, 0, 0 };
                            new OpenWorldDropPlan(seed, true).Apply("test", drops, shuffle, false);
                            Check(drops[0] != 73 && drops[2] != 73 && drops[1] == 5 && drops[3] == 10, "Consumable survived or drop rate changed.");
                        }
                        var plan = new LiberationSealPlan(seed, false, travel, true);
                        var replay = new LiberationSealPlan(seed, false, travel, true);
                        Check(old.EscapeTalismanChest == null && old.Chests.SequenceEqual(plan.Chests), "Legacy placement changed.");
                        Check(plan.EscapeTalismanChest != null && plan.EscapeTalismanChest == replay.EscapeTalismanChest, "Placement is missing or unstable.");
                        foreach (var treasure in new TreasureShuffleProfile?[] { null, TreasureShuffleProfile.Create(seed) })
                        {
                            var rewards = plan.Rewards(treasure);
                            Check(S1TreasureCatalog.Chests.Count(c => rewards.PartyItems(c) == LiberationSealPlan.EscapeTalisman) == 1, "Not exactly one talisman.");
                            Check(S1TreasureCatalog.Chests.All(c => rewards.InventoryItem(c) != 73) && rewards.VaultReward != 73, "Consumable survived in reward pool.");
                        }
                    }
                }
            }),
            ("Wider talisman location uses independent seed stream and keeps legacy chests", () =>
            {
                foreach (var travel in new[] { SealTravel.Free, SealTravel.Progressive })
                {
                    int early = 0;
                    var locations = new HashSet<string>();
                    var areas = new HashSet<string>();
                    var boats = new Dictionary<string, int>();
                    var cores = new Dictionary<string, int>();
                    for (int index = 0; index < 10000; index++)
                    {
                        string seed = "talisman-v2-" + index;
                        var old = new LiberationSealPlan(seed, false, travel, true, true);
                        var plan = new LiberationSealPlan(seed, false, travel, true, true, true);
                        var restored = new LiberationSealPlan(seed, false, travel, true, true, EscapeTalismanState.Parse("talisman-v2:none").WidePlacement);
                        var chest = plan.EscapeTalismanChest!;
                        Check(old.EscapeTalismanChest!.AreaName is "Mt. Seifu" or "Mt. Tigerwolf" &&
                            old.EscapeTalismanChest == new LiberationSealPlan(seed, false, travel, true, true, EscapeTalismanState.Parse("talisman-v1:none").WidePlacement).EscapeTalismanChest,
                            "Legacy talisman moved.");
                        Check(chest == restored.EscapeTalismanChest && LiberationSealPlan.EligibleChests.Contains(chest) &&
                            old.Chests.SequenceEqual(plan.Chests) &&
                            old.FortressSeal == plan.FortressSeal && old.CourierChest == plan.CourierChest &&
                            chest != LiberationSealPlan.ExtraChest(seed) && !plan.TravelKeys.Values.Contains(chest) &&
                            !plan.Chests.Any(c => c.Bank == chest.FlagIndex && c.Mask == chest.FlagMask),
                            "Talisman placement changed another seed roll or collided.");
                        Check(S1TreasureCatalog.Chests.Count(c => plan.Rewards(null).PartyItems(c) == LiberationSealPlan.EscapeTalisman) == 1, "Wrong talisman count.");
                        if (travel == SealTravel.Progressive)
                        {
                            var boat = plan.TravelKeys[SealJourney.Boat];
                            var core = plan.TravelKeys[SealJourney.Flight];
                            Check(plan.TravelKeys[SealJourney.Pass] == old.TravelKeys[SealJourney.Pass] &&
                                old.TravelKeys[SealJourney.Boat].AreaName == "Great Forest" &&
                                old.TravelKeys[SealJourney.Flight].AreaName == "Toran Lake Castle" &&
                                plan.TravelKeys.SequenceEqual(restored.TravelKeys) &&
                                plan.TravelKeys.Values.Distinct().Count() == 3 &&
                                SealJourney.WideBoatCandidate(boat) && SealJourney.WideCoreCandidate(core), "Travel placement or dependency drift.");
                            foreach (var key in plan.TravelKeys.Values)
                                Check(!plan.Chests.Any(c => c.Bank == key.FlagIndex && c.Mask == key.FlagMask) &&
                                    key != LiberationSealPlan.ExtraChest(seed), "Travel key collision.");
                            var boatHint = SealJourney.Conversation(SealJourney.Boat, boat, false);
                            var windHint = SealJourney.Conversation(SealJourney.Flight, core, false);
                            Check(boatHint != windHint && !boatHint.Contains(SealJourney.Boat) && !windHint.Contains(SealJourney.Flight),
                                "Travel clues are identical or reveal an item by name.");
                            if (SealJourney.WideBoatCandidate(core))
                                Check(windHint.Contains("wind") || windHint.Contains("gust"), "A walking-route core lost its wind clue.");
                            boats[boat.AreaName] = boats.GetValueOrDefault(boat.AreaName) + 1;
                            cores[core.AreaName] = cores.GetValueOrDefault(core.AreaName) + 1;
                        }
                        else Check(plan.TravelKeys.Count == 0 && old.TravelKeys.Count == 0, "Free travel gained keys.");
                        if (chest.AreaName is "Mt. Seifu" or "Mt. Tigerwolf") early++;
                        areas.Add(chest.AreaName);
                        locations.Add(chest.LocationId);
                    }
                    if (travel == SealTravel.Progressive)
                    {
                        Check(boats.Count == 4 && cores.Count == 7, "Failed to reach every reviewed new area.");
                        Console.WriteLine("Boat License: " + string.Join(", ", boats.OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Value}")));
                        Console.WriteLine("Wind Rune Core: " + string.Join(", ", cores.OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Value}")));
                    }
                    Check(early > 0 && early < 5000 && areas.Count > 10, "Placement did not spread over the journey.");
                    Console.WriteLine($"{travel}: {early}/10000 starter trail, {10000-early}/10000 elsewhere; {locations.Count} locations in {areas.Count} areas.");
                }
            }),
            ("Catalog contains exactly 136 ordinary chest flags and 132 shuffle locations", () =>
            {
                Check(S1TreasureCatalog.Chests.Count == 136, "Wrong ordinary chest count.");
                Check(S1TreasureCatalog.Chests.Count(chest => chest.IsShuffleEligible) == 132, "Wrong shuffle pool.");
                Check(S1TreasureCatalog.Chests.Select(chest => chest.LocationId).Distinct().Count() == 136, "Alias duplicated a location.");
                Check(S1TreasureCatalog.Chests.All(chest => S1TreasureCatalog.TryGetChest(chest.FlagIndex, chest.FlagMask, out var found)
                    && ReferenceEquals(found, chest)), "Flag lookup lost a chest.");
            }),
            ("Catalog digest matches the independently serialized original corpus", () =>
            {
                Check(S1TreasureCatalog.CatalogDigest == "a28907f68d22a9419c2240f5fcb6a5e4d7873e5a792f5c472121019bc64488e2", "Catalog reward or script drifted.");
            }),
            ("Rockland map aliases share one location and money and special flags stay outside the catalog", () =>
            {
                Check(S1TreasureCatalog.TryGetChest(172, 0x10, out var rockland)
                    && rockland.LocationId == "s1:tmp-event:172:10" && rockland.OriginalItemId == 25, "Rockland alias flag changed.");
                Check(!S1TreasureCatalog.TryGetChest(16, 0x20, out _) && !S1TreasureCatalog.TryGetChest(170, 0x10, out _)
                    && !S1TreasureCatalog.TryGetChest(184, 0x04, out _), "Money or custom reward entered normal pool.");
            }),
            ("Whole-script guard requires the original bytes and exact item operand cursor", () =>
            {
                foreach (var chest in S1TreasureCatalog.Chests)
                {
                    byte[] bytes = chest.Script.ToArray();
                    Check(chest.MatchesOriginalScript(bytes, chest.ItemOperandOffset), "Original script rejected.");
                    Check(!chest.MatchesOriginalScript(bytes, chest.ItemOperandOffset - 1), "Opcode cursor accepted as operand.");
                    Check(!chest.MatchesOriginalScript(bytes.AsSpan(1), chest.ItemOperandOffset), "Truncated script accepted.");
                    bytes[^1] ^= 1;
                    Check(!chest.MatchesOriginalScript(bytes, chest.ItemOperandOffset), "Changed suffix accepted.");
                    bytes = chest.Script.ToArray();
                    bytes[chest.ItemOperandOffset] ^= 1;
                    Check(!chest.MatchesOriginalScript(bytes, chest.ItemOperandOffset), "Already edited item accepted.");
                }
            }),
            ("Seed shuffle matches an independent Python golden mapping", () =>
            {
                var profile = TreasureShuffleProfile.Create("Agilen-080");
                Check(profile.Fingerprint == "aaed73dbc36b595ab52097608fe564fdd0b6d7902b192e21ff6ef961ebec6d40", "Algorithm or profile serialization changed.");
                int[] first = S1TreasureCatalog.Chests.Take(12).Select(chest => profile.Assignments[chest.LocationId]).ToArray();
                Check(first.SequenceEqual(new[] {73,91,57,17,144,37,146,46,104,105,25,110}), "Cross-language reward fixture differs.");
            }),
            ("A thousand seeds preserve reward multiplicity and protected recruitment and travel items", () =>
            {
                int[] pool = S1TreasureCatalog.Chests.Select(chest => chest.OriginalItemId).OrderBy(id => id).ToArray();
                foreach (int index in Enumerable.Range(0, 1000))
                {
                    var profile = TreasureShuffleProfile.Create("treasure-" + index);
                    Check(profile.Assignments.Count == 136 && profile.Assignments.Values.OrderBy(id => id).SequenceEqual(pool), "Reward pool changed.");
                    foreach (var chest in S1TreasureCatalog.Chests.Where(chest => !chest.IsShuffleEligible))
                        Check(profile.Assignments[chest.LocationId] == chest.OriginalItemId, "Protected reward moved.");
                }
            }),
            ("Same seed reproduces a mapping and different seeds vary eligible rewards", () =>
            {
                var a = TreasureShuffleProfile.Create("repeat");
                var b = TreasureShuffleProfile.Create("repeat");
                var c = TreasureShuffleProfile.Create("different");
                Check(a.Fingerprint == b.Fingerprint && a.Assignments.SequenceEqual(b.Assignments), "Seed changed on replay.");
                Check(a.Fingerprint != c.Fingerprint && a.Assignments.Any(pair => c.Assignments[pair.Key] != pair.Value), "Different seeds collapsed.");
                Check(!a.TryGetReward("unknown", out _), "Unknown chest resolved.");
            }),
            ("Seed whitespace and Unicode normalize and malformed seeds are rejected", () =>
            {
                Check(TreasureShuffleProfile.Create(" seed ").Fingerprint == TreasureShuffleProfile.Create("seed").Fingerprint, "Whitespace differs.");
                Check(TreasureShuffleProfile.Create("e\u0301").Fingerprint == TreasureShuffleProfile.Create("é").Fingerprint, "Unicode differs.");
                foreach (string seed in new[] {"", " ", new string('a',129), "bad\nseed", "bad\0seed"})
                    Reject(() => TreasureShuffleProfile.Create(seed));
                Reject(() => TreasureShuffleProfile.Create(null!));
            }),
            ("Catalog scripts and reward assignments are immutable", () =>
            {
                var chest = S1TreasureCatalog.Chests[0];
                var profile = TreasureShuffleProfile.Create("immutable");
                Reject(() => ((IList<TreasureChest>)S1TreasureCatalog.Chests)[0] = S1TreasureCatalog.Chests[1]);
                Reject(() => ((IList<byte>)chest.Script)[0] = 0);
                Reject(() => ((IDictionary<string, int>)profile.Assignments)[chest.LocationId] = 0);
            }),
            ("Invalid flag indices cannot collide with a real collection bit", () =>
            {
                foreach (int index in new[] {-1,240,int.MinValue,int.MaxValue,170 + (1 << 24)})
                    Check(!S1TreasureCatalog.TryGetChest(index, 1, out _), "Invalid flag index aliased a chest.");
                Check(!S1TreasureCatalog.TryGetChest(170,0,out _) && !S1TreasureCatalog.TryGetChest(170,3,out _), "Non-single bit resolved.");
            }),
            ("Treasure creation cannot change character-shuffle mapping", () =>
            {
                var before = AvatarShuffleProfile.Create("Agilen-080");
                TreasureShuffleProfile.Create("Agilen-080");
                var after = AvatarShuffleProfile.Create("Agilen-080");
                Check(before.Fingerprint == after.Fingerprint
                    && before.Fingerprint == "27d283e70e6bfb8ec2143e68d79e56fe19f5f7b8178c3ff1ee1356ca744acac4", "Character shuffle changed.");
            })
        };

        foreach (var test in tests)
        {
            try { test.Run(); Console.WriteLine("PASS " + test.Name); }
            catch (Exception error) { Console.Error.WriteLine("FAIL " + test.Name + " " + error); return 1; }
        }
        Console.WriteLine(tests.Length + " treasure checks passed.");
        return 0;
    }
}
