using System;
using System.Linq;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranSmithTests
{
    // Synthetic post-recruitment-gate room. The corpus replay independently
    // checks the original commands and the full map-copy and gate pipeline.
    private static EVENT_VL Fixture()
    {
        byte[] shop = [67, 3, 3, 251, 253, 253, 253, 253, 253];
        return new()
        {
            eventDat =
            [
                new() { flag1 = 3, image = 72, x = 13, y = 24, eventForm = new([20, 255, 0, 14, 70, 14, 69, 14, 5, 5, 6, 6, 6, 6, 6]),
                    eventPut = new([17, 72, 6, 250, 0, 6, 6, 6, 6]), eventCom = new([.. new byte[80], .. shop]) },
                new() { flag1 = 1, image = 72, eventForm = new([5, 6, 6, 6, 6, 6]), eventCom = new([.. new byte[43], .. shop]) },
                new() { flag1 = 7, image = 125, x = 30, y = 28, eventPut = new([6, 250, 0, 6, 6, 6, 6]),
                    eventForm = new([5, 6, 6, 6, 6, 6]), eventCom = new([11, 1, 4, 0, 4, 2, 12, 253, 253, 253, 253, 253]) },
                new() { eventCom = new([3, 0, 73, 39, 253]) }
            ]
        };
    }

    internal static void Run(EVENT_VL? stock = null)
    {
        var saved = (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work);
        var roster = ToranOpenParty.Recruited.ToArray();
        var room = stock ?? Fixture();
        try
        {
            OldSrcBase.global_work = new();
            var original = room.eventDat[2].eventCom.ToArray();
            void Enter(bool expectShop, EVENT_VL? source = null)
            {
                source ??= room;
                var flags = OldSrcBase.game_work.member_flag.ToArray();
                var working = ToranPassageTests.Visit("ve1", 4, source);
                var after = working.eventDat;
                var before = source.eventDat;
                if (ToranCampaign.Current!.Runtime.Error is not null || !OldSrcBase.game_work.member_flag.SequenceEqual(flags) ||
                    !room.eventDat[2].eventCom.SequenceEqual(original) ||
                    (expectShop ? after[2].eventCom is not [11, 1, 4, 0, 4, 2, 12, 67, 3, 3, 253, 253]
                        : !after[2].eventCom.SequenceEqual(before[2].eventCom)) ||
                    !after[2].eventForm.SequenceEqual(before[2].eventForm) || !after[2].eventPut.SequenceEqual(before[2].eventPut) ||
                    !after[0].eventPut.SequenceEqual(before[0].eventPut) ||
                    new[] { 0, 1, 3 }.Any(i => !after[i].eventCom.SequenceEqual(before[i].eventCom)))
                    throw new InvalidOperationException($"Smith changed another interaction or failed for role 72 flag {flags[72]}, shop={expectShop}.");
            }
            foreach (string seed in new[] { "15", "42", "0", "11", "stars-of-destiny" })
            {
                var run = ToranCampaign.Current = new(seed, 0, SealTravel.Progressive, true, true) { OpenWorld = true, AwaitingStart = false };
                var game = OldSrcBase.game_work = new();
                run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
                ToranDiscoveryWorld.SetStartingParty(run, game, run.Runtime.Profile.GetOpenWorldStartingRoles());
                bool recruited = seed is "15" or "42";
                if (game.member_flag[72] != (recruited ? 9 : 0)) throw new InvalidOperationException("Seeded smith start changed.");
                Enter(recruited);
                Enter(recruited);
            }
            var members = OldSrcBase.game_work.member_flag;
            foreach (bool shuffled in new[] { true, false })
            {
                var run = ToranCampaign.Current = new("15", travel: SealTravel.Free) { OpenWorld = true, AwaitingStart = false };
                run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("15", shuffled);
                foreach (byte status in new byte[] { 0, 1, 2, 3, 4, 8, 9, 11 })
                {
                    members[72] = status;
                    Enter(status is 1 or 2 or 3 or 9 or 11);
                }
                members[72] = 9;
                run.Liberation = new(LiberationGenerator.Create("smith"), "smith");
                Enter(false);
                run.Liberation = null;
                run.OpenWorld = false;
                Enter(false);
            }
            ToranCampaign.Current = new() { OpenWorld = true };
            Enter(false);
            ToranCampaign.Current = new(travel: SealTravel.Progressive) { OpenWorld = true };
            foreach (int index in new[] { 0, 1, 2 })
            {
                var changed = new EVENT_VL();
                changed.CopyFrom(room);
                var command = changed.eventDat[index].eventCom.ToArray();
                command[^9] ^= 1;
                changed.eventDat[index].eventCom = new(command);
                Enter(false, changed);
            }
            Console.WriteLine($"Smith recruitment checks passed for five seeded starts, availability, membership, repeated entry and mode controls ({(stock is null ? "fixture" : "original room")}).");
        }
        finally
        {
            (ToranCampaign.Current, OldSrcBase.game_work, OldSrcBase.global_work) = saved;
            ToranOpenParty.Recruited.Clear();
            ToranOpenParty.Recruited.UnionWith(roster);
        }
    }
}
