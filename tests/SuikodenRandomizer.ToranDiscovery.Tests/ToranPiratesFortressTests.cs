using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranPiratesFortressTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        foreach (var travel in new[] { SealTravel.Free, SealTravel.Progressive })
        {
            var awarded = new HashSet<int>();
            for (int i = 0; i < 1024; i++)
            {
                string seed = FormattableString.Invariant($"Pirates-{i}");
                var previous = new LiberationSealPlan(seed, false, travel, reusableTalisman: true);
                var plan = new LiberationSealPlan(seed, false, travel, reusableTalisman: true, fortressLayout: true);
                var replay = new LiberationSealPlan(seed, false, travel, reusableTalisman: true, fortressLayout: true);
                var keepers = Enumerable.Range(0, LiberationSealPlan.ContactCount).Select(plan.Contact).ToArray();
                var stars = plan.Chests.Select(chest => chest.Stars).Concat(keepers.Select(keeper => keeper.Stars))
                    .Append(plan.FortressSeal).Where(star => star != 0).Order().ToArray();
                var recruits = ToranWorldSites.PlanRecruits(seed, true);
                var oldRecruits = ToranWorldSites.PlanRecruits(seed);
                var pirates = ToranWorldSites.FortressRecruits.Select(site => site.Role).ToHashSet();
                Check(stars.SequenceEqual(Enumerable.Range(1, 7)) && plan.FortressSeal == replay.FortressSeal &&
                    keepers.SequenceEqual(Enumerable.Range(0, LiberationSealPlan.ContactCount).Select(replay.Contact)),
                    "A fortress seed lost, duplicated or moved a seal on replay.");
                Check(previous.Chests.SequenceEqual(plan.Chests) && previous.CourierChest == plan.CourierChest &&
                    previous.TravelKeys.SequenceEqual(plan.TravelKeys) && previous.EscapeTalismanChest == plan.EscapeTalismanChest &&
                    previous.FortressSeal == 0 && Enumerable.Range(0, LiberationSealPlan.ContactCount)
                        .All(id => plan.Contact(id) == previous.Contact(id) || previous.Contact(id) == (plan.FortressSeal, 0)),
                    "The fortress moved a chest, travel key or keeper favor.");
                Check(recruits.Where(site => !pirates.Contains(site.Role)).SequenceEqual(oldRecruits.Where(site => !pirates.Contains(site.Role))) &&
                    recruits.Where(site => pirates.Contains(site.Role)).ToHashSet().SetEquals(ToranWorldSites.FortressRecruits),
                    "The fortress moved an unrelated recruit or failed to reserve a pirate.");
                Check(ToranWorldSites.PlanKeepers(seed, plan, recruits).Length == (plan.FortressSeal == 0 ? 4 : 3),
                    "A replaced keeper still appeared in the room plan.");
                if (travel == SealTravel.Progressive)
                {
                    var required = SealJourney.Required(9, 3, 1);
                    Check(SealJourney.Blocked(required, false, false, false) == SealJourney.Pass &&
                        SealJourney.Blocked(required, true, false, false) == SealJourney.Boat &&
                        SealJourney.Blocked(required, true, true, false) is null &&
                        SealJourney.Required(1, 42, 1) == required && SealJourney.Required(9, 42, 1) == required &&
                        plan.TravelKeys[SealJourney.Pass].AreaName is "Mt. Seifu" or "Mt. Tigerwolf" &&
                        plan.TravelKeys[SealJourney.Boat].AreaName == "Great Forest",
                        "A fortress seal can lock its own approach or require flight.");
                }
                awarded.Add(plan.FortressSeal);
            }
            Check(awarded.SetEquals(Enumerable.Range(0, 8)), "The sample missed a seal or rewardless fortress.");
        }
        CheckSave();
        Console.WriteLine("Pirates' Fortress: 2,048 seeded layouts, unique seals, independent travel and legacy snapshot bindings passed.");
    }

    private static void CheckSave()
    {
        string folder = Path.Combine(Path.GetTempPath(), "sod-fortress-" + Guid.NewGuid().ToString("N"));
        var plan = ToranDiscoveryPlan.Create("Pirates");
        try
        {
            int i = 0;
            foreach (var expected in new ToranDiscoveryPlan.FortressProgress[] { default, new(false, true), new(true, false), new(true, true) })
            {
                string identity = (++i).ToString(System.Globalization.CultureInfo.InvariantCulture);
                plan.Store(folder, identity, "bound", 0, false, travel: SealTravel.Free,
                    islandFieldEntry: true, sonyaDefeated: true, talisman: new EscapeTalismanState(), fortress: expected);
                Check(plan.Load(folder, identity, "bound", out _, out _, out _, out _, out var travel,
                    out var island, out var sonya, out var talisman, out var actual) != null &&
                    actual == expected && travel == SealTravel.Free && island && sonya && talisman != null,
                    "The fortress could not restore a guarded snapshot alongside existing metadata.");
                try
                {
                    plan.Store(folder, identity, "bound", 0, false, travel: SealTravel.Free,
                        islandFieldEntry: true, sonyaDefeated: true, talisman: new EscapeTalismanState(),
                        fortress: expected with { Defeated = !expected.Defeated });
                    throw new InvalidOperationException("An immutable snapshot accepted conflicting fortress state.");
                }
                catch (InvalidDataException) { }
            }
            try
            {
                plan.Store(folder, "legacy", "bound", 0, false, fortress: new(true, false));
                throw new InvalidOperationException("A legacy snapshot accepted guarded fortress rules.");
            }
            catch (InvalidDataException) { }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    internal static void Replay(EVENT_VL outside, EVENT_VL interior)
    {
        var previous = ToranCampaign.Current;
        try
        {
            foreach (bool fortress in new[] { false, true })
            {
                var run = ToranCampaign.Current = new("fortress-replay", travel: SealTravel.Progressive, fortress: fortress) { OpenWorld = true };
                var party = OldSrcBase.game_work.party_data;
                party.player_kazu = 1;
                run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("fortress-replay", true);
                var landing = ToranPassageTests.Visit("vb8", 0, outside);
                Check(landing.eventDat[0].eventCom == outside.eventDat[0].eventCom &&
                    landing.eventDat[1].eventCom == outside.eventDat[1].eventCom, "The boat exit or interior entrance changed.");
                var room = ToranPassageTests.Visit("vb8", 1, interior);
                Check(room.eventDat[0].eventCom == interior.eventDat[0].eventCom &&
                    room.eventDat[0].eventForm == interior.eventDat[0].eventForm, "The native interior exit changed.");
                var challenge = new Event_c { eventNo = 3, eventWK = room.eventDat[3], eventComTMP = room.eventDat[3].eventCom };
                Check(ToranPiratesFortress.TryRequest(run, challenge) &&
                    challenge.eventWK.eventForm.SequenceEqual(new byte[] { 11, 27, 27, 12, 8, 8, 4, 0, 6 }),
                    "The alcove challenge was not bound to the new movement trigger.");
                foreach (int retired in new[] { 2, 4, 5, 6, 7 })
                    Check(room.eventDat[retired].eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 }) &&
                        room.eventDat[retired].eventCom.SequenceEqual(new byte[] { 253 }), "An old story continuation remained active.");
                foreach (var site in ToranWorldSites.FortressRecruits)
                {
                    var actor = room.eventDat[site.Event];
                    var invite = new Event_c { eventNo = site.Event, eventWK = actor, eventComTMP = actor.eventCom };
                    Check(ToranDiscoveryAutomaticRecruits.TryMeeting(invite, out var candidate) && candidate == site &&
                        actor.eventForm.SequenceEqual(new byte[] { 5, 6 }) && actor.eventPut[0] == 6,
                        "A pirate invitation still depended on the battle, castle or active party.");
                    invite.eventComTMPindex = ToranDiscoveryAutomaticRecruits.Offset(invite) + ToranDiscoveryAutomaticRecruits.GrantOperand;
                    Check(ToranDiscoveryRecruit.Prefix(invite, out var grant) && grant?.Role == site.Role, "A pirate did not grant their canonical role.");
                    OldSrcBase.game_work.member_flag[site.Role] = 1;
                    ToranDiscoveryRecruit.Postfix(grant);
                    Check(ToranOpenParty.Recruited.SetEquals(new[] { site.Role }) &&
                        !ToranDiscoveryRecruit.Prefix(invite, out _), "A repeat invitation granted twice or another pirate was recruited.");
                    ToranOpenParty.Recruited.Clear();
                    OldSrcBase.game_work.member_flag[site.Role] = 0;
                }
                ToranOpenParty.Lost.Add(41);
                ToranOpenParty.Recruited.Add(11);
                run.FortressDefeated = true;
                challenge.eventNo = 0; // The movement scan carries the candidate row, independently of the selected command.
                byte eligible = 1;
                ToranPiratesFortressGate.Postfix(challenge, 0, ref eligible);
                Check(eligible == 0, "A defeated guardian left its movement trigger active until the room was rebuilt.");
                room = ToranPassageTests.Visit("vb8", 1, interior);
                Check(new[] { 1, 3, 8 }.All(index => room.eventDat[index].eventCom.SequenceEqual(new byte[] { 253 })) &&
                    room.eventDat[9].eventForm.SequenceEqual(new byte[] { 5, 6 }),
                    "Returning after victory, recruitment or permanent loss suppressed the wrong offers.");
                ToranOpenParty.Lost.Clear();
                ToranOpenParty.Recruited.Clear();
            }
            ToranCampaign.Current = new() { OpenWorld = true };
            var legacy = ToranPassageTests.Visit("vb8", 1, interior);
            Check(legacy.eventDat.Take(10).Zip(interior.eventDat).All(pair => pair.First.eventCom == pair.Second.eventCom),
                "Legacy Discovery lost the stock recruitment scene.");
            var unknown = new EVENT_VL();
            unknown.CopyFrom(interior);
            unknown.eventDat[4].eventCom = new([253]);
            ToranCampaign.Current = new(travel: SealTravel.Free, fortress: true) { OpenWorld = true };
            var unsupported = ToranPassageTests.Visit("vb8", 1, unknown);
            Check(unsupported.eventDat.Take(10).Zip(unknown.eventDat).All(pair => pair.First.eventCom == pair.Second.eventCom),
                "An unrecognized native room received a partial fortress rewrite.");
        }
        finally { ToranCampaign.Current = previous; }
        Console.WriteLine("Pirates' Fortress: native entrance, exit, three independent invitations and guarded challenge trigger replayed.");
    }
}
