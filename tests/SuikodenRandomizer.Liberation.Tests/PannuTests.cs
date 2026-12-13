using System;
using System.IO;
using System.Linq;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;

public static partial class LiberationSmoke
{
    private static void PannuTests()
    {
        int[] roster = new[] { 8, 1, 4, 7, 17, 19, 21, 23, 26, 35, 36, 75 };
        var all = new PannuBattle("TORAN", CombatCatalog.NormalCombatIds.Concat(new[] { 8, 8, 109, -1, 27 }));
        Require(all.Roster.Count == 76 && all.Roster.All(id => PannuCompany.Role(id).Trait != Talent.None), "fighter table");
        Require(all.Companies[3].Name == "Imperial deputy", "no duplicated commander");
        int guard = all.Companies[0].Stars[0];
        int aide = all.Companies[2].Stars[1];
        Require(all.Assign(0, 0, aide) && all.Companies[2].Stars[1] == guard, "swap formation");
        Require(!all.Assign(1, 0, 27) && !all.Assign(0, 2, 5000), "reject missing recruits");
        var demo = new PannuController(new PannuBattle("TORAN", roster));
        var battle = demo.Battle;
        Require(battle.Companies[0].Name == "Tir McDohl" && battle.Companies[2].Has(Talent.Focus), "practice formation");
        demo.Input(PannuKey.Ok);
        Require(!battle.Assign(0, 0, 1) && !battle.Act(0, PannuBattle.Gate, ArmyOrder.Wait), "lock formation and range");
        Require(!battle.Act(0, 94, ArmyOrder.Attack, 4) && !battle.Act(0, 94, ArmyOrder.Mend, 0), "reject illegal target");
        demo.Input(PannuKey.Ok);
        demo.Input(PannuKey.Up);
        demo.Input(PannuKey.Ok);
        Require(demo.Page == PannuPage.Order && battle.Companies[0].Position == 94, "no provisional move leakage");
        demo.Input(PannuKey.Back);
        demo.Input(PannuKey.Back);
        Require(demo.Cursor == 94 && !battle.Companies[0].Spent, "undo");
        demo.Input(PannuKey.Ok);
        demo.Input(PannuKey.Right);
        demo.Input(PannuKey.Ok);
        Require(demo.Orders.Contains(ArmyOrder.Gale), "available skill");
        demo.Input(PannuKey.Ok);
        Require(demo.Page == PannuPage.Target, "confirm skill preview");
        demo.Input(PannuKey.Ok);
        Require(battle.Companies[0].Spent && !battle.Companies[0].Ready(Talent.Gale) &&
            battle.Companies[1].Inspired, "single charge and movement buff");
        demo.Input(PannuKey.Menu);
        demo.Input(PannuKey.Down);
        demo.Input(PannuKey.Ok);
        Require(demo.Page == PannuPage.EndPhase && demo.Choice == 0 && !battle.Companies[1].Spent, "confirm before skipping ready companies");
        demo.Input(PannuKey.Back);
        Require(demo.Page == PannuPage.Menu && demo.Choice == 1 && battle.State == BattleState.Player, "cancel end phase");
        demo.Input(PannuKey.Ok);
        demo.Input(PannuKey.Down);
        demo.Input(PannuKey.Ok);
        Require(demo.Page == PannuPage.Enemy && battle.Companies[1].Spent, "confirmed end phase");
        for (int i = 0; i < 4; i++) demo.Tick(2);
        Require(battle.Round == 2 && !battle.Companies[1].Inspired, "round reset");
        demo.Input(PannuKey.Menu);
        demo.Input(PannuKey.Down);
        demo.Input(PannuKey.Ok);
        demo.Input(PannuKey.Down);
        demo.Input(PannuKey.Ok);
        demo.Tick(2);
        Require(battle.At(battle.AdvanceBridge) is { Enemy: true }, "promised bridge advance");
        Require(!battle.Companies[battle.LastActor].Guarding, "idle enemy should not announce an expired guard");
        for (int i = 0; i < 3; i++) demo.Tick(2);
        Require(battle.Round == 3 && demo.Page == PannuPage.Select, "player regains command before withdrawal");
        demo.Input(PannuKey.Menu);
        demo.Input(PannuKey.Up);
        demo.Input(PannuKey.Ok);
        demo.Input(PannuKey.Down);
        demo.Input(PannuKey.Ok);
        Require(demo.Closed && !demo.Accepted, "withdraw");

        int wins = 0, gates = 0, routs = 0, militia = 0;
        string? wonSeed = null;
        for (int seed = 0; seed < 64; seed++)
        {
            string key = "PANNU-" + seed;
            var sim = new PannuBattle(key, roster);
            Simulate(sim, false);
            if (sim.State == BattleState.Victory)
            {
                wonSeed ??= key;
                wins++;
                if (sim.GateTaken) gates++;
                else routs++;
            }
            var tiny = new PannuBattle(key, Array.Empty<int>());
            Simulate(tiny, true);
            if (tiny.State == BattleState.Victory) militia++;
            if (seed >= 8) continue;
            var replay = new PannuBattle(key, roster.Reverse());
            Simulate(replay, false);
            Require(sim.State == replay.State && sim.Round == replay.Round && sim.Report == replay.Report &&
                sim.Companies.Select(x => (x.Position, x.Wounds)).SequenceEqual(replay.Companies.Select(x => (x.Position, x.Wounds))),
                "stable retries and roster order");
        }
        Console.WriteLine($"Pannu opening policy over 64 seeds: {wins} victories ({gates} gate, {routs} rout), {militia} volunteer wins.");
        Require(gates > 0 && routs > 0 && militia > 0, "both victory paths and minimal roster");
        TestPannuSave(wonSeed!, roster);
        TestPannuController(wonSeed!, roster);
    }

    // Play through the public commands. No position, health or outcome setters.
    private static void Simulate(PannuBattle battle, bool favorGate)
    {
        battle.Deploy();
        for (int i = 0; i < 160 && battle.State is BattleState.Player or BattleState.Empire; i++)
        {
            if (battle.State == BattleState.Empire) { battle.AdvanceEmpire(); continue; }
            var action = Turn(battle, favorGate);
            Require(battle.Act(action.Actor.Id, action.To, action.Order, action.Target), "legal order");
        }
    }

    private static (PannuCompany Actor, int To, ArmyOrder Order, int Target) Turn(PannuBattle battle, bool favorGate)
    {
        var actor = battle.Companies.First(x => x.Active && !x.Enemy && !x.Spent);
        var moves = battle.Moves(actor);
        Require(moves.All(p => PannuBattle.Open(p) && (p == actor.Position || battle.At(p) == null)), "legal moves");
        int Cost(int pos)
        {
            if (pos / 13 <= 4) return PannuBattle.Distance(pos, PannuBattle.Gate);
            int bridge = pos % 13 < 6 || pos % 13 == 6 && actor.Id == 0 ? 56 : 60;
            return PannuBattle.Distance(pos, bridge) + 5;
        }
        int to = moves.OrderBy(Cost).ThenBy(p => p).First();
        var hit = (from v in battle.Companies
                   where v.Active && v.Enemy
                   from p in moves
                   from skill in new[] { ArmyOrder.SoulEater, ArmyOrder.Attack }
                   where PannuBattle.CanTarget(actor, p, skill, v)
                   orderby v.Wounds descending, skill descending, Cost(p), v.Id
                   select (v, p, skill)).FirstOrDefault();
        return to == PannuBattle.Gate || hit.v is null || favorGate && Cost(to) < 2
            ? (actor, to, ArmyOrder.Guard, -1) : (actor, hit.p, hit.skill, hit.v.Id);
    }

    // Replay the same decisions through the controls, including target
    // confirmation, timed exchanges, phase changes and the return button.
    private static void TestPannuController(string seed, int[] roster)
    {
        var b = new PannuBattle(seed, roster);
        var v = new PannuController(b);
        void Key(PannuKey key) => v.Input(key);
        void Point(int pos)
        {
            for (int i = 0; i < 13 && v.Cursor % 13 != pos % 13; i++) Key(v.Cursor % 13 < pos % 13 ? PannuKey.Right : PannuKey.Left);
            for (int i = 0; i < 9 && v.Cursor != pos; i++) Key(v.Cursor < pos ? PannuKey.Down : PannuKey.Up);
        }
        Key(PannuKey.Ok);
        for (int count = 0; count < 200 && (v.Exchanging || v.Page != PannuPage.Result); count++)
        {
            if (v.Exchanging || v.Page == PannuPage.Enemy) { v.Tick(2); continue; }
            Require(v.Page == PannuPage.Select, "ready for next activation");
            var action = Turn(b, false);
            Point(action.Actor.Position);
            Key(PannuKey.Ok);
            Require(v.Page == PannuPage.Move, "controller selects actor");
            Point(action.To);
            Key(PannuKey.Ok);
            Require(v.Page == PannuPage.Order && v.Orders.Contains(action.Order), "controller lists the legal order");
            for (int i = 0; i < v.Orders.Length && v.Orders[v.Choice] != action.Order; i++) Key(PannuKey.Down);
            Key(PannuKey.Ok);
            if (action.Target < 0) continue;
            Require(v.Page == PannuPage.Target && v.Targets.Any(t => t.Id == action.Target), "controller targets");
            for (int i = 0; i < v.Targets.Length && v.Targets[v.Choice].Id != action.Target; i++) Key(PannuKey.Next);
            Key(PannuKey.Ok);
        }
        Require(v.Page == PannuPage.Result && b.State == BattleState.Victory, "controller victory");
        Key(PannuKey.Ok);
        Require(v.Accepted && v.Closed, "controller returns once");
    }

    private static void TestPannuSave(string seed, int[] roster)
    {
        var data = LiberationGenerator.Create(seed, "toran", "earned");
        var campaign = new Session(data, "army", true);
        Require(campaign.BeginPannu(roster) == null, "early access blocked");
        for (int i = 0; !campaign.NeedsPannu && i < data.Objectives.Length; i++)
        {
            var n = campaign.Available().First();
            if (n.Kind == "Chest") Pickup(campaign, n.Id);
            else if (n.IsEncounter) Fight(campaign, n.Id);
            else Require(campaign.Complete(n.Id, Outcome.Success, 3, 2, 4, 1).Changed, "campaign can reach the chief");
        }
        Require(campaign.NeedsPannu && !campaign.IsAvailable("dragon") &&
            ToranLiberationSites.All.Single(s => s.Id == "dragon").Active(campaign), "dragon alternate approach");
        var before = campaign.Save("1", "before");
        var first = campaign.BeginPannu(roster);
        Require(campaign.Pending && campaign.BeginEncounter("dragon") == null && campaign.BeginPannu(roster) == null, "one operation");
        Reject<InvalidOperationException>(() => campaign.Save("1", "active"), "no partial combat save");
        Require(!campaign.FinishPannu(first, true) && campaign.NeedsPannu, "no credit for abandoned deployment");
        var loss = campaign.BeginPannu(roster);
        loss.Deploy();
        for (int i = 0; i < 150 && loss.State != BattleState.Defeat; i++)
        {
            loss.EndPhase();
            loss.AdvanceEmpire();
        }
        Require(loss.State == BattleState.Defeat && !campaign.FinishPannu(loss, true), "defeat and retry");
        var stale = campaign.BeginPannu(roster);
        Simulate(stale, false);
        campaign.Restore(before, "1", "before");
        var win = campaign.BeginPannu(roster);
        Require(!campaign.FinishPannu(stale, true) && campaign.Pending, "ignore late callbacks");
        Simulate(win, false);
        Require(campaign.FinishPannu(win, true) && !campaign.FinishPannu(win, true) && !campaign.Has("dragon"), "army victory once");
        string dir = Path.Combine(Path.GetTempPath(), "stars-pannu-" + Guid.NewGuid().ToString("N"));
        try
        {
            ToranLiberationBinding.Store(dir, "slot01", "native", "test", campaign);
            var loaded = ToranLiberationBinding.Load(dir, "slot01", "native", "test", seed);
            Require(loaded.PannuEnabled && loaded.PannuCleared && loaded.IsAvailable("dragon") &&
                loaded.BeginPannu(roster) == null, "bound victory persists");
            Fight(loaded, "dragon");
            Require(loaded.IsAvailable("kwanda") && loaded.PannuCleared, "duel stays separate");
            var original = new Session(data, "army").Save("1", "legacy");
            loaded.Restore(original, "1", "legacy");
            Require(!loaded.PannuEnabled && !loaded.PannuCleared && original.SequenceEqual(loaded.Save("1", "legacy")), "unchanged old format");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
