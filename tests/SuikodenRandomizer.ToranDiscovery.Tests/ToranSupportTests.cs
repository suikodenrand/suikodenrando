using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Recording;

internal static class ToranSupportTests
{
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var support = CaptureCatalog.Characters.Where(character => character.SourceRole == "Non-Combat")
            .Select(character => character.Id).ToArray();
        var game = new GAME_WORK();
        for (int i = 0; i < game.member_flag.Count; i++) game.member_flag[i] = (byte)(i % 3 switch { 0 => 0x40, 1 => 4, _ => 2 });
        var before = game.member_flag.ToArray();
        ToranDiscoveryWorld.RecruitSupport(game);
        foreach (int id in support)
        {
            byte expected = (byte)(((before[id] & 2) != 0 ? 0 : before[id] & ~4) | 9);
            Check(game.member_flag[id] == expected, "Support member not recruited: " + id);
        }
        foreach (int id in CombatCatalog.NormalCombatIds.Append(CombatCatalog.TirId)
            .Append(CombatCatalog.TedId).Append(CombatCatalog.OdessaId))
            Check(game.member_flag[id] == before[id], "Combat or guest membership changed: " + id);
        var once = game.member_flag.ToArray();
        ToranDiscoveryWorld.RecruitSupport(game);
        Check(game.member_flag.SequenceEqual(once), "Support recruitment was not idempotent.");

        var shortGame = new GAME_WORK { member_flag = new(new byte[106]) };
        try
        {
            ToranDiscoveryWorld.RecruitSupport(shortGame);
            throw new InvalidOperationException("A truncated member table was accepted.");
        }
        catch (InvalidOperationException error) when (error.Message == "Support recruitment flags are unavailable.") { }
        Check(shortGame.member_flag.All(flag => flag == 0), "A failed support update partially changed membership.");

        var original = new EVENT_VL
        {
            eventDat =
            [
                new() { flag1 = 3, image = 46, eventPut = new([17, 46, 6]), eventForm = new([5, 6]) },
                new() { flag1 = 3, image = 46, eventPut = new([6, 255, 0, 6]), eventForm = new([5, 6]) },
                new() { flag1 = 3, image = 47, eventPut = new([17, 47, 6]), eventForm = new([5, 6]) }
            ]
        };
        var working = new EVENT_VL();
        working.CopyFrom(original);
        ToranDiscoverySupport.RemoveWorldActors("test", 0, working, original);
        Check(working.eventDat[0].eventPut[0] == 7 && working.eventDat[0].eventForm[0] == 7 &&
            working.eventDat[1].eventPut == original.eventDat[1].eventPut &&
            working.eventDat[2].eventPut == original.eventDat[2].eventPut,
            "Support removal changed a post-recruitment service or a fighter.");

        var previousGame = OldSrcBase.game_work;
        var previousCampaign = ToranCampaign.Current;
        try
        {
            game = new GAME_WORK();
            OldSrcBase.game_work = game;
            var run = ToranCampaign.Current = new() { OpenWorld = true };
            ToranDiscoverySupportLoad.Postfix(false, game);
            Check(run.SoulOwner is null && game.member_flag.All(flag => flag == 0), "A failed load changed membership.");
            run.OpenWorld = false;
            ToranDiscoverySupportLoad.Postfix(true, game);
            Check(run.SoulOwner is null && game.member_flag.All(flag => flag == 0), "A story load changed membership.");
            run.OpenWorld = true;
            var otherGame = OldSrcBase.game_work = new GAME_WORK();
            var (bank, mask, _) = run.Seals.Chests.First();
            game.tmpEventFlagS[bank] |= mask;
            ToranDiscoverySupportLoad.Postfix(true, game);
            Check(run.SoulOwner == game && run.SoulSeals == 1, "The previous game supplied a loaded spell level.");
            Check(run.Runtime.Error is null && support.All(id => game.member_flag[id] == 9) && otherGame.member_flag.All(flag => flag == 0),
                "An existing Open World save did not receive the support members.");
        }
        finally
        {
            OldSrcBase.game_work = previousGame;
            ToranCampaign.Current = previousCampaign;
        }
    }

    internal static void CheckOriginalRecruitmentGates(Dictionary<(string, int), EVENT_VL> rooms)
    {
        // These original recruitment actors explicitly require their support
        // member to be absent. The native member flags remove those actors.
        int[] gated = [46, 57, 58, 60, 82, 83, 84, 85, 86, 87, 89, 90, 93, 94, 96, 97, 98, 99, 100, 103, 104, 105, 106];
        foreach (int id in gated)
            Check(rooms.Values.SelectMany(room => room.eventDat).Any(entry =>
                (entry.flag1 & 1) != 0 && HasAbsentMemberGate(entry.eventPut, id)),
                "The original support recruitment gate was not found for " + id);

        var previous = ToranCampaign.Current;
        try
        {
            ToranCampaign.Current = new ToranCampaign { OpenWorld = true };
            foreach (var (village, map, index) in new[]
            {
                ("vg1", 6, 0), ("vd1", 5, 0), ("vg3", 0, 1), ("vb3", 9, 3),
                ("vh1", 5, 1), ("vh1", 13, 2), ("vd7", 0, 25), ("vb1", 5, 15), ("vb1", 5, 23)
            })
            {
                var result = ToranPassageTests.Visit(village, map, rooms[(village, map)]);
                Check(result.eventDat[index].eventForm[0] == 7 && result.eventDat[index].eventForm[2] == 0,
                    "A support recruitment scene remains active at " + village + "/" + map + "/" + index);
            }
        }
        finally { ToranCampaign.Current = previous; }
    }

    private static bool HasAbsentMemberGate(IReadOnlyList<byte> code, int id)
    {
        for (int i = 0; i < code.Count;)
        {
            int op = code[i];
            if (op == 6) return false;
            int width = op switch
            {
                3 or 5 or 26 => 1,
                4 or (>= 13 and <= 18) or (>= 21 and <= 25) => 2,
                1 or 2 or (>= 7 and <= 12) or 19 or 20 => 3,
                _ => 0
            };
            if (width == 0 || i + width > code.Count) return false;
            if (op == 17 && code[i + 1] == id) return true;
            i += width;
        }
        return false;
    }
}
