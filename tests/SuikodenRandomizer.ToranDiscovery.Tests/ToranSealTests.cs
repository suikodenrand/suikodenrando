using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

internal static class ToranSealTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var old = OldSrcBase.game_work;
        try
        {
            var allLocations = new HashSet<(int, byte)>();
            var hintedAreas = new HashSet<string>();
            for (int i = 0; i < 128; i++)
            {
                var seed = "seals-" + i;
                var game = OldSrcBase.game_work = new();
                var run = new ToranCampaign(seed);
                var sites = Enumerable.Range(0, LiberationSealPlan.ContactCount).Select(run.Seals.Contact).ToArray();
                Check(sites.Where(s => s.Stars > 0).Select(s => s.Stars).Concat(run.Seals.Chests.Select(s => s.Stars)).Order().SequenceEqual(Enumerable.Range(1, 7)),
                    "A seed omitted or duplicated a seal.");
                var restored = new LiberationSealPlan(seed);
                Check(restored.Chests.SequenceEqual(run.Seals.Chests) && restored.CourierChest == run.Seals.CourierChest,
                    "Chest or clue changed on load.");
                var target = run.Seals.CourierChest;
                int courier = Array.FindIndex(sites, site => site.Favor == 1);
                Check(run.Seals.Chests.Any(c => c.Bank == target.FlagIndex && c.Mask == target.FlagMask),
                    "Courier chose an unrelated chest.");
                hintedAreas.Add(target.AreaName);
                run.MeetSealKeeper(courier);
                Check(run.Dialogue.Single().Text.Contains(target.AreaName) && !run.Dialogue.Peek().Text.Contains("{location}"),
                    "Courier did not name this seed's seal destination.");
                run.Dialogue.Clear();
                if (target.FlagIndex != 171 || target.FlagMask != 2)
                {
                    game.tmpEventFlagS[171] |= 2;
                    run.MeetSealKeeper(courier);
                    Check(!LiberationSealPlan.Has(run.SealMask, sites[courier].Stars) && run.Dialogue.Single().Text.Contains(target.AreaName),
                        "The old Mt. Tigerwolf flag unlocked an unrelated courier.");
                    game.tmpEventFlagS[171] = 0;
                    run.Dialogue.Clear();
                }
                Check(run.SealCount == 0 && !run.FinaleOpened, "A fresh seed started with a key.");
                run.OpenFinale();
                Check(!run.FinaleOpened, "The signal could be given at the start.");
                for (int id = 0; id < sites.Length; id++) run.MeetSealKeeper(id);
                Check(run.SealCount == 2, "A favor could be collected without completing it.");
                foreach (var c in run.Seals.Chests)
                {
                    Check(S1TreasureCatalog.TryGetChest(c.Bank, c.Mask, out var native) && native.IsShuffleEligible, "Unknown seal chest.");
                    game.tmpEventFlagS[c.Bank] |= c.Mask;
                    allLocations.Add((c.Bank, c.Mask));
                }
                Check(run.SealCount == 5, "A chest opened in an older save did not credit its seal.");
                run.MeetSealKeeper(courier);
                Check(run.SealCount == 6, "Opening the hinted chest did not complete the courier's favor.");
                run.BossDefeated = true;
                for (int id = 0; id < sites.Length; id++) { run.MeetSealKeeper(id); run.MeetSealKeeper(id); }
                Check(run.SealCount == 7, "A previously completed favor was inaccessible or counted twice.");
                run.OpenFinale();
                Check(run.FinaleOpened, "All seven seals failed to authorize the finale.");
            }
            Check(allLocations.Count > 20 && hintedAreas.Count >= 10, "Seals or clues still use a narrow pool.");
            CheckCourierPool();
            var dir = Directory.CreateTempSubdirectory("liberation-seal-");
            try
            {
                var plan = ToranDiscoveryPlan.Create("pact");
                plan.Store(dir.FullName, "before", "pact", 0, false, sealProgress: 4);
                plan.Store(dir.FullName, "after", "pact", 0, false, sealProgress: 255);
                plan.Load(dir.FullName, "before", "pact", out var before);
                plan.Load(dir.FullName, "after", "pact", out var after);
                Check(before == 4 && after == 255, "Key items or fountain signal crossed save identities.");
                Check(plan.Load(dir.FullName, "before", "pact", out _, out bool original) != null && !original,
                    "A new save loaded the original seal layout.");
                var record = File.ReadAllLines(Path.Combine(dir.FullName, "after.txt"));
                File.WriteAllLines(Path.Combine(dir.FullName, "v4.txt"), new[] { "s1-toran-discovery-v4" }.Concat(record.Skip(1)));
                Check(plan.Load(dir.FullName, "v4", "pact", out int oldMask, out bool oldLayout) != null && oldMask == 255 && oldLayout,
                    "The previous save format lost its chest assignments or seal mask.");
                plan.Store(dir.FullName, "resaved", "pact", 0, false, sealProgress: oldMask, originalChests: oldLayout);
                Check(plan.Load(dir.FullName, "resaved", "pact", out _, out bool resaved) != null && resaved,
                    "Saving a previous run moved its chests.");
                var previous = new LiberationSealPlan("pact", originalChests: true);
                Check(previous.Chests.SequenceEqual(new[] { (178, (byte)64, 5), (172, (byte)4, 4), (170, (byte)1, 2) })
                    && previous.Contact(6) == (3, 1) && previous.Chests.Any(c => c.Bank == previous.CourierChest.FlagIndex &&
                        c.Mask == previous.CourierChest.FlagMask), "The r25 reference seed changed or received a false clue.");
                File.WriteAllLines(Path.Combine(dir.FullName, "v3.txt"), new[] { "s1-toran-discovery-v3" }.Concat(record.Skip(1).Take(5)));
                Check(plan.Load(dir.FullName, "v3", "pact", out var legacy) != null && legacy == 0, "Legacy travel save did not load.");
            }
            finally { dir.Delete(true); }
        }
        finally { OldSrcBase.game_work = old; }
    }

    private static void CheckCourierPool()
    {
        var eligible = LiberationSealPlan.EligibleChests;
        Check(eligible.Count == 88 && eligible.DistinctBy(c => c.AreaName).Count() == 19 &&
            eligible.All(c => c.IsShuffleEligible && c.AreaName != "Gregminster" && c.Script[c.ItemOperandOffset + 14] == 0xfd),
            "The verified pre-finale seal pool changed.");
        var targets = new HashSet<TreasureChest>();
        for (int i = 0; i < 8192 && targets.Count < eligible.Count; i++)
        {
            string seed = "clue-" + i;
            var plan = new LiberationSealPlan(seed);
            var chests = plan.Chests.Select(c => S1TreasureCatalog.TryGetChest(c.Bank, c.Mask, out var native)
                ? native : throw new InvalidOperationException("Unrecognized seal location.")).ToArray();
            Check(chests.DistinctBy(c => c.AreaName).Count() == 3 && chests.All(eligible.Contains) &&
                chests.Contains(plan.CourierChest), "Clue and seal destinations disagree or overlap.");
            targets.Add(plan.CourierChest);
        }
        Check(targets.SetEquals(eligible), "A reviewed seal chest cannot be chosen by the courier.");
        var dir = Directory.CreateTempSubdirectory("courier-dialogue-");
        var loader = Path.Combine(dir.FullName, "BepInEx");
        var file = Path.Combine(dir.FullName, "Dialogue.json");
        try
        {
            File.WriteAllText(file, "{\"seal.courier\":\"Lost parcel at {location}!\"}");
            ToranDialogueText.LoadProfile(loader, _ => { });
            var run = new ToranCampaign("custom-courier");
            var flags = (OldSrcBase.game_work = new()).tmpEventFlagS;
            var site = run.Seals.CourierChest;
            int courier = Enumerable.Range(0, LiberationSealPlan.ContactCount).Single(id => run.Seals.Contact(id).Favor == 1);
            run.MeetSealKeeper(courier);
            Check(run.Dialogue.Dequeue().Text == $"Lost parcel at {site.AreaName}!", "Custom clue was not expanded.");
            flags[site.FlagIndex] |= site.FlagMask;
            var loaded = new ToranCampaign("custom-courier");
            loaded.MeetSealKeeper(courier);
            Check(loaded.SealCount == 2, "Opening the target before meeting the courier blocked the reward after reload.");
        }
        finally
        {
            File.Delete(file);
            ToranDialogueText.LoadProfile(loader, _ => { });
            dir.Delete();
        }
        Console.WriteLine($"Verified courier hints for all {targets.Count} eligible seal chests in {targets.DistinctBy(c => c.AreaName).Count()} areas.");
    }

    private static void CheckLocals(Dictionary<(string, int), EVENT_VL>? rooms = null)
    {
        var old = ToranCampaign.Current;
        var oldGame = OldSrcBase.game_work;
        var village = OldSrcBase.global_work.village_c;
        var oldParty = village.fm_party_data;
        try
        {
            var visited = new HashSet<(string Item, string Village, int Map)>();
            var hinted = new HashSet<string>();
            var keys = new[] { SealJourney.Pass, SealJourney.Boat, SealJourney.Flight };
            var names = new[] { "Mt. Tigerwolf", "Mt. Seifu", "Great Forest", "Toran Lake Castle" };
            Check(new ToranCampaign().LocalSites.Length == 0 && new ToranCampaign(travel: SealTravel.Free).LocalSites.Length == 0,
                "A save with no travel items spawned a travel contact.");
            for (int i = 0; i < 512; i++)
            {
                string seed = "tavern-" + i;
                var game = OldSrcBase.game_work = new();
                village.fm_party_data = game.party_data;
                var run = ToranCampaign.Current = new(seed, travel: SealTravel.Progressive) { OpenWorld = true };
                Check(run.LocalSites.Select(s => s.Item).SequenceEqual(keys) &&
                    run.LocalSites.SequenceEqual(ToranWorldSites.PlanLocals(seed, run.Seals, run.RecruitSites, run.KeeperSites)),
                    "Local contacts changed on load.");
                foreach (var (k, item) in run.LocalSites)
                {
                    var chest = run.Seals.TravelKeys[item];
                    Check((item switch
                    {
                        SealJourney.Pass => k.Village is "va3" or "va5" || k.Village == "va7" && chest.AreaName == "Mt. Seifu",
                        SealJourney.Boat => k.Village == "vb6",
                        _ => k.Village == "vb2"
                    }) && k.Facing < 4 && !run.RecruitSites.Any(r => r.Village == k.Village && r.Map == k.Map) &&
                        !run.KeeperSites.Any(r => r.Village == k.Village && r.Map == k.Map), "Unreachable or occupied local room.");
                    visited.Add((item, k.Village, k.Map));
                    hinted.Add(chest.LocationId);
                    var line = SealJourney.Conversation(item, chest, false);
                    Check(!names.Concat(keys).Any(s => line.Contains(s, StringComparison.OrdinalIgnoreCase)) &&
                        SealJourney.Pickup(item) == "Found the " + item + "." &&
                        !names.Any(s => SealJourney.Refusal(item)!.Contains(s) || SealJourney.Purpose(item)!.Contains(s)),
                        "Travel directions leaked into dialogue or Party Items.");
                    var stock = rooms == null ? new EVENT_VL
                    {
                        eventDat = Enumerable.Range(0, k.RoomSize).Select(_ => new EVENT_WK()).ToList()
                    } : rooms[(k.Village, k.Map)];
                    EVENT_VL copy;
                    if (rooms == null)
                    {
                        village.vil.name = k.Village;
                        game.party_data.map_no = checked((byte)k.Map);
                        copy = new();
                        copy.CopyFrom(stock);
                        ToranDiscoveryPassages.PlaceResidents(run, k.Village, k.Map, copy, stock);
                    }
                    else copy = ToranPassageTests.Visit(k.Village, k.Map, stock);
                    Check(copy.eventDat.Count == k.Event + 1 && copy.mapEventMax == copy.eventDat.Count &&
                        stock.eventDat.Count == k.RoomSize && run.Dialogue.Count == 0 && run.Runtime.Error == null,
                        "Arrival spoke, failed or changed the original room at " + k + " " + run.Runtime.Error);
                    var entry = copy.eventDat[k.Event];
                    var driver = new Event_c { eventNo = k.Event - 1, eventWK = entry, eventComTMP = entry.eventCom };
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 0, "Wrong resident spoke.");
                    driver.eventNo = k.Event;
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 1 && run.Dialogue.Dequeue().Text == line, "Missing native local conversation.");
                    driver.eventComTMPindex = 1;
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 0 && run.SealMask == 0 && !run.HasTravelKey(item),
                        "Retry repeated the rumor or gave an item.");
                    game.tmpEventFlagS[chest.FlagIndex] |= chest.FlagMask;
                    driver.eventComTMPindex = 0;
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 1 && run.Dialogue.Dequeue().Text != line, "Rumor continued after pickup.");
                }
            }
            Check(keys.All(key => visited.Count(v => v.Item == key) > 1) &&
                LiberationSealPlan.EligibleChests.Where(c => names.Contains(c.AreaName)).All(c => hinted.Contains(c.LocationId)),
                "An eligible chest or alternative room was never used.");
            Console.WriteLine($"Replayed 1,536 local conversations for {hinted.Count} key chests in {visited.Count} rooms.");
            CheckWideLocals(rooms);
        }
        finally
        {
            ToranCampaign.Current = old;
            OldSrcBase.game_work = oldGame;
            village.fm_party_data = oldParty;
        }
    }

    private static void CheckWideLocals(Dictionary<(string, int), EVENT_VL>? rooms)
    {
        foreach (string seed in new[] { "497", "0", "stars-of-destiny" })
            foreach (bool windFirst in new[] { false, true })
            {
                ToranCampaign Reload() => ToranCampaign.Current = new(seed, 0, SealTravel.Progressive, true, true) { OpenWorld = true };
                var village = OldSrcBase.global_work.village_c;
                var game = OldSrcBase.game_work = new();
                village.fm_party_data = game.party_data;
                var initial = Reload();
                var keys = initial.Seals.TravelKeys;
                string Rumor(string item) => SealJourney.Conversation(item, keys[item], false);
                Check(Rumor(SealJourney.Boat) != Rumor(SealJourney.Flight), "Two locals shared a travel clue.");
                if (seed == "497")
                    Check(Rumor(SealJourney.Boat).Contains("official papers") && Rumor(SealJourney.Flight).Contains("wind") &&
                        initial.LocalSites[1].Actor is { Village: "vb6", Map: 10, X: 17, Y: 22 } &&
                        initial.LocalSites[2].Actor is { Village: "vb2", Map: 0, X: 22, Y: 40 }, "Dwarf Trail clues or actors changed.");
                string first = windFirst ? SealJourney.Flight : SealJourney.Boat;
                string second = windFirst ? SealJourney.Boat : SealJourney.Flight;
                foreach (string pickup in new[] { SealJourney.Pass, first, second })
                {
                    var chest = keys[pickup];
                    game.tmpEventFlagS[chest.FlagIndex] |= chest.FlagMask;
                    var flags = game.tmpEventFlagS.ToArray();
                    var run = Reload();
                    Check(initial.LocalSites.SequenceEqual(run.LocalSites) && keys.SequenceEqual(run.Seals.TravelKeys),
                        "A reload rerolled an item or speaker.");
                    foreach (var (k, item) in run.LocalSites.Skip(1))
                    {
                        village.vil.name = k.Village;
                        game.party_data.map_no = checked((byte)k.Map);
                        var stock = rooms == null ? new EVENT_VL
                        {
                            eventDat = Enumerable.Range(0, k.RoomSize).Select(_ => new EVENT_WK()).ToList()
                        } : rooms[(k.Village, k.Map)];
                        var copy = new EVENT_VL();
                        copy.CopyFrom(stock);
                        ToranDiscoveryPassages.PlaceResidents(run, k.Village, k.Map, copy, stock);
                        var entry = copy.eventDat[k.Event];
                        ToranDiscoverySealTalk.Prefix(new Event_c { eventNo = k.Event, eventWK = entry, eventComTMP = entry.eventCom });
                        bool collected = pickup == second || pickup == first && item == first;
                        Check(run.Dialogue.Count == 1 && run.Dialogue.Dequeue().Text == SealJourney.Conversation(item, keys[item], collected)
                            && flags.SequenceEqual(game.tmpEventFlagS), "A local used the wrong collection bit or changed a pickup.");
                    }
                }
            }
        Console.WriteLine("Wide travel clues passed both pickup orders and reloads for 497, 0 and stars-of-destiny.");
    }

    internal static void CheckKeeperPlans()
    {
        CheckLocals();
        var seen = new HashSet<(string Village, int Map)>();
        var visits = new HashSet<(int Id, string Area)>();
        var images = new HashSet<byte>();
        var facings = new HashSet<byte>();
        for (int i = 0; i < 512; i++)
        {
            string seed = "keeper-" + i;
            var run = new ToranCampaign(seed);
            var keepers = run.KeeperSites;
            var legacy = ToranWorldSites.PlanKeepers(seed, new LiberationSealPlan(seed, originalChests: true), run.RecruitSites);
            Check(keepers.SequenceEqual(ToranWorldSites.PlanKeepers(seed)) && keepers.SequenceEqual(legacy),
                "The seed, spoiler or saved chest version moved a keeper.");
            Check(keepers.Length == 4 && keepers.Select(k => k.Id).SequenceEqual(Enumerable.Range(0, LiberationSealPlan.ContactCount)
                .Where(id => run.Seals.Contact(id).Stars > 0)), "One or more keeper offers are unreachable.");
            Check(keepers.Select(k => ToranWorldSites.Area(k.Village)).Distinct().Count() == 4, "Keepers clustered in one area.");
            foreach (var k in keepers)
            {
                Check(k.Village is not ("va1" or "vaa" or "vac" or "vad") && k.Image >= 109 && k.Facing < 4 &&
                    !run.RecruitSites.Any(r => r.Village == k.Village && r.Map == k.Map),
                    "A keeper displaced the fountain, a fighter, or an alternate seven-seal meeting.");
                seen.Add((k.Village, k.Map));
                visits.Add((k.Id, ToranWorldSites.Area(k.Village)));
                images.Add(k.Image);
                facings.Add(k.Facing);
            }
        }
        Check(seen.Count >= 40 && seen.Any(s => s.Map == 0) && seen.Any(s => s.Map != 0) &&
            seen.Any(s => s.Village == "va7") && seen.Any(s => s.Village is "vc3" or "vc6" or "vf1") &&
            images.Count >= 12 && facings.Count == 4 && visits.GroupBy(v => v.Id).All(g => g.Count() >= 10),
            "Keepers failed to spread among streets, interiors, mountains and dungeons.");
        Console.WriteLine($"Verified seeded keepers in {seen.Count} rooms across {visits.Select(v => v.Area).Distinct().Count()} areas.");
    }

    internal static void CheckContacts(Dictionary<(string, int), EVENT_VL> rooms)
    {
        CheckLocals(rooms);
        var old = ToranCampaign.Current;
        var oldGame = OldSrcBase.game_work;
        var village = OldSrcBase.global_work.village_c;
        var oldParty = village.fm_party_data;
        try
        {
            var known = new HashSet<int>();
            for (int i = 0; i < 512; i++)
            {
                var game = OldSrcBase.game_work = new();
                village.fm_party_data = game.party_data;
                var run = ToranCampaign.Current = new("keeper-" + i) { OpenWorld = true };
                foreach (var k in run.KeeperSites)
                {
                    var stock = rooms[(k.Village, k.Map)];
                    var copy = ToranPassageTests.Visit(k.Village, k.Map, stock);
                    Check(stock.eventDat.Count == k.RoomSize && copy.eventDat.Count == k.Event + 1 &&
                        copy.mapEventMax == copy.eventDat.Count && run.Runtime.Error == null, "Wrong event count at " + k);
                    var entry = copy.eventDat[k.Event];
                    var code = entry.eventCom;
                    Check(entry.image == k.Image && entry.x == k.X && entry.y == k.Y &&
                        entry.eventForm.SequenceEqual(new byte[] { 5, 6 }) && entry.eventPut.SequenceEqual(new byte[] { 6, 255, k.Facing, 6 }),
                        "Keeper cannot be addressed on first arrival at " + k);
                    Check(code.SequenceEqual(new byte[] { 0x54, 0xfd, ToranDiscoveryPassages.SealMarker, (byte)k.Id, 0xfd }),
                        "A keeper can rewind to the grant while its conversation closes.");
                    var driver = new Event_c { eventNo = k.Event - 1, eventWK = entry, eventComTMP = code };
                    run.Dialogue.Clear();
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 0, "A native resident triggered a seal grant.");
                    driver.eventNo = k.Event;
                    ToranDiscoverySealTalk.Prefix(driver);
                    var (stars, favor) = run.Seals.Contact(k.Id);
                    Check(LiberationSealPlan.Has(run.SealMask, stars) == (favor == 0), "Keeper did not enforce its favor on arrival.");
                    run.Dialogue.Clear();
                    driver.eventComTMPindex = 1;
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(run.Dialogue.Count == 0, "Retrying COMMANDEND reopened the keeper's dialogue.");
                    known.Add(k.Id);
                }
                var target = run.Seals.CourierChest;
                game.tmpEventFlagS[target.FlagIndex] |= target.FlagMask;
                run.BossDefeated = true;
                foreach (var k in run.KeeperSites)
                {
                    var stock = rooms[(k.Village, k.Map)];
                    var copy = ToranPassageTests.Visit(k.Village, k.Map, stock);
                    var entry = copy.eventDat[k.Event];
                    var driver = new Event_c { eventNo = k.Event, eventWK = entry, eventComTMP = entry.eventCom };
                    ToranDiscoverySealTalk.Prefix(driver);
                    Check(LiberationSealPlan.Has(run.SealMask, run.Seals.Contact(k.Id).Stars), "Keeper unavailable after a favor.");
                    run.OpenWorld = false;
                    Check(ToranPassageTests.Visit(k.Village, k.Map, stock).eventDat.Count == stock.eventDat.Count,
                        "The keeper appeared outside Open World.");
                    run.OpenWorld = true;
                }
            }
            Check(known.Count == LiberationSealPlan.ContactCount, "An active keeper ID never appeared.");
        }
        finally
        {
            OldSrcBase.game_work = oldGame;
            village.fm_party_data = oldParty;
            ToranCampaign.Current = old;
        }
    }
}
