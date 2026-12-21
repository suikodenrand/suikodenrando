using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;

internal static class Program
{
    private const int CheckCount = 10;
    private const int FirstInnerChest = 5;
    private const int FirstMountainChest = 8;

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }

    private static void ExpectInvalid(Action operation, string detail)
    {
        try { operation(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(detail);
    }

    private static void Main(string[] args)
    {
        if (args is ["--export-travel", var corpus, var output])
        {
            ToranPassageTests.ReplayCorpus(corpus, output);
            return;
        }
        var layouts = new HashSet<int>();
        for (int i = 0; i < 512; i++)
        {
            string seed = "discovery-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var plan = ToranDiscoveryPlan.Create(seed);
            VerifyLayout(plan, seed, layouts);
        }
        VerifyLayout(ToranDiscoveryPlan.Create("Ãƒâ€œlÃƒÂ­na \"Toran\""), "Ãƒâ€œlÃƒÂ­na \"Toran\"", layouts);
        Require(layouts.Count == 3, "Sample missed a legacy airship construction site.");
        VerifyStoryRules();
        VerifyStartingAirship();
        VerifyLegacyBuilders();
        VerifySaves();
        VerifyJourney();
        ToranFieldMusicTests.Run();
        ToranFlightRoutesTests.Run();
        ToranFlightBorderTests.Run();
        ToranFieldDrawTests.Run();
        ToranAirshipPoseTests.Run();
        ToranAirshipBerthsTests.Run();
        ToranLandingTerrainTests.Run();
        ToranPassageTests.Run();
        ToranSealTests.Run();
        ToranPiratesFortressTests.Run();
        ToranDialogueInputTests.Run();
        ToranArrowPickupTests.Run();
        ToranFinaleTests.Run();
        ToranGuardianWipeTests.Run();
        ToranOriginalBossTests.Run();
        ToranRecruitMeetingTests.Run();
        ToranAutomaticRecruitTests.Run();
        ToranIslandTests.CheckArrival();
        ToranForestEntranceTests.Run();
        if (args is ["--travel-corpus", var path]) ToranPassageTests.ReplayCorpus(path);
        ToranAirshipInputTests.Run();
        Console.WriteLine($"Toran discovery: 513 deterministic seeds, {layouts.Count} legacy airship sites, open routes, saves, overworld flight, landing sites and hull presentation passed.");
    }

    private static void VerifyStoryRules()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sod-story-settings-" + Guid.NewGuid().ToString("N"));
        const string identity = "snapshot", fingerprint = "permutation", seed = "two companions";
        var settings = new StoryRandomizerRules(StoryRandomizerRules.FeatureKeys.Aggregate(OpenWorldFeatures.None,
            (flags, key) => flags | key.Feature), true, 4, 2, true);
        try
        {
            Require(ReferenceEquals(StoryRandomizerRules.Load(folder, identity, fingerprint, seed), StoryRandomizerRules.Original),
                "An old campaign inherited launcher changes.");
            StoryRandomizerRules.Original.Store(folder, identity, fingerprint, seed);
            Require(!Directory.Exists(folder), "No-op configuration produced a sidecar.");
            System.Threading.Tasks.Parallel.For(0, 8, _ => settings.Store(folder, identity, fingerprint, seed));
            var restored = StoryRandomizerRules.Load(folder, identity, fingerprint, seed);
            Require(restored.Options.Features == settings.Options.Features && restored.Options.ExperienceMultiplier == 4 &&
                restored.Options.PotchMultiplier == 2 && restored.ShuffleChests && !restored.Options.LevelOneStart &&
                restored.Options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke && restored.Options.EnemyDifficulty is null,
                "Reload changed ordinary campaign rules.");
            Require(restored.ForParty(false).Options.RecruitmentMode != OpenWorldRecruitmentMode.Nuzlocke &&
                restored.ForParty(false).Options.Features == restored.Options.Features, "Roster filtering changed unrelated options.");
            ExpectInvalid(() => StoryRandomizerRules.Original.Store(folder, identity, fingerprint, seed), "A different run replaced the saved rules.");
            ExpectInvalid(() => StoryRandomizerRules.Load(folder, identity, fingerprint, "other"), "A different campaign read the saved rules.");

            if (OperatingSystem.IsWindows())
            {
                // Hold delete access on a disposable file, as a winning atomic
                // rename can do when another writer checks the published record.
                const string publishing = "concurrent-publication";
                settings.Store(folder, publishing, fingerprint, seed);
                using var publishingHandle = new FileStream(StoryRandomizerRules.BindingPath(folder, publishing),
                    FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.DeleteOnClose);
                settings.Store(folder, publishing, fingerprint, seed);
                Require(StoryRandomizerRules.Load(folder, publishing, fingerprint, seed).Options.Features == settings.Options.Features,
                    "An identical concurrent save could not confirm the published settings.");
                ExpectInvalid(() => StoryRandomizerRules.Original.Store(folder, publishing, fingerprint, seed),
                    "A conflicting save replaced settings during publication.");
            }

            const string expanded = "shuffle-expanded";
            var enemy = new EncounterDifficulty(true, new(1, 55), new(65, 190), new(-8, 6), new(-20, 35));
            var extended = new StoryRandomizerRules(settings.Options.Features, true, 4, 2, true, enemy, EncounterDifficulty.StoryBosses);
            System.Threading.Tasks.Parallel.For(0, 8, _ => extended.Store(folder, expanded, fingerprint, seed));
            var newer = StoryRandomizerRules.Load(folder, expanded, fingerprint, seed);
            Require(newer.PermanentLosses && newer.Options.EnemyDifficulty?.Serialize() == enemy.Serialize() &&
                newer.Options.BossDifficulty?.Serialize() == EncounterDifficulty.StoryBosses.Serialize() &&
                newer.ForParty(false).Options.EnemyDifficulty?.Adaptive == true &&
                newer.ForParty(false, false).Options.EnemyDifficulty is null,
                "New campaign difficulty or mode admission did not round-trip.");
            ExpectInvalid(() => extended.Store(folder, identity, fingerprint, seed), "Expanded rules replaced a legacy binding.");
            ExpectInvalid(() => settings.Store(folder, expanded, fingerprint, seed), "Legacy rules replaced expanded rules.");
            var path = StoryRandomizerRules.BindingPath(folder, expanded);
            string saved = File.ReadAllText(path);
            Require(saved.StartsWith("story-rules-v2\n", StringComparison.Ordinal), "Expanded rules did not use their own schema.");
            File.WriteAllText(path, saved.Replace(enemy.Serialize(), "1,55,1,65,190,-8,6,-20,35", StringComparison.Ordinal));
            ExpectInvalid(() => StoryRandomizerRules.Load(folder, expanded, fingerprint, seed), "An inverted saved difficulty range was accepted.");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void VerifyLayout(ToranDiscoveryPlan plan, string seed, HashSet<int> layouts)
    {
        var repeat = ToranDiscoveryPlan.Create(seed);
        int core = Enumerable.Range(0, CheckCount).Single(i => plan.HasLegacyCore(1 << i));
        Require(core is >= FirstInnerChest and < FirstMountainChest && repeat.HasLegacyCore(1 << core) &&
            !plan.HasLegacyCore(0), seed + ": legacy construction site changed.");
        layouts.Add(core);
        foreach (int i in Enumerable.Range(0, CheckCount))
            Require(ToranDiscoveryPlan.Has(1 << i, i) && !ToranDiscoveryPlan.Has(0, i), "Lost a saved visit bit.");
    }

    private static void VerifyStartingAirship()
    {
        var berth = ToranAirshipBerths.Gregminster;
        Require(berth == new ToranAirshipBerth(0, 58, 41) && ToranLandingTerrain.IsOpenAt(0, berth.X, berth.Y),
            "Starting airship is not on open ground outside the south gate.");
        Require(ToranAirshipBerths.Nearby(0, berth.X, berth.Y, 1)?.Name == "Gregminster", "Starting airship is not beside Gregminster’s exit.");
    }

    private static void VerifyLegacyBuilders()
    {
        for (int i = 0; i < 32; i++)
        {
            string seed = $"shipyard-{i}";
            var profile = AvatarShuffleProfile.CreateToranDiscovery(seed);
            Require(profile.ProfileId == AvatarShuffleProfile.ToranDiscoveryProfileId && !profile.IncludesTir,
                "Shipwright campaign has the wrong shuffle identity.");
            Require(profile.GetDonor(20) == 20 && profile.GetDonor(67) == 67, "Gen or Kamandol lost his canonical identity.");
            Require(profile.RoleIds.Select(profile.GetDonor).Distinct().Count() == profile.RoleIds.Count,
                "Protected shipwrights duplicated another recruit.");
            Require(profile.Fingerprint == AvatarShuffleProfile.CreateToranDiscovery(seed).Fingerprint &&
                profile.Fingerprint != AvatarShuffleProfile.Create(seed).Fingerprint,
                "Shipwright shuffle fingerprints do not distinguish the two campaign types.");
            var campaign = AvatarShuffleCampaignState.CreateNew(profile);
            Require(campaign.ApplyNewGame(() => true), "Could not initialize a shipwright profile.");
            string save = new('a', 64), build = new('b', 64);
            var snapshot = campaign.Capture(save, build);
            var restored = AvatarShuffleCampaignState.Restore(snapshot, save, build);
            Require(restored.IsInitialized && restored.Profile?.Fingerprint == profile.Fingerprint &&
                restored.Profile.GetDonor(20) == 20 && restored.Profile.GetDonor(67) == 67,
                "A restored discovery save lost the original shipwrights.");
        }
    }

    private static void VerifyFlightSaves(ToranDiscoveryPlan plan, string root, string fingerprint, ToranAirshipBerth yard)
    {
        Require(plan.Load(root, "airborne", fingerprint, out _, out _, out var legacyPosition) is { Flying: true }
            && legacyPosition is null, "An old in-flight save invented an independent world position.");
        Require(!ToranFlightWorld.UseContinuousMap(AirshipMap.Original, legacyPosition) &&
            ToranFlightWorld.UseContinuousMap(OpenWorldOptions.DefaultFlightMap, legacyPosition),
            "A regional save must respect explicit Original and otherwise default to Continuous.");
        foreach (var travel in new[] { SealTravel.Progressive, SealTravel.Free })
        {
            foreach (var map in new[] { AirshipMap.Original, AirshipMap.Continuous })
            {
                string slot = $"flight-{travel}-{map}";
                (int X, int Y)? ocean = map == AirshipMap.Continuous ? (0, 0) : null;
                plan.Store(root, slot, fingerprint, 1, false, true, yard, 4, false, ocean, travel: travel);
                Require(plan.Load(root, slot, fingerprint, out int seals, out _, out var position, out _, out var restoredTravel)
                    == (1, false, true, yard) && seals == 4 && restoredTravel == travel && position == ocean,
                    "The flight map changed travel rules, progress or coordinates.");
                Require(ToranFlightWorld.UseContinuousMap(AirshipMap.Original, position) == ocean.HasValue &&
                    ToranFlightWorld.UseContinuousMap(AirshipMap.Continuous, position),
                    "Switching maps discarded an airborne save over the ocean.");
                plan.Store(root, slot + "-landed", fingerprint, 1, false, false, yard, 4, false, travel: travel);
                Require(plan.Load(root, slot + "-landed", fingerprint, out _, out _, out var landed) is { Flying: false }
                    && !ToranFlightWorld.UseContinuousMap(AirshipMap.Original, landed),
                    "The next takeoff did not return to the original overworld.");
            }
        }
        foreach (bool original in new[] { true, false })
        {
            foreach (var position in new[] { (0, 0), (409, 326), (0, 326), (409, 0), (225, 188) })
            {
                string slot = $"world-{original}-{position.Item1}-{position.Item2}";
                plan.Store(root, slot, fingerprint, 1, false, true, yard, 4, original, position);
                plan.Store(root, slot, fingerprint, 1, false, true, yard, 4, original, position);
                Require(plan.Load(root, slot, fingerprint, out int seals, out bool chestLayout, out var point)
                    == (1, false, true, yard) && point == position && seals == 4 && original == chestLayout,
                    "A world flight lost its position, last berth, checks or seal layout.");
                ExpectInvalid(() => plan.Store(root, slot, fingerprint, 1, false, true, yard, 4, original, (1, 1)),
                    "A second position claimed the same save identity.");
                ExpectInvalid(() => plan.Store(root, slot, fingerprint, 1, false, true, yard, 4, original),
                    "A repeated save discarded the current world position.");
            }
        }
        foreach (var invalid in new[] { (410, 0), (0, 327), (0, -1), (-1, 0) })
            ExpectInvalid(() => plan.Store(root, "bad-world", fingerprint, 0, false, true, yard, flightPosition: invalid),
                "An out-of-bounds flight position could be saved.");
        ExpectInvalid(() => plan.Store(root, "bad-world", fingerprint, 0, false, false, yard, flightPosition: (0, 0)),
            "A landed save retained in-flight coordinates.");
        string[] record = File.ReadAllLines(Path.Combine(root, "world-False-0-0.txt"));
        foreach (var (field, value) in new[] { (4, "landed"), (7, "unknown"), (8, "0,327"), (8, "0,"), (8, "0,0,0") })
        {
            var broken = record.ToArray();
            broken[field] = value;
            File.WriteAllLines(Path.Combine(root, "bad-world.txt"), broken);
            ExpectInvalid(() => plan.Load(root, "bad-world", fingerprint), "Accepted invalid world flight data.");
        }
    }

    private static void VerifyLiberationSaves(string root, ToranDiscoveryPlan plan, string fingerprint)
    {
        const string seed = "save-test", slot = "gsd1/Data0", identity = "release-run";
        plan.Store(root, identity, fingerprint, 0, false, liberation: true);
        Require(plan.Load(root, identity, fingerprint, out _, out _, out _, out bool liberation) is not null && liberation,
            "Lost the Liberation mode marker.");
        ExpectInvalid(() => plan.Store(root, identity, fingerprint, 0, false), "Seven Seals silently replaced a Liberation save.");
        plan.Store(root, "flight-lib", fingerprint, 0, true, true, flightPosition: (409, 326), liberation: true);
        Require(plan.Load(root, "flight-lib", fingerprint, out _, out _, out var point, out bool flightMode)?.Flying == true
            && point == (409, 326) && flightMode, "Lost the Liberation airship position.");

        var data = StarsOfDestiny.Liberation.LiberationGenerator.Create(seed, "toran", "start");
        var previous = StarsOfDestiny.Liberation.LiberationGenerator.FromVersion(
            StarsOfDestiny.Liberation.LiberationGenerator.LegacyVersion, seed, "toran", "start");
        var oldRun = new StarsOfDestiny.Liberation.Session(previous, "r33");
        oldRun.Complete("plans", StarsOfDestiny.Liberation.Outcome.Success);
        ToranLiberationBinding.Store(root, slot, "legacy", identity, oldRun);
        var loaded = ToranLiberationBinding.Load(root, slot, "legacy", identity, seed);
        Require(loaded.Has("plans") && loaded.Data.Fingerprint == previous.Fingerprint &&
            loaded.Data.Chests.Length == 20, "Previous Liberation saves must retain their locations and flags.");
        var session = new StarsOfDestiny.Liberation.Session(data, "test-campaign");
        ToranLiberationBinding.Store(root, slot, "before", identity, session);
        var chest = data.Chests.First(c => session.IsAvailable(c.ObjectiveId));
        var ticket = session.BeginChest(chest.AssetName, chest.MapIndex, chest.EventIndex, chest.ItemId, chest.CommandSha256);
        Require(ticket is not null, "Failed to prepare test chest.");
        bool refused = false;
        try { ToranLiberationBinding.Store(root, slot, "pending", identity, session); }
        catch (InvalidOperationException) { refused = true; }
        Require(refused, "Published a partial key award.");
        var key = session.FinishChest(ticket!, StarsOfDestiny.Liberation.Outcome.Success).AwardedKey;
        Require(key is not null, "Expected a permanent key.");
        ToranLiberationBinding.Store(root, slot, "after", identity, session);
        ToranLiberationBinding.Store(root, slot, "after", identity, session);
        var saved = ToranLiberationBinding.Load(root, slot, "after", identity, seed);
        Require(saved.Has(key!) && saved.Data.Start == "toran" && saved.AirshipAvailable && saved.CampaignId == session.CampaignId,
            "A restored Liberation run lost its key, campaign ID or settings.");
        Require(!ToranLiberationBinding.Load(root, slot, "before", identity, seed).Has(key!), "New key contaminated the previous revision.");
        ExpectInvalid(() => ToranLiberationBinding.Load(root, slot, "after", identity, "other"), "Admitted the wrong seed.");
        ExpectInvalid(() => ToranLiberationBinding.Load(root, "Data1", "after", identity, seed), "Admitted the wrong slot.");
        ExpectInvalid(() => ToranLiberationBinding.Load(root, slot, "changed", identity, seed), "Admitted the wrong revision.");
        ExpectInvalid(() => ToranLiberationBinding.Store(root, slot, "before", identity, session), "Overwrote an older native pair.");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "liberation-v1")))
        {
            byte[] bytes = File.ReadAllBytes(file);
            bytes[^1] ^= 1;
            File.WriteAllBytes(file, bytes);
        }
        ExpectInvalid(() => ToranLiberationBinding.Load(root, slot, "after", identity, seed), "Accepted a corrupt key ledger.");
    }

    private static void VerifyJourney()
    {
        int near = 0, far = 0;
        for (int i = 0; i < 512; i++)
        {
            string seed = "journey-" + i;
            var plan = new LiberationSealPlan(seed, false, SealTravel.Progressive);
            var free = new LiberationSealPlan(seed, false, SealTravel.Free);
            Require(free.TravelKeys.Count == 0 && free.Guarded && plan.Guarded && plan.Chests.SequenceEqual(free.Chests),
                "The travel switch moved the seals or removed guardians.");
            var keys = plan.TravelKeys;
            Require(keys.Count == 3 && keys[SealJourney.Pass].AreaName is "Mt. Seifu" or "Mt. Tigerwolf" &&
                keys[SealJourney.Boat].AreaName == "Great Forest" && keys[SealJourney.Flight].AreaName == "Toran Lake Castle",
                "A travel key was behind its own gate.");
            var rewards = plan.Rewards(SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create(seed));
            Require(keys.All(k => rewards.PartyItems(k.Value) == k.Key && rewards.InventoryItem(k.Value) == null),
                "Travel rewards collided with a seal or keepsake.");
            var keepers = ToranWorldSites.PlanKeepers(seed);
            var rooms = plan.Chests.Select(s => LiberationSealPlan.EligibleChests.Single(c =>
                c.FlagIndex == s.Bank && c.FlagMask == s.Mask).AreaName).ToArray();
            if (keepers.All(k => k.Village[1] is 'a' or 'b' or 'c' or 'd' or 'e') &&
                rooms.All(r => r is "Mt. Seifu" or "Mt. Tigerwolf" or "Great Forest" or "Magician's Island" or "Kouan"
                    or "Toran Lake Castle" or "Dwarf Trail" or "Pannu Yakuta" or "Scarleticia" or "Soniere" or "Qlon")) near++;
            if (rooms.Any(r => r == "Moravia")) far++;
        }
        Require(near > 0 && far > 0, "No grounded route or no remote goal found.");
        Require(SealJourney.Required(2, 0, 1, wide: true) == SealJourney.Pass &&
            SealJourney.Required(2, 0, 1) == SealJourney.Boat &&
            SealJourney.Required(3, 5, 0, wide: true) == SealJourney.Pass &&
            SealJourney.Required(3, 4, 0, wide: true) == SealJourney.Boat &&
            SealJourney.Required(2, 5, 0, wide: true) == SealJourney.Boat &&
            SealJourney.Required(7, 0, 0, wide: true) == SealJourney.Flight &&
            SealJourney.FieldTransferRequired("vb6", 6, 2, 59, 38, true) == SealJourney.Pass &&
            SealJourney.FieldTransferRequired("vb4", 0, 3, 129, 54, true) == SealJourney.Pass &&
            SealJourney.FieldTransferRequired("vd7", 0, 3, 79, 25, true) == SealJourney.Pass &&
            SealJourney.FieldTransferRequired("vb4", 0, 3, 129, 54, false) == SealJourney.Boat &&
            SealJourney.FieldTransferRequired("vb4", 1, 3, 129, 54, true) == SealJourney.Boat &&
            SealJourney.FieldTransferRequired("vb6", 6, 2, 59, 39, true) == SealJourney.Boat,
            "Wide travel changed a non-corridor or legacy gate.");
        Require(SealJourney.Required(0, 5, 2) == SealJourney.Pass && SealJourney.Required(1, 5, 3) == SealJourney.Pass &&
            SealJourney.Required(1, 4) == SealJourney.Boat && SealJourney.Required(7, 0) == SealJourney.Flight &&
            SealJourney.Required(0, 0) == null && SealJourney.Blocked(SealJourney.Flight, true, true, false) == SealJourney.Flight &&
            SealJourney.Blocked(SealJourney.Boat, true, true, false) == null, "Journey gates changed.");
        Console.WriteLine($"Journey checks passed on 512 seeds, including {near} with all seven locations in the local test pool and {far} with a Moravia chest.");
    }

    private static void VerifySaves()
    {
        var plan = ToranDiscoveryPlan.Create("save-test");
        string root = Path.Combine(AppContext.BaseDirectory, "save-check-" + Guid.NewGuid().ToString("N"));
        const string fingerprint = "test-profile";
        try
        {
            Require(plan.Load(root, "first", fingerprint) is null, "Absent snapshot was not treated as missing.");
            VerifyLiberationSaves(root, plan, fingerprint);
            var western = EscapeEntrance.Observe(null, EscapeRegion.Forest, 1, 5, 1, 3, 30, true)!;
            var eastern = EscapeEntrance.Observe(null, EscapeRegion.Forest, 2, 6, 6, 44, 23, true)!;
            Require(western != eastern && EscapeEntrance.Observe(western, EscapeRegion.Forest, 1, 5, 4, 3, 36, true) == western,
                "A later forest floor replaced the true entrance.");
            Require(EscapeEntrance.Observe(eastern, EscapeRegion.Forest, 1, 5, 2, 44, 20, true) == eastern,
                "The eastern forest entrance was lost across aliases.");
            foreach (var entry in new[] { western, eastern,
                new EscapeEntrance(EscapeRegion.Seifu, 0, 6, 0, 32, 59),
                new EscapeEntrance(EscapeRegion.Toran, 1, 4, 0, 16, 43),
                new EscapeEntrance(EscapeRegion.Qlon, 4, 1, 3, 27, 28),
                new EscapeEntrance(EscapeRegion.Tigerwolf, 0, 8, 9, 23, 59) })
            {
                var state = new EscapeTalismanState(entry);
                Require(state.Target(false, entry.Region) == null && state.Target(true, EscapeRegion.None) == null,
                    "An undiscovered talisman or town was accepted.");
                Require(state.Target(true, entry.Region) == entry && state.Target(true, entry.Region) == entry,
                    "Use consumed or changed the entrance.");
                Require(EscapeTalismanState.Parse(state.ToString()) == state, "Saved entrance failed roundtrip.");
                Require(entry.Transfer(entry.Area, entry.Village).SequenceEqual(new byte[] { 3, entry.Map, entry.X, entry.Y, 253 }),
                    "Incorrect native same-village entrance.");
            }
            Require(EscapeEntrance.RegionOf("vb6", 0) == EscapeRegion.None && EscapeEntrance.RegionOf("vb3", 2) == EscapeRegion.None &&
                EscapeEntrance.RegionOf("va1", 0) == EscapeRegion.None && EscapeEntrance.RegionOf("ve2", 1) == EscapeRegion.None,
                "Town or inn was treated as a dungeon.");
            Require(EscapeEntrance.RegionOf("vf1", 10) == EscapeRegion.DragonsDen && EscapeEntrance.RegionOf("vc1", 10) == EscapeRegion.DwarfTrail &&
                EscapeEntrance.RegionOf("ve3", 23) == EscapeRegion.Neclord, "Dungeon region mapping is incomplete.");
            Require(eastern.Transfer(1, 5).SequenceEqual(new byte[] { 3, 250, 2, 6, 6, 44, 23, 253 }),
                "Cross-village escape did not preserve the true entrance.");
            Require(EscapeEntrance.Observe(null, EscapeRegion.Forest, 1, 5, 4, 3, 36, false) == null, "Loading invented a new entrance.");
            foreach (var (asset, area, village, map, expected) in new (string, byte, byte, byte, EscapeRegion)[]
            {
                ("va4", 0, 3, 0, EscapeRegion.Island), ("va7", 11, 5, 0, EscapeRegion.Seifu),
                ("va8", 0, 8, 9, EscapeRegion.Tigerwolf), ("vb5", 9, 4, 0, EscapeRegion.Toran),
                ("vb5g", 1, 48, 1, EscapeRegion.Toran), ("vc1", 2, 7, 10, EscapeRegion.DwarfTrail),
                ("vc3", 2, 2, 0, EscapeRegion.Vault), ("vc6", 2, 5, 0, EscapeRegion.Pannu),
                ("vd5", 3, 3, 0, EscapeRegion.Soniere), ("vd6", 3, 4, 0, EscapeRegion.Scarleticia),
                ("ve2", 4, 1, 3, EscapeRegion.Qlon), ("ve6", 4, 5, 0, EscapeRegion.Neclord),
                ("ve3", 4, 2, 1, EscapeRegion.Neclord), ("vf1", 5, 0, 10, EscapeRegion.DragonsDen),
                ("vf2", 5, 1, 0, EscapeRegion.SeekValley), ("vg2", 6, 1, 0, EscapeRegion.Kalekka),
                ("vh1", 7, 0, 0, EscapeRegion.Moravia), ("vs2", 9, 0, 0, EscapeRegion.Shasarazade),
                ("vs1", 9, 49, 1, EscapeRegion.Shasarazade), ("vb3", 1, 2, 20, EscapeRegion.Lepant),
                ("vb8", 9, 3, 0, EscapeRegion.Pirates), ("vg3", 6, 2, 0, EscapeRegion.SecretFactory)
            })
            {
                Require(EscapeEntrance.RegionOf(asset, map) == expected, "Native area classification changed.");
                var captured = EscapeEntrance.Observe(null, expected, area, village, map, 10, 10, true);
                Require(captured != null && captured.Valid && new EscapeTalismanState(captured).Target(true, expected) == captured,
                    "A recognized route failed to preserve its entrance.");
                Require(EscapeEntrance.Observe(null, expected, area, village, 255, 10, 10, true) == null,
                    "An invalid map became a native transfer.");
            }
            var talisman = new EscapeTalismanState(western);
            plan.Store(root, "talisman", fingerprint, 0, false, travel: SealTravel.Progressive, talisman: talisman);
            Require(plan.Load(root, "talisman", fingerprint, out _, out _, out _, out _, out _, out _, out _, out var savedTalisman) != null &&
                savedTalisman == talisman, "Talisman binding did not persist.");
            foreach (var travel in new[] { SealTravel.Progressive, SealTravel.Free })
            {
                foreach (var entry in new EscapeEntrance?[] { null, western })
                {
                    var wide = new EscapeTalismanState(entry, widePlacement: true);
                    string slot = "wide-" + travel + (entry is null ? "-none" : "-entry");
                    plan.Store(root, slot, fingerprint, 0, false, travel: travel, talisman: wide);
                    Require(plan.Load(root, slot, fingerprint, out _, out _, out _, out _, out _, out _, out _, out var saved) != null &&
                        saved == wide && saved.WidePlacement && saved.ToString().StartsWith("talisman-v2:"),
                        "New placement policy did not round-trip.");
                    ExpectInvalid(() => plan.Store(root, slot, fingerprint, 0, false, travel: travel, talisman: new EscapeTalismanState(entry)),
                        "Placement policy was overwritten.");
                }
            }
            ExpectInvalid(() => plan.Store(root, "talisman", fingerprint, 0, false, travel: SealTravel.Progressive),
                "Existing talisman rules were overwritten.");
            ExpectInvalid(() => plan.Store(root, "legacy-talisman", fingerprint, 0, false, talisman: talisman),
                "Legacy mode accepted new talisman rules.");
            foreach (var mode in new[] { SealTravel.Progressive, SealTravel.Free })
            {
                string slot = "seals-" + mode;
                var berth = new ToranAirshipBerth(1, 68, 32);
                plan.Store(root, slot, fingerprint, 0, false, false, berth, 13, false, travel: mode);
                var saved = plan.Load(root, slot, fingerprint, out int progress, out bool old, out _, out bool story, out var travel);
                Require(saved?.Berth == berth && travel == mode && progress == 13 && !old && !story, "Travel or guardian win lost.");
                ExpectInvalid(() => plan.Store(root, slot, fingerprint, 0, false, false, berth, 13, false),
                    "Legacy rules overwrote a new game.");
            }
            // Sonya completion is independent of the native story gates and seal count.
            foreach (var mode in new[] { SealTravel.Progressive, SealTravel.Free })
            {
                string id = "sonya-" + mode;
                string old = "seals-" + mode;
                Require(plan.Load(root, old, fingerprint, out _, out _, out _, out _, out _, out _, out var prior) is not null && !prior,
                    "An existing Seven Seals snapshot inherited a boss victory.");
                plan.Store(root, id, fingerprint, 0, false, sealProgress: 13, travel: mode, islandFieldEntry: true, sonyaDefeated: true);
                Require(plan.Load(root, id, fingerprint, out var progress, out _, out _, out _, out var travel, out var island, out var won) is not null &&
                    progress == 13 && travel == mode && island && won, "Sonya completion altered seals, travel or island provenance.");
                plan.Store(root, id, fingerprint, 0, false, sealProgress: 13, travel: mode, islandFieldEntry: true, sonyaDefeated: true);
                ExpectInvalid(() => plan.Store(root, id, fingerprint, 0, false, sealProgress: 13, travel: mode, islandFieldEntry: true), "Existing boss completion was overwritten.");
                plan.Store(root, id + "-flight", fingerprint, 0, false, flying: true, flightPosition: (10, 20), travel: mode, sonyaDefeated: true);
                Require(plan.Load(root, id + "-flight", fingerprint, out _, out _, out var position, out _, out _, out _, out won) is { Flying: true } &&
                    position == (10, 20) && won, "Sonya completion displaced the saved flight position.");
            }
            ExpectInvalid(() => plan.Store(root, "legacy-sonya", fingerprint, 0, false, sonyaDefeated: true), "Legacy records accepted modern boss progress.");
            plan.Store(root, "field-island", fingerprint, 0, false, travel: SealTravel.Free, islandFieldEntry: true);
            Require(plan.Load(root, "field-island", fingerprint, out _, out _, out _, out _, out _, out var fromField) is not null && fromField,
                "Island field provenance was lost on save/load.");
            ExpectInvalid(() => plan.Store(root, "field-island", fingerprint, 0, false, travel: SealTravel.Free),
                "A conflicting record silently discarded island provenance.");
            plan.Store(root, "shuttle-island", fingerprint, 0, false, travel: SealTravel.Free);
            Require(plan.Load(root, "shuttle-island", fingerprint, out _, out _, out _, out _, out _, out fromField) is not null && !fromField,
                "Legacy or shuttle record incorrectly used field provenance.");
            plan.Store(root, "first", fingerprint, 0, false);
            plan.Store(root, "first", fingerprint, 0, false);
            Require(plan.Load(root, "first", fingerprint) == (0, false, false, (ToranAirshipBerth?)ToranAirshipBerths.Gregminster), "Could not reload empty state.");
            string legacyPath = Path.Combine(root, "old-unbuilt.txt");
            string[] unbuilt = ["s1-toran-discovery-v2", fingerprint, "0", "exploring", "landed", "unbuilt"];
            File.WriteAllLines(legacyPath, unbuilt);
            Require(plan.Load(root, "old-unbuilt", fingerprint)?.Berth == ToranAirshipBerths.Gregminster,
                "An older unbuilt save did not receive the free airship.");
            plan.Store(root, "old-unbuilt", fingerprint, 0, false);
            Require(File.ReadAllLines(legacyPath).SequenceEqual(unbuilt), "Continuing an older run modified its original record.");
            ExpectInvalid(() => plan.Load(root, "first", "other-profile"), "Conflicting profile silently admitted.");
            const int firstVisit = 0;
            plan.Store(root, "progress", fingerprint, 1 << firstVisit, false);
            ExpectInvalid(() => plan.Store(root, "progress", fingerprint, 0, false), "Snapshot identity silently overwritten.");
            plan.Store(root, "overland", fingerprint, 0, true);
            Require(plan.Load(root, "overland", fingerprint) == (0, true, false, (ToranAirshipBerth?)ToranAirshipBerths.Gregminster),
                "An immediate ruins victory did not survive reload.");
            int core = Enumerable.Range(FirstInnerChest, FirstMountainChest - FirstInnerChest).Single(i => plan.HasLegacyCore(1 << i));
            int shipMask = (1 << firstVisit) | (1 << core);
            var yard = ToranAirshipBerths.Shipyard;
            var mountain = new ToranAirshipBerth(0, 113, 44);
            plan.Store(root, "core", fingerprint, shipMask, false);
            Require(plan.Load(root, "core", fingerprint) == (shipMask, false, false, (ToranAirshipBerth?)ToranAirshipBerths.Gregminster),
                "Collecting the old core moved the starting airship.");
            plan.Store(root, "built", fingerprint, shipMask, false, false, yard);
            Require(plan.Load(root, "built", fingerprint) == (shipMask, false, false, yard),
                "A newly built airship did not persist at Gen's yard.");
            plan.Store(root, "airborne", fingerprint, shipMask, false, true, yard);
            Require(plan.Load(root, "airborne", fingerprint) == (shipMask, false, true, yard),
                "An airborne autosave lost the flight state or last berth.");
            VerifyFlightSaves(plan, root, fingerprint, yard);
            plan.Store(root, "landed", fingerprint, shipMask, false, false, mountain);
            Require(plan.Load(root, "landed", fingerprint) == (shipMask, false, false, mountain),
                "The ship did not stay where it landed.");
            Require(File.ReadAllLines(Path.Combine(root, "landed.txt")) is ["s1-toran-discovery-v5", _, _, _, "landed", _, _],
                "A landed save unnecessarily changed version.");
            // A save from before open-ground parking contains the same six lines,
            // including the named berth's original chart even on an overlapping map.
            var originalBerths = Enumerable.Range(0, 11)
                .SelectMany(area => ToranAirshipBerths.Projected(area).ToArray().Where(site => site.Berth.Area == area))
                .Select(site => site.Berth).Distinct().ToArray();
            Require(originalBerths.Length == 43, "The legacy parking fixture is incomplete.");
            foreach (var berth in originalBerths)
            {
                string[] record = ["s1-toran-discovery-v2", fingerprint, shipMask.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "exploring", "landed", FormattableString.Invariant($"{berth.Area},{berth.X},{berth.Y}")];
                string path = Path.Combine(root, "legacy-location.txt");
                File.WriteAllLines(path, record);
                Require(plan.Load(root, "legacy-location", fingerprint) == (shipMask, false, false, berth),
                    $"Existing save lost the airship at {record[5]}.");
                plan.Store(root, "legacy-location", fingerprint, shipMask, false, false, berth);
                Require(File.ReadAllLines(path).SequenceEqual(record), "Resaving replaced an existing berth record.");
            }
            // A pre-fix landing on the Pirate's Fortress island, followed by the fortress's stock boat exit.
            string[] pirateSave = ["s1-toran-discovery-v2", fingerprint, shipMask.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "exploring", "landed", "9,27,54"];
            File.WriteAllLines(Path.Combine(root, "pirates.txt"), pirateSave);
            var pirate = plan.Load(root, "pirates", fingerprint);
            Require(pirate is { Flying: false, Berth: { } parked } &&
                ToranIslandMoorings.TryBoard(parked, 9, 31, 58, out int hullX, out int hullY) && (hullX, hullY) == (27, 54),
                "A legacy Pirate's Fortress landing could not be recovered from its boat exit at the saved coordinates.");
            foreach (var ground in new ToranAirshipBerth[] { new(0, 106, 55), new(3, 81, 53), new(11, 106, 55) })
            {
                Require(!ToranAirshipBerths.IsBerth(ground), $"Expected an unnamed parking location at {ground}.");
                string slot = "open-ground-" + ground.Area;
                plan.Store(root, slot, fingerprint, shipMask, false, false, ground);
                Require(plan.Load(root, slot, fingerprint) == (shipMask, false, false, ground),
                    $"A save on foot lost the exact parking location at {ground}.");
                plan.Store(root, slot + "-flight", fingerprint, shipMask, false, true, ground);
                Require(plan.Load(root, slot + "-flight", fingerprint) == (shipMask, false, true, ground),
                    $"A save in flight lost the last parking location at {ground}.");
            }
            plan.Store(root, "no-core", fingerprint, 0, false, true, yard);
            Require(plan.Load(root, "no-core", fingerprint) == (0, false, true, yard), "Airship needs an obsolete construction item.");
            var corruptLegacy = new[] { "s1-toran-discovery-v2", fingerprint, "0", "exploring", "flying", "unbuilt" };
            File.WriteAllLines(Path.Combine(root, "bad-legacy-flight.txt"), corruptLegacy);
            ExpectInvalid(() => plan.Load(root, "bad-legacy-flight", fingerprint), "Loaded an airborne legacy record without a ship.");
            ExpectInvalid(() => plan.Store(root, "boat-as-airship", fingerprint, shipMask, false, false, new(9, 105, 74)),
                "Accepted Lake Toran's boat as an airship parking spot.");
            foreach (var invalid in new ToranAirshipBerth[] { new(8, 50, 50), new(12, 50, 50), new(3, 130, 52), new(3, 106, 103) })
                ExpectInvalid(() => plan.Store(root, "invalid-ground", fingerprint, shipMask, false, false, invalid),
                    $"Accepted parking outside the overworld at {invalid}.");
            plan.Store(root, "finish", fingerprint, ToranDiscoveryPlan.AllChecks, true, false, mountain);
            Require(plan.Load(root, "finish", fingerprint) == (ToranDiscoveryPlan.AllChecks, true, false, mountain),
                "Victory and the last parking location did not round-trip.");
            Require(plan.Load(root, "first", fingerprint) == (0, false, false, (ToranAirshipBerth?)ToranAirshipBerths.Gregminster), "Loading an older slot leaked a later unlock.");
            plan.Store(root, "forest-first", fingerprint, 1 << FirstInnerChest, false);
            Require(plan.Load(root, "forest-first", fingerprint)?.Mask == 1 << FirstInnerChest, "Could not start in the inner forest.");
            ExpectInvalid(() => plan.Store(root, "bad-mask", fingerprint, ToranDiscoveryPlan.AllChecks + 1, false), "Accepted an unknown check.");
            File.WriteAllText(Path.Combine(root, "incomplete.txt"), "partial record");
            ExpectInvalid(() => plan.Load(root, "incomplete", fingerprint), "An incomplete record loaded as a fresh game.");
            string[] malformed = File.ReadAllLines(Path.Combine(root, "built.txt"));
            malformed[5] = "3,106,";
            File.WriteAllLines(Path.Combine(root, "damaged-berth.txt"), malformed);
            ExpectInvalid(() => plan.Load(root, "damaged-berth", fingerprint), "A damaged parking coordinate did not invalidate the record.");
            foreach (string blocked in new[] { "2,49,8", "3,8,20", "9,62,45" }) // Forest, mountain, lake.
            {
                malformed[5] = blocked;
                File.WriteAllLines(Path.Combine(root, "blocked-ground.txt"), malformed);
                ExpectInvalid(() => plan.Load(root, "blocked-ground", fingerprint), $"Loaded a parked hull on blocked terrain at {blocked}.");
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
