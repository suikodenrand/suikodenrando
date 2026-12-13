using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranFinaleTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Event_c Driver(EVENT_WK actor, int index) => new() { eventNo = index, eventWK = actor, eventComTMP = actor.eventCom };
    private static EVENT_VL Clone(EVENT_VL room) { var clone = new EVENT_VL(); clone.CopyFrom(room); return clone; }

    internal static void Run()
    {
        var previous = OldSrcBase.game_work;
        var oldWork = BattleBase.battle_work;
        try
        {
            var game = OldSrcBase.game_work = new();
            var party = game.party_data;
            var run = new ToranCampaign("finale", LiberationSealPlan.AllSeals) { OpenWorld = true };
            var shortRun = new ToranCampaign("other", 63) { OpenWorld = true };
            ToranFountainTests.Run(run, shortRun);
            var exit = Driver(new() { eventCom = new([65, 6, 3, 17, 23, 28, 253, 253, 253, 253, 253]) }, 1);
            ToranDiscoveryFinale.TalkOrApproach(run, exit);
            Check(exit.eventComTMP.SequenceEqual(new byte[] { 65, 6, 3, 250, 11, 0, 17, 23, 28, 253 }), "Same-visit bridge entry did not reach Ain Gide.");
            (party.area_no, party.vil_no, party.map_no) = (11, 8, 1);
            var stair = Driver(new(), 0);
            byte allowed = 1;
            ToranDiscoveryFinale.CheckPassage(shortRun, stair.eventNo, ref allowed);
            Check(allowed == 0, "The upper stair could be used before the signal.");
            string guarded = shortRun.Dialogue.Dequeue().Text;
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(shortRun, stair.eventNo, ref allowed);
            Check(allowed == 0 && shortRun.Dialogue.Count == 0, "The guarded stair reopened its dialogue while Tir remained in place.");
            OldSrcBase.global_work.village_c.player.map_x++;
            shortRun.ObservePassage();
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(shortRun, stair.eventNo, ref allowed);
            Check(shortRun.Dialogue.Dequeue().Text == guarded, "The guard could no longer be heard on a new approach.");
            var pages = ToranDialoguePages.Wrap(guarded, 2, line => line.Length <= 16).ToArray();
            Check(pages.Length > 1 && pages.All(page => page.Length <= 2 && page.All(line => line.Length <= 16)) &&
                string.Join(" ", pages.SelectMany(page => page)) == guarded, "The guard's directions lost text between native lines or pages.");
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(run, stair.eventNo, ref allowed);
            Check(allowed == 0, "The upper stair bypassed Ain Gide.");
            (party.vil_no, party.map_no) = (0, 17);
            game.battle_data = new() { ground = new() { monster_data = [new() { id = "vac_map_28_battle_01_monster_data_00" }] } };
            var battle = BattleBase.battle_work = new() { pm_kazu = 2, player_kazu = 1, monster_kazu = 1, pm_data = [new(), new() { hp = 1 }, new() { hp = 90 }] };
            ToranDiscoveryFinale.OnVictory(run);
            Check(game.tmpEventFlagS[25] == 0, "Ain Gide admitted a retreat or loss.");
            battle.pm_data[2].hp = 0;
            ToranDiscoveryFinale.OnVictory(run);
            (party.vil_no, party.map_no) = (8, 1);
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(run, stair.eventNo, ref allowed);
            Check(allowed == 1 && game.tmpEventFlagS[25] == 8, "A solo victory did not open the rooftop route.");
            (party.vil_no, party.map_no) = (8, 9);
            var garden = Driver(new() { eventForm = new([7, 25, 8, 8, 25, 16, 11, 18, 20, 12, 55, 55, 6, 6, 6, 6, 6]) }, 8);
            var player = OldSrcBase.global_work.village_c.player;
            (player.map_x, player.map_y) = (20, 55);
            ToranDiscoveryFinale.TalkOrApproach(run, garden);
            (party.vil_no, party.map_no, party.x, party.y) = (12, 0, 29, 18);
            game.tmpEventFlagS[25] |= 16;
            ToranDiscoveryFinale.Recover(run, party);
            Check((party.vil_no, party.map_no, party.x, party.y) == (8, 9, 20, 55) && game.tmpEventFlagS[25] == 8, "A Hydra wipe entered the ending.");
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(run, garden.eventNo, ref allowed);
            Check(allowed == 0, "A Hydra wipe immediately restarted the battle.");
            player.map_y = 56;
            ToranDiscoveryFinale.CheckPassage(run, garden.eventNo, ref allowed);
            player.map_y = 55;
            allowed = 1;
            ToranDiscoveryFinale.CheckPassage(run, garden.eventNo, ref allowed);
            Check(allowed == 1, "The player could not deliberately retry the Hydra.");
        }
        finally
        {
            OldSrcBase.game_work = previous;
            BattleBase.battle_work = oldWork;
        }
    }

    internal static void CheckRoute(Dictionary<(string, int), EVENT_VL> rooms)
    {
        var run = new ToranCampaign("final-palace", LiberationSealPlan.AllSeals | LiberationSealPlan.Opened);
        var flags = OldSrcBase.game_work.tmpEventFlagS;
        byte before = flags[25];
        try
        {
            flags[25] |= 8;
            EVENT_VL Visit(string village, int map)
            {
                var copy = Clone(rooms[(village, map)]);
                ToranDiscoveryFinale.Prepare(run, village, map, copy);
                return copy;
            }
            var street = Visit("va1", 0);
            Check(street.eventDat[27].eventCom.SequenceEqual(new byte[] { 11, 0, 4, 0, 0, 2, 12, 253, 253, 253, 253, 253 }),
                "The original fountain conversation no longer opens, waits and closes natively.");
            var lateCity = Visit("vac", 0);
            Check(lateCity.eventDat[0].eventForm.SequenceEqual(new byte[] { 6 }) &&
                lateCity.eventDat[0].eventCom.SequenceEqual(new byte[] { 3, 250, 0, 0, 0, 101, 107, 253 }),
                "A late-world boat/airship arrival reached the scripted city.");
            var bridge = Visit("vac", 17);
            Check(bridge.eventDat[2].eventForm[0] == 5 && bridge.eventDat[2].eventCom.TakeLast(3).SequenceEqual(new byte[] { 71, 0, 253 }) &&
                bridge.eventDat[3].eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 }), "The original bridge still requires the scripted party.");
            var garden = Visit("vad", 9);
            var closedGarden = Clone(rooms[("vad", 9)]);
            ToranDiscoveryFinale.Prepare(new ToranCampaign(), "vad", 9, closedGarden);
            Check(closedGarden.eventDat.Skip(8).All(e => e.eventForm.SequenceEqual(new byte[] { 7, 0, 0, 6 })) &&
                closedGarden.eventDat[1].eventCom.SequenceEqual(garden.eventDat[1].eventCom),
                "An older save inside the final garden bypassed the seal requirement or lost its way out.");
            var emperor = garden.eventDat[8].eventCom;
            Check(emperor.TakeLast(11).Take(6).SequenceEqual(new byte[] { 3, 252, 12, 0, 29, 18 }), "Barbarossa's scene did not transfer to the native three-head battle.");
            var ending = garden.eventDat[24].eventCom;
            Check(ending.Take(108).SequenceEqual(rooms[("vad", 9)].eventDat[24].eventCom.Take(108)) &&
                ending.TakeLast(7).SequenceEqual(new byte[] { 3, 252, 9, 0, 0, 0, 253 }), "The garden farewell or the original credits transition is missing.");
            Check(Visit("vad", 10).eventDat[1].eventCom.SequenceEqual(new byte[] { 3, 250, 0, 0, 0, 101, 7, 253 }),
                "Leaving the palace escaped into the story-locked endgame overworld.");
        }
        finally { flags[25] = before; }
    }
}
