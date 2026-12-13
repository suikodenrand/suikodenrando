using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

var seen = new HashSet<string> { "va1" };
Dictionary<string, object> Read(string mode = "standard", int seals = 0) =>
    ToranTrackerState.Create(seals, false, false, false, false, false, mode, "va1", seen, false, false, SealTravel.Progressive);
void Check(bool result, string message)
{
    if (!result) throw new InvalidOperationException(message);
}
var initial = Read();
Check((string)initial["campaign"] == "seals" && !(bool)initial["boat"] && !(bool)initial["airship"] &&
    !(bool)initial["kwaba_pass"] && (int)initial["soul_level"] == 1, "Wrong opening route or spell count.");
Check(!initial.Keys.Any(k => k.StartsWith("gate_", StringComparison.Ordinal) || k.StartsWith("mission_", StringComparison.Ordinal)
    || k.StartsWith("ready_", StringComparison.Ordinal)), "Archived campaign data leaked into the tracker.");
foreach (string seed in new[] { "0", "11", "13", "15", "497", "stars-of-destiny" })
{
    foreach (var (travel, wide) in new[] { (SealTravel.Progressive, true), (SealTravel.Progressive, false),
        (SealTravel.Free, true), (SealTravel.Legacy, false) })
    {
        var layout = new LiberationSealPlan(seed, false, travel, wide, wide, wide);
        bool progressive = travel == SealTravel.Progressive;
        if (progressive && wide && seed is "497" or "13" or "11")
        {
            var license = layout.TravelKeys[SealJourney.Boat];
            Check((license.FlagIndex, license.FlagMask) == (seed switch { "497" => (176, 8), "13" => (180, 32), _ => (177, 2) }),
                "The test no longer exercises a walking route to the Boat License.");
        }
        foreach (string view in new[] { "standard", "blind", "developer" })
        {
            // Pass, core before license, flight, reload to license only, then back before the pass.
            foreach (int bits in new[] { 1, 5, 7, 3, 7, 0 })
            {
                bool boat = !progressive || (bits & 3) == 3;
                bool flight = !progressive || bits == 7;
                var snapshot = ToranTrackerState.Create(0, false, false, false, false, flight, view, "va1", seen,
                    boat, !progressive || (bits & 1) != 0, travel);
                foreach (var (item, chest) in layout.TravelKeys)
                {
                    int bit = item == SealJourney.Pass ? 1 : item == SealJourney.Boat ? 2 : 4;
                    snapshot[$"chest_{chest.FlagIndex}_{chest.FlagMask}"] = (bits & bit) != 0;
                }
                int before = snapshot.Count;
                ToranTrackerState.CaptureTravel(snapshot, layout);
                ToranTrackerState.LimitVisibility(snapshot, seen);
                Check(snapshot.Count == before + 2 && (bool)snapshot["wide_travel"] == (progressive && wide) &&
                    (bool)snapshot["wind_rune_core"] == (progressive && (bits & 4) != 0) &&
                    (bool)snapshot["airship"] == flight && (bool)snapshot["boat"] == boat,
                    $"Travel access, core or public data mismatch for {seed}, {travel}, {wide}, {view}, {bits}.");
            }
        }
    }
}
Console.WriteLine("Travel snapshots passed for 6 seeds, 4 layouts, 3 views, both collection orders and rollback.");
Check(SealSoulEater.Spells.Select(s => s.Spell).SequenceEqual(new[] { "Finger of Death", "Black Shadow", "Hell", "Final Judgment" }), "Native spell order.");
for (int rank = 1; rank <= 4; rank++)
{
    for (int previous = 0; previous <= 4; previous++)
    {
        for (int slot = 0; slot <= 5; slot++)
        {
            byte charged = SealSoulEater.Charges(0, slot, previous, rank);
            Check(charged == (slot > previous && slot <= rank ? 1 : 0), "Spent MP refilled or missing first charge.");
            Check(SealSoulEater.Charges(7, slot, previous, rank) == 7, "A normal MP pool was reduced.");
            Check(SealSoulEater.Charges(0, slot, rank, rank) == 0, "Reload restored a spent charge.");
        }
    }
}
for (int bits = 0; bits < 128; bits++)
{
    var state = Read("standard", bits);
    Check((int)state["key_count"] == System.Numerics.BitOperations.PopCount((uint)bits) && !state.ContainsKey("key_engine"), "Seal count or cross-mode leak");
    foreach (var travel in new[] { SealTravel.Progressive, SealTravel.Free, SealTravel.Legacy })
    {
        var progress = ToranTrackerState.Create(bits, true, true, false, false, travel != SealTravel.Progressive,
            "standard", "va1", seen, boat: true, pass: true, travel: travel);
        int guards = travel == SealTravel.Legacy ? 0 : (int)state["key_count"];
        Check((int)progress["guardian_count"] == guards && (bool)progress["ruins"] && (bool)progress["fountain"] &&
            !(bool)progress["gide"] && !(bool)progress["hydra"] && (int)progress["soul_level"] == 1 + (int)state["key_count"] / 2 &&
            (int)progress["boss_count"] == guards + 1 && (string)progress["travel_mode"] == travel.ToString().ToLowerInvariant() &&
            (bool)progress["airship"] == (travel != SealTravel.Progressive), "Guardian or free travel count.");
    }
    for (int i = 0; i < 7; i++) Check((bool)state["seal" + (i + 1)] == ((bits & (1 << i)) != 0), "Seal ID mismatch");
}
foreach (string mode in new[] { "standard", "blind", "developer", "bad" })
{
    var state = Read(mode);
    foreach (string key in new[] { "reward_170_4", "recruit_45", "seal_location_4", "recruit_done_va1", "recruit_total_va7", "recruits_va7" })
        state[key] = "fixture";
    ToranTrackerState.LimitVisibility(state, seen);
    Check(state.ContainsKey("recruit_done_va1") && state.ContainsKey("recruit_total_va7") == (mode != "blind") &&
        state.ContainsKey("recruits_va7") == (mode != "blind"), "Incorrect location policy");
    foreach (string key in new[] { "reward_170_4", "recruit_45", "seal_location_4" })
        Check(state.ContainsKey(key) == (mode == "developer"), "Incorrect spoiler policy");
}
Console.WriteLine("Seven Seals tracker passed privacy, native charge rules, travel, and all 128 seal masks.");

var noFortress = Read();
ToranTrackerState.CaptureFortress(noFortress, false, true, 0);
Check(!(bool)noFortress["fortress_available"] && !(bool)noFortress["fortress_defeated"] &&
    (int)noFortress["boss_count"] == 0, "A campaign without the guardian reported a castle victory.");
var unsealedFortress = Read();
ToranTrackerState.CaptureFortress(unsealedFortress, true, true, 0);
Check((bool)unsealedFortress["fortress_available"] && (bool)unsealedFortress["fortress_defeated"] &&
    (int)unsealedFortress["boss_count"] == 1 && (int)unsealedFortress["guardian_count"] == 0,
    "A fortress victory without a seal should count as one extra battle.");
var sealedFortress = Read(seals: 1);
ToranTrackerState.CaptureFortress(sealedFortress, true, true, 1);
Check((bool)sealedFortress["fortress_defeated"] && (int)sealedFortress["boss_count"] == 1 &&
    (int)sealedFortress["guardian_count"] == 1, "Counted the fortress battle twice after its seal was awarded.");
var fortressBeforeVictory = Read();
ToranTrackerState.CaptureFortress(fortressBeforeVictory, true, false, 0);
Check((bool)fortressBeforeVictory["fortress_available"] && !(bool)fortressBeforeVictory["fortress_defeated"] &&
    (int)fortressBeforeVictory["boss_count"] == 0, "A pending or rolled back fortress battle was marked clear.");

var pirates = ToranWorldSites.FortressRecruits.ToDictionary(site => site.Role);
foreach (bool newLayout in new[] { false, true })
{
    for (int i = 0; i < 64; i++)
    {
        string seed = "track-fortress-" + i;
        var profile = AvatarShuffleProfile.CreateOpenWorld(seed, i % 2 == 0);
        var sites = ToranWorldSites.PlanRecruits(seed, newLayout);
        var roster = new ToranTrackerRoster(profile, sites, fortressOffers: true);
        for (int index = 0; index < sites.Length; index++)
            Check(roster.Site(index) == pirates.GetValueOrDefault(sites[index].Role, sites[index]),
                "The fortress map changed a recruit's role or an unrelated meeting.");
        var starter = profile.GetOpenWorldStartingRoles();
        bool Starts(int role) => role == starter.First || role == starter.Second;
        var record = new ToranRosterRecord();
        record.Register(starter.First);
        record.Register(starter.Second);
        int outstandingPirates = pirates.Keys.Count(role => !Starts(role));
        foreach (bool alternate in new[] { false, true })
        {
            var before = Read();
            roster.Capture(record, true, alternate, before);
            int otherOffers = sites.Count(site => site.Village == "vb8" && !pirates.ContainsKey(site.Role) &&
                !Starts(site.Role) && (!site.Late || alternate));
            Check((int)before["recruit_total_vb8"] == outstandingPirates + otherOffers &&
                (int)before["recruits_vb8"] == outstandingPirates + otherOffers &&
                before.Where(pair => pair.Key.StartsWith("recruit_total_", StringComparison.Ordinal))
                    .Sum(pair => (int)pair.Value) == 73, "The tracker omitted or duplicated a fortress offer.");
        }
        foreach (int role in pirates.Keys)
            if (!Starts(role)) record.Register(role);
        foreach (bool alternate in new[] { false, true })
        {
            var after = Read();
            roster.Capture(record, true, alternate, after);
            Check((int)after["recruit_done_vb8"] == outstandingPirates &&
                (int)after["field_count"] == outstandingPirates, "Fortress recruits did not clear their map checks.");
        }
    }
}
Console.WriteLine("Fortress guardian, seal accounting and tracker offers passed on both fortress layouts.");

for (int i = 0; i < 128; i++)
{
    string seed = "track-heroes-" + i;
    var profile = AvatarShuffleProfile.CreateOpenWorld(seed, i % 2 == 0);
    var sites = ToranWorldSites.PlanRecruits(seed);
    var roster = new ToranTrackerRoster(profile, sites);
    var starter = profile.GetOpenWorldStartingRoles();
    var record = new ToranRosterRecord();
    record.Register(starter.First);
    record.Register(starter.Second);
    var next = sites.First(s => s.Role != starter.First && s.Role != starter.Second);
    Dictionary<string, object> Snapshot(ToranRosterRecord ledger, bool deaths = true, bool alternate = false)
    {
        var values = Read();
        roster.Capture(ledger, deaths, alternate, values);
        return values;
    }
    int Total(Dictionary<string, object> data, string prefix) => data.Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal)).Sum(x => (int)x.Value);
    var start = Snapshot(record);
    Check((int)start["fighter_count"] == 2 && (int)start["field_count"] == 0 && (int)start["living_count"] == 2 &&
        (bool)start["permadeath"] && (int)start["lost_count"] == 0 && Total(start, "recruit_total_") == 73 &&
        (bool)start["starter_" + profile.GetDonor(starter.First)] && (bool)start["starter_" + profile.GetDonor(starter.Second)] &&
        !start.ContainsKey("fighter_" + CombatCatalog.TirId), "Starting party or permadeath mode.");
    Check(!record.Lose(next.Role) && record.Register(next.Role) && !record.Register(next.Role), "Invalid or duplicate encounter.");
    var before = Snapshot(record);
    int id = profile.GetDonor(next.Role);
    Check((bool)before["fighter_" + id] && (int)before["field_count"] == 1 && Total(before, "recruit_done_") == 1,
        "The displayed recruit or map check is wrong.");
    var rollback = new ToranRosterRecord();
    foreach (int role in record.Recruited) rollback.Register(role);
    Check(record.Lose(next.Role) && !record.Lose(next.Role) && record.Lose(starter.Second) && !record.Lose(CombatCatalog.TirId),
        "Invalid permanent loss.");
    var after = Snapshot(record);
    Check((int)after["fighter_count"] == 3 && (int)after["field_count"] == 1 && (int)after["lost_count"] == 2 &&
        (int)after["living_count"] == 1 && (bool)after["fighter_" + id] && (bool)after["lost_" + id] &&
        (bool)after["lost_" + profile.GetDonor(starter.Second)] && Total(after, "recruit_done_") == 1, "Loss reopened a check.");
    Check(JsonSerializer.Serialize(before) == JsonSerializer.Serialize(Snapshot(rollback)), "Loading the earlier roster retained a loss.");
    var standard = Snapshot(record, false);
    Check(!(bool)standard["permadeath"] && (int)standard["lost_count"] == 0 && !(bool)standard["lost_" + id],
        "An ordinary campaign displayed a death.");
    foreach (var site in sites) record.Register(site.Role);
    var all = Snapshot(record, alternate: true);
    Check((int)all["fighter_count"] == 75 && (int)all["field_count"] == 73 && (int)all["living_count"] == 73 &&
        Total(all, "recruit_total_") == 73 && Total(all, "recruit_done_") == 73 && Total(all, "recruits_") == 0,
        "Alternate offers counted a second time.");
}
Console.WriteLine("128 shuffled and original rosters passed, including starters, losses, duplicate grants, all 75 fighters and rollback.");
