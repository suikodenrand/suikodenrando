using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranGasparTests
{
    internal static void Run()
    {
        var tavern = new EVENT_VL { eventDat = Enumerable.Range(0, 16).Select(_ => new EVENT_WK()).ToList() };
        tavern.eventDat[12].flag1 = 3;
        tavern.eventDat[12].eventForm = new([20, 255, 2, 5, 6, 6, 6, 6, 6]);
        tavern.eventDat[12].x = 22;
        tavern.eventDat[12].y = 13;
        foreach (var actor in tavern.eventDat.Skip(12)) actor.image = 88;
        var board = new EVENT_VL { eventDat = [new(), new()] };
        board.eventDat[1].eventCom = new([61, 18, 3, 2, 2, 4, 61, 20, 17, 128, 0, 3, 6, 22, 20, 253]);
        CheckVisits(tavern, board);
    }

    internal static void CheckVisits(EVENT_VL tavern, EVENT_VL board, EVENT_VL? castleBoard = null)
    {
        var previous = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { OpenWorld = true };
        var party = OldSrcBase.global_work.village_c.fm_party_data;
        var from = (party.x, party.y);
        var oldMember = OldSrcBase.game_work.member_flag[88];
        var kakuWager = board.eventDat[1].eventCom.ToArray();
        void Check(bool valid, string detail)
        {
            if (!valid || run.Runtime.Error is not null) throw new InvalidOperationException(detail + " " + run.Runtime.Error);
        }
        try
        {
            if (castleBoard is not null)
            {
                // The Open World start has flag 12 bit 1 set. Without Tai Ho,
                // neither original dice-room arrival condition can start a game.
                Check(!OriginalBoardStarts(board.eventDat[0], 0xeb, false) &&
                    !OriginalBoardStarts(board.eventDat[1], 0xeb, false),
                    "The stock Gaspar arrival no longer reproduces the missing dice trigger.");
            }
            foreach (var features in new[] { OpenWorldFeatures.None, OpenWorldFeatures.GasparInKaku })
                foreach (byte member in new byte[] { 0, 9 })
                {
                    OldSrcBase.game_work.member_flag[88] = member;
                    run.Options = new(features);
                    var invitation = ToranPassageTests.Visit("vb2", 6, tavern);
                    var actor = invitation.eventDat[12];
                    Check(actor.eventPut[0] == 6 && actor.eventForm.SequenceEqual(new byte[] { 5, 6 }) &&
                        invitation.eventDat.Skip(13).All(e => e.eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 })),
                        "Gaspar's placement, recruitment outcome or story fallback can still override the tavern game.");
                    if (features == OpenWorldFeatures.None)
                    {
                        Check(actor.eventCom == tavern.eventDat[15].eventCom,
                            "Gaspar did not keep his native conversation while the game option was off.");
                        (party.x, party.y) = (22, 16);
                        var disabledBoard = ToranPassageTests.Visit("vb2", 8, board);
                        Check(disabledBoard.eventDat.Zip(board.eventDat).All(pair => pair.First.eventCom == pair.Second.eventCom &&
                            pair.First.eventForm == pair.Second.eventForm), "The Gaspar dice game was enabled with its option off.");
                        continue;
                    }
                    var code = actor.eventCom.ToArray();
                    int branch = Array.IndexOf(code, (byte)47);
                    int accept = Array.IndexOf(code, (byte)3, branch + 3);
                    int decline = Array.IndexOf(code, (byte)252, branch + 3);
                    Check(branch >= 0 && code[branch + 1] == 130 && code[branch + 2] == 252 &&
                        code.AsSpan(accept, 5).SequenceEqual(new byte[] { 3, 8, 22, 16, 253 }) && code[decline + 1] == 253,
                        "The stock Play and Don't Play choices fail to enter or decline the wager.");
                    (party.x, party.y) = (22, 15);
                    var quest = ToranPassageTests.Visit("vb2", 8, board);
                    Check(quest.eventDat.Zip(board.eventDat).All(pair => pair.First.eventCom == pair.Second.eventCom &&
                        pair.First.eventForm == pair.Second.eventForm), "An ordinary Kaku dice quest was modified.");
                    party.y = 16;
                    var free = ToranPassageTests.Visit("vb2", 8, board);
                    var wager = free.eventDat[0].eventCom.ToArray();
                    // chinchirofunc60 uses the second dice argument as a village-local
                    // message table. Kaku table 2 ends at row 30; the rules use rows 31 and 32.
                    Check(wager.Length >= 8 && wager[5] == 4 && wager[5] == kakuWager[5],
                        "The repeatable wager cannot display the dice rules from Kaku's message table.");
                    Check(ToranPassageTests.At(free.eventDat[0], 22, 16, 0) && !ToranPassageTests.At(free.eventDat[1], 22, 16, 0) &&
                        wager.Take(4).SequenceEqual(kakuWager.Take(4)) && wager[4] == 0 && wager.Skip(5).SequenceEqual(kakuWager.Skip(5)) &&
                        board.eventDat[1].eventCom.SequenceEqual(kakuWager) && kakuWager[4] == 2 &&
                        OldSrcBase.game_work.member_flag[88] == member,
                        "The dice room did not run repeatable Gaspar, close the game and return to the Kaku basement.");
                    if (castleBoard is not null)
                        Check(castleBoard.eventDat[0].eventCom[4] == wager[4], "The wager did not select the castle's repeatable play mode.");
                }
        }
        finally
        {
            OldSrcBase.game_work.member_flag[88] = oldMember;
            (party.x, party.y) = from;
            ToranCampaign.Current = previous;
        }
    }

    private static bool OriginalBoardStarts(EVENT_WK entry, byte flag12, bool taiHo)
    {
        var code = entry.eventForm;
        for (int i = 0; i < code.Count;)
        {
            switch (code[i++])
            {
                case 6: return true;
                case 7:
                case 8:
                    bool requireSet = code[i - 1] == 7;
                    int index = code[i++], mask = code[i++];
                    int bits = index == 12 ? flag12 : 0;
                    if (((bits & mask) != 0) != requireSet) return false;
                    break;
                case 16: if (code[i++] == 32 && !taiHo) return false; break;
                case 11:
                case 12:
                    int position = code[i - 1] == 11 ? 22 : 15;
                    int min = code[i++], max = code[i++];
                    if (position < min || position > max) return false;
                    break;
                default: throw new InvalidOperationException("Unexpected stock dice-room predicate.");
            }
        }
        throw new InvalidOperationException("Unterminated stock dice-room predicate.");
    }
}
